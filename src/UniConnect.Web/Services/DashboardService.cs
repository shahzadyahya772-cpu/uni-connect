using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Core.Matching;
using UniConnect.Infrastructure.Data;
using UniConnect.Web.Helpers;
using UniConnect.Web.ViewModels.Dashboard;

namespace UniConnect.Web.Services;

/// <summary>
/// Loads the graph for the signed-in student, delegates all ranking to the pure
/// MatchingService, and maps the results into dashboard cards.
/// </summary>
public class DashboardService
{
    private readonly ApplicationDbContext _db;
    private readonly MatchingService _matchingService;

    public DashboardService(ApplicationDbContext db, MatchingService matchingService)
    {
        _db = db;
        _matchingService = matchingService;
    }

    public async Task<DashboardViewModel?> GetDashboardAsync(string studentId, CancellationToken cancellationToken = default)
    {
        // Load all non-admin students + current student in ONE query graph instead of two separate queries.
        var allUsers = await _db.Users
            .AsNoTracking()
            .AsSplitQuery()
            .Where(s => s.Id == studentId || !_db.UserRoles.Any(ur => ur.UserId == s.Id
                && _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == DbSeeder.AdminRole)))
            .Include(s => s.Interests)
            .Include(s => s.StudentSkills).ThenInclude(ss => ss.Skill)
            .Include(s => s.StudySubjects)
            .Include(s => s.Availabilities)
            .ToListAsync(cancellationToken);

        var current = allUsers.FirstOrDefault(s => s.Id == studentId);
        if (current is null)
        {
            return null;
        }

        var candidates = allUsers.Where(s => s.Id != studentId).ToList();

        var requests = await _db.ConnectionRequests
            .AsNoTracking()
            .Where(c => c.FromStudentId == studentId || c.ToStudentId == studentId)
            .ToListAsync(cancellationToken);

        var groups = await _db.Groups
            .AsNoTracking()
            .Include(g => g.Memberships)
            .Include(g => g.CreatedByStudent)
            .Include("Subject")
            .ToListAsync(cancellationToken);

        var myGroupIds = groups
            .Where(g => g.Memberships.Any(m => m.StudentId == studentId && m.Status == MembershipStatus.Accepted))
            .Select(g => g.Id)
            .ToHashSet();

        var peerSuggestions = _matchingService
            .RankStudents(current, candidates, requests)
            .Where(s => s.Score > 0)
            .Take(4)
            .ToList();

        var groupSuggestions = _matchingService
            .RankGroups(current, groups, myGroupIds)
            .Where(s => s.Score > 0)
            .Take(3)
            .ToList();

        var candidatesById = candidates.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var groupsById = groups.ToDictionary(g => g.Id);

        var cards = new List<DashboardMatchCardViewModel>();

        foreach (var suggestion in peerSuggestions)
        {
            if (!candidatesById.TryGetValue(suggestion.StudentId, out var candidate))
            {
                continue;
            }

            cards.Add(new DashboardMatchCardViewModel
            {
                IsGroup = false,
                TargetKey = suggestion.TargetKey,
                StudentId = suggestion.StudentId,
                DisplayName = suggestion.DisplayName,
                Initials = candidate.Initials,
                AvatarTone = UiConstants.Tone(candidate.Id),
                ContextLine = $"Semester {candidate.Semester} · {candidate.RegistrationNo}",
                Reason = suggestion.Reason,
                ActionLabel = "Connect",
                Score = suggestion.Score,
                SuggestedConnectionType = suggestion.SuggestedConnectionType,
                KindLabel = suggestion.IsReciprocalSkillMatch
                    ? "Reciprocal skill match"
                    : suggestion.HasSkillExchange
                        ? "Skill exchange"
                        : suggestion.SharedSubjects.Count > 0
                            ? "Study partner"
                            : "Interest match",
                IsReciprocal = suggestion.IsReciprocalSkillMatch,
                Tag = suggestion.SharedSubjects.FirstOrDefault() ?? suggestion.SharedInterests.FirstOrDefault()
            });
        }

        foreach (var suggestion in groupSuggestions)
        {
            if (!groupsById.TryGetValue(suggestion.GroupId, out var group))
            {
                continue;
            }

            cards.Add(new DashboardMatchCardViewModel
            {
                IsGroup = true,
                TargetKey = suggestion.TargetKey,
                GroupId = group.Id,
                DisplayName = group.Name,
                Initials = UiConstants.Initials(group.Name),
                AvatarTone = UiConstants.Tone(group.MatchKey),
                ContextLine = $"{group.GroupKind} · {suggestion.AcceptedCount}/{suggestion.MaxCapacity} {group.CapacityUnit} filled",
                Reason = suggestion.Reason,
                ActionLabel = "View group",
                IsGroupFull = suggestion.IsFull,
                OpenSpots = suggestion.OpenSpots,
                Score = suggestion.Score,
                SuggestedConnectionType = suggestion.SuggestedConnectionType,
                KindLabel = group.GroupKind,
                Tag = group.Tag
            });
        }

        var strength = ProfileStrengthCalculator.Calculate(current);

        var model = new DashboardViewModel
        {
            FirstName = current.FirstName,
            FullName = current.FullName,
            Initials = current.Initials,
            ProfileStrength = strength.Score,
            ProfileStrengthLabel = strength.Label,
            StrengthTips = strength.Tips,
            MatchCards = cards
                .OrderByDescending(c => c.Score)
                .ThenBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Take(6)
                .ToList(),
            YourGroups = groups
                .Where(g => myGroupIds.Contains(g.Id))
                .OrderByDescending(g => g.CreatedByStudentId == studentId)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var membership = g.Memberships.First(m => m.StudentId == studentId && m.Status == MembershipStatus.Accepted);
                    var accepted = g.Memberships.Count(m => m.Status == MembershipStatus.Accepted);
                    return new DashboardGroupViewModel
                    {
                        GroupId = g.Id,
                        Name = g.Name,
                        GroupKind = g.GroupKind,
                        Tag = g.Tag,
                        Role = membership.Role,
                        IsOwner = g.CreatedByStudentId == studentId,
                        AcceptedCount = accepted,
                        MaxCapacity = g.MaxCapacity,
                        CapacityPercent = UiConstants.CapacityPercent(accepted, g.MaxCapacity),
                        CapacityTone = UiConstants.CapacityTone(accepted, g.MaxCapacity),
                        CapacityUnit = g.CapacityUnit
                    };
                })
                .ToList(),
            Stats = new DashboardStatsViewModel
            {
                ActiveConnections = requests.Count(c => c.Status == ConnectionStatus.Accepted),
                PendingRequests = requests.Count(c => c.Status == ConnectionStatus.Pending && c.ToStudentId == studentId),
                SkillsExchanged = requests.Count(c => c.Status == ConnectionStatus.Accepted && c.Type == ConnectionType.SkillExchange),
                GroupsJoined = myGroupIds.Count
            }
        };

        return model;
    }
}
