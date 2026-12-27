using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;

namespace UniConnect.Tests;

public class GroupMembershipServiceTests
{
    private static async Task<(Student Owner, SportsGroup Group)> SeedCricketGroupAsync(
        ApplicationDbContext db,
        int maxCapacity = 11,
        int acceptedCount = 8)
    {
        var owner = TestSupport.NewStudent("owner", "Hamza Tariq");
        db.Users.Add(owner);

        var group = new SportsGroup
        {
            Name = "UET Tigers Cricket XI",
            Description = "Weekend cricket squad representing UET in inter-university matches.",
            CreatedByStudentId = owner.Id,
            CreatedByStudent = owner,
            MaxCapacity = maxCapacity,
            SportType = "Cricket",
            Schedule = "Saturday Evening",
            Location = "UET Main Ground",
            NeededRoles = "Bowler, Wicket-keeper, All-rounder"
        };

        group.Memberships.Add(new GroupMembership
        {
            StudentId = owner.Id,
            Student = owner,
            Role = "Captain",
            Status = MembershipStatus.Accepted,
            RequestedAtUtc = DateTime.UtcNow.AddDays(-20),
            RespondedAtUtc = DateTime.UtcNow.AddDays(-20)
        });

        for (var i = 1; i < acceptedCount; i++)
        {
            var member = TestSupport.NewStudent($"member-{i}", $"Squad Member {i}");
            db.Users.Add(member);
            group.Memberships.Add(new GroupMembership
            {
                StudentId = member.Id,
                Student = member,
                Role = i % 2 == 0 ? "Bowler" : "Batsman",
                Status = MembershipStatus.Accepted,
                RequestedAtUtc = DateTime.UtcNow.AddDays(-15),
                RespondedAtUtc = DateTime.UtcNow.AddDays(-14)
            });
        }

        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return (owner, group);
    }

    private static async Task<Student> AddStudentAsync(ApplicationDbContext db, string id, string name)
    {
        var student = TestSupport.NewStudent(id, name);
        db.Users.Add(student);
        await db.SaveChangesAsync();
        return student;
    }

    [Fact]
    public async Task RequestToJoin_WithOpenCapacity_CreatesPendingRequest()
    {
        using var db = TestSupport.CreateDb();
        var (_, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 8);
        var student = await AddStudentAsync(db, "requester", "Usman Ali");
        var service = new GroupMembershipService(db);

        var result = await service.RequestToJoinAsync(group.Id, student.Id);

        Assert.True(result.Succeeded);
        Assert.Equal(MembershipError.None, result.Error);
        Assert.True(result.MembershipId > 0);

        var membership = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == result.MembershipId);
        Assert.Equal(group.Id, membership.GroupId);
        Assert.Equal(student.Id, membership.StudentId);
        Assert.Equal(MembershipStatus.Pending, membership.Status);
        Assert.Equal("Member", membership.Role);
        Assert.Null(membership.RespondedAtUtc);

