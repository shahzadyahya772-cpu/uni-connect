using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;
using UniConnect.Web.Helpers;
using UniConnect.Web.ViewModels;
using UniConnect.Web.ViewModels.Profile;

namespace UniConnect.Web.Services;

public sealed record ProfileUpdateResult(bool Succeeded, string Message)
{
    public static ProfileUpdateResult Ok(string message) => new(true, message);
    public static ProfileUpdateResult Fail(string message) => new(false, message);
}

/// <summary>
/// Application service for reading and editing profiles. Controllers only coordinate
/// HTTP concerns; validation of catalogue IDs, sync of tags and persistence live here.
/// </summary>
public class ProfileService
{
    private readonly ApplicationDbContext _db;
    private readonly ConnectionService _connectionService;
    private readonly IMemoryCache _cache;

    private static readonly TimeSpan CatalogCacheDuration = TimeSpan.FromMinutes(10);

    public ProfileService(ApplicationDbContext db, ConnectionService connectionService, IMemoryCache cache)
    {
        _db = db;
        _connectionService = connectionService;
        _cache = cache;
    }

    public async Task<ProfileViewModel?> GetProfileAsync(
        string targetStudentId,
        string currentStudentId,
        CancellationToken cancellationToken = default)
    {
        var target = await _db.Users
            .AsNoTracking()
            .AsSplitQuery()
            .Include(s => s.Interests)
            .Include(s => s.StudentSkills).ThenInclude(ss => ss.Skill)
            .Include(s => s.StudySubjects)
            .Include(s => s.Availabilities)
            .FirstOrDefaultAsync(s => s.Id == targetStudentId, cancellationToken);

        if (target is null)
        {
            return null;
        }

        var isOwn = string.Equals(target.Id, currentStudentId, StringComparison.Ordinal);
        var strength = ProfileStrengthCalculator.Calculate(target);

        var model = new ProfileViewModel
        {
            StudentId = target.Id,
            FullName = target.FullName,
            FirstName = target.FirstName,
            RegistrationNo = target.RegistrationNo,
            Semester = target.Semester,
            Bio = target.Bio,
            ProfilePhotoUrl = target.ProfilePhotoUrl,
            Initials = target.Initials,
            IsOwnProfile = isOwn,
            Interests = target.Interests.OrderBy(i => i.Name).Select(i => i.Name).ToList(),
            SkillsOffered = target.StudentSkills
                .Where(s => s.Direction == SkillDirection.Offered && s.Skill is not null)
                .Select(s => s.Skill!.Name).Distinct().OrderBy(n => n).ToList(),
            SkillsWanted = target.StudentSkills
                .Where(s => s.Direction == SkillDirection.Wanted && s.Skill is not null)
                .Select(s => s.Skill!.Name).Distinct().OrderBy(n => n).ToList(),
            StudySubjects = target.StudySubjects
                .OrderBy(s => s.Name).Select(s => $"{s.Name} · {s.Level}").ToList(),
            ProfileStrength = strength.Score,
            ProfileStrengthLabel = strength.Label,
            StrengthTips = strength.Tips,
            Availability = UiConstants.Days
                .Select(day => new AvailabilityDayViewModel
                {
                    Day = day,
                    Slots = target.Availabilities
                        .Where(a => a.DayOfWeek == day)
                        .OrderBy(a => a.TimeSlot)
                        .Select(a => a.TimeSlot)
                        .ToList()
                })
                .Where(d => d.Slots.Count > 0)
                .ToList()
        };

        if (isOwn)
        {
            model.CanSeeContact = true;
            model.ContactEmail = target.Email;
            model.ContactHint = "This is the email attached to your account. It is never shown to peers unless you are connected.";
            model.SharedGroupsCount = 0;
        }
        else
        {
            // Single ConnectionRequests query handles both contact privacy gating (NFR-04) and status UI.
            var request = await _db.ConnectionRequests
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => (c.FromStudentId == currentStudentId && c.ToStudentId == target.Id) ||
                         (c.FromStudentId == target.Id && c.ToStudentId == currentStudentId),
                    cancellationToken);

            var isConnected = request?.Status == ConnectionStatus.Accepted;
            model.CanSeeContact = isConnected;
            model.ContactEmail = isConnected ? target.Email : null;
            model.ContactHint = isConnected
                ? "Visible because your connection request was accepted."
                : "Contact details are hidden. They unlock automatically once a connection request between you is accepted.";

            if (request is not null && request.Status is ConnectionStatus.Pending or ConnectionStatus.Accepted)
            {
                model.ConnectionStatus = request.Status;
                model.ConnectionRequestId = request.Id;
                model.ConnectionInitiatedByMe = request.FromStudentId == currentStudentId;
                model.IsConnected = isConnected;
            }

            model.SharedGroupsCount = await _db.Groups.CountAsync(
                g => g.Memberships.Any(m => m.StudentId == target.Id && m.Status == MembershipStatus.Accepted) &&
                     g.Memberships.Any(m => m.StudentId == currentStudentId && m.Status == MembershipStatus.Accepted),
                cancellationToken);
        }

