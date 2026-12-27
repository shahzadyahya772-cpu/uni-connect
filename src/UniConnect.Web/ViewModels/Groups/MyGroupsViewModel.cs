namespace UniConnect.Web.ViewModels.Groups;

public class MyGroupsViewModel
{
    public List<MyGroupItemViewModel> Groups { get; set; } = new();
    public List<GroupInvitationViewModel> PendingInvitations { get; set; } = new();
    public int PendingRequestTotal => Groups.Sum(g => g.PendingRequestCount);
    public int OwnedCount => Groups.Count(g => g.IsOwner);
}

public class GroupInvitationViewModel
{
    public int MembershipId { get; set; }
    public int GroupId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string GroupKind { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string Role { get; set; } = "Member";
    public int AcceptedCount { get; set; }
    public int MaxCapacity { get; set; }
    public string CapacityUnit { get; set; } = "members";
    public bool IsFull { get; set; }
    public string InvitedAgo { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
}

public class MyGroupItemViewModel
{
    public int GroupId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string GroupKind { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public string Role { get; set; } = "Member";
    public bool IsOwner { get; set; }
    public bool IsSportsGroup { get; set; }
    public int AcceptedCount { get; set; }
    public int MaxCapacity { get; set; }
    public string CapacityUnit { get; set; } = "members";
    public int CapacityPercent { get; set; }
    public string CapacityTone { get; set; } = "success";
    public bool IsFull { get; set; }
    public string ScheduleSummary { get; set; } = string.Empty;
    public string LocationSummary { get; set; } = string.Empty;
    public int PendingRequestCount { get; set; }
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
}
