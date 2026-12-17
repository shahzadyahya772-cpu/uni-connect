using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Core.Matching;

namespace UniConnect.Tests;

public class MatchingServiceTests
{
    private readonly MatchingService _service = new();

    // ---------------------------------------------------------------------
    // Peer matching
    // ---------------------------------------------------------------------

    [Fact]
    public void RankStudents_SharedInterests_RankHigherAndExplainWhy()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza").WithInterests("Cricket", "Photography");
        var both = TestSupport.NewStudent("both", "Sara Khan").WithInterests("Cricket", "Photography");
        var one = TestSupport.NewStudent("one", "Bilal Ahmed").WithInterests("Cricket");
        var none = TestSupport.NewStudent("none", "Dania Malik").WithInterests("Chess");

        var results = _service.RankStudents(current, new[] { none, one, both });

        Assert.Equal(new[] { "both", "one", "none" }, results.Select(r => r.StudentId));
        Assert.Equal(6, results[0].Score);
        Assert.Equal(3, results[1].Score);
        Assert.Equal(0, results[2].Score);

        Assert.Equal(new[] { "Cricket", "Photography" }, results[0].SharedInterests);
        Assert.Contains("You share interests in Cricket and Photography", results[0].Reason);
        Assert.Contains("You both listed Cricket as an interest", results[1].Reason);
        Assert.All(results, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
        Assert.All(results, r => Assert.Equal(MatchTargetKind.Student, r.TargetKind));
        Assert.All(results, r => Assert.Equal(3 * r.SharedInterests.Count, r.Score));
    }

    [Fact]
    public void RankStudents_SubjectOverlap_AddsWeightAndNamesTheSubject()
    {
        var oop = TestSupport.NewSubject(1, "Object-Oriented Programming", "Intermediate");
        var dsa = TestSupport.NewSubject(2, "Data Structures", "Intermediate");

        var current = TestSupport.NewStudent("me", "Ahmed Raza");
        current.StudySubjects.Add(oop);

        var sameSubject = TestSupport.NewStudent("same", "Sara Khan");
        sameSubject.StudySubjects.Add(oop);

        var otherSubject = TestSupport.NewStudent("other", "Bilal Ahmed");
        otherSubject.StudySubjects.Add(dsa);

        var results = _service.RankStudents(current, new[] { otherSubject, sameSubject });

        Assert.Equal("same", results[0].StudentId);
        Assert.Equal(4, results[0].Score);
        Assert.Equal(new[] { "Object-Oriented Programming" }, results[0].SharedSubjects);
        Assert.Contains("You're both studying Object-Oriented Programming", results[0].Reason);
        Assert.Equal(ConnectionType.StudyPartner, results[0].SuggestedConnectionType);

        Assert.Equal("other", results[1].StudentId);
        Assert.Equal(0, results[1].Score);
        Assert.Empty(results[1].SharedSubjects);
    }

    [Fact]
    public void RankStudents_ReciprocalSkills_GetBonusAboveOneWaySwaps()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza");
        TestSupport.Offer(current, "Programming");
        TestSupport.Want(current, "Premiere Pro");

        var reciprocal = TestSupport.NewStudent("reciprocal", "Sara Khan");
        TestSupport.Offer(reciprocal, "Premiere Pro");
        TestSupport.Want(reciprocal, "Programming");

        var oneWay = TestSupport.NewStudent("oneway", "Bilal Ahmed");
        TestSupport.Offer(oneWay, "Premiere Pro");

        var noSkills = TestSupport.NewStudent("none", "Dania Malik");

        var results = _service.RankStudents(current, new[] { noSkills, oneWay, reciprocal });

        var top = results[0];
        Assert.Equal("reciprocal", top.StudentId);
        Assert.Equal(11, top.Score); // 4 + 4 + 3 reciprocal bonus
        Assert.True(top.IsReciprocalSkillMatch);
        Assert.True(top.HasSkillExchange);
        Assert.Equal(new[] { "Premiere Pro" }, top.SkillsTheyCanTeachMe);
        Assert.Equal(new[] { "Programming" }, top.SkillsICanTeachThem);
        Assert.Equal(ConnectionType.SkillExchange, top.SuggestedConnectionType);
        Assert.StartsWith("Reciprocal skill swap: you can teach Programming and they can teach Premiere Pro", top.Reason);

