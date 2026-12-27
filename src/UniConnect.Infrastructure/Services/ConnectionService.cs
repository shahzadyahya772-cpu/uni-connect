using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;

namespace UniConnect.Infrastructure.Services;

/// <summary>
/// Owns connection-request transitions and the contact-details privacy rule.
/// </summary>
public class ConnectionService
{
    private readonly ApplicationDbContext _db;

    public ConnectionService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<ConnectionResult> SendRequestAsync(
        string fromStudentId,
        string toStudentId,
        ConnectionType type,
        string? matchReason,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(fromStudentId, toStudentId, StringComparison.Ordinal))
        {
            return ConnectionResult.Failure(ConnectionError.CannotConnectToSelf, "You cannot send a connection request to yourself.");
        }

        var reason = (matchReason ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            return ConnectionResult.Failure(ConnectionError.InvalidReason, "A match reason is required for every connection request.");
        }

        if (reason.Length > 500)
        {
            return ConnectionResult.Failure(ConnectionError.InvalidReason, "Match reason cannot exceed 500 characters.");
        }

        var targetExists = await _db.Users.AnyAsync(s => s.Id == toStudentId, cancellationToken);
        if (!targetExists)
        {
            return ConnectionResult.Failure(ConnectionError.TargetNotFound, "That student no longer exists.");
        }

        // Look in both directions: there is at most one row per pair.
        var existing = await _db.ConnectionRequests.FirstOrDefaultAsync(
            c => (c.FromStudentId == fromStudentId && c.ToStudentId == toStudentId) ||
                 (c.FromStudentId == toStudentId && c.ToStudentId == fromStudentId),
            cancellationToken);

        var now = DateTime.UtcNow;
        if (existing is not null)
        {
            if (existing.Status == ConnectionStatus.Accepted)
            {
                return ConnectionResult.Failure(ConnectionError.AlreadyConnected, "You are already connected with this student.");
            }

            if (existing.Status == ConnectionStatus.Pending)
            {
                return ConnectionResult.Failure(ConnectionError.RequestAlreadyPending, "A connection request between you two is already pending.");
            }

            // Declined earlier: reuse the row for a fresh request.
            existing.FromStudentId = fromStudentId;
            existing.ToStudentId = toStudentId;
            existing.Type = type;
            existing.MatchReason = reason;
            existing.Status = ConnectionStatus.Pending;
            existing.CreatedAtUtc = now;
            existing.RespondedAtUtc = null;
        }
        else
        {
            existing = new ConnectionRequest
            {
                FromStudentId = fromStudentId,
                ToStudentId = toStudentId,
                Type = type,
                MatchReason = reason,
                Status = ConnectionStatus.Pending,
                CreatedAtUtc = now
            };
            _db.ConnectionRequests.Add(existing);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return ConnectionResult.Failure(ConnectionError.RequestAlreadyPending, "A connection request between you two is already pending.");
        }

        return ConnectionResult.Success("Connection request sent.", existing.Id);
    }

    public async Task<ConnectionResult> RespondToRequestAsync(
        int requestId,
        string currentStudentId,
        bool accept,
        CancellationToken cancellationToken = default)
    {
        var request = await _db.ConnectionRequests
            .Include(c => c.FromStudent)
            .Include(c => c.ToStudent)
            .FirstOrDefaultAsync(c => c.Id == requestId, cancellationToken);

        if (request is null)
        {
            return ConnectionResult.Failure(ConnectionError.RequestNotFound, "Connection request not found.");
        }

        if (!string.Equals(request.ToStudentId, currentStudentId, StringComparison.Ordinal))
        {
            return ConnectionResult.Failure(ConnectionError.NotRecipient, "Only the recipient can respond to this connection request.");
        }

        if (request.Status != ConnectionStatus.Pending)
        {
            return ConnectionResult.Failure(ConnectionError.RequestAlreadyHandled, "This connection request has already been handled.");
        }

        request.Status = accept ? ConnectionStatus.Accepted : ConnectionStatus.Declined;
        request.RespondedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);

        var fromName = request.FromStudent?.FullName ?? "The student";
        return ConnectionResult.Success(
            accept
                ? $"You are now connected with {fromName}. Contact details are unlocked."
                : $"You declined {fromName}'s connection request.",
            request.Id);
    }

    /// <summary>
    /// Allows the sender (and only the sender) to withdraw/cancel a pending connection request.
    /// </summary>
    public async Task<ConnectionResult> CancelRequestAsync(
        int requestId,
        string currentStudentId,
        CancellationToken cancellationToken = default)
    {
        var request = await _db.ConnectionRequests
            .Include(c => c.ToStudent)
            .FirstOrDefaultAsync(c => c.Id == requestId, cancellationToken);

        if (request is null)
        {
            return ConnectionResult.Failure(ConnectionError.RequestNotFound, "Connection request not found.");
        }

        if (!string.Equals(request.FromStudentId, currentStudentId, StringComparison.Ordinal))
        {
            return ConnectionResult.Failure(ConnectionError.NotSender, "Only the sender can cancel this connection request.");
        }

        if (request.Status != ConnectionStatus.Pending)
        {
            return ConnectionResult.Failure(ConnectionError.RequestAlreadyHandled, "Only pending connection requests can be cancelled.");
        }

        var toName = request.ToStudent?.FullName ?? "the student";
        _db.ConnectionRequests.Remove(request);
        await _db.SaveChangesAsync(cancellationToken);

        return ConnectionResult.Success($"Cancelled your connection request to {toName}.", requestId);
    }

    /// <summary>
    /// NFR-04: returns the peer's contact email only when an accepted connection exists.
    /// A pending or declined request (in either direction) always returns null.
    /// </summary>
    public async Task<string?> GetContactEmailIfConnectedAsync(
        string currentStudentId,
        string otherStudentId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(currentStudentId) ||
            string.IsNullOrWhiteSpace(otherStudentId) ||
            string.Equals(currentStudentId, otherStudentId, StringComparison.Ordinal))
        {
            return null;
        }

        var connected = await _db.ConnectionRequests.AnyAsync(
            c => c.Status == ConnectionStatus.Accepted &&
                 ((c.FromStudentId == currentStudentId && c.ToStudentId == otherStudentId) ||
                  (c.FromStudentId == otherStudentId && c.ToStudentId == currentStudentId)),
            cancellationToken);

        if (!connected)
        {
            return null;
        }

        return await _db.Users
            .Where(s => s.Id == otherStudentId)
            .Select(s => s.Email)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
