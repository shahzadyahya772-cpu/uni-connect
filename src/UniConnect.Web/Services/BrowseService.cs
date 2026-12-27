using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Core.Matching;
using UniConnect.Infrastructure.Data;
using UniConnect.Web.Helpers;
using UniConnect.Web.ViewModels;
using UniConnect.Web.ViewModels.Browse;

namespace UniConnect.Web.Services;

/// <summary>
/// Implements Browse/Search. Every tab shares the same pipeline:
/// load current graph -> filter by tab-specific criteria -> delegate ranking to
/// MatchingService -> map to result cards that include a human-readable match reason.
/// </summary>
public class BrowseService
{
    private readonly ApplicationDbContext _db;
    private readonly MatchingService _matchingService;

    public BrowseService(ApplicationDbContext db, MatchingService matchingService)
    {
        _db = db;
        _matchingService = matchingService;
    }

    public async Task<BrowseViewModel> GetBrowseAsync(
        BrowseQuery query,
        string currentStudentId,
        CancellationToken cancellationToken = default)
    {
        var tab = query.NormalizedTab;
        var days = ParseDays(query.Day);
        var slots = ParseSlots(query.Slot);

        var model = new BrowseViewModel
        {
            Query = query,
            ActiveTab = tab,
            ActiveTabLabel = BrowseTabs.DisplayName(tab),
            SportsGroupsTabUrl = BuildBrowseUrl(query, BrowseTabs.SportsGroups),
            StudyPartnersTabUrl = BuildBrowseUrl(query, BrowseTabs.StudyPartners),
            SkillExchangeTabUrl = BuildBrowseUrl(query, BrowseTabs.SkillExchange),
            ShowOpenOnly = tab == BrowseTabs.SportsGroups,
            ShowAvailabilityFilters = true,
            DayFilters = UiConstants.Days
                .Select(d => new FilterOption { Value = d.ToString(), Label = d.ToString(), IsChecked = days.Contains(d) })
                .ToList(),
            SlotFilters = UiConstants.Slots
                .Select(s => new FilterOption { Value = s.ToString(), Label = s.ToString(), IsChecked = slots.Contains(s) })
                .ToList()
        };

        switch (tab)
        {
            case BrowseTabs.StudyPartners:
                model.SearchPlaceholder = "Search study partners by name, subject or skill…";
                model.PrimaryFilterTitle = "Subject";
                var subjects = await _db.StudySubjects.AsNoTracking()
                    .OrderBy(s => s.Name).ThenBy(s => s.Level).ToListAsync(cancellationToken);
                model.PrimaryFilters = subjects
                    .Select(s => new FilterOption
                    {
                        Value = s.Id.ToString(),
                        Label = $"{s.Name} · {s.Level}",
                        Group = "subject",
                        IsChecked = query.Subject.Contains(s.Id)
                    })
                    .ToList();
                model.SecondaryFilterTitle = "Level";
                model.SecondaryFilters = UiConstants.Levels
                    .Select(level => new FilterOption
                    {
                        Value = level,
                        Label = level,
                        Group = "level",
                        IsChecked = query.Level.Contains(level, StringComparer.OrdinalIgnoreCase)
                    })
                    .ToList();
                break;

            case BrowseTabs.SkillExchange:
                model.SearchPlaceholder = "Search skill exchange partners by skill or name…";
                model.PrimaryFilterTitle = "Skill";
                var skills = await _db.Skills.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);
                model.PrimaryFilters = skills
                    .Select(s => new FilterOption
                    {
                        Value = s.Id.ToString(),
                        Label = s.Name,
                        Group = "skill",
                        IsChecked = query.Skill.Contains(s.Id)
                    })
                    .ToList();
                break;

            default:
                model.SearchPlaceholder = "Search groups by sport, subject or name…";
                model.PrimaryFilterTitle = "Sport or subject";
                var sportNames = await _db.SportsGroups.AsNoTracking()
                    .Select(g => g.SportType).Distinct().OrderBy(s => s).ToListAsync(cancellationToken);
                var groupSubjects = await _db.StudyGroups.AsNoTracking()
                    .Select(g => new { g.SubjectId, Name = g.Subject!.Name, g.Subject.Level })
                    .Distinct().OrderBy(s => s.Name).ToListAsync(cancellationToken);

                var primary = new List<FilterOption>();
                primary.AddRange(sportNames.Select(s => new FilterOption
                {
                    Value = s,
                    Label = s,
                    Group = "sport",
                    IsChecked = query.Sport.Contains(s, StringComparer.OrdinalIgnoreCase)
                }));
                primary.AddRange(groupSubjects.Select(s => new FilterOption
                {
                    Value = s.SubjectId.ToString(),
                    Label = $"{s.Name} · {s.Level}",
                    Group = "subject",
                    IsChecked = query.Subject.Contains(s.SubjectId)
                }));
                model.PrimaryFilters = primary;
                break;
        }

