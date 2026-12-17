using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;

namespace UniConnect.Web.Services;

public sealed record NotificationSummary(int PendingConnectionRequests, int PendingJoinRequests)
{
    public int Total => PendingConnectionRequests + PendingJoinRequests;
}

public class NotificationService
{
    private readonly ApplicationDbContext _db;

    public NotificationService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<NotificationSummary> GetForStudentAsync(string studentId, CancellationToken cancellationToken = default)
    {
        var pendingConnections = await _db.ConnectionRequests.CountAsync(
            c => c.ToStudentId == studentId && c.Status == ConnectionStatus.Pending,
            cancellationToken);

        var pendingJoins = await _db.GroupMemberships.CountAsync(
            m => m.Status == MembershipStatus.Pending && m.Group!.CreatedByStudentId == studentId,
            cancellationToken);

        return new NotificationSummary(pendingConnections, pendingJoins);
    }
}