        return model;
    }

    public async Task<ProfileEditViewModel?> GetEditModelAsync(
        string studentId,
        CancellationToken cancellationToken = default)
    {
        var student = await _db.Users
            .AsNoTracking()
            .AsSplitQuery()
            .Include(s => s.Interests)
            .Include(s => s.StudentSkills)
            .Include(s => s.StudySubjects)
            .Include(s => s.Availabilities)
            .FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

        if (student is null)
        {
            return null;
        }

        var model = new ProfileEditViewModel
        {
            FullName = student.FullName,
            RegistrationNo = student.RegistrationNo,
            Email = student.Email,
            Semester = student.Semester,
            Bio = student.Bio,
            ProfilePhotoUrl = student.ProfilePhotoUrl,
            SelectedInterestIds = student.Interests.Select(i => i.Id).ToList(),
            SelectedOfferedSkillIds = student.StudentSkills
                .Where(s => s.Direction == SkillDirection.Offered).Select(s => s.SkillId).Distinct().ToList(),
            SelectedWantedSkillIds = student.StudentSkills
                .Where(s => s.Direction == SkillDirection.Wanted).Select(s => s.SkillId).Distinct().ToList(),
            SelectedSubjectIds = student.StudySubjects.Select(s => s.Id).ToList(),
            SelectedAvailability = student.Availabilities
                .Select(a => $"{a.DayOfWeek}|{a.TimeSlot}").ToList()
        };

        await PopulateOptionsAsync(model, cancellationToken);
        return model;
    }

    public async Task PopulateOptionsAsync(ProfileEditViewModel model, CancellationToken cancellationToken = default)
    {
        model.InterestOptions = await _cache.GetOrCreateAsync("catalog:interests", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CatalogCacheDuration;
            return await _db.Interests.AsNoTracking()
                .OrderBy(i => i.Category).ThenBy(i => i.Name)
                .Select(i => new CatalogOption(i.Id, $"{i.Name} · {i.Category}"))
                .ToListAsync(cancellationToken);
        }) ?? new List<CatalogOption>();

        model.SkillOptions = await _cache.GetOrCreateAsync("catalog:skills", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CatalogCacheDuration;
            return await _db.Skills.AsNoTracking()
                .OrderBy(s => s.Name)
                .Select(s => new CatalogOption(s.Id, s.Name))
                .ToListAsync(cancellationToken);
        }) ?? new List<CatalogOption>();

        model.SubjectOptions = await _cache.GetOrCreateAsync("catalog:subjects", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CatalogCacheDuration;
            return await _db.StudySubjects.AsNoTracking()
                .OrderBy(s => s.Name).ThenBy(s => s.Level)
                .Select(s => new CatalogOption(s.Id, $"{s.Name} · {s.Level}"))
                .ToListAsync(cancellationToken);
        }) ?? new List<CatalogOption>();
    }

    /// <summary>
    /// Refills what the form does not post (registration number, email and the option lists)
    /// so the page can be shown again with the student's input after a validation error.
    /// </summary>
    public async Task PrepareForRedisplayAsync(
        string studentId,
        ProfileEditViewModel model,
        CancellationToken cancellationToken = default)
    {
        var account = await _db.Users
            .AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new { s.RegistrationNo, s.Email })
            .FirstOrDefaultAsync(cancellationToken);

        model.RegistrationNo = account?.RegistrationNo ?? string.Empty;
        model.Email = account?.Email;
        await PopulateOptionsAsync(model, cancellationToken);
    }

    /// <summary>
    /// Validates every selected catalogue ID and availability cell, then synchronises
    /// the student's tags and availability grid with the submitted form.
    /// </summary>
    public async Task<ProfileUpdateResult> UpdateProfileAsync(
        string studentId,
        ProfileEditViewModel model,
        CancellationToken cancellationToken = default)
    {
        // Loaded with change tracking: SaveChanges only writes changes on tracked entities.
        var student = await _db.Users
            .AsSplitQuery()
            .Include(s => s.Interests)
            .Include(s => s.StudentSkills)
            .Include(s => s.StudySubjects)
            .Include(s => s.Availabilities)
            .FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

        if (student is null)
        {
            return ProfileUpdateResult.Fail("Your account could not be found.");
        }

        var interestIds = model.SelectedInterestIds.Distinct().ToList();
        var offeredSkillIds = model.SelectedOfferedSkillIds.Distinct().ToList();
        var wantedSkillIds = model.SelectedWantedSkillIds.Distinct().ToList();
        var subjectIds = model.SelectedSubjectIds.Distinct().ToList();

        if (interestIds.Count > 12)
        {
            return ProfileUpdateResult.Fail("Please choose at most 12 interests.");
        }

        if (offeredSkillIds.Count > 10 || wantedSkillIds.Count > 10)
        {
            return ProfileUpdateResult.Fail("Please choose at most 10 skills in each skill list.");
        }

        if (subjectIds.Count > 10)
        {
            return ProfileUpdateResult.Fail("Please choose at most 10 study subjects.");
        }

        var validInterests = await _db.Interests.Where(i => interestIds.Contains(i.Id)).ToListAsync(cancellationToken);
        if (validInterests.Count != interestIds.Count)
        {
            return ProfileUpdateResult.Fail("One or more selected interests are no longer available. Refresh the page and try again.");
        }

        var validSkills = await _db.Skills.Where(s => offeredSkillIds.Contains(s.Id) || wantedSkillIds.Contains(s.Id)).ToListAsync(cancellationToken);
        if (validSkills.Count(s => offeredSkillIds.Contains(s.Id)) != offeredSkillIds.Count ||
            validSkills.Count(s => wantedSkillIds.Contains(s.Id)) != wantedSkillIds.Count)
        {
            return ProfileUpdateResult.Fail("One or more selected skills are no longer available. Refresh the page and try again.");
        }

        var inBothLists = validSkills
            .Where(s => offeredSkillIds.Contains(s.Id) && wantedSkillIds.Contains(s.Id))
            .Select(s => s.Name)
            .OrderBy(n => n)
            .ToList();
        if (inBothLists.Count > 0)
        {
            return ProfileUpdateResult.Fail(
                $"A skill can be offered or wanted, not both. Remove it from one list: {string.Join(", ", inBothLists)}.");
        }

        var validSubjects = await _db.StudySubjects.Where(s => subjectIds.Contains(s.Id)).ToListAsync(cancellationToken);
        if (validSubjects.Count != subjectIds.Count)
        {
            return ProfileUpdateResult.Fail("One or more selected subjects are no longer available. Refresh the page and try again.");
        }

        var availability = new List<(DayOfWeek Day, TimeSlot Slot)>();
        foreach (var raw in model.SelectedAvailability.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var parts = raw.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length != 2 ||
                !Enum.TryParse<DayOfWeek>(parts[0], true, out var day) ||
                !Enum.TryParse<TimeSlot>(parts[1], true, out var slot) ||
                !Enum.IsDefined(day) || !Enum.IsDefined(slot) ||
                !string.Equals(Enum.GetName(day), parts[0], StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Enum.GetName(slot), parts[1], StringComparison.OrdinalIgnoreCase))
            {
                return ProfileUpdateResult.Fail("One or more availability slots were not valid. Refresh the page and try again.");
            }

            availability.Add((day, slot));
        }

        if (availability.Count > 21)
        {
            return ProfileUpdateResult.Fail("Availability cannot contain more than 21 slots.");
        }

        // Scalar profile fields
        student.FullName = model.FullName.Trim();
        student.Semester = model.Semester;
        student.Bio = string.IsNullOrWhiteSpace(model.Bio) ? null : model.Bio.Trim();
        student.ProfilePhotoUrl = string.IsNullOrWhiteSpace(model.ProfilePhotoUrl) ? null : model.ProfilePhotoUrl.Trim();

        // Interests (many-to-many)
        foreach (var existing in student.Interests.Where(i => !interestIds.Contains(i.Id)).ToList())
        {
            student.Interests.Remove(existing);
        }

        var currentInterestIds = student.Interests.Select(i => i.Id).ToHashSet();
        foreach (var interest in validInterests.Where(i => !currentInterestIds.Contains(i.Id)))
        {
            student.Interests.Add(interest);
        }

        // Study subjects (many-to-many)
        foreach (var existing in student.StudySubjects.Where(s => !subjectIds.Contains(s.Id)).ToList())
        {
            student.StudySubjects.Remove(existing);
        }

        var currentSubjectIds = student.StudySubjects.Select(s => s.Id).ToHashSet();
        foreach (var subject in validSubjects.Where(s => !currentSubjectIds.Contains(s.Id)))
        {
            student.StudySubjects.Add(subject);
        }

        // Offered and wanted skills (explicit join entity with Direction)
        await SyncSkillsAsync(student, SkillDirection.Offered, offeredSkillIds, validSkills, cancellationToken);
        await SyncSkillsAsync(student, SkillDirection.Wanted, wantedSkillIds, validSkills, cancellationToken);

        // Availability grid
        foreach (var existing in student.Availabilities
                     .Where(a => !availability.Contains((a.DayOfWeek, a.TimeSlot)))
                     .ToList())
        {
            _db.Availabilities.Remove(existing);
        }

        var existingSlots = student.Availabilities.Select(a => (a.DayOfWeek, a.TimeSlot)).ToHashSet();
        foreach (var (day, slot) in availability.Where(a => !existingSlots.Contains(a)))
        {
            _db.Availabilities.Add(new Availability
            {
                StudentId = studentId,
                DayOfWeek = day,
                TimeSlot = slot
            });
        }

        await _db.SaveChangesAsync(cancellationToken);
        return ProfileUpdateResult.Ok("Profile saved. Your matches have been refreshed.");
    }

    private async Task SyncSkillsAsync(
        Student student,
        SkillDirection direction,
        List<int> selectedSkillIds,
        List<Skill> validSkills,
        CancellationToken cancellationToken)
    {
        var existing = student.StudentSkills.Where(s => s.Direction == direction).ToList();
        var existingIds = existing.Select(s => s.SkillId).ToHashSet();

        foreach (var removed in existing.Where(s => !selectedSkillIds.Contains(s.SkillId)))
        {
            _db.StudentSkills.Remove(removed);
        }

        foreach (var skill in validSkills.Where(s => selectedSkillIds.Contains(s.Id) && !existingIds.Contains(s.Id)))
        {
            _db.StudentSkills.Add(new StudentSkill
            {
                StudentId = student.Id,
                SkillId = skill.Id,
                Direction = direction
            });
        }

        await Task.CompletedTask;
    }
}