        var accepted = await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted);
        Assert.Equal(8, accepted);
    }

    [Fact]
    public async Task RequestToJoin_WhenGroupIsFull_RejectsTheTwelfthPlayer()
    {
        using var db = TestSupport.CreateDb();
        var (_, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 11);
        var twelfth = await AddStudentAsync(db, "twelfth", "Twelfth Player");
        var service = new GroupMembershipService(db);

        var result = await service.RequestToJoinAsync(group.Id, twelfth.Id);

        Assert.False(result.Succeeded);
        Assert.Equal(MembershipError.GroupFull, result.Error);
        Assert.Contains("11/11 players", result.Message);
        Assert.False(await db.GroupMemberships.AnyAsync(m => m.GroupId == group.Id && m.StudentId == twelfth.Id));
        Assert.Equal(11, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));
    }

    [Fact]
    public async Task AcceptingPendingRequest_WhenCapacityFillsInBetween_BlocksTheTwelfthMember()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 10);
        var eleventh = await AddStudentAsync(db, "eleventh", "Eleventh Player");
        var twelfth = await AddStudentAsync(db, "twelfth", "Twelfth Player");
        var service = new GroupMembershipService(db);

        // Both request while one spot is still open, so neither request consumes capacity yet.
        var eleventhRequest = await service.RequestToJoinAsync(group.Id, eleventh.Id);
        var twelfthRequest = await service.RequestToJoinAsync(group.Id, twelfth.Id);
        Assert.True(eleventhRequest.Succeeded);
        Assert.True(twelfthRequest.Succeeded);

        var acceptEleventh = await service.RespondToRequestAsync(eleventhRequest.MembershipId, owner.Id, accept: true);
        Assert.True(acceptEleventh.Succeeded);

        // The group is now 11/11: accepting the 12th student's pending request must be rejected.
        var acceptTwelfth = await service.RespondToRequestAsync(twelfthRequest.MembershipId, owner.Id, accept: true);

        Assert.False(acceptTwelfth.Succeeded);
        Assert.Equal(MembershipError.GroupFull, acceptTwelfth.Error);
        Assert.Contains("11/11 players", acceptTwelfth.Message);

        var twelfthMembership = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == twelfthRequest.MembershipId);
        Assert.Equal(MembershipStatus.Pending, twelfthMembership.Status);
        Assert.Null(twelfthMembership.RespondedAtUtc);
        Assert.Equal(11, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));
    }

    [Fact]
    public async Task RequestToJoin_WhenAlreadyAcceptedMember_IsRejected()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db);
        var service = new GroupMembershipService(db);

        var result = await service.RequestToJoinAsync(group.Id, owner.Id);

        Assert.False(result.Succeeded);
        Assert.Equal(MembershipError.AlreadyMember, result.Error);
        Assert.Equal(1, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.StudentId == owner.Id));

        var member = await AddStudentAsync(db, "existing", "Existing Member");
        db.GroupMemberships.Add(new GroupMembership { GroupId = group.Id, StudentId = member.Id, Role = "Batsman", Status = MembershipStatus.Accepted });
        await db.SaveChangesAsync();

        var memberResult = await service.RequestToJoinAsync(group.Id, member.Id);
        Assert.False(memberResult.Succeeded);
        Assert.Equal(MembershipError.AlreadyMember, memberResult.Error);
    }

    [Fact]
    public async Task RequestToJoin_TwiceWhilePending_IsRejectedAndCreatesOnlyOneRow()
    {
        using var db = TestSupport.CreateDb();
        var (_, group) = await SeedCricketGroupAsync(db);
        var student = await AddStudentAsync(db, "dupe", "Duplicate Requester");
        var service = new GroupMembershipService(db);

        var first = await service.RequestToJoinAsync(group.Id, student.Id);
        var second = await service.RequestToJoinAsync(group.Id, student.Id);

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal(MembershipError.RequestAlreadyPending, second.Error);
        Assert.Contains("already have a pending request", second.Message);
        Assert.Equal(1, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.StudentId == student.Id));
    }

    [Fact]
    public async Task RejectedStudent_CanRequestAgain_ByReusingTheSameRow()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db);
        var student = await AddStudentAsync(db, "retry", "Retry Student");
        var service = new GroupMembershipService(db);

        var first = await service.RequestToJoinAsync(group.Id, student.Id);
        var reject = await service.RespondToRequestAsync(first.MembershipId, owner.Id, accept: false);

        Assert.True(reject.Succeeded);
        Assert.Equal(MembershipStatus.Rejected, (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == first.MembershipId)).Status);

        var second = await service.RequestToJoinAsync(group.Id, student.Id);

        Assert.True(second.Succeeded);
        Assert.Equal(first.MembershipId, second.MembershipId);
        var membership = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.GroupId == group.Id && m.StudentId == student.Id);
        Assert.Equal(MembershipStatus.Pending, membership.Status);
        Assert.Null(membership.RespondedAtUtc);
        Assert.Equal("Member", membership.Role);
    }

    [Fact]
    public async Task RespondToRequest_OwnerAccepts_AddsMemberToRoster()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 8);
        var student = await AddStudentAsync(db, "req", "New Recruit");
        var service = new GroupMembershipService(db);
        var request = await service.RequestToJoinAsync(group.Id, student.Id);

        var result = await service.RespondToRequestAsync(request.MembershipId, owner.Id, accept: true);

        Assert.True(result.Succeeded);
        Assert.Contains("New Recruit is now a member", result.Message);

        var membership = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == request.MembershipId);
        Assert.Equal(MembershipStatus.Accepted, membership.Status);
        Assert.NotNull(membership.RespondedAtUtc);
        Assert.Equal(9, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));
    }

    [Fact]
    public async Task RespondToRequest_NonOwner_IsRejected()
    {
        using var db = TestSupport.CreateDb();
        var (_, group) = await SeedCricketGroupAsync(db);
        var student = await AddStudentAsync(db, "req", "New Recruit");
        var service = new GroupMembershipService(db);
        var request = await service.RequestToJoinAsync(group.Id, student.Id);

        var result = await service.RespondToRequestAsync(request.MembershipId, student.Id, accept: true);

        Assert.False(result.Succeeded);
        Assert.Equal(MembershipError.NotGroupOwner, result.Error);
        Assert.Equal(MembershipStatus.Pending, (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == request.MembershipId)).Status);
    }

    [Fact]
    public async Task RespondToRequest_AlreadyReviewed_CannotBeChangedAgain()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db);
        var student = await AddStudentAsync(db, "req", "New Recruit");
        var service = new GroupMembershipService(db);
        var request = await service.RequestToJoinAsync(group.Id, student.Id);
        await service.RespondToRequestAsync(request.MembershipId, owner.Id, accept: true);

        var second = await service.RespondToRequestAsync(request.MembershipId, owner.Id, accept: false);

        Assert.False(second.Succeeded);
        Assert.Equal(MembershipError.RequestAlreadyReviewed, second.Error);
        Assert.Equal(MembershipStatus.Accepted, (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == request.MembershipId)).Status);
    }

    [Fact]
    public async Task InviteStudent_RequiresStudentApprovalBeforeJoiningRoster()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 8);
        var invited = await AddStudentAsync(db, "invited", "Invited Bowler");
        var service = new GroupMembershipService(db);

        var result = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "Bowler");

        Assert.True(result.Succeeded);
        var membership = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == result.MembershipId);
        // Must NOT be Accepted automatically — the student has to approve first!
        Assert.Equal(MembershipStatus.Invited, membership.Status);
        Assert.Equal("Bowler", membership.Role);
        Assert.Null(membership.RespondedAtUtc);
        Assert.Equal(8, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));

        // Duplicate invite while pending is blocked.
        var duplicate = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "All-rounder");
        Assert.False(duplicate.Succeeded);
        Assert.Equal(MembershipError.AlreadyInvited, duplicate.Error);

        // RequestToJoin while invited is blocked (student should respond to invite instead).
        var joinAttempt = await service.RequestToJoinAsync(group.Id, invited.Id);
        Assert.False(joinAttempt.Succeeded);
        Assert.Equal(MembershipError.AlreadyInvited, joinAttempt.Error);

        // Even the group owner CANNOT accept on behalf of the invited student!
        var ownerAccept = await service.RespondToInviteAsync(result.MembershipId, owner.Id, accept: true);
        Assert.False(ownerAccept.Succeeded);
        Assert.Equal(MembershipError.NotInvitedStudent, ownerAccept.Error);

        // Once the invited student explicitly accepts, they join the roster.
        var accept = await service.RespondToInviteAsync(result.MembershipId, invited.Id, accept: true);
        Assert.True(accept.Succeeded);
        var accepted = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == result.MembershipId);
        Assert.Equal(MembershipStatus.Accepted, accepted.Status);
        Assert.NotNull(accepted.RespondedAtUtc);
        Assert.Equal(9, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));

        // Inviting an already-accepted student is blocked.
        var alreadyMember = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "All-rounder");
        Assert.False(alreadyMember.Succeeded);
        Assert.Equal(MembershipError.AlreadyMember, alreadyMember.Error);
    }

    [Fact]
    public async Task InviteStudent_DeclineAndCapacityRecheckOnAccept()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 10);
        var first = await AddStudentAsync(db, "first", "First Invite");
        var second = await AddStudentAsync(db, "second", "Second Invite");
        var service = new GroupMembershipService(db);

        var firstInvite = await service.InviteStudentAsync(group.Id, owner.Id, first.Id, "Bowler");
        var secondInvite = await service.InviteStudentAsync(group.Id, owner.Id, second.Id, "Batsman");
        Assert.True(firstInvite.Succeeded);
        Assert.True(secondInvite.Succeeded);

        // First declines -> marked Rejected, capacity stays 10/11.
        var decline = await service.RespondToInviteAsync(firstInvite.MembershipId, first.Id, accept: false);
        Assert.True(decline.Succeeded);
        Assert.Equal(MembershipStatus.Rejected, (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == firstInvite.MembershipId)).Status);
        Assert.Equal(10, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));

        // Second accepts -> fills the 11th spot (11/11).
        var secondAccept = await service.RespondToInviteAsync(secondInvite.MembershipId, second.Id, accept: true);
        Assert.True(secondAccept.Succeeded);
        Assert.Equal(11, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));

        // Re-inviting while full is blocked.
        var reinviteFull = await service.InviteStudentAsync(group.Id, owner.Id, first.Id, "Bowler");
        Assert.False(reinviteFull.Succeeded);
        Assert.Equal(MembershipError.GroupFull, reinviteFull.Error);
    }

    [Fact]
    public async Task RespondToInvite_WhenGroupFillsBeforeAccept_BlocksJoining()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 10);
        var invited = await AddStudentAsync(db, "invited-late", "Late Responder");
        var filler = await AddStudentAsync(db, "filler", "Filled Spot");
        var service = new GroupMembershipService(db);

        var invite = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "Bowler");
        Assert.True(invite.Succeeded);

        // Another student takes the last spot before invited student accepts.
        var joinReq = await service.RequestToJoinAsync(group.Id, filler.Id);
        Assert.True((await service.RespondToRequestAsync(joinReq.MembershipId, owner.Id, accept: true)).Succeeded);

        var lateAccept = await service.RespondToInviteAsync(invite.MembershipId, invited.Id, accept: true);
        Assert.False(lateAccept.Succeeded);
        Assert.Equal(MembershipError.GroupFull, lateAccept.Error);
        Assert.Equal(11, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));
    }

    [Fact]
    public async Task InviteStudent_WhenFullOrNotOwner_IsBlocked()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 11);
        var outsider = await AddStudentAsync(db, "outsider", "Outside Student");
        var service = new GroupMembershipService(db);

        var fullResult = await service.InviteStudentAsync(group.Id, owner.Id, outsider.Id, "Bowler");

        Assert.False(fullResult.Succeeded);
        Assert.Equal(MembershipError.GroupFull, fullResult.Error);
        Assert.Contains("Invitations are blocked", fullResult.Message);
        Assert.False(await db.GroupMemberships.AnyAsync(m => m.GroupId == group.Id && m.StudentId == outsider.Id));

        var openGroup = new SportsGroup
        {
            Name = "Open Futsal Five",
            Description = "Futsal group with open capacity for invite tests.",
            CreatedByStudentId = owner.Id,
            MaxCapacity = 5,
            SportType = "Futsal",
            Schedule = "Friday Evening",
            Location = "Court 1"
        };
        db.Groups.Add(openGroup);
        await db.SaveChangesAsync();

        var notOwner = await service.InviteStudentAsync(openGroup.Id, outsider.Id, outsider.Id, "Member");

        Assert.False(notOwner.Succeeded);
        Assert.Equal(MembershipError.NotGroupOwner, notOwner.Error);
        Assert.False(await db.GroupMemberships.AnyAsync(m => m.GroupId == openGroup.Id));
    }

    [Fact]
    public async Task RequestToJoin_UnknownGroup_ReturnsGroupNotFound()
    {
        using var db = TestSupport.CreateDb();
        var student = await AddStudentAsync(db, "req", "New Recruit");
        var service = new GroupMembershipService(db);

        var result = await service.RequestToJoinAsync(9999, student.Id);

        Assert.False(result.Succeeded);
        Assert.Equal(MembershipError.GroupNotFound, result.Error);
        Assert.Empty(await db.GroupMemberships.ToListAsync());
    }

    [Fact]
    public async Task DeleteGroup_OwnerRemovesGroupAndMemberships()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 3);
        var service = new GroupMembershipService(db);

        var result = await service.DeleteGroupAsync(group.Id, owner.Id);

        Assert.True(result.Succeeded);
        Assert.Contains("has been deleted", result.Message);
        Assert.Null(await db.Groups.FindAsync(group.Id));
        Assert.Empty(await db.GroupMemberships.Where(m => m.GroupId == group.Id).ToListAsync());
    }

    [Fact]
    public async Task DeleteGroup_NonOwnerOrUnknownGroup_IsBlocked()
    {
        using var db = TestSupport.CreateDb();
        var (_, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 2);
        var outsider = await AddStudentAsync(db, "outsider", "Not Owner");
        var service = new GroupMembershipService(db);

        var notOwner = await service.DeleteGroupAsync(group.Id, outsider.Id);
        Assert.False(notOwner.Succeeded);
        Assert.Equal(MembershipError.NotGroupOwner, notOwner.Error);
        Assert.NotNull(await db.Groups.FindAsync(group.Id));

        var missing = await service.DeleteGroupAsync(99999, outsider.Id);
        Assert.False(missing.Succeeded);
        Assert.Equal(MembershipError.GroupNotFound, missing.Error);
    }

    [Fact]
    public async Task RequestAndRespond_PreserveOrAssignCustomRole()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 2);
        var bowler = await AddStudentAsync(db, "bowler", "Fast Bowler");
        var service = new GroupMembershipService(db);

        var request = await service.RequestToJoinAsync(group.Id, bowler.Id, "Bowler");
        Assert.True(request.Succeeded);
        Assert.Equal("Bowler", (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == request.MembershipId)).Role);

        var accept = await service.RespondToRequestAsync(request.MembershipId, owner.Id, accept: true, assignedRole: "All-rounder");
        Assert.True(accept.Succeeded);
        var updated = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == request.MembershipId);
        Assert.Equal(MembershipStatus.Accepted, updated.Status);
        Assert.Equal("All-rounder", updated.Role);
    }

    [Fact]
    public void SportsGroup_RoleRequirements_ParseFormatAndComputeRemainingSlots()
    {
        var group = new SportsGroup
        {
            Name = "Campus XI",
            Description = "Cricket team with custom role slots.",
            CreatedByStudentId = "owner",
            MaxCapacity = 11,
            SportType = "Cricket",
            Schedule = "Saturday Evening",
            Location = "Main Ground",
            NeededRoles = SportsGroup.FormatRoleRequirements(new[]
            {
                new RoleRequirement("Batsman", 2),
                new RoleRequirement("Bowler", 2),
                new RoleRequirement("All-rounder", 1)
            })
        };

        Assert.Equal("Batsman:2, Bowler:2, All-rounder:1", group.NeededRoles);
        Assert.Equal(3, group.RoleRequirements.Count);
        Assert.All(group.RoleRequirements, r => Assert.True(r.HasExplicitCount));

        // 1 Batsman and 1 Bowler already filled => 1 Batsman, 1 Bowler, 1 All-rounder + 1 flexible open spot.
        var slots = group.GetRemainingOpenSlotLabels(new[] { "Captain", "Batsman", "Bowler" }, openSlots: 4);
        Assert.Equal(new[]
        {
            "Needs a batsman",
            "Needs a bowler",
            "Needs an all-rounder",
            "Open / flexible spot"
        }, slots);

        // Legacy comma-separated format without counts continues to parse cleanly.
        var legacy = SportsGroup.ParseRoleRequirements("Bowler, Wicket-keeper");
        Assert.Equal(2, legacy.Count);
        Assert.All(legacy, r => Assert.False(r.HasExplicitCount));
        Assert.Equal("Bowler", legacy[0].RoleName);
        Assert.Equal("Wicket-keeper", legacy[1].RoleName);
    }

    [Fact]
    public async Task ReservedLeaderRoles_CannotBeAssignedToNonOwners()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 2);
        var student = await AddStudentAsync(db, "challenger", "New Player");
        var service = new GroupMembershipService(db);

        // Cannot request to join as Captain or Group Leader.
        var reqCaptain = await service.RequestToJoinAsync(group.Id, student.Id, "Captain");
        Assert.False(reqCaptain.Succeeded);
        Assert.Equal(MembershipError.ReservedRole, reqCaptain.Error);

        var reqLeader = await service.RequestToJoinAsync(group.Id, student.Id, "Group Leader");
        Assert.False(reqLeader.Succeeded);
        Assert.Equal(MembershipError.ReservedRole, reqLeader.Error);

        // Cannot invite another student as Captain or Group Leader.
        var inviteCaptain = await service.InviteStudentAsync(group.Id, owner.Id, student.Id, "Captain");
        Assert.False(inviteCaptain.Succeeded);
        Assert.Equal(MembershipError.ReservedRole, inviteCaptain.Error);

        // Valid custom role works, but owner cannot promote them to Captain on accept.
        var validReq = await service.RequestToJoinAsync(group.Id, student.Id, "Striker");
        Assert.True(validReq.Succeeded);

        var acceptAsCaptain = await service.RespondToRequestAsync(validReq.MembershipId, owner.Id, accept: true, assignedRole: "Captain");
        Assert.False(acceptAsCaptain.Succeeded);
        Assert.Equal(MembershipError.ReservedRole, acceptAsCaptain.Error);

        // Vice Captain is allowed!
        var acceptAsVice = await service.RespondToRequestAsync(validReq.MembershipId, owner.Id, accept: true, assignedRole: "Vice Captain");
        Assert.True(acceptAsVice.Succeeded);
        Assert.Equal("Vice Captain", (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == validReq.MembershipId)).Role);
    }

    [Fact]
    public async Task RequestToJoin_WhenRequestedRoleQuotaIsFull_IsBlocked()
    {
        using var db = TestSupport.CreateDb();
        var (_, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 2);
        group.NeededRoles = "Bowler:1, Batsman:2";
        await db.SaveChangesAsync();

        var student = await AddStudentAsync(db, "extra-bowler", "Extra Bowler");
        var service = new GroupMembershipService(db);

        // SeedCricketGroupAsync already has 1 accepted member with role "Bowler" (i == 2? wait count 2 has owner + member-1 "Batsman")
        // Add 1 accepted Bowler to fill the quota.
        var existingBowler = await AddStudentAsync(db, "bowler-1", "First Bowler");
        db.GroupMemberships.Add(new GroupMembership { GroupId = group.Id, StudentId = existingBowler.Id, Role = "Bowler", Status = MembershipStatus.Accepted });
        await db.SaveChangesAsync();

        var fullRole = await service.RequestToJoinAsync(group.Id, student.Id, "Bowler");
        Assert.False(fullRole.Succeeded);
        Assert.Equal(MembershipError.RoleFull, fullRole.Error);

        var openRole = await service.RequestToJoinAsync(group.Id, student.Id, "Batsman");
        Assert.True(openRole.Succeeded);
        Assert.Equal("Batsman", (await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == openRole.MembershipId)).Role);
    }

    [Fact]
    public async Task CancelJoinRequestAndCancelInvite_RemovePendingRowsOnlyByAuthorizedUser()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 2);
        var requester = await AddStudentAsync(db, "req-cancel", "Requester");
        var invited = await AddStudentAsync(db, "inv-cancel", "Invited");
        var service = new GroupMembershipService(db);

        // Student withdraws their own pending join request.
        var joinReq = await service.RequestToJoinAsync(group.Id, requester.Id, "Bowler");
        Assert.True(joinReq.Succeeded);
        var cancelJoin = await service.CancelJoinRequestAsync(group.Id, requester.Id);
        Assert.True(cancelJoin.Succeeded);
        Assert.Null(await db.GroupMemberships.FindAsync(joinReq.MembershipId));

        // Cancelling when no pending request exists fails cleanly.
        var cancelAgain = await service.CancelJoinRequestAsync(group.Id, requester.Id);
        Assert.False(cancelAgain.Succeeded);
        Assert.Equal(MembershipError.RequestNotFound, cancelAgain.Error);

        // Only owner can cancel a pending invitation.
        var invite = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "Striker");
        Assert.True(invite.Succeeded);

        var notOwnerCancel = await service.CancelInviteAsync(invite.MembershipId, invited.Id);
        Assert.False(notOwnerCancel.Succeeded);
        Assert.Equal(MembershipError.NotGroupOwner, notOwnerCancel.Error);

        var ownerCancel = await service.CancelInviteAsync(invite.MembershipId, owner.Id);
        Assert.True(ownerCancel.Succeeded);
        Assert.Null(await db.GroupMemberships.FindAsync(invite.MembershipId));
    }
}
