using System.Text;
using UniConnect.Core.Enums;

namespace UniConnect.Web.ViewModels.Browse;

public static class BrowseTabs
{
    public const string SportsGroups = "SportsGroups";
    public const string StudyPartners = "StudyPartners";
    public const string SkillExchange = "SkillExchange";

    public static string Normalize(string? tab) => tab?.Trim().ToLowerInvariant() switch
    {
        "study" or "studypartners" or "study-partners" or "partners" => StudyPartners,
        "skills" or "skillexchange" or "skill-exchange" or "skill" => SkillExchange,
        _ => SportsGroups
    };

    public static string DisplayName(string tab) => Normalize(tab) switch
    {
        StudyPartners => "Study Partners",
        SkillExchange => "Skill Exchange",
        _ => "Sports Groups"
    };
}

/// <summary>Query string model bound from the Browse search bar, tabs and filter panel.</summary>
public class BrowseQuery
{
    public string Tab { get; set; } = BrowseTabs.SportsGroups;
    public string? Q { get; set; }
    public List<string> Sport { get; set; } = new();
    public List<int> Subject { get; set; } = new();
    public List<int> Skill { get; set; } = new();
    public List<string> Level { get; set; } = new();
    public List<string> Day { get; set; } = new();
    public List<string> Slot { get; set; } = new();
    public bool OpenOnly { get; set; }

    public string NormalizedTab => BrowseTabs.Normalize(Tab);

    /// <summary>Builds a canonical query string for tab links, AJAX fetches and return URLs.</summary>
    public string ToQueryString(string? overrideTab = null, bool includeTab = true)
    {
        var parts = new List<string>();
        if (includeTab)
        {
            parts.Add($"tab={Uri.EscapeDataString(BrowseTabs.Normalize(overrideTab ?? Tab))}");
        }

        if (!string.IsNullOrWhiteSpace(Q))
        {
            parts.Add($"q={Uri.EscapeDataString(Q.Trim())}");
        }

        foreach (var value in Sport.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            parts.Add($"sport={Uri.EscapeDataString(value)}");
        }

        foreach (var value in Subject.Distinct())
        {
            parts.Add($"subject={value}");
        }

        foreach (var value in Skill.Distinct())
        {
            parts.Add($"skill={value}");
        }

        foreach (var value in Level.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            parts.Add($"level={Uri.EscapeDataString(value)}");
        }

        foreach (var value in Day.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            parts.Add($"day={Uri.EscapeDataString(value)}");
        }

        foreach (var value in Slot.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            parts.Add($"slot={Uri.EscapeDataString(value)}");
        }

        if (OpenOnly)
        {
            parts.Add("openOnly=true");
        }

        return parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts);
    }
}

public class BrowseViewModel
{
    public BrowseQuery Query { get; set; } = new();
    public string ActiveTab { get; set; } = BrowseTabs.SportsGroups;
    public string ActiveTabLabel { get; set; } = "Sports Groups";
    public string SearchPlaceholder { get; set; } = "Search groups by sport, subject or name…";

    public string PrimaryFilterTitle { get; set; } = "Sport or subject";
    public List<FilterOption> PrimaryFilters { get; set; } = new();

    public string? SecondaryFilterTitle { get; set; }
    public List<FilterOption> SecondaryFilters { get; set; } = new();

    public bool ShowOpenOnly { get; set; }
    public bool ShowAvailabilityFilters { get; set; } = true;

    public List<FilterOption> DayFilters { get; set; } = new();
    public List<FilterOption> SlotFilters { get; set; } = new();

    public string SportsGroupsTabUrl { get; set; } = string.Empty;
    public string StudyPartnersTabUrl { get; set; } = string.Empty;
    public string SkillExchangeTabUrl { get; set; } = string.Empty;

    public bool HasActiveFilters => Query.Subject.Count > 0 || Query.Skill.Count > 0 ||
                                    Query.Level.Count > 0 || Query.Day.Count > 0 ||
                                    Query.Slot.Count > 0 || Query.OpenOnly ||
                                    PrimaryFilters.Any(f => f.IsChecked);

    public BrowseResultsViewModel Results { get; set; } = new();
}

public class BrowseResultsViewModel
{
    public string Tab { get; set; } = BrowseTabs.SportsGroups;
    public string SearchTerm { get; set; } = string.Empty;
    public string Heading { get; set; } = string.Empty;
    public string SummaryText { get; set; } = string.Empty;
    public string ReturnUrl { get; set; } = "/Browse";
    public int TotalCount { get; set; }
    public List<GroupResultCardViewModel> Groups { get; set; } = new();
    public List<PeerResultCardViewModel> Peers { get; set; } = new();
    public string EmptyTitle { get; set; } = "No matches yet";
    public string EmptyMessage { get; set; } = "Try removing a filter or broadening your search.";
}

public class GroupResultCardViewModel
{
    public int GroupId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string GroupKind { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Schedule { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public bool IsStudyGroup { get; set; }

    public int AcceptedCount { get; set; }
    public int MaxCapacity { get; set; }
    public int OpenSpots { get; set; }
    public string CapacityUnit { get; set; } = "members";
    public bool IsFull { get; set; }
    public int CapacityPercent { get; set; }
    public string CapacityTone { get; set; } = "success";
    public string CapacityText { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;
    public int MatchScore { get; set; }

    public bool ViewerIsOwner { get; set; }
    public bool ViewerIsMember { get; set; }
    public bool ViewerHasPendingRequest { get; set; }
    public bool ViewerHasPendingInvite { get; set; }
    public List<GroupRoleOptionViewModel> RoleOptions { get; set; } = new();
    public bool CanRequestJoin => !IsFull && !ViewerIsOwner && !ViewerIsMember && !ViewerHasPendingRequest && !ViewerHasPendingInvite;
}

public class GroupRoleOptionViewModel
{
    public string RoleName { get; set; } = string.Empty;
    public int RemainingCount { get; set; }
    public bool HasExplicitCount { get; set; }
    public bool IsFull { get; set; }
}

public class PeerResultCardViewModel
{
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public int Semester { get; set; }
    public string RegistrationNo { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public int Score { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string ContextLine { get; set; } = string.Empty;
    public List<string> HighlightTags { get; set; } = new();
    public bool IsReciprocal { get; set; }
    public bool HasSkillExchange { get; set; }
    public ConnectionType SuggestedConnectionType { get; set; }
}
