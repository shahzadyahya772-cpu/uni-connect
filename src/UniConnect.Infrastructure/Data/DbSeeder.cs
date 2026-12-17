using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;

namespace UniConnect.Infrastructure.Data;

/// <summary>
/// Creates roles and a realistic demo dataset. Safe to call on every startup:
/// migrations are applied, roles are ensured, and demo data is only inserted when
/// the database has no users or groups yet.
/// </summary>
public static class DbSeeder
{
    public const string StudentRole = "Student";
    public const string AdminRole = "Admin";
    public const string DemoStudentPassword = "Student@123";
    public const string DemoAdminPassword = "Admin@123";
    public const string DemoStudentEmail = "ahmed@uniconnect.local";
    public const string DemoAdminEmail = "admin@uniconnect.local";

    public static async Task SeedAsync(
        IServiceProvider services,
        string? studentPassword = null,
        string? adminPassword = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Student>>();

        await db.Database.MigrateAsync();

        await EnsureRoleAsync(roleManager, StudentRole);
        await EnsureRoleAsync(roleManager, AdminRole);

        if (await userManager.Users.AnyAsync() || await db.Groups.AnyAsync())
        {
            return;
        }

        studentPassword ??= DemoStudentPassword;
        adminPassword ??= DemoAdminPassword;

        // ------------------------------------------------------------------
        // Catalogues
        // ------------------------------------------------------------------
        var interestSeed = new (string Name, string Category)[]
        {
            ("Cricket", "Sport"), ("Football", "Sport"), ("Futsal", "Sport"),
            ("Badminton", "Sport"), ("Basketball", "Sport"), ("Table Tennis", "Sport"),
            ("Photography", "Hobby"), ("Film Making", "Hobby"), ("Music", "Hobby"),
            ("Reading", "Hobby"), ("Debating", "Hobby"), ("Chess", "Hobby"),
            ("Gaming", "Hobby"), ("Volunteering", "Hobby"), ("Coding", "Tech"),
            ("Public Speaking", "Skill"), ("Entrepreneurship", "Career")
        };
        var interests = interestSeed.ToDictionary(
            x => x.Name,
            x => new Interest { Name = x.Name, Category = x.Category },
            StringComparer.OrdinalIgnoreCase);
        db.Interests.AddRange(interests.Values);

        var skillNames = new[]
        {
            "Programming", "Premiere Pro", "Video Editing", "Public Speaking",
            "Graphic Design", "Data Analysis", "Web Development", "Mathematics",
            "Cricket Coaching", "Football Coaching", "Photography", "English Writing",
            "UI Design", "Python"
        };
        var skills = skillNames.ToDictionary(
            n => n,
            n => new Skill { Name = n },
            StringComparer.OrdinalIgnoreCase);
        db.Skills.AddRange(skills.Values);

        var subjectSeed = new (string Name, string Level)[]
        {
            ("Object-Oriented Programming", "Intermediate"),
            ("Data Structures & Algorithms", "Intermediate"),
            ("Database Systems", "Intermediate"),
            ("Software Engineering", "Intermediate"),
            ("Web Technologies", "Intermediate"),
            ("Artificial Intelligence", "Advanced"),
            ("Operating Systems", "Intermediate"),
            ("Discrete Mathematics", "Beginner"),
            ("Calculus", "Beginner"),
            ("Linear Algebra", "Intermediate")
        };
        var subjects = subjectSeed.ToDictionary(
            x => SubjectKey(x.Name, x.Level),
            x => new StudySubject { Name = x.Name, Level = x.Level },
            StringComparer.OrdinalIgnoreCase);
        db.StudySubjects.AddRange(subjects.Values);

        await db.SaveChangesAsync();

        // ------------------------------------------------------------------
        // Shortcuts for catalogue lookups inside this method
        // ------------------------------------------------------------------
        Interest I(string name) => interests[name];
        Skill Sk(string name) => skills[name];
        StudySubject Sub(string name, string level = "Intermediate") => subjects[SubjectKey(name, level)];
        static string SubjectKey(string name, string level) => $"{name}|{level}";

        async Task<Student> CreateStudentAsync(
            string email,
            string fullName,
            string registrationNo,
            int semester,
            string bio,
            string[] interestNames,
            (string Name, SkillDirection Direction)[] skillPairs,
            StudySubject[] subjectList,
            (DayOfWeek Day, TimeSlot Slot)[] slots,
            string role = StudentRole,
            string? password = null)
        {
            var student = new Student
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                RegistrationNo = registrationNo,
                Semester = semester,
                Bio = bio,
                ProfilePhotoUrl = null
            };

            var created = await userManager.CreateAsync(student, password ?? studentPassword);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create seed user {email}: {string.Join("; ", created.Errors.Select(e => e.Description))}");
            }

