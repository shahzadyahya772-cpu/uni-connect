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

            if (existing.Status == MembershipStatus.Invited)
            {
                return MembershipResult.Failure(
                    MembershipError.AlreadyInvited,
                    $"You already have an invitation to join {group.Name}. Accept or decline it from your invitations.");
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
        if (!string.Equals(group.CreatedByStudentId, studentId, StringComparison.Ordinal) && IsReservedLeaderRole(assignedRole))
        {
            return MembershipResult.Failure(
                MembershipError.ReservedRole,
                $"Only the group creator can hold the {assignedRole} role. Please choose a different role.");
        }

        if (group is SportsGroup sportsGroup && !string.Equals(assignedRole, "Member", StringComparison.OrdinalIgnoreCase))
        {
            var roleReq = sportsGroup.RoleRequirements.FirstOrDefault(r =>
                r.HasExplicitCount && string.Equals(r.RoleName, assignedRole, StringComparison.OrdinalIgnoreCase));
            if (roleReq is not null)
            {
                var filled = group.Memberships.Count(m =>
                    m.Status == MembershipStatus.Accepted &&
                    string.Equals(m.Role?.Trim(), roleReq.RoleName, StringComparison.OrdinalIgnoreCase));
                if (filled >= roleReq.Count)
                {
                    return MembershipResult.Failure(
                        MembershipError.RoleFull,
                        $"All {roleReq.Count} {roleReq.RoleName} {(roleReq.Count == 1 ? "slot is" : "slots are")} already filled in {group.Name}. Please choose another open role.");
                }
            }
        }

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

            string? nextRole = null;
            if (!string.IsNullOrWhiteSpace(assignedRole))
            {
                nextRole = NormalizeRole(assignedRole);
                if (!string.Equals(group.CreatedByStudentId, membership.StudentId, StringComparison.Ordinal) && IsReservedLeaderRole(nextRole))
                {
                    return MembershipResult.Failure(
                        MembershipError.ReservedRole,
                        $"Only the group creator can hold the {nextRole} role.");
                }
            }

            membership.Status = MembershipStatus.Accepted;
            if (nextRole is not null)
            {
                membership.Role = nextRole;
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
    /// Owner-initiated invitation. Creates a pending invitation that the student must
    /// explicitly accept before being added to the group (never auto-accepted).
    /// Capacity and duplicate rules are still enforced here.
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
        if (existing is not null)
        {
            if (existing.Status == MembershipStatus.Accepted)
            {
                return MembershipResult.Failure(
                    MembershipError.AlreadyMember,
                    $"{student.FullName} is already a member of {group.Name}.");
            }

            if (existing.Status == MembershipStatus.Invited)
            {
                return MembershipResult.Failure(
                    MembershipError.AlreadyInvited,
                    $"An invitation is already waiting for {student.FullName} to accept.");
            }

            if (existing.Status == MembershipStatus.Pending)
            {
                return MembershipResult.Failure(
                    MembershipError.RequestAlreadyPending,
                    $"{student.FullName} has already requested to join {group.Name}. Review their request in Pending join requests.");
            }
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
        if (!string.Equals(group.CreatedByStudentId, studentId, StringComparison.Ordinal) && IsReservedLeaderRole(assignedRole))
        {
            return MembershipResult.Failure(
                MembershipError.ReservedRole,
                $"Only the group creator can hold the {assignedRole} role. Please choose another role to invite as.");
        }

        if (existing is not null)
        {
            // Reuse a previously declined/rejected row so uniqueness on (GroupId, StudentId) holds.
            existing.Status = MembershipStatus.Invited;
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
                Status = MembershipStatus.Invited,
                RequestedAtUtc = now,
                RespondedAtUtc = null
            };
            _db.GroupMemberships.Add(existing);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return MembershipResult.Success(
            $"Invitation sent to {student.FullName} as {assignedRole}. They will join once they accept.",
            existing.Id);
    }

    /// <summary>
    /// Allows the invited student (and only that student) to accept or decline a group invitation.
    /// Re-checks group capacity on acceptance so the group can never overflow.
    /// </summary>
    public async Task<MembershipResult> RespondToInviteAsync(
        int membershipId,
        string studentId,
        bool accept,
        CancellationToken cancellationToken = default)
    {
        var membership = await _db.GroupMemberships
            .Include(m => m.Group!)
            .ThenInclude(g => g.Memberships)
            .FirstOrDefaultAsync(m => m.Id == membershipId, cancellationToken);

        if (membership is null || membership.Group is null)
        {
            return MembershipResult.Failure(MembershipError.RequestNotFound, "Invitation not found.");
        }

        if (!string.Equals(membership.StudentId, studentId, StringComparison.Ordinal))
        {
            return MembershipResult.Failure(
                MembershipError.NotInvitedStudent,
                "Only the invited student can accept or decline this invitation.");
        }

        if (membership.Status != MembershipStatus.Invited)
        {
            return MembershipResult.Failure(
                MembershipError.RequestAlreadyReviewed,
                "This invitation has already been handled.");
        }

        var group = membership.Group;
        if (accept)
        {
            var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
            IJoinable joinable = group;
            if (joinable.IsFull(acceptedCount))
            {
                return MembershipResult.Failure(
                    MembershipError.GroupFull,
                    $"{group.Name} is already full ({acceptedCount}/{group.MaxCapacity} {group.CapacityUnit}). You cannot join right now.");
            }

            membership.Status = MembershipStatus.Accepted;
            membership.RespondedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            return MembershipResult.Success($"You joined {group.Name} as {membership.Role}.", membership.Id);
        }

        membership.Status = MembershipStatus.Rejected;
        membership.RespondedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
        return MembershipResult.Success($"You declined the invitation to {group.Name}.", membership.Id);
    }

    /// <summary>
    /// Allows a student to cancel/withdraw their own pending join request.
    /// </summary>
    public async Task<MembershipResult> CancelJoinRequestAsync(
        int groupId,
        string studentId,
        CancellationToken cancellationToken = default)
    {
        var membership = await _db.GroupMemberships
            .Include(m => m.Group)
            .FirstOrDefaultAsync(m => m.GroupId == groupId && m.StudentId == studentId, cancellationToken);

        if (membership is null || membership.Status != MembershipStatus.Pending)
        {
            return MembershipResult.Failure(
                MembershipError.RequestNotFound,
                "You do not have a pending join request for this group.");
        }

        var groupName = membership.Group?.Name ?? "this group";
        _db.GroupMemberships.Remove(membership);
        await _db.SaveChangesAsync(cancellationToken);

        return MembershipResult.Success($"Cancelled your join request to {groupName}.", membership.Id);
    }

    /// <summary>
    /// Allows the group owner to cancel/withdraw a pending invitation before the student responds.
    /// </summary>
    public async Task<MembershipResult> CancelInviteAsync(
        int membershipId,
        string ownerId,
        CancellationToken cancellationToken = default)
    {
        var membership = await _db.GroupMemberships
            .Include(m => m.Group)
            .Include(m => m.Student)
            .FirstOrDefaultAsync(m => m.Id == membershipId, cancellationToken);

        if (membership is null || membership.Group is null)
        {
            return MembershipResult.Failure(MembershipError.RequestNotFound, "Invitation not found.");
        }

        if (!string.Equals(membership.Group.CreatedByStudentId, ownerId, StringComparison.Ordinal))
        {
            return MembershipResult.Failure(
                MembershipError.NotGroupOwner,
                "Only the group owner can cancel this invitation.");
        }

        if (membership.Status != MembershipStatus.Invited)
        {
            return MembershipResult.Failure(
                MembershipError.RequestAlreadyReviewed,
                "Only pending invitations can be cancelled.");
        }

        var studentName = membership.Student?.FullName ?? "the student";
        _db.GroupMemberships.Remove(membership);
        await _db.SaveChangesAsync(cancellationToken);

        return MembershipResult.Success($"Cancelled the invitation sent to {studentName}.", membership.Id);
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

    public static bool IsReservedLeaderRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        var normalized = role.Trim();
        return string.Equals(normalized, "Captain", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(normalized, "Group Leader", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeRole(string? role)
    {
        var normalized = string.IsNullOrWhiteSpace(role) ? "Member" : role.Trim();
        return normalized.Length > 40 ? normalized[..40] : normalized;
    }
}
