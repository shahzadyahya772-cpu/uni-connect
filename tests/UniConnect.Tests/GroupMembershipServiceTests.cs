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
    public async Task InviteStudent_OwnerAddsAcceptedMemberWithRole_RespectingCapacity()
    {
        using var db = TestSupport.CreateDb();
        var (owner, group) = await SeedCricketGroupAsync(db, maxCapacity: 11, acceptedCount: 8);
        var invited = await AddStudentAsync(db, "invited", "Invited Bowler");
        var service = new GroupMembershipService(db);

        var result = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "Bowler");

        Assert.True(result.Succeeded);
        var membership = await db.GroupMemberships.AsNoTracking().SingleAsync(m => m.Id == result.MembershipId);
        Assert.Equal(MembershipStatus.Accepted, membership.Status);
        Assert.Equal("Bowler", membership.Role);
        Assert.NotNull(membership.RespondedAtUtc);
        Assert.Equal(9, await db.GroupMemberships.CountAsync(m => m.GroupId == group.Id && m.Status == MembershipStatus.Accepted));

        // Inviting the same accepted student again is blocked as a duplicate membership.
        var duplicate = await service.InviteStudentAsync(group.Id, owner.Id, invited.Id, "All-rounder");
        Assert.False(duplicate.Succeeded);
        Assert.Equal(MembershipError.AlreadyMember, duplicate.Error);

        // A different student can still be invited while the 9/11 group has space.
        var second = await AddStudentAsync(db, "invited-2", "Invited Keeper");
        var secondResult = await service.InviteStudentAsync(group.Id, owner.Id, second.Id, "Wicket-keeper");
        Assert.True(secondResult.Succeeded);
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
}
