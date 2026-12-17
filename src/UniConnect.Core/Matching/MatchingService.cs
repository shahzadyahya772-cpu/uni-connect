using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Core.Interfaces;

namespace UniConnect.Core.Matching;

/// <summary>
/// Rule-based, side-effect-free ranking engine.
///
/// Peer score = shared interests + shared study subjects + skill-exchange points
///             (+ a small availability-overlap bonus).
/// Group score = sport/subject fit + schedule fit (sports only).
///
/// The service never touches the database; callers load the graph and pass it in.
/// That keeps the ranking rules easy to unit test and keeps controllers thin.
/// </summary>
public class MatchingService
{
    public const int SharedInterestWeight = 3;
    public const int SubjectOverlapWeight = 4;
    public const int SkillExchangeWeight = 4;
    public const int ReciprocalBonus = 3;
    public const int AvailabilityOverlapWeight = 1;
    public const int MaxAvailabilityBonus = 3;
    public const int GroupInterestWeight = 6;
    public const int GroupSubjectWeight = 6;
    public const int GroupScheduleWeight = 1;
    public const int MaxGroupScheduleBonus = 3;

    /// <summary>
    /// Ranks peer students for <paramref name="currentStudent"/>. Pending or accepted
    /// connections are excluded from the result. Every remaining candidate receives a
    /// suggestion, even with score 0, and always with a non-empty reason.
    /// </summary>
    public IReadOnlyList<MatchSuggestion> RankStudents(
        Student currentStudent,
        IEnumerable<Student> candidates,
        IEnumerable<ConnectionRequest>? existingRequests = null)
    {
        ArgumentNullException.ThrowIfNull(currentStudent);
        ArgumentNullException.ThrowIfNull(candidates);

        var excludedIds = BuildExcludedPeerIds(currentStudent.Id, existingRequests);
        var suggestions = new List<MatchSuggestion>();

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate.Id) ||
                string.Equals(candidate.Id, currentStudent.Id, StringComparison.Ordinal) ||
                excludedIds.Contains(candidate.Id))
            {
                continue;
            }

            suggestions.Add(BuildStudentSuggestion(currentStudent, candidate));
        }

        return suggestions
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.SharedInterests.Count + s.SharedSubjects.Count + s.SkillsTheyCanTeachMe.Count + s.SkillsICanTeachThem.Count)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Ranks groups for <paramref name="currentStudent"/>. SportsGroups are scored by
    /// interest/schedule fit and StudyGroups by subject overlap. Full groups are still
    /// returned (with a reason that says they are full) so the UI can render a disabled
    /// state; callers can filter with <see cref="MatchSuggestion.IsFull"/> or
    /// <see cref="MatchSuggestion.Score"/> as needed.
    /// </summary>
    public IReadOnlyList<MatchSuggestion> RankGroups(
        Student currentStudent,
        IEnumerable<Group> groups,
        ISet<int>? excludedGroupIds = null)
    {
        ArgumentNullException.ThrowIfNull(currentStudent);
        ArgumentNullException.ThrowIfNull(groups);

        var suggestions = new List<MatchSuggestion>();

        foreach (var group in groups)
        {
            if (excludedGroupIds is not null && excludedGroupIds.Contains(group.Id))
            {
                continue;
            }

            suggestions.Add(BuildGroupSuggestion(currentStudent, group));
        }

        return suggestions
            .OrderByDescending(s => s.Score)
            .ThenByDescending(s => s.OpenSpots)
            .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static MatchSuggestion BuildStudentSuggestion(Student currentStudent, Student candidate)
    {
        IMatchable matchable = candidate;

        var sharedInterests = IntersectNames(
            currentStudent.Interests.Select(i => i.Name),
            candidate.Interests.Select(i => i.Name));

        var sharedSubjects = IntersectSubjects(currentStudent.StudySubjects, candidate.StudySubjects);

        var myWanted = SkillNames(currentStudent, SkillDirection.Wanted);
        var myOffered = SkillNames(currentStudent, SkillDirection.Offered);
        var theirOffered = SkillNames(candidate, SkillDirection.Offered);
        var theirWanted = SkillNames(candidate, SkillDirection.Wanted);

        var skillsTheyCanTeachMe = IntersectNames(myWanted, theirOffered);
        var skillsICanTeachThem = IntersectNames(myOffered, theirWanted);

        var sharedSlots = currentStudent.Availabilities
            .Select(a => (a.DayOfWeek, a.TimeSlot))
            .Intersect(candidate.Availabilities.Select(a => (a.DayOfWeek, a.TimeSlot)))
            .OrderBy(a => a.DayOfWeek)
            .ThenBy(a => a.TimeSlot)
            .ToList();

        var sharedAvailability = sharedSlots
            .Select(a => $"{a.DayOfWeek} {a.TimeSlot}")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var interestScore = sharedInterests.Count * SharedInterestWeight;
        var subjectScore = sharedSubjects.Count * SubjectOverlapWeight;
        var skillScore = (skillsTheyCanTeachMe.Count + skillsICanTeachThem.Count) * SkillExchangeWeight;
        var isReciprocal = skillsTheyCanTeachMe.Count > 0 && skillsICanTeachThem.Count > 0;
        if (isReciprocal)
        {
            skillScore += ReciprocalBonus;
        }

        var availabilityScore = Math.Min(
            sharedSlots.Count * AvailabilityOverlapWeight,
            MaxAvailabilityBonus);

        var score = interestScore + subjectScore + skillScore + availabilityScore;

        var suggestedType = DetermineConnectionType(sharedSubjects.Count > 0, sharedInterests.Count > 0, skillsTheyCanTeachMe.Count > 0 || skillsICanTeachThem.Count > 0);

        var reason = BuildStudentReason(
            sharedInterests,
            sharedSubjects,
            skillsTheyCanTeachMe,
            skillsICanTeachThem,
            sharedAvailability,
            sharedSlots.Select(a => a.TimeSlot).Distinct().OrderBy(t => t).ToList());

        return new MatchSuggestion
        {
            TargetKind = MatchTargetKind.Student,
            TargetKey = matchable.MatchKey,
            StudentId = candidate.Id,
            DisplayName = matchable.MatchDisplayName,
            Score = score,
            SuggestedConnectionType = suggestedType,
            SharedInterests = sharedInterests,
            SharedSubjects = sharedSubjects,
            SkillsTheyCanTeachMe = skillsTheyCanTeachMe,
            SkillsICanTeachThem = skillsICanTeachThem,
            SharedAvailability = sharedAvailability,
            Reason = reason
        };
    }

    private static MatchSuggestion BuildGroupSuggestion(Student currentStudent, Group group)
    {
        IMatchable matchable = group;
        IJoinable joinable = group;

        var acceptedCount = group.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
        var isFull = joinable.IsFull(acceptedCount);
        var openSpots = joinable.RemainingCapacity(acceptedCount);

        var score = 0;
        var sharedInterests = new List<string>();
        var sharedSubjects = new List<string>();
        var sharedAvailability = new List<string>();
        string fitSentence;
        ConnectionType suggestedType;

        switch (group)
        {
            case SportsGroup sportsGroup:
            {
                suggestedType = ConnectionType.SportsTeammate;

                var interestMatch = currentStudent.Interests
                    .Any(i => string.Equals(i.Name?.Trim(), sportsGroup.SportType?.Trim(), StringComparison.OrdinalIgnoreCase));

                if (interestMatch)
                {
                    sharedInterests.Add(sportsGroup.SportType);
                    score += GroupInterestWeight;
                }

                var scheduleMatches = FindScheduleMatches(sportsGroup.Schedule, currentStudent.Availabilities);
                sharedAvailability = scheduleMatches.Select(m => m.Label).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                score += Math.Min(scheduleMatches.Count * GroupScheduleWeight, MaxGroupScheduleBonus);

                var fitParts = new List<string>();
                if (interestMatch)
                {
                    fitParts.Add($"{sportsGroup.SportType} matches your interests");
                }

                if (sharedAvailability.Count > 0)
                {
                    fitParts.Add($"the schedule fits your {JoinHuman(sharedAvailability)} availability");
                }

                fitSentence = fitParts.Count > 0
                    ? Capitalize(string.Join(" and ", fitParts))
                    : $"{sportsGroup.SportType} is not among your interests or availability yet";
                break;
            }

            case StudyGroup studyGroup:
            {
                suggestedType = ConnectionType.StudyPartner;
                var subject = studyGroup.Subject;

                var exactMatch = subject is not null && currentStudent.StudySubjects.Any(s => s.Id == subject.Id && subject.Id != 0);
                var sameNameDifferentLevel = !exactMatch && subject is not null && currentStudent.StudySubjects.Any(s =>
                    string.Equals(s.Name?.Trim(), subject.Name?.Trim(), StringComparison.OrdinalIgnoreCase));

                if (exactMatch && subject is not null)
                {
                    sharedSubjects.Add(subject.Name);
                    score += GroupSubjectWeight;
                    fitSentence = $"You're studying {subject.Name} ({subject.Level}), which matches this study circle";
                }
                else if (sameNameDifferentLevel && subject is not null)
                {
                    var myLevel = currentStudent.StudySubjects
                        .First(s => string.Equals(s.Name?.Trim(), subject.Name?.Trim(), StringComparison.OrdinalIgnoreCase))
                        .Level;
                    sharedSubjects.Add(subject.Name);
                    score += GroupSubjectWeight / 2;
                    fitSentence = $"You're studying {subject.Name} at {myLevel} level, and this circle covers {studyGroup.Level}";
                }
                else
                {
                    var subjectLabel = subject is null ? "this subject" : $"{subject.Name} ({studyGroup.Level})";
                    fitSentence = $"This study circle focuses on {subjectLabel}, which is not in your study subjects yet";
                }

                break;
            }

            default:
            {
                suggestedType = ConnectionType.StudyPartner;
                fitSentence = $"{group.Tag} is a {group.GroupKind.ToLowerInvariant()} you might like";
                break;
            }
        }

        var capacitySentence = isFull
            ? $"The group is full right now ({acceptedCount}/{joinable.MaxCapacity} {group.CapacityUnit})."
            : $"{openSpots} of {joinable.MaxCapacity} {group.CapacityUnit} spots are still open.";

        return new MatchSuggestion
        {
            TargetKind = MatchTargetKind.Group,
            TargetKey = matchable.MatchKey,
            GroupId = group.Id,
            DisplayName = matchable.MatchDisplayName,
            Score = score,
            SuggestedConnectionType = suggestedType,
            SharedInterests = sharedInterests,
            SharedSubjects = sharedSubjects,
            SharedAvailability = sharedAvailability,
            AcceptedCount = acceptedCount,
            MaxCapacity = joinable.MaxCapacity,
            OpenSpots = openSpots,
            IsFull = isFull,
            Reason = $"{fitSentence.TrimEnd('.')}. {capacitySentence}"
        };
    }

    private static ConnectionType DetermineConnectionType(bool hasSubjectOverlap, bool hasInterestOverlap, bool hasSkillExchange)
    {
        if (hasSkillExchange)
        {
            return ConnectionType.SkillExchange;
        }

        if (hasSubjectOverlap)
        {
            return ConnectionType.StudyPartner;
        }

        return hasInterestOverlap ? ConnectionType.SportsTeammate : ConnectionType.StudyPartner;
    }

    private static string BuildStudentReason(
        IReadOnlyList<string> sharedInterests,
        IReadOnlyList<string> sharedSubjects,
        IReadOnlyList<string> skillsTheyCanTeachMe,
        IReadOnlyList<string> skillsICanTeachThem,
        IReadOnlyList<string> sharedAvailability,
        IReadOnlyList<TimeSlot> sharedTimeSlots)
    {
        var parts = new List<string>();

        if (skillsTheyCanTeachMe.Count > 0 && skillsICanTeachThem.Count > 0)
        {
            parts.Add($"Reciprocal skill swap: you can teach {JoinHuman(skillsICanTeachThem)} and they can teach {JoinHuman(skillsTheyCanTeachMe)}");
        }
        else if (skillsTheyCanTeachMe.Count > 0)
        {
            parts.Add($"Skill exchange: they can teach you {JoinHuman(skillsTheyCanTeachMe)}");
        }
        else if (skillsICanTeachThem.Count > 0)
        {
            parts.Add($"Skill exchange: you can teach them {JoinHuman(skillsICanTeachThem)}");
        }

        if (sharedSubjects.Count > 0)
        {
            parts.Add($"You're both studying {JoinHuman(sharedSubjects)}");
        }

        if (sharedInterests.Count > 0)
        {
            parts.Add(sharedInterests.Count == 1
                ? $"You both listed {sharedInterests[0]} as an interest"
                : $"You share interests in {JoinHuman(sharedInterests)}");
        }

        var hasCoreMatch = parts.Count > 0;
        var reason = hasCoreMatch ? string.Join(". ", parts) : string.Empty;

        if (sharedAvailability.Count > 0)
        {
            var availabilityPhrase = BuildAvailabilityPhrase(sharedAvailability, sharedTimeSlots);
            reason = hasCoreMatch
                ? $"{reason} and {availabilityPhrase}"
                : Capitalize(availabilityPhrase);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return "No shared interests, subjects or skills yet — explore their profile to find common ground.";
        }

        return $"{reason.TrimEnd('.')}.";
    }

    private static string BuildAvailabilityPhrase(IReadOnlyList<string> sharedAvailability, IReadOnlyList<TimeSlot> sharedTimeSlots)
    {
        if (sharedTimeSlots.Count == 1)
        {
            var slot = sharedTimeSlots[0].ToString().ToLowerInvariant();
            return sharedAvailability.Count == 1
                ? $"you share a free {slot} slot"
                : $"you share free {slot} slots";
        }

        return $"you are both free on {JoinHuman(sharedAvailability)}";
    }

    private static List<string> IntersectNames(IEnumerable<string> first, IEnumerable<string> second)
    {
        var lookup = new HashSet<string>(
            second.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()),
            StringComparer.OrdinalIgnoreCase);

        return first
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Where(lookup.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<string> IntersectSubjects(IEnumerable<StudySubject> first, IEnumerable<StudySubject> second)
    {
        var lookup = second
            .Where(s => s is not null)
            .Select(SubjectKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return first
            .Where(s => s is not null)
            .Where(s => lookup.Contains(SubjectKey(s)))
            .Select(s => s.Name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string SubjectKey(StudySubject subject) =>
        subject.Id != 0
            ? $"id:{subject.Id}"
            : $"name:{subject.Name?.Trim()}|{subject.Level?.Trim()}";

    private static List<string> SkillNames(Student student, SkillDirection direction) =>
        student.StudentSkills
            .Where(s => s.Direction == direction && s.Skill is not null && !string.IsNullOrWhiteSpace(s.Skill.Name))
            .Select(s => s.Skill!.Name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static HashSet<string> BuildExcludedPeerIds(
        string? currentStudentId,
        IEnumerable<ConnectionRequest>? existingRequests)
    {
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        if (existingRequests is null || string.IsNullOrWhiteSpace(currentStudentId))
        {
            return excluded;
        }

        foreach (var request in existingRequests)
        {
            if (request.Status is not (ConnectionStatus.Pending or ConnectionStatus.Accepted))
            {
                continue;
            }

            if (string.Equals(request.FromStudentId, currentStudentId, StringComparison.Ordinal))
            {
                excluded.Add(request.ToStudentId);
            }
            else if (string.Equals(request.ToStudentId, currentStudentId, StringComparison.Ordinal))
            {
                excluded.Add(request.FromStudentId);
            }
        }

        return excluded;
    }

    private static List<(string Label, TimeSlot Slot)> FindScheduleMatches(string? schedule, IEnumerable<Availability> availabilities)
    {
        var matches = new List<(string Label, TimeSlot Slot)>();
        if (string.IsNullOrWhiteSpace(schedule))
        {
            return matches;
        }

        foreach (var availability in availabilities)
        {
            var dayName = availability.DayOfWeek.ToString();
            var slotName = availability.TimeSlot.ToString();

            // A schedule entry such as "Saturday & Sunday · Evening" fits only when
            // both the day and the part of day appear in it.
            if (schedule.Contains(dayName, StringComparison.OrdinalIgnoreCase) &&
                schedule.Contains(slotName, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(($"{dayName} {slotName}", availability.TimeSlot));
            }
        }

        return matches
            .GroupBy(m => m.Label, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(m => m.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string JoinHuman(IReadOnlyList<string> items)
    {
        if (items.Count == 0)
        {
            return string.Empty;
        }

        if (items.Count == 1)
        {
            return items[0];
        }

        if (items.Count == 2)
        {
            return $"{items[0]} and {items[1]}";
        }

        return $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";
    }

    private static string Capitalize(string text) =>
        string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
