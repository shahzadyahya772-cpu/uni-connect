using UniConnect.Core.Enums;

namespace UniConnect.Web.ViewModels.Dashboard;

public class DashboardViewModel
{
    public string FirstName { get; set; } = "Student";
    public string FullName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int ProfileStrength { get; set; }
    public string ProfileStrengthLabel { get; set; } = string.Empty;
    public List<string> StrengthTips { get; set; } = new();

    public List<DashboardMatchCardViewModel> MatchCards { get; set; } = new();
    public List<DashboardGroupViewModel> YourGroups { get; set; } = new();
    public DashboardStatsViewModel Stats { get; set; } = new();

    public bool HasMatches => MatchCards.Count > 0;
    public bool ProfileIsComplete => ProfileStrength >= 100;
}

public class DashboardMatchCardViewModel
{
    public bool IsGroup { get; set; }
    public string TargetKey { get; set; } = string.Empty;
    public string? StudentId { get; set; }
    public int GroupId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public string ContextLine { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = "Connect";
    public bool IsGroupFull { get; set; }
    public int OpenSpots { get; set; }
    public int Score { get; set; }
    public ConnectionType SuggestedConnectionType { get; set; }
    public string KindLabel { get; set; } = "Peer match";
    public bool IsReciprocal { get; set; }
    public string? Tag { get; set; }
}

public class DashboardGroupViewModel
{
    public int GroupId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string GroupKind { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public string Role { get; set; } = "Member";
    public bool IsOwner { get; set; }
    public int AcceptedCount { get; set; }
    public int MaxCapacity { get; set; }
    public int CapacityPercent { get; set; }
    public string CapacityTone { get; set; } = "success";
    public string CapacityUnit { get; set; } = "members";
    public bool IsFull => AcceptedCount >= MaxCapacity;
}

public class DashboardStatsViewModel
{
    public int ActiveConnections { get; set; }
    public int PendingRequests { get; set; }
    public int SkillsExchanged { get; set; }
    public int GroupsJoined { get; set; }
}
