using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;

namespace UniConnect.Web.Services;

public sealed record NotificationSummary(
    int PendingConnectionRequests,
    int PendingJoinRequests,
    int PendingInvitations = 0,
    string? DisplayName = null)
{
    public int Total => PendingConnectionRequests + PendingJoinRequests + PendingInvitations;
}

/// <summary>
/// Fetches navbar user display name and all notification counts in ONE database round-trip
/// (cached per HTTP request so _Layout and NotificationBell share the single query).
/// </summary>
public class NotificationService
{
    private readonly ApplicationDbContext _db;
    private readonly Dictionary<string, NotificationSummary> _requestCache = new(StringComparer.Ordinal);

    public NotificationService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<NotificationSummary> GetForStudentAsync(string studentId, CancellationToken cancellationToken = default)
    {
        if (_requestCache.TryGetValue(studentId, out var cached))
        {
            return cached;
        }

        // Single SQL round-trip with correlated scalar counts (huge win over remote DBs).
        var row = await _db.Users
            .AsNoTracking()
            .Where(u => u.Id == studentId)
            .Select(u => new
            {
                u.FullName,
                PendingConnections = _db.ConnectionRequests.Count(
                    c => c.ToStudentId == studentId && c.Status == ConnectionStatus.Pending),
                PendingJoins = _db.GroupMemberships.Count(
                    m => m.Status == MembershipStatus.Pending && m.Group!.CreatedByStudentId == studentId),
                PendingInvites = _db.GroupMemberships.Count(
                    m => m.StudentId == studentId && m.Status == MembershipStatus.Invited)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var summary = row is null
            ? new NotificationSummary(0, 0, 0, null)
            : new NotificationSummary(row.PendingConnections, row.PendingJoins, row.PendingInvites, row.FullName);

        _requestCache[studentId] = summary;
        return summary;
    }
}
