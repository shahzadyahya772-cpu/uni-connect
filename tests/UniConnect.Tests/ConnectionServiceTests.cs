using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;

namespace UniConnect.Tests;

public class ConnectionServiceTests
{
    private static async Task<(Student Ahmed, Student Sara, Student Bilal)> SeedStudentsAsync(ApplicationDbContext db)
    {
        var ahmed = TestSupport.NewStudent("ahmed", "Ahmed Raza", "ahmed@uniconnect.test");
        var sara = TestSupport.NewStudent("sara", "Sara Khan", "sara@uniconnect.test");
        var bilal = TestSupport.NewStudent("bilal", "Bilal Ahmed", "bilal@uniconnect.test");
        db.Users.AddRange(ahmed, sara, bilal);
        await db.SaveChangesAsync();
        return (ahmed, sara, bilal);
    }

    [Fact]
    public async Task SendRequest_Valid_CreatesPendingRequestWithReasonAndType()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, _) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);

        var result = await service.SendRequestAsync(
            ahmed.Id,
            sara.Id,
            ConnectionType.SkillExchange,
            "Reciprocal skill swap: you can teach Programming and they can teach Premiere Pro.");

        Assert.True(result.Succeeded);
        Assert.Equal(ConnectionError.None, result.Error);
        Assert.True(result.RequestId > 0);

        var request = await db.ConnectionRequests.AsNoTracking().SingleAsync();
        Assert.Equal(ahmed.Id, request.FromStudentId);
        Assert.Equal(sara.Id, request.ToStudentId);
        Assert.Equal(ConnectionType.SkillExchange, request.Type);
        Assert.Equal(ConnectionStatus.Pending, request.Status);
        Assert.Contains("Reciprocal skill swap", request.MatchReason);
        Assert.Null(request.RespondedAtUtc);
    }

    [Fact]
    public async Task SendRequest_InvalidInputs_AreRejected()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, _) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);

        var toSelf = await service.SendRequestAsync(ahmed.Id, ahmed.Id, ConnectionType.StudyPartner, "Same person");
        var missingReason = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "   ");
        var longReason = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, new string('x', 501));
        var missingTarget = await service.SendRequestAsync(ahmed.Id, "does-not-exist", ConnectionType.StudyPartner, "Valid reason");

        Assert.False(toSelf.Succeeded);
        Assert.Equal(ConnectionError.CannotConnectToSelf, toSelf.Error);

        Assert.False(missingReason.Succeeded);
        Assert.Equal(ConnectionError.InvalidReason, missingReason.Error);

        Assert.False(longReason.Succeeded);
        Assert.Equal(ConnectionError.InvalidReason, longReason.Error);

        Assert.False(missingTarget.Succeeded);
        Assert.Equal(ConnectionError.TargetNotFound, missingTarget.Error);

        Assert.Empty(await db.ConnectionRequests.ToListAsync());
    }

    [Fact]
    public async Task SendRequest_WhilePendingOrAfterAcceptance_IsBlockedInBothDirections()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, _) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);

        var first = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Shared OOP subject");
        Assert.True(first.Succeeded);

        var duplicateSameDirection = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Again");
        var duplicateReverseDirection = await service.SendRequestAsync(sara.Id, ahmed.Id, ConnectionType.SkillExchange, "Reverse attempt");

        Assert.False(duplicateSameDirection.Succeeded);
        Assert.Equal(ConnectionError.RequestAlreadyPending, duplicateSameDirection.Error);
        Assert.False(duplicateReverseDirection.Succeeded);
        Assert.Equal(ConnectionError.RequestAlreadyPending, duplicateReverseDirection.Error);
        Assert.Equal(1, await db.ConnectionRequests.CountAsync());

        var accept = await service.RespondToRequestAsync(first.RequestId, sara.Id, accept: true);
        Assert.True(accept.Succeeded);

        var afterAcceptSame = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Already connected");
        var afterAcceptReverse = await service.SendRequestAsync(sara.Id, ahmed.Id, ConnectionType.StudyPartner, "Already connected");

        Assert.False(afterAcceptSame.Succeeded);
        Assert.Equal(ConnectionError.AlreadyConnected, afterAcceptSame.Error);
        Assert.False(afterAcceptReverse.Succeeded);
        Assert.Equal(ConnectionError.AlreadyConnected, afterAcceptReverse.Error);
        Assert.Equal(1, await db.ConnectionRequests.CountAsync());
    }

    [Fact]
    public async Task Respond_OnlyRecipientCanRespond_AndOnlyOnce()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, bilal) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);
        var sent = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Shared OOP subject");

        var bySender = await service.RespondToRequestAsync(sent.RequestId, ahmed.Id, accept: true);
        var byUnrelated = await service.RespondToRequestAsync(sent.RequestId, bilal.Id, accept: true);

        Assert.False(bySender.Succeeded);
        Assert.Equal(ConnectionError.NotRecipient, bySender.Error);
        Assert.False(byUnrelated.Succeeded);
        Assert.Equal(ConnectionError.NotRecipient, byUnrelated.Error);
        Assert.Equal(ConnectionStatus.Pending, (await db.ConnectionRequests.AsNoTracking().SingleAsync()).Status);

        var accept = await service.RespondToRequestAsync(sent.RequestId, sara.Id, accept: true);
        Assert.True(accept.Succeeded);
        Assert.Contains("Contact details are unlocked", accept.Message);

        var secondResponse = await service.RespondToRequestAsync(sent.RequestId, sara.Id, accept: false);
        Assert.False(secondResponse.Succeeded);
        Assert.Equal(ConnectionError.RequestAlreadyHandled, secondResponse.Error);
        Assert.Equal(ConnectionStatus.Accepted, (await db.ConnectionRequests.AsNoTracking().SingleAsync()).Status);

        var missing = await service.RespondToRequestAsync(123456, sara.Id, accept: true);
        Assert.False(missing.Succeeded);
        Assert.Equal(ConnectionError.RequestNotFound, missing.Error);
    }

    [Fact]
    public async Task ContactEmail_IsHiddenUntilAccepted_ThenVisibleToBothSidesOnly()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, bilal) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);
        var sent = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.SkillExchange, "Reciprocal skill swap");

        // Pending: hidden for both students and for an unrelated third student.
        Assert.Null(await service.GetContactEmailIfConnectedAsync(ahmed.Id, sara.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(sara.Id, ahmed.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(bilal.Id, ahmed.Id));

        await service.RespondToRequestAsync(sent.RequestId, sara.Id, accept: true);

        // Accepted: both sides see each other's email, outsiders and self lookups still get nothing.
        Assert.Equal("sara@uniconnect.test", await service.GetContactEmailIfConnectedAsync(ahmed.Id, sara.Id));
        Assert.Equal("ahmed@uniconnect.test", await service.GetContactEmailIfConnectedAsync(sara.Id, ahmed.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(bilal.Id, ahmed.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(bilal.Id, sara.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(ahmed.Id, ahmed.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(ahmed.Id, "missing-student"));
    }

    [Fact]
    public async Task Decline_KeepsContactHidden_AndAllowsAFreshRequestReusingTheRow()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, _) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);
        var sent = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Shared OOP subject");

        var decline = await service.RespondToRequestAsync(sent.RequestId, sara.Id, accept: false);

        Assert.True(decline.Succeeded);
        Assert.Contains("You declined Ahmed Raza's connection request", decline.Message);
        var declined = await db.ConnectionRequests.AsNoTracking().SingleAsync();
        Assert.Equal(ConnectionStatus.Declined, declined.Status);
        Assert.NotNull(declined.RespondedAtUtc);
        Assert.Null(await service.GetContactEmailIfConnectedAsync(ahmed.Id, sara.Id));
        Assert.Null(await service.GetContactEmailIfConnectedAsync(sara.Id, ahmed.Id));

        // Sara can send a fresh request after the decline; the existing row is reused with the new direction.
        var retry = await service.SendRequestAsync(sara.Id, ahmed.Id, ConnectionType.SkillExchange, "Let's swap skills instead");

        Assert.True(retry.Succeeded);
        Assert.Equal(sent.RequestId, retry.RequestId);
        var refreshed = await db.ConnectionRequests.AsNoTracking().SingleAsync();
        Assert.Equal(sara.Id, refreshed.FromStudentId);
        Assert.Equal(ahmed.Id, refreshed.ToStudentId);
        Assert.Equal(ConnectionType.SkillExchange, refreshed.Type);
        Assert.Equal(ConnectionStatus.Pending, refreshed.Status);
        Assert.Null(refreshed.RespondedAtUtc);
        Assert.Equal(1, await db.ConnectionRequests.CountAsync());
        Assert.Null(await service.GetContactEmailIfConnectedAsync(sara.Id, ahmed.Id));

        var accept = await service.RespondToRequestAsync(retry.RequestId, ahmed.Id, accept: true);
        Assert.True(accept.Succeeded);
        Assert.Equal("ahmed@uniconnect.test", await service.GetContactEmailIfConnectedAsync(sara.Id, ahmed.Id));
        Assert.Equal("sara@uniconnect.test", await service.GetContactEmailIfConnectedAsync(ahmed.Id, sara.Id));
    }

    [Fact]
    public async Task CancelRequest_OnlySenderCanCancelPendingRequest()
    {
        using var db = TestSupport.CreateDb();
        var (ahmed, sara, bilal) = await SeedStudentsAsync(db);
        var service = new ConnectionService(db);
        var sent = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Shared subject");

        // Recipient and unrelated users cannot cancel someone else's request.
        var byRecipient = await service.CancelRequestAsync(sent.RequestId, sara.Id);
        Assert.False(byRecipient.Succeeded);
        Assert.Equal(ConnectionError.NotSender, byRecipient.Error);

        var byOutsider = await service.CancelRequestAsync(sent.RequestId, bilal.Id);
        Assert.False(byOutsider.Succeeded);
        Assert.Equal(ConnectionError.NotSender, byOutsider.Error);

        // Sender cancels pending request cleanly.
        var cancelled = await service.CancelRequestAsync(sent.RequestId, ahmed.Id);
        Assert.True(cancelled.Succeeded);
        Assert.Empty(await db.ConnectionRequests.ToListAsync());

        // Cannot cancel an accepted request.
        var second = await service.SendRequestAsync(ahmed.Id, sara.Id, ConnectionType.StudyPartner, "Retry");
        Assert.True((await service.RespondToRequestAsync(second.RequestId, sara.Id, accept: true)).Succeeded);
        var afterAccept = await service.CancelRequestAsync(second.RequestId, ahmed.Id);
        Assert.False(afterAccept.Succeeded);
        Assert.Equal(ConnectionError.RequestAlreadyHandled, afterAccept.Error);
    }
}