            var roleResult = await userManager.AddToRoleAsync(student, role);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not assign role {role} to {email}: {string.Join("; ", roleResult.Errors.Select(e => e.Description))}");
            }

            foreach (var interestName in interestNames)
            {
                student.Interests.Add(I(interestName));
            }

            foreach (var (skillName, direction) in skillPairs)
            {
                student.StudentSkills.Add(new StudentSkill
                {
                    StudentId = student.Id,
                    SkillId = Sk(skillName).Id,
                    Skill = Sk(skillName),
                    Direction = direction
                });
            }

            foreach (var subject in subjectList)
            {
                student.StudySubjects.Add(subject);
            }

            foreach (var (day, slot) in slots)
            {
                student.Availabilities.Add(new Availability
                {
                    StudentId = student.Id,
                    DayOfWeek = day,
                    TimeSlot = slot
                });
            }

            await db.SaveChangesAsync();
            return student;
        }

        // ------------------------------------------------------------------
        // Administrator
        // ------------------------------------------------------------------
        var admin = new Student
        {
            UserName = DemoAdminEmail,
            Email = DemoAdminEmail,
            EmailConfirmed = true,
            FullName = "UniConnect Admin",
            RegistrationNo = "ADMIN-001",
            Semester = 8,
            Bio = "Platform administrator. Reviews reports and keeps the community safe."
        };
        var adminCreated = await userManager.CreateAsync(admin, adminPassword);
        if (!adminCreated.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create seed admin: {string.Join("; ", adminCreated.Errors.Select(e => e.Description))}");
        }

        await userManager.AddToRoleAsync(admin, AdminRole);

        // ------------------------------------------------------------------
        // Demo students
        // ------------------------------------------------------------------
        var ahmed = await CreateStudentAsync(
            DemoStudentEmail,
            "Ahmed Raza",
            "2023-CS-001",
            4,
            "CS student who loves building things, weekend cricket and short films. Looking for a study circle and someone to swap coding lessons for video-editing tips.",
            new[] { "Cricket", "Coding", "Photography", "Film Making" },
            new[]
            {
                ("Programming", SkillDirection.Offered),
                ("Cricket Coaching", SkillDirection.Offered),
                ("Premiere Pro", SkillDirection.Wanted),
                ("Video Editing", SkillDirection.Wanted),
                ("Public Speaking", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Data Structures & Algorithms"), Sub("Database Systems") },
            new[]
            {
                (DayOfWeek.Monday, TimeSlot.Evening),
                (DayOfWeek.Wednesday, TimeSlot.Evening),
                (DayOfWeek.Friday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Morning),
                (DayOfWeek.Saturday, TimeSlot.Evening)
            });

        var sara = await CreateStudentAsync(
            "sara@uniconnect.local",
            "Sara Khan",
            "2023-CS-014",
            4,
            "Film-making club member and Premiere Pro tinkerer. I can help you turn raw footage into a clean story, and I want to finally understand programming.",
            new[] { "Film Making", "Photography", "Music" },
            new[]
            {
                ("Premiere Pro", SkillDirection.Offered),
                ("Video Editing", SkillDirection.Offered),
                ("Graphic Design", SkillDirection.Offered),
                ("Programming", SkillDirection.Wanted),
                ("Web Development", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Software Engineering"), Sub("Database Systems") },
            new[]
            {
                (DayOfWeek.Monday, TimeSlot.Evening),
                (DayOfWeek.Wednesday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Afternoon)
            });

        var ayesha = await CreateStudentAsync(
            "ayesha@uniconnect.local",
            "Ayesha Siddiqui",
            "2023-CS-022",
            4,
            "OOP tutor, debate society regular and Python enthusiast. I like breaking big problems into small, teachable pieces.",
            new[] { "Coding", "Debating", "Reading" },
            new[]
            {
                ("Mathematics", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Offered),
                ("Python", SkillDirection.Offered),
                ("Data Analysis", SkillDirection.Wanted),
                ("Programming", SkillDirection.Wanted),
                ("Web Development", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Data Structures & Algorithms"), Sub("Artificial Intelligence", "Advanced") },
            new[]
            {
                (DayOfWeek.Tuesday, TimeSlot.Evening),
                (DayOfWeek.Thursday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Afternoon)
            });

        var mahnoor = await CreateStudentAsync(
            "mahnoor@uniconnect.local",
            "Mahnoor Fatima",
            "2023-CS-031",
            3,
            "Design-minded CS student who enjoys photography walks and writing. Hoping to trade design feedback for programming basics.",
            new[] { "Photography", "Music", "Reading", "Film Making" },
            new[]
            {
                ("Graphic Design", SkillDirection.Offered),
                ("Photography", SkillDirection.Offered),
                ("English Writing", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Wanted),
                ("Programming", SkillDirection.Wanted),
                ("Premiere Pro", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Software Engineering"), Sub("Discrete Mathematics", "Beginner") },
            new[]
            {
                (DayOfWeek.Monday, TimeSlot.Evening),
                (DayOfWeek.Tuesday, TimeSlot.Afternoon),
                (DayOfWeek.Saturday, TimeSlot.Morning)
            });

        var hamza = await CreateStudentAsync(
            "hamza@uniconnect.local",
            "Hamza Tariq",
            "2023-CS-009",
            5,
            "Vice-captain of the UET Tigers and a five-a-side regular. Ask me about cricket cover drives or operating systems revision.",
            new[] { "Cricket", "Football", "Futsal", "Gaming" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Offered),
                ("Programming", SkillDirection.Wanted),
                ("Data Analysis", SkillDirection.Wanted)
            },
            new[] { Sub("Data Structures & Algorithms"), Sub("Operating Systems") },
            new[]
            {
                (DayOfWeek.Wednesday, TimeSlot.Afternoon),
                (DayOfWeek.Friday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Evening),
                (DayOfWeek.Sunday, TimeSlot.Evening)
            });

        var bilal = await CreateStudentAsync(
            "bilal@uniconnect.local",
            "Bilal Hussain",
            "2023-CS-018",
            4,
            "Opening batsman who also enjoys futsal on Fridays. Looking for people to revise databases and build side projects with.",
            new[] { "Cricket", "Football", "Futsal", "Gaming" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Wanted),
                ("Programming", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Database Systems") },
            new[]
            {
                (DayOfWeek.Wednesday, TimeSlot.Afternoon),
                (DayOfWeek.Friday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Evening)
            });

        var usman = await CreateStudentAsync(
            "usman@uniconnect.local",
            "Usman Ali",
            "2023-CS-027",
            4,
            "Fast bowler, casual gamer and web development beginner. Always up for a net session before the weekend match.",
            new[] { "Cricket", "Gaming" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Programming", SkillDirection.Wanted),
                ("Web Development", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Web Technologies") },
            new[]
            {
                (DayOfWeek.Saturday, TimeSlot.Evening),
                (DayOfWeek.Sunday, TimeSlot.Evening)
            });

        var zain = await CreateStudentAsync(
            "zain@uniconnect.local",
            "Zain Abbas",
            "2023-CS-033",
            3,
            "All-rounder on the field, goalkeeper on Fridays. I enjoy photography and picking up new programming tricks.",
            new[] { "Cricket", "Futsal", "Music" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Photography", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Wanted),
                ("Programming", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Data Structures & Algorithms") },
            new[]
            {
                (DayOfWeek.Friday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Evening),
                (DayOfWeek.Sunday, TimeSlot.Evening)
            });

        var faisal = await CreateStudentAsync(
            "faisal@uniconnect.local",
            "Faisal Iqbal",
            "2023-CS-041",
            5,
            "Wicket-keeper and AI elective student. I like reading history and would love to improve my technical writing.",
            new[] { "Cricket", "Reading" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("English Writing", SkillDirection.Wanted)
            },
            new[] { Sub("Operating Systems"), Sub("Artificial Intelligence", "Advanced") },
            new[]
            {
                (DayOfWeek.Saturday, TimeSlot.Evening)
            });

        var ali = await CreateStudentAsync(
            "ali@uniconnect.local",
            "Ali Hassan",
            "2024-CS-006",
            2,
            "Second-year CS student, lively fielder and gaming fan. Trying to get comfortable with programming this semester.",
            new[] { "Cricket", "Gaming" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Programming", SkillDirection.Wanted)
            },
            new[] { Sub("Discrete Mathematics", "Beginner"), Sub("Calculus", "Beginner") },
            new[]
            {
                (DayOfWeek.Saturday, TimeSlot.Evening)
            });

        var umar = await CreateStudentAsync(
            "umar@uniconnect.local",
            "Umar Farooq",
            "2024-CS-012",
            2,
            "Fielder, volunteer at campus clean-up drives and a keen learner of public speaking.",
            new[] { "Cricket", "Volunteering" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Wanted),
                ("English Writing", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Calculus", "Beginner") },
            new[]
            {
                (DayOfWeek.Saturday, TimeSlot.Evening),
                (DayOfWeek.Sunday, TimeSlot.Evening)
            });

        var hassan = await CreateStudentAsync(
            "hassan@uniconnect.local",
            "Hassan Javed",
            "2023-CS-045",
            4,
            "Cricket all-rounder hopeful, football winger and maths peer tutor. I want to build confidence in programming and public speaking.",
            new[] { "Cricket", "Football", "Futsal", "Coding" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Mathematics", SkillDirection.Offered),
                ("Programming", SkillDirection.Wanted),
                ("Public Speaking", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Data Structures & Algorithms") },
            new[]
            {
                (DayOfWeek.Wednesday, TimeSlot.Afternoon),
                (DayOfWeek.Friday, TimeSlot.Evening),
                (DayOfWeek.Saturday, TimeSlot.Evening),
                (DayOfWeek.Sunday, TimeSlot.Evening)
            });

        var fatima = await CreateStudentAsync(
            "fatima@uniconnect.local",
            "Fatima Noor",
            "2023-EE-010",
            4,
            "Electrical engineering student who plays badminton to unwind. I write well and want to get better at presentations and design.",
            new[] { "Badminton", "Reading", "Photography", "Volunteering" },
            new[]
            {
                ("English Writing", SkillDirection.Offered),
                ("Photography", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Wanted),
                ("Graphic Design", SkillDirection.Wanted)
            },
            new[] { Sub("Software Engineering"), Sub("Discrete Mathematics", "Beginner") },
            new[]
            {
                (DayOfWeek.Tuesday, TimeSlot.Afternoon),
                (DayOfWeek.Thursday, TimeSlot.Afternoon),
                (DayOfWeek.Saturday, TimeSlot.Morning)
            });

        var saad = await CreateStudentAsync(
            "saad@uniconnect.local",
            "Saad Mahmood",
            "2023-ME-004",
            5,
            "Mechanical engineering student, football organiser and futsal captain. I enjoy coaching and analytics in equal measure.",
            new[] { "Football", "Futsal", "Cricket", "Gaming" },
            new[]
            {
                ("Cricket Coaching", SkillDirection.Offered),
                ("Football Coaching", SkillDirection.Offered),
                ("Public Speaking", SkillDirection.Wanted),
                ("Data Analysis", SkillDirection.Wanted)
            },
            new[] { Sub("Calculus", "Beginner"), Sub("Linear Algebra") },
            new[]
            {
                (DayOfWeek.Wednesday, TimeSlot.Afternoon),
                (DayOfWeek.Friday, TimeSlot.Evening),
                (DayOfWeek.Sunday, TimeSlot.Evening)
            });

        var sana = await CreateStudentAsync(
            "sana@uniconnect.local",
            "Sana Yousaf",
            "2023-CS-050",
            3,
            "Badminton club organiser and self-taught designer. I can help with visual identity while learning web development from a patient mentor.",
            new[] { "Badminton", "Reading", "Photography", "Music" },
            new[]
            {
                ("Graphic Design", SkillDirection.Offered),
                ("English Writing", SkillDirection.Offered),
                ("Web Development", SkillDirection.Wanted),
                ("Public Speaking", SkillDirection.Wanted),
                ("Programming", SkillDirection.Wanted)
            },
            new[] { Sub("Object-Oriented Programming"), Sub("Web Technologies"), Sub("Software Engineering") },
            new[]
            {
                (DayOfWeek.Tuesday, TimeSlot.Afternoon),
                (DayOfWeek.Thursday, TimeSlot.Afternoon),
                (DayOfWeek.Saturday, TimeSlot.Morning)
            });

        var iqra = await CreateStudentAsync(
            "iqra@uniconnect.local",
            "Iqra Aslam",
            "2023-CS-056",
            3,
            "Badminton regular and volunteer event helper. I enjoy presenting ideas and want to learn programming and photography.",
            new[] { "Badminton", "Volunteering", "Gaming" },
            new[]
            {
                ("Public Speaking", SkillDirection.Offered),
                ("Programming", SkillDirection.Wanted),
                ("Photography", SkillDirection.Wanted)
            },
            new[] { Sub("Database Systems"), Sub("Discrete Mathematics", "Beginner") },
            new[]
            {
                (DayOfWeek.Wednesday, TimeSlot.Afternoon),
                (DayOfWeek.Saturday, TimeSlot.Morning)
            });

        // ------------------------------------------------------------------
        // Groups + memberships
        // ------------------------------------------------------------------
        async Task<T> AddGroupAsync<T>(T group) where T : Group
        {
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group;
        }

        var now = DateTime.UtcNow;

        var cricketGroup = await AddGroupAsync(new SportsGroup
        {
            Name = "UET Tigers Cricket XI",
            Description = "Weekend cricket squad preparing for the UET Inter-Department Cup. We train hard, back each other and still make it to the canteen before the samosas run out.",
            CreatedByStudentId = ahmed.Id,
            MaxCapacity = 11,
            SportType = "Cricket",
            Schedule = "Saturday & Sunday · Evening",
            Location = "UET Main Ground, Lahore",
            NeededRoles = "Bowler, Wicket-keeper, All-rounder"
        });

        var cricketNetsGroup = await AddGroupAsync(new SportsGroup
        {
            Name = "Saturday Cricket Nets",
            Description = "A relaxed Saturday-morning nets session for batters and bowlers who want extra practice. We rotate in small groups so everyone gets plenty of deliveries.",
            CreatedByStudentId = hamza.Id,
            MaxCapacity = 12,
            SportType = "Cricket",
            Schedule = "Saturday · Morning",
            Location = "UET Practice Nets, Lahore",
            NeededRoles = "Batsman, Bowler, Fielder, Wicket-keeper"
        });

        var futsalGroup = await AddGroupAsync(new SportsGroup
        {
            Name = "Friday Futsal Five",
            Description = "Fast, friendly five-a-side football every Friday evening. The squad is currently full, but you can still follow the group and cheer us on.",
            CreatedByStudentId = saad.Id,
            MaxCapacity = 5,
            SportType = "Futsal",
            Schedule = "Friday · Evening",
            Location = "UET Sports Complex, Court 2",
            NeededRoles = "Substitute"
        });

        var badmintonGroup = await AddGroupAsync(new SportsGroup
        {
            Name = "Campus Badminton Club",
            Description = "Casual badminton for all skill levels. We book two courts, rotate doubles pairs and welcome complete beginners — just bring non-marking shoes.",
            CreatedByStudentId = sana.Id,
            MaxCapacity = 8,
            SportType = "Badminton",
            Schedule = "Tuesday & Thursday · Afternoon",
            Location = "UET Gymnasium Hall",
            NeededRoles = "Doubles partner, Beginner player, Smasher"
        });

        var footballGroup = await AddGroupAsync(new SportsGroup
        {
            Name = "Football Falcons",
            Description = "Eleven-a-side football team for the inter-faculty league. We focus on fitness, positioning and having a proper goalkeeper for once.",
            CreatedByStudentId = saad.Id,
            MaxCapacity = 11,
            SportType = "Football",
            Schedule = "Wednesday & Friday · Afternoon",
            Location = "UET Football Ground",
            NeededRoles = "Goalkeeper, Striker, Winger, Defender"
        });

        var oopSubject = Sub("Object-Oriented Programming");
        var oopGroup = await AddGroupAsync(new StudyGroup
        {
            Name = "OOP Study Circle",
            Description = "A small, focused circle for Object-Oriented Programming. We work through past papers, explain design patterns to each other and review each other's lab code.",
            CreatedByStudentId = ahmed.Id,
            MaxCapacity = 6,
            SubjectId = oopSubject.Id,
            Level = "Intermediate"
        });

        var dsaSubject = Sub("Data Structures & Algorithms");
        var dsaGroup = await AddGroupAsync(new StudyGroup
        {
            Name = "Data Structures Sprint",
            Description = "Six weeks of graphs, trees and dynamic programming. Bring one problem you could not solve and leave with three new ways to think about it.",
            CreatedByStudentId = ayesha.Id,
            MaxCapacity = 5,
            SubjectId = dsaSubject.Id,
            Level = "Intermediate"
        });

        GroupMembership Member(Group group, Student student, string role, MembershipStatus status, DateTime requested, DateTime? responded = null) =>
            new()
            {
                GroupId = group.Id,
                StudentId = student.Id,
                Role = role,
                Status = status,
                RequestedAtUtc = requested,
                RespondedAtUtc = responded
            };

        // Cricket: exactly 8 accepted players out of 11, plus one pending request.
        db.GroupMemberships.AddRange(
            Member(cricketGroup, ahmed, "Captain", MembershipStatus.Accepted, now.AddDays(-21), now.AddDays(-21)),
            Member(cricketGroup, hamza, "Vice Captain", MembershipStatus.Accepted, now.AddDays(-20), now.AddDays(-20)),
            Member(cricketGroup, bilal, "Batsman", MembershipStatus.Accepted, now.AddDays(-19), now.AddDays(-19)),
            Member(cricketGroup, usman, "Bowler", MembershipStatus.Accepted, now.AddDays(-18), now.AddDays(-18)),
            Member(cricketGroup, zain, "All-rounder", MembershipStatus.Accepted, now.AddDays(-17), now.AddDays(-16)),
            Member(cricketGroup, faisal, "Wicket-keeper", MembershipStatus.Accepted, now.AddDays(-15), now.AddDays(-15)),
            Member(cricketGroup, ali, "Fielder", MembershipStatus.Accepted, now.AddDays(-12), now.AddDays(-11)),
            Member(cricketGroup, umar, "Fielder", MembershipStatus.Accepted, now.AddDays(-10), now.AddDays(-9)),
            Member(cricketGroup, hassan, "Member", MembershipStatus.Pending, now.AddHours(-6)));

        // Saturday nets: an open cricket group the demo student is not part of yet.
        db.GroupMemberships.AddRange(
            Member(cricketNetsGroup, hamza, "Captain", MembershipStatus.Accepted, now.AddDays(-8), now.AddDays(-8)),
            Member(cricketNetsGroup, ali, "Batsman", MembershipStatus.Accepted, now.AddDays(-7), now.AddDays(-7)),
            Member(cricketNetsGroup, faisal, "Wicket-keeper", MembershipStatus.Accepted, now.AddDays(-6), now.AddDays(-6)));

        // Futsal: full at 5/5 so the UI can show the disabled "Group full" state.
        db.GroupMemberships.AddRange(
            Member(futsalGroup, saad, "Captain", MembershipStatus.Accepted, now.AddDays(-30), now.AddDays(-30)),
            Member(futsalGroup, hamza, "Winger", MembershipStatus.Accepted, now.AddDays(-29), now.AddDays(-29)),
            Member(futsalGroup, bilal, "Defender", MembershipStatus.Accepted, now.AddDays(-28), now.AddDays(-28)),
            Member(futsalGroup, zain, "Goalkeeper", MembershipStatus.Accepted, now.AddDays(-27), now.AddDays(-27)),
            Member(futsalGroup, hassan, "Striker", MembershipStatus.Accepted, now.AddDays(-25), now.AddDays(-25)));

        // Badminton: open group at 3/8.
        db.GroupMemberships.AddRange(
            Member(badmintonGroup, sana, "Captain", MembershipStatus.Accepted, now.AddDays(-14), now.AddDays(-14)),
            Member(badmintonGroup, fatima, "Member", MembershipStatus.Accepted, now.AddDays(-12), now.AddDays(-12)),
            Member(badmintonGroup, iqra, "Member", MembershipStatus.Accepted, now.AddDays(-9), now.AddDays(-9)));

        // Football: open group at 4/11.
        db.GroupMemberships.AddRange(
            Member(footballGroup, saad, "Captain", MembershipStatus.Accepted, now.AddDays(-16), now.AddDays(-16)),
            Member(footballGroup, hamza, "Midfielder", MembershipStatus.Accepted, now.AddDays(-15), now.AddDays(-15)),
            Member(footballGroup, bilal, "Defender", MembershipStatus.Accepted, now.AddDays(-14), now.AddDays(-14)),
            Member(footballGroup, hassan, "Forward", MembershipStatus.Accepted, now.AddDays(-11), now.AddDays(-10)));

        // OOP Study Circle: 3/6 filled, one pending request for the demo owner to review.
        db.GroupMemberships.AddRange(
            Member(oopGroup, ahmed, "Group Leader", MembershipStatus.Accepted, now.AddDays(-13), now.AddDays(-13)),
            Member(oopGroup, sara, "Member", MembershipStatus.Accepted, now.AddDays(-12), now.AddDays(-12)),
            Member(oopGroup, ayesha, "Member", MembershipStatus.Accepted, now.AddDays(-11), now.AddDays(-11)),
            Member(oopGroup, mahnoor, "Member", MembershipStatus.Pending, now.AddHours(-20)));

        // DSA Study Group: 4/5 filled.
        db.GroupMemberships.AddRange(
            Member(dsaGroup, ayesha, "Group Leader", MembershipStatus.Accepted, now.AddDays(-10), now.AddDays(-10)),
            Member(dsaGroup, ahmed, "Member", MembershipStatus.Accepted, now.AddDays(-9), now.AddDays(-9)),
            Member(dsaGroup, zain, "Member", MembershipStatus.Accepted, now.AddDays(-8), now.AddDays(-8)),
            Member(dsaGroup, hassan, "Member", MembershipStatus.Accepted, now.AddDays(-7), now.AddDays(-7)));

        // ------------------------------------------------------------------
        // Connections: accepted contacts are visible; pending is in the inbox.
        // ------------------------------------------------------------------
        db.ConnectionRequests.AddRange(
            new ConnectionRequest
            {
                FromStudentId = ahmed.Id,
                ToStudentId = hamza.Id,
                Type = ConnectionType.SportsTeammate,
                Status = ConnectionStatus.Accepted,
                MatchReason = "You both play cricket and share the Saturday Evening slot.",
                CreatedAtUtc = now.AddDays(-18),
                RespondedAtUtc = now.AddDays(-17)
            },
            new ConnectionRequest
            {
                FromStudentId = ahmed.Id,
                ToStudentId = sana.Id,
                Type = ConnectionType.SkillExchange,
                Status = ConnectionStatus.Accepted,
                MatchReason = "Skill exchange: you can teach Sana Programming while she shares design feedback.",
                CreatedAtUtc = now.AddDays(-8),
                RespondedAtUtc = now.AddDays(-7)
            },
            new ConnectionRequest
            {
                FromStudentId = mahnoor.Id,
                ToStudentId = ahmed.Id,
                Type = ConnectionType.SkillExchange,
                Status = ConnectionStatus.Pending,
                MatchReason = "Skill exchange: you can teach Mahnoor Programming and you share the Monday Evening slot.",
                CreatedAtUtc = now.AddHours(-2)
            });

        // ------------------------------------------------------------------
        // Moderation queue
        // ------------------------------------------------------------------
        db.AdminReviewItems.AddRange(
            new AdminReviewItem
            {
                ReportedByStudentId = sara.Id,
                TargetType = ReviewTargetType.Group,
                TargetId = badmintonGroup.Id.ToString(),
                Reason = "The venue says UET Gymnasium Hall, but the description mentions booking external courts. Please confirm the location.",
                Status = ReviewStatus.Pending,
                CreatedAtUtc = now.AddHours(-9)
            },
            new AdminReviewItem
            {
                ReportedByStudentId = sana.Id,
                TargetType = ReviewTargetType.Student,
                TargetId = bilal.Id,
                Reason = "Profile bio was edited earlier today and may contain a promotional link.",
                Status = ReviewStatus.Pending,
                CreatedAtUtc = now.AddHours(-5)
            },
            new AdminReviewItem
            {
                ReportedByStudentId = fatima.Id,
                TargetType = ReviewTargetType.Group,
                TargetId = futsalGroup.Id.ToString(),
                Reason = "Possible duplicate of another Friday football listing.",
                Status = ReviewStatus.Approved,
                CreatedAtUtc = now.AddDays(-3),
                ReviewedAtUtc = now.AddDays(-2),
                ReviewedByStudentId = admin.Id
            });

        await db.SaveChangesAsync();
    }

    private static async Task EnsureRoleAsync(RoleManager<IdentityRole> roleManager, string roleName)
    {
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(roleName));
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create role {roleName}: {string.Join("; ", result.Errors.Select(e => e.Description))}");
            }
        }
    }
}