        model.Results = await GetResultsAsync(query, currentStudentId, cancellationToken);
        return model;
    }

    public async Task<BrowseResultsViewModel> GetResultsAsync(
        BrowseQuery query,
        string currentStudentId,
        CancellationToken cancellationToken = default)
    {
        var tab = query.NormalizedTab;
        if (tab is BrowseTabs.StudyPartners or BrowseTabs.SkillExchange)
        {
            return await BuildPeerResultsAsync(query, currentStudentId, tab, cancellationToken);
        }

        var current = await LoadCurrentStudentAsync(currentStudentId, cancellationToken);
        if (current is null)
        {
            throw new InvalidOperationException("The signed-in student profile could not be loaded.");
        }

        return await BuildGroupResultsAsync(query, current, tab, cancellationToken);
    }

    private async Task<BrowseResultsViewModel> BuildGroupResultsAsync(
        BrowseQuery query,
        Student current,
        string tab,
        CancellationToken cancellationToken)
    {
        var search = Normalize(query.Q);
        var selectedSports = new HashSet<string>(
            query.Sport.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var selectedSubjectIds = query.Subject.Where(id => id > 0).ToHashSet();
        var days = ParseDays(query.Day);
        var slots = ParseSlots(query.Slot);

        var groups = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Memberships)
            .Include(g => g.CreatedByStudent)
            .Include("Subject")
            .ToListAsync(cancellationToken);

        var filtered = groups.Where(group =>
        {
            // Primary filters: sports match by sport, study groups match by subject.
            var hasSportFilter = selectedSports.Count > 0;
            var hasSubjectFilter = selectedSubjectIds.Count > 0;
            var primaryMatch =
                (!hasSportFilter && !hasSubjectFilter) ||
                (group is SportsGroup sportsGroup && hasSportFilter && selectedSports.Contains(sportsGroup.SportType)) ||
                (group is StudyGroup studyGroup && hasSubjectFilter && selectedSubjectIds.Contains(studyGroup.SubjectId));

            if (!primaryMatch)
            {
                return false;
            }

            if (search.Length > 0 && !BuildGroupHaystack(group).Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Open-only applies to every group type; availability applies to sports schedules.
            if (query.OpenOnly)
            {
                var accepted = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
                if (group.IsFull(accepted))
                {
                    return false;
                }
            }

            if (group is SportsGroup sg && !MatchesSchedule(sg.Schedule, days, slots))
            {
                return false;
            }

            return true;
        }).ToList();

        var suggestions = _matchingService.RankGroups(current, filtered);
        var groupsById = filtered.ToDictionary(g => g.Id);

        var cards = new List<GroupResultCardViewModel>();
        foreach (var suggestion in suggestions)
        {
            if (!groupsById.TryGetValue(suggestion.GroupId, out var group))
            {
                continue;
            }

            var accepted = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
            var membership = group.Memberships.FirstOrDefault(m => m.StudentId == current.Id);
            var unit = group.CapacityUnit;

            cards.Add(new GroupResultCardViewModel
            {
                GroupId = group.Id,
                Name = group.Name,
                GroupKind = group.GroupKind,
                Tag = group.Tag,
                Description = group.Description,
                Schedule = group.ScheduleSummary,
                Location = group.LocationSummary,
                OwnerName = group.CreatedByStudent?.FullName ?? "Group owner",
                Initials = UiConstants.Initials(group.Name),
                AvatarTone = UiConstants.Tone(group.MatchKey),
                IsStudyGroup = group is StudyGroup,
                AcceptedCount = accepted,
                MaxCapacity = group.MaxCapacity,
                OpenSpots = group.RemainingCapacity(accepted),
                CapacityUnit = unit,
                IsFull = group.IsFull(accepted),
                CapacityPercent = UiConstants.CapacityPercent(accepted, group.MaxCapacity),
                CapacityTone = UiConstants.CapacityTone(accepted, group.MaxCapacity),
                CapacityText = $"{accepted} / {group.MaxCapacity} {unit}",
                Reason = suggestion.Reason,
                MatchScore = suggestion.Score,
                ViewerIsOwner = group.CreatedByStudentId == current.Id,
                ViewerIsMember = membership?.Status == MembershipStatus.Accepted,
                ViewerHasPendingRequest = membership?.Status == MembershipStatus.Pending,
                ViewerHasPendingInvite = membership?.Status == MembershipStatus.Invited,
                RoleOptions = BuildGroupRoleOptions(group)
            });
        }

        return new BrowseResultsViewModel
        {
            Tab = tab,
            SearchTerm = search,
            Heading = "Groups for you",
            SummaryText = cards.Count == 0
                ? "No groups match the current filters."
                : $"{cards.Count} {(cards.Count == 1 ? "group" : "groups")} · ranked by fit with your interests, subjects and schedule.",
            ReturnUrl = BuildBrowseUrl(query, tab),
            TotalCount = cards.Count,
            Groups = cards,
            EmptyTitle = "No groups match those filters",
            EmptyMessage = "Try removing a sport, subject or availability filter, turn off “Open groups only”, or broaden your search."
        };
    }

    private async Task<BrowseResultsViewModel> BuildPeerResultsAsync(
        BrowseQuery query,
        string currentStudentId,
        string tab,
        CancellationToken cancellationToken)
    {
        var isSkill = tab == BrowseTabs.SkillExchange;
        var search = Normalize(query.Q);

        // Tab links keep the whole query, so only apply the filters this tab actually shows.
        var selectedSubjectIds = isSkill
            ? new HashSet<int>()
            : query.Subject.Where(id => id > 0).ToHashSet();
        var selectedSkillIds = isSkill
            ? query.Skill.Where(id => id > 0).ToHashSet()
            : new HashSet<int>();
        var selectedLevels = new HashSet<string>(
            isSkill ? Enumerable.Empty<string>() : query.Level.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var days = ParseDays(query.Day);
        var slots = ParseSlots(query.Slot);

        // Load signed-in student and all non-admin peers in ONE query graph (cuts DB round-trips in half).
        var allUsers = await _db.Users
            .AsNoTracking()
            .AsSplitQuery()
            .Where(s => s.Id == currentStudentId || !_db.UserRoles.Any(ur => ur.UserId == s.Id
                && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == DbSeeder.AdminRole)))
            .Include(s => s.Interests)
            .Include(s => s.StudentSkills).ThenInclude(ss => ss.Skill)
            .Include(s => s.StudySubjects)
            .Include(s => s.Availabilities)
            .ToListAsync(cancellationToken);

        var current = allUsers.FirstOrDefault(s => s.Id == currentStudentId);
        if (current is null)
        {
            throw new InvalidOperationException("The signed-in student profile could not be loaded.");
        }

        var candidates = allUsers.Where(s => s.Id != currentStudentId).ToList();

        var requests = await _db.ConnectionRequests
            .AsNoTracking()
            .Where(c => c.FromStudentId == current.Id || c.ToStudentId == current.Id)
            .ToListAsync(cancellationToken);

        var candidatesById = candidates.ToDictionary(c => c.Id, StringComparer.Ordinal);
        IEnumerable<MatchSuggestion> ranked = _matchingService.RankStudents(current, candidates, requests);
        if (isSkill)
        {
            // Two-way swaps first, then one-way swaps, then everyone else who lists skills.
            ranked = ranked
                .OrderByDescending(s => s.IsReciprocalSkillMatch)
                .ThenByDescending(s => s.HasSkillExchange);
        }

        var filtered = new List<(MatchSuggestion Suggestion, Student Candidate)>();
        foreach (var suggestion in ranked)
        {
            if (!candidatesById.TryGetValue(suggestion.StudentId, out var candidate))
            {
                continue;
            }

            // A student without skills has nothing to swap, but can still be found by name.
            if (isSkill && search.Length == 0 && candidate.StudentSkills.Count == 0)
            {
                continue;
            }

            if (selectedSubjectIds.Count > 0 && !candidate.StudySubjects.Any(s => selectedSubjectIds.Contains(s.Id)))
            {
                continue;
            }

            if (selectedLevels.Count > 0 && !candidate.StudySubjects.Any(s => selectedLevels.Contains(s.Level)))
            {
                continue;
            }

            if (selectedSkillIds.Count > 0 && !candidate.StudentSkills.Any(s => selectedSkillIds.Contains(s.SkillId)))
            {
                continue;
            }

            if ((days.Count > 0 || slots.Count > 0) && !MatchesPeerAvailability(candidate, days, slots))
            {
                continue;
            }

            if (search.Length > 0 && !BuildPeerHaystack(candidate).Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            filtered.Add((suggestion, candidate));
        }

        var cards = filtered
            .Select(pair => MapPeerCard(pair.Suggestion, pair.Candidate, tab))
            .ToList();

        return new BrowseResultsViewModel
        {
            Tab = tab,
            SearchTerm = search,
            Heading = isSkill ? "Skill exchange partners" : "Study partners for you",
            SummaryText = cards.Count == 0
                ? "No peers match the current filters."
                : $"{cards.Count} {(cards.Count == 1 ? "peer" : "peers")} · ranked by {RankingSummary(tab)}. Every card explains why it appears.",
            ReturnUrl = BuildBrowseUrl(query, tab),
            TotalCount = cards.Count,
            Peers = cards,
            EmptyTitle = isSkill ? "No skill swaps match those filters" : "No study partners match those filters",
            EmptyMessage = isSkill
                ? "Try clearing a skill filter or searching for another skill or name. Students you are already connected with are not listed here."
                : "Try removing a subject, level or availability filter, or broaden your search. Students you are already connected with are not listed here."
        };
    }

    private static string RankingSummary(string tab) => tab switch
    {
        BrowseTabs.SkillExchange => "two-way skill swaps, then one-way swaps, then other students with skills",
        _ => "shared subjects, skill exchange and availability"
    };

    private static PeerResultCardViewModel MapPeerCard(MatchSuggestion suggestion, Student candidate, string tab)
    {
        var tags = new List<string>();

        if (tab == BrowseTabs.SkillExchange)
        {
            tags.AddRange(suggestion.SkillsTheyCanTeachMe.Select(s => $"Teaches {s}"));
            tags.AddRange(suggestion.SkillsICanTeachThem.Select(s => $"Wants {s}"));

            if (tags.Count < 4)
            {
                tags.AddRange(candidate.StudentSkills
                    .Where(ss => ss.Direction == SkillDirection.Offered && ss.Skill is not null)
                    .OrderBy(ss => ss.Skill!.Name)
                    .Select(ss => $"Teaches {ss.Skill!.Name}"));
            }

            if (tags.Count < 4)
            {
                tags.AddRange(candidate.StudentSkills
                    .Where(ss => ss.Direction == SkillDirection.Wanted && ss.Skill is not null)
                    .OrderBy(ss => ss.Skill!.Name)
                    .Select(ss => $"Wants {ss.Skill!.Name}"));
            }
        }
        else
        {
            tags.AddRange(suggestion.SharedSubjects.Select(s => $"Shared subject · {s}"));
            tags.AddRange(candidate.StudySubjects.OrderBy(s => s.Name).Select(s => $"{s.Name} · {s.Level}"));
            if (tags.Count < 4)
            {
                tags.AddRange(candidate.Interests.OrderBy(i => i.Name).Select(i => i.Name));
            }
        }

        return new PeerResultCardViewModel
        {
            StudentId = candidate.Id,
            FullName = candidate.FullName,
            Initials = candidate.Initials,
            AvatarTone = UiConstants.Tone(candidate.Id),
            Semester = candidate.Semester,
            RegistrationNo = candidate.RegistrationNo,
            Bio = candidate.Bio,
            Score = suggestion.Score,
            Reason = suggestion.Reason,
            ContextLine = $"Semester {candidate.Semester} · {candidate.RegistrationNo}",
            HighlightTags = tags.Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList(),
            IsReciprocal = suggestion.IsReciprocalSkillMatch,
            HasSkillExchange = suggestion.HasSkillExchange,
            SuggestedConnectionType = suggestion.SuggestedConnectionType
        };
    }

    private async Task<Student?> LoadCurrentStudentAsync(string studentId, CancellationToken cancellationToken) =>
        await _db.Users
            .AsSplitQuery()
            .Include(s => s.Interests)
            .Include(s => s.StudentSkills).ThenInclude(ss => ss.Skill)
            .Include(s => s.StudySubjects)
            .Include(s => s.Availabilities)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == studentId, cancellationToken);

    private static string BuildBrowseUrl(BrowseQuery query, string tab) =>
        "/Browse" + query.ToQueryString(tab);

    private static string Normalize(string? value) => (value ?? string.Empty).Trim();

    private static HashSet<DayOfWeek> ParseDays(IEnumerable<string> values)
    {
        var result = new HashSet<DayOfWeek>();
        foreach (var value in values)
        {
            if (Enum.TryParse<DayOfWeek>(value, true, out var day) && Enum.IsDefined(day))
            {
                result.Add(day);
            }
        }

        return result;
    }

    private static HashSet<TimeSlot> ParseSlots(IEnumerable<string> values)
    {
        var result = new HashSet<TimeSlot>();
        foreach (var value in values)
        {
            if (Enum.TryParse<TimeSlot>(value, true, out var slot) && Enum.IsDefined(slot))
            {
                result.Add(slot);
            }
        }

        return result;
    }

    private static bool MatchesPeerAvailability(Student candidate, HashSet<DayOfWeek> days, HashSet<TimeSlot> slots) =>
        candidate.Availabilities.Any(a =>
            (days.Count == 0 || days.Contains(a.DayOfWeek)) &&
            (slots.Count == 0 || slots.Contains(a.TimeSlot)));

    private static bool MatchesSchedule(string? schedule, HashSet<DayOfWeek> days, HashSet<TimeSlot> slots)
    {
        if (days.Count == 0 && slots.Count == 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(schedule))
        {
            return false;
        }

        var dayOk = days.Count == 0 || days.Any(d => schedule.Contains(d.ToString(), StringComparison.OrdinalIgnoreCase));
        var slotOk = slots.Count == 0 || slots.Any(s => schedule.Contains(s.ToString(), StringComparison.OrdinalIgnoreCase));
        return dayOk && slotOk;
    }

    private static List<GroupRoleOptionViewModel> BuildGroupRoleOptions(Group group)
    {
        if (group is not SportsGroup sportsGroup)
        {
            return new List<GroupRoleOptionViewModel>();
        }

        var filledCounts = group.Memberships
            .Where(m => m.Status == MembershipStatus.Accepted && !string.IsNullOrWhiteSpace(m.Role))
            .GroupBy(m => m.Role.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        var options = sportsGroup.RoleRequirements
            .Where(r => !UniConnect.Infrastructure.Services.GroupMembershipService.IsReservedLeaderRole(r.RoleName))
            .Select(r =>
            {
                var filled = filledCounts.GetValueOrDefault(r.RoleName, 0);
                var remaining = Math.Max(0, r.Count - filled);
                return new GroupRoleOptionViewModel
                {
                    RoleName = r.RoleName,
                    HasExplicitCount = r.HasExplicitCount,
                    RemainingCount = remaining,
                    IsFull = r.HasExplicitCount && filled >= r.Count
                };
            })
            .ToList();

        return options;
    }

    private static string BuildGroupHaystack(Group group) =>
        string.Join(" ", new[]
        {
            group.Name,
            group.Description,
            group.Tag,
            group.GroupKind,
            group.ScheduleSummary,
            group.LocationSummary,
            group is SportsGroup sg ? sg.NeededRoles : string.Empty
        });

    private static string BuildPeerHaystack(Student student) =>
        string.Join(" ", new[]
            {
                student.FullName,
                student.RegistrationNo,
                student.Bio ?? string.Empty
            }
            .Concat(student.Interests.Select(i => i.Name))
            .Concat(student.StudySubjects.Select(s => $"{s.Name} {s.Level}"))
            .Concat(student.StudentSkills.Where(ss => ss.Skill is not null).Select(ss => ss.Skill!.Name)));
}
