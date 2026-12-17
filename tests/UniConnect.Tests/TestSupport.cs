using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;

namespace UniConnect.Tests;

/// <summary>Shared builders for isolated EF Core InMemory databases and pure domain objects.</summary>
internal static class TestSupport
{
    public static ApplicationDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"uniconnect-tests-{Guid.NewGuid():N}")
            .Options);

    public static Student NewStudent(string id, string fullName, string? email = null) => new()
    {
        Id = id,
        UserName = email ?? $"{id}@uniconnect.test",
        Email = email ?? $"{id}@uniconnect.test",
        EmailConfirmed = true,
        FullName = fullName,
        RegistrationNo = $"REG-{id}",
        Semester = 4
    };

    public static Interest NewInterest(string name, string category = "General") => new()
    {
        Name = name,
        Category = category
    };

    public static StudentSkill Offer(Student student, string skillName)
    {
        var skill = new Skill { Name = skillName };
        var link = new StudentSkill { Student = student, StudentId = student.Id, Skill = skill, SkillId = 0, Direction = SkillDirection.Offered };
        student.StudentSkills.Add(link);
        return link;
    }

    public static StudentSkill Want(Student student, string skillName)
    {
        var skill = new Skill { Name = skillName };
        var link = new StudentSkill { Student = student, StudentId = student.Id, Skill = skill, SkillId = 0, Direction = SkillDirection.Wanted };
        student.StudentSkills.Add(link);
        return link;
    }

    public static StudySubject NewSubject(int id, string name, string level = "Intermediate") => new()
    {
        Id = id,
        Name = name,
        Level = level
    };

    public static Student WithAvailability(this Student student, params (DayOfWeek Day, TimeSlot Slot)[] slots)
    {
        foreach (var (day, slot) in slots)
        {
            student.Availabilities.Add(new Availability
            {
                StudentId = student.Id,
                DayOfWeek = day,
                TimeSlot = slot
            });
        }

        return student;
    }

    public static Student WithInterests(this Student student, params string[] names)
    {
        foreach (var name in names)
        {
            student.Interests.Add(NewInterest(name));
        }

        return student;
    }

    public static GroupMembership Accepted(string studentId, string role = "Member") => new()
    {
        StudentId = studentId,
        Role = role,
        Status = MembershipStatus.Accepted,
        RequestedAtUtc = DateTime.UtcNow.AddDays(-10),
        RespondedAtUtc = DateTime.UtcNow.AddDays(-9)
    };

    public static IEnumerable<GroupMembership> AcceptedMemberships(int count)
    {
        for (var i = 0; i < count; i++)
        {
            yield return Accepted($"member-{i}");
        }
    }
}