        var second = results[1];
        Assert.Equal("oneway", second.StudentId);
        Assert.Equal(4, second.Score);
        Assert.False(second.IsReciprocalSkillMatch);
        Assert.True(second.HasSkillExchange);
        Assert.Contains("they can teach you Premiere Pro", second.Reason);
        Assert.DoesNotContain("Reciprocal", second.Reason);

        Assert.Equal(0, results[2].Score);
        Assert.False(results[2].HasSkillExchange);
    }

    [Fact]
    public void RankStudents_ExcludesSelfPendingAndAccepted_ButKeepsDeclined()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza").WithInterests("Cricket");
        var self = current;
        var pendingOut = TestSupport.NewStudent("pending-out", "Pending Out").WithInterests("Cricket");
        var pendingIn = TestSupport.NewStudent("pending-in", "Pending In").WithInterests("Cricket");
        var accepted = TestSupport.NewStudent("accepted", "Accepted Peer").WithInterests("Cricket");
        var declined = TestSupport.NewStudent("declined", "Declined Peer").WithInterests("Cricket");
        var fresh = TestSupport.NewStudent("fresh", "Fresh Peer").WithInterests("Cricket");

        var requests = new[]
        {
            new ConnectionRequest { FromStudentId = "me", ToStudentId = "pending-out", Status = ConnectionStatus.Pending, Type = ConnectionType.StudyPartner, MatchReason = "Test" },
            new ConnectionRequest { FromStudentId = "pending-in", ToStudentId = "me", Status = ConnectionStatus.Pending, Type = ConnectionType.StudyPartner, MatchReason = "Test" },
            new ConnectionRequest { FromStudentId = "me", ToStudentId = "accepted", Status = ConnectionStatus.Accepted, Type = ConnectionType.StudyPartner, MatchReason = "Test" },
            new ConnectionRequest { FromStudentId = "me", ToStudentId = "declined", Status = ConnectionStatus.Declined, Type = ConnectionType.StudyPartner, MatchReason = "Test" }
        };

        var results = _service.RankStudents(current, new[] { self, pendingOut, pendingIn, accepted, declined, fresh }, requests);

        Assert.Equal(new[] { "declined", "fresh" }, results.Select(r => r.StudentId).OrderBy(id => id));
        Assert.DoesNotContain(results, r => r.StudentId == "me");
        Assert.DoesNotContain(results, r => r.StudentId is "pending-out" or "pending-in" or "accepted");
    }

    [Fact]
    public void RankStudents_NoOverlap_StillHasHumanReadableReason()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza").WithInterests("Cricket");
        var candidate = TestSupport.NewStudent("other", "Dania Malik").WithInterests("Chess");

        var result = Assert.Single(_service.RankStudents(current, new[] { candidate }));

        Assert.Equal(0, result.Score);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.Contains("No shared interests, subjects or skills yet", result.Reason);
        Assert.Equal("other", result.TargetKey);
        Assert.Equal("Dania Malik", result.DisplayName);
    }

    [Fact]
    public void RankStudents_AvailabilityOverlap_AddsSmallBonusCappedAtThree()
    {
        var slots = new[]
        {
            (DayOfWeek.Monday, TimeSlot.Morning),
            (DayOfWeek.Monday, TimeSlot.Afternoon),
            (DayOfWeek.Tuesday, TimeSlot.Morning),
            (DayOfWeek.Wednesday, TimeSlot.Evening),
            (DayOfWeek.Thursday, TimeSlot.Morning)
        };

        var current = TestSupport.NewStudent("me", "Ahmed Raza").WithAvailability(slots);
        var manyOverlaps = TestSupport.NewStudent("many", "Sara Khan").WithAvailability(slots);
        var oneOverlap = TestSupport.NewStudent("one", "Bilal Ahmed").WithAvailability(
            (DayOfWeek.Monday, TimeSlot.Morning),
            (DayOfWeek.Friday, TimeSlot.Evening));

        var results = _service.RankStudents(current, new[] { oneOverlap, manyOverlaps });

        Assert.Equal("many", results[0].StudentId);
        Assert.Equal(3, results[0].Score); // 5 shared slots but capped at +3
        Assert.Equal(5, results[0].SharedAvailability.Count);
        Assert.Contains("You are both free on", results[0].Reason);

        Assert.Equal("one", results[1].StudentId);
        Assert.Equal(1, results[1].Score);
        Assert.Equal(new[] { "Monday Morning" }, results[1].SharedAvailability);
        Assert.Contains("You share a free morning slot", results[1].Reason);
    }

    // ---------------------------------------------------------------------
    // Group matching
    // ---------------------------------------------------------------------

    [Fact]
    public void RankGroups_SportsGroup_ScoresInterestAndScheduleAndRanksBestFirst()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza")
            .WithInterests("Cricket")
            .WithAvailability((DayOfWeek.Saturday, TimeSlot.Evening), (DayOfWeek.Friday, TimeSlot.Morning));

        var cricket = new SportsGroup
        {
            Id = 1,
            Name = "UET Tigers Cricket XI",
            Description = "Weekend cricket squad for UET students.",
            CreatedByStudentId = "owner",
            MaxCapacity = 11,
            SportType = "Cricket",
            Schedule = "Saturday Evening",
            Location = "UET Main Ground",
            NeededRoles = "Bowler, Wicket-keeper"
        };
        cricket.Memberships = TestSupport.AcceptedMemberships(8).ToList();

        var futsal = new SportsGroup
        {
            Id = 2,
            Name = "Friday Futsal Five",
            Description = "Five-a-side futsal every Friday night.",
            CreatedByStudentId = "owner",
            MaxCapacity = 5,
            SportType = "Futsal",
            Schedule = "Friday Evening",
            Location = "Sports Complex Court 2"
        };
        futsal.Memberships = TestSupport.AcceptedMemberships(2).ToList();

        var results = _service.RankGroups(current, new Group[] { futsal, cricket });

        Assert.Equal(new[] { 1, 2 }, results.Select(r => r.GroupId));
        Assert.Equal(MatchTargetKind.Group, results[0].TargetKind);

        var top = results[0];
        Assert.Equal(7, top.Score); // +6 cricket interest, +1 Saturday Evening schedule
        Assert.Equal(new[] { "Cricket" }, top.SharedInterests);
        Assert.Equal(new[] { "Saturday Evening" }, top.SharedAvailability);
        Assert.Equal(ConnectionType.SportsTeammate, top.SuggestedConnectionType);
        Assert.Contains("Cricket matches your interests", top.Reason);
        Assert.Contains("the schedule fits your Saturday Evening availability", top.Reason);
        Assert.Contains("3 of 11 players spots are still open.", top.Reason);
        Assert.False(top.IsFull);
        Assert.Equal(8, top.AcceptedCount);
        Assert.Equal(11, top.MaxCapacity);
        Assert.Equal(3, top.OpenSpots);

        var second = results[1];
        Assert.Equal(0, second.Score);
        Assert.Contains("Futsal is not among your interests or availability yet", second.Reason);
        Assert.Contains("3 of 5 players spots are still open.", second.Reason);
        Assert.All(results, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
    }

    [Fact]
    public void RankGroups_FullGroup_IsStillReturnedWithFullReasonAndZeroOpenSpots()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza")
            .WithInterests("Cricket")
            .WithAvailability((DayOfWeek.Saturday, TimeSlot.Evening));

        var fullGroup = new SportsGroup
        {
            Id = 3,
            Name = "Saturday Cricket Nets",
            Description = "A full cricket squad used to verify capacity messaging.",
            CreatedByStudentId = "owner",
            MaxCapacity = 12,
            SportType = "Cricket",
            Schedule = "Saturday Evening",
            Location = "UET Nets"
        };
        fullGroup.Memberships = TestSupport.AcceptedMemberships(12).ToList();

        var result = Assert.Single(_service.RankGroups(current, new[] { fullGroup }));

        Assert.True(result.IsFull);
        Assert.Equal(0, result.OpenSpots);
        Assert.Equal(12, result.AcceptedCount);
        Assert.Equal(12, result.MaxCapacity);
        Assert.Equal(7, result.Score);
        Assert.Contains("The group is full right now (12/12 players).", result.Reason);
        Assert.DoesNotContain("still open", result.Reason);
    }

    [Fact]
    public void RankGroups_ExcludedGroupIds_AreSkipped()
    {
        var current = TestSupport.NewStudent("me", "Ahmed Raza");
        var first = new SportsGroup
        {
            Id = 10,
            Name = "Group Ten",
            Description = "First group in the exclusion test.",
            CreatedByStudentId = "owner",
            MaxCapacity = 11,
            SportType = "Cricket",
            Schedule = "Saturday Evening",
            Location = "Ground A"
        };
        var second = new SportsGroup
        {
            Id = 11,
            Name = "Group Eleven",
            Description = "Second group in the exclusion test.",
            CreatedByStudentId = "owner",
            MaxCapacity = 11,
            SportType = "Futsal",
            Schedule = "Friday Evening",
            Location = "Ground B"
        };

        var results = _service.RankGroups(current, new Group[] { first, second }, new HashSet<int> { 10 });

        var only = Assert.Single(results);
        Assert.Equal(11, only.GroupId);
    }

    [Fact]
    public void RankGroups_StudyGroup_ExactSubjectScoresSix_SameNameDifferentLevelScoresThree()
    {
        var oopIntermediate = TestSupport.NewSubject(1, "Object-Oriented Programming", "Intermediate");
        var current = TestSupport.NewStudent("me", "Ahmed Raza");
        current.StudySubjects.Add(oopIntermediate);

        var exact = new StudyGroup
        {
            Id = 20,
            Name = "OOP Problem Solvers",
            Description = "Weekly study circle for Object-Oriented Programming.",
            CreatedByStudentId = "owner",
            MaxCapacity = 8,
            SubjectId = oopIntermediate.Id,
            Subject = oopIntermediate,
            Level = "Intermediate"
        };
        exact.Memberships = TestSupport.AcceptedMemberships(3).ToList();

        var differentLevel = new StudyGroup
        {
            Id = 21,
            Name = "Advanced OOP Circle",
            Description = "Advanced study circle covering design patterns.",
            CreatedByStudentId = "owner",
            MaxCapacity = 8,
            SubjectId = 2,
            Subject = TestSupport.NewSubject(2, "Object-Oriented Programming", "Advanced"),
            Level = "Advanced"
        };

        var unrelated = new StudyGroup
        {
            Id = 22,
            Name = "Calculus Crew",
            Description = "Calculus revision circle for first-year students.",
            CreatedByStudentId = "owner",
            MaxCapacity = 8,
            SubjectId = 3,
            Subject = TestSupport.NewSubject(3, "Calculus", "Beginner"),
            Level = "Beginner"
        };

        var results = _service.RankGroups(current, new Group[] { unrelated, differentLevel, exact });

        Assert.Equal(new[] { 20, 21, 22 }, results.Select(r => r.GroupId));

        var exactResult = results[0];
        Assert.Equal(6, exactResult.Score);
        Assert.Equal(new[] { "Object-Oriented Programming" }, exactResult.SharedSubjects);
        Assert.Equal(ConnectionType.StudyPartner, exactResult.SuggestedConnectionType);
        Assert.Contains("You're studying Object-Oriented Programming (Intermediate), which matches this study circle.", exactResult.Reason);
        Assert.Contains("5 of 8 members spots are still open.", exactResult.Reason);

        var levelResult = results[1];
        Assert.Equal(3, levelResult.Score);
        Assert.Equal(new[] { "Object-Oriented Programming" }, levelResult.SharedSubjects);
        Assert.Contains("You're studying Object-Oriented Programming at Intermediate level, and this circle covers Advanced.", levelResult.Reason);

        var unrelatedResult = results[2];
        Assert.Equal(0, unrelatedResult.Score);
        Assert.Empty(unrelatedResult.SharedSubjects);
        Assert.Contains("This study circle focuses on Calculus (Beginner), which is not in your study subjects yet.", unrelatedResult.Reason);
        Assert.All(results, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
        Assert.All(results, r => Assert.Equal(ConnectionType.StudyPartner, r.SuggestedConnectionType));
    }
}
