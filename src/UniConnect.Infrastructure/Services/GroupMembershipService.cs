using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Core.Interfaces;
using UniConnect.Infrastructure.Data;

namespace UniConnect.Infrastructure.Services;

/// <summary>
/// Owns every state transition on GroupMembership: join requests, owner decisions
/// and owner invitations. Capacity and duplicate rules are enforced here (not just
/// hidden in the UI), so the same guarantees hold for any caller.
/// </summary>
public class GroupMembershipService
{
    private readonly ApplicationDbContext _db;

    public GroupMembershipService(ApplicationDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Creates a pending request for a student. Rejected students may ask again.
    /// A group at MaxCapacity rejects the request before anything is written.
    /// </summary>
    public async Task<MembershipResult> RequestToJoinAsync(
        int groupId,
        string studentId,
        CancellationToken cancellationToken = default) =>
        await RequestToJoinAsync(groupId, studentId, null, cancellationToken);

    /// <summary>
    /// Creates a pending request for a student with an optional preferred role.
    /// Rejected students may ask again. A group at MaxCapacity rejects the request.
    /// </summary>
    public async Task<MembershipResult> RequestToJoinAsync(
        int groupId,
        string studentId,
        string? preferredRole,
        CancellationToken cancellationToken = default)
    {
        var group = await _db.Groups
            .Include(g => g.Memberships)
            .FirstOrDefaultAsync(g => g.Id == groupId, cancellationToken);

        if (group is null)
        {
            return MembershipResult.Failure(MembershipError.GroupNotFound, "That group no longer exists.");
        }

        var studentExists = await _db.Users.AnyAsync(s => s.Id == studentId, cancellationToken);
        if (!studentExists)
        {
            return MembershipResult.Failure(MembershipError.StudentNotFound, "Student account not found.");
        }

        var existing = group.Memberships.FirstOrDefault(m => m.StudentId == studentId);
        if (existing is not null)
        {
            if (existing.Status == MembershipStatus.Accepted)
            {
                return MembershipResult.Failure(
                    MembershipError.AlreadyMember,
                    $"You are already a member of {group.Name}.");
            }

            if (existing.Status == MembershipStatus.Pending)
            {
                return MembershipResult.Failure(
                    MembershipError.RequestAlreadyPending,
                    $"You already have a pending request for {group.Name}.");
            }
        }

        var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
        IJoinable joinable = group;
        if (joinable.IsFull(acceptedCount))
        {
            return MembershipResult.Failure(
                MembershipError.GroupFull,
                $"{group.Name} is already full ({acceptedCount}/{group.MaxCapacity} {group.CapacityUnit}). Join requests are blocked.");
        }

        var assignedRole = NormalizeRole(preferredRole);
        var now = DateTime.UtcNow;
        if (existing is not null)
        {
            // Reuse the rejected row so the (GroupId, StudentId) uniqueness rule holds.
            existing.Status = MembershipStatus.Pending;
            existing.Role = assignedRole;
            existing.RequestedAtUtc = now;
            existing.RespondedAtUtc = null;
        }
        else
        {
            existing = new GroupMembership
            {
                GroupId = groupId,
                StudentId = studentId,
                Role = assignedRole,
                Status = MembershipStatus.Pending,
                RequestedAtUtc = now
            };
            _db.GroupMemberships.Add(existing);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Unique index on (GroupId, StudentId) catches any concurrent duplicate.
            return MembershipResult.Failure(
                MembershipError.RequestAlreadyPending,
                $"A membership or request for {group.Name} already exists.");
        }

        return MembershipResult.Success(
            $"Request sent to {group.Name}. The group owner will review it.",
            existing.Id);
    }

    /// <summary>
    /// Accepts or rejects a pending request. Only the group owner may decide, and
    /// accepting is blocked if the group has reached capacity since the request was made.
    /// </summary>
    public async Task<MembershipResult> RespondToRequestAsync(
        int membershipId,
        string ownerId,
        bool accept,
        CancellationToken cancellationToken = default) =>
        await RespondToRequestAsync(membershipId, ownerId, accept, null, cancellationToken);

    /// <summary>
    /// Accepts or rejects a pending request, optionally assigning a role on accept.
    /// </summary>
    public async Task<MembershipResult> RespondToRequestAsync(
        int membershipId,
        string ownerId,
        bool accept,
        string? assignedRole,
        CancellationToken cancellationToken = default)
    {
        var membership = await _db.GroupMemberships
            .Include(m => m.Group!)
            .ThenInclude(g => g.Memberships)
            .Include(m => m.Student)
            .FirstOrDefaultAsync(m => m.Id == membershipId, cancellationToken);

        if (membership is null || membership.Group is null)
        {
            return MembershipResult.Failure(MembershipError.RequestNotFound, "Join request not found.");
        }

        var group = membership.Group;
        if (!string.Equals(group.CreatedByStudentId, ownerId, StringComparison.Ordinal))
        {
            return MembershipResult.Failure(
                MembershipError.NotGroupOwner,
                "Only the group owner can manage join requests.");
        }

        if (membership.Status != MembershipStatus.Pending)
        {
            return MembershipResult.Failure(
                MembershipError.RequestAlreadyReviewed,
                "This join request has already been reviewed.");
        }

        if (accept)
        {
            var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
            IJoinable joinable = group;
            if (joinable.IsFull(acceptedCount))
            {
                return MembershipResult.Failure(
                    MembershipError.GroupFull,
                    $"{group.Name} is already full ({acceptedCount}/{group.MaxCapacity} {group.CapacityUnit}). Reject a request or remove a member before accepting more.");
            }

            membership.Status = MembershipStatus.Accepted;
            if (!string.IsNullOrWhiteSpace(assignedRole))
            {
                membership.Role = NormalizeRole(assignedRole);
            }
            membership.RespondedAtUtc = DateTime.UtcNow;

            var name = membership.Student?.FullName ?? "The student";
            await _db.SaveChangesAsync(cancellationToken);
            return MembershipResult.Success($"{name} is now a member of {group.Name} as {membership.Role}.", membership.Id);
        }

        membership.Status = MembershipStatus.Rejected;
        membership.RespondedAtUtc = DateTime.UtcNow;

        var rejectedName = membership.Student?.FullName ?? "The student";
        await _db.SaveChangesAsync(cancellationToken);
        return MembershipResult.Success($"Request from {rejectedName} was declined.", membership.Id);
    }

    /// <summary>
    /// Owner-initiated invitation. The student is added directly as an accepted member,
    /// still subject to the same capacity and duplicate rules.
    /// </summary>
    public async Task<MembershipResult> InviteStudentAsync(
        int groupId,
        string ownerId,
        string studentId,
        string? role = null,
        CancellationToken cancellationToken = default)
    {
        var group = await _db.Groups
            .Include(g => g.Memberships)
            .FirstOrDefaultAsync(g => g.Id == groupId, cancellationToken);

        if (group is null)
        {
            return MembershipResult.Failure(MembershipError.GroupNotFound, "That group no longer exists.");
        }

        if (!string.Equals(group.CreatedByStudentId, ownerId, StringComparison.Ordinal))
        {
            return MembershipResult.Failure(
                MembershipError.NotGroupOwner,
                "Only the group owner can invite members.");
        }

        var student = await _db.Users.FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);
        if (student is null)
        {
            return MembershipResult.Failure(MembershipError.StudentNotFound, "Student account not found.");
        }

        var existing = group.Memberships.FirstOrDefault(m => m.StudentId == studentId);
        if (existing is not null && existing.Status == MembershipStatus.Accepted)
        {
            return MembershipResult.Failure(
                MembershipError.AlreadyMember,
                $"{student.FullName} is already a member of {group.Name}.");
        }

        var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
        IJoinable joinable = group;
        if (joinable.IsFull(acceptedCount))
        {
            return MembershipResult.Failure(
                MembershipError.GroupFull,
                $"{group.Name} is already full ({acceptedCount}/{group.MaxCapacity} {group.CapacityUnit}). Invitations are blocked.");
        }

        var now = DateTime.UtcNow;
        var assignedRole = NormalizeRole(role);

        if (existing is not null)
        {
            existing.Status = MembershipStatus.Accepted;
            existing.Role = assignedRole;
            existing.RespondedAtUtc = now;
            existing.RequestedAtUtc = now;
        }
        else
        {
            existing = new GroupMembership
            {
                GroupId = groupId,
                StudentId = studentId,
                Role = assignedRole,
                Status = MembershipStatus.Accepted,
                RequestedAtUtc = now,
                RespondedAtUtc = now
            };
            _db.GroupMemberships.Add(existing);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return MembershipResult.Success($"{student.FullName} was added to {group.Name} as {assignedRole}.", existing.Id);
    }

    /// <summary>
    /// Permanently deletes a group and its memberships. Only the group owner may delete it.
    /// </summary>
    public async Task<MembershipResult> DeleteGroupAsync(
        int groupId,
        string ownerId,
        CancellationToken cancellationToken = default)
    {
        var group = await _db.Groups
            .Include(g => g.Memberships)
            .FirstOrDefaultAsync(g => g.Id == groupId, cancellationToken);

        if (group is null)
        {
            return MembershipResult.Failure(MembershipError.GroupNotFound, "That group no longer exists.");
        }

        if (!string.Equals(group.CreatedByStudentId, ownerId, StringComparison.Ordinal))
        {
            return MembershipResult.Failure(
                MembershipError.NotGroupOwner,
                "Only the group owner can delete this group.");
        }

        var groupName = group.Name;
        _db.GroupMemberships.RemoveRange(group.Memberships);
        _db.Groups.Remove(group);
        await _db.SaveChangesAsync(cancellationToken);

        return MembershipResult.Success($"“{groupName}” has been deleted.");
    }

    private static string NormalizeRole(string? role)
    {
        var normalized = string.IsNullOrWhiteSpace(role) ? "Member" : role.Trim();
        return normalized.Length > 40 ? normalized[..40] : normalized;
    }
}
