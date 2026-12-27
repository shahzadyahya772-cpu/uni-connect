namespace UniConnect.Web.ViewModels.Groups;

public class GroupDetailViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string GroupKind { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
    public string ScheduleSummary { get; set; } = string.Empty;
    public string LocationSummary { get; set; } = string.Empty;
    public string CapacityUnit { get; set; } = "members";
    public bool IsSportsGroup { get; set; }

    public int AcceptedCount { get; set; }
    public int MaxCapacity { get; set; }
    public int OpenSpots { get; set; }
    public int CapacityPercent { get; set; }
    public bool IsFull { get; set; }
    public string CapacityTone { get; set; } = "success";
    public string CapacityText { get; set; } = string.Empty;

    public string OwnerName { get; set; } = string.Empty;
    public string OwnerInitials { get; set; } = "?";
    public int OwnerTone { get; set; }

    public bool ViewerIsOwner { get; set; }
    public bool ViewerIsMember { get; set; }
    public bool ViewerHasPendingRequest { get; set; }
    public bool ViewerHasPendingInvite { get; set; }
    public int ViewerInviteMembershipId { get; set; }
    public string? ViewerInvitedRole { get; set; }
    public string? ViewerRole { get; set; }
    public bool CanRequestJoin => !IsFull && !ViewerIsOwner && !ViewerIsMember && !ViewerHasPendingRequest && !ViewerHasPendingInvite;

    public List<RosterMemberViewModel> Members { get; set; } = new();
    public List<RosterSlotViewModel> OpenSlots { get; set; } = new();
    public List<PendingRequestViewModel> PendingRequests { get; set; } = new();
    public List<SentInvitationViewModel> SentInvitations { get; set; } = new();
    public List<InviteCandidateViewModel> InviteCandidates { get; set; } = new();

    public string NextEventTitle { get; set; } = "Next scheduled match";
    public string NextEventValue { get; set; } = string.Empty;
    public string NextEventDetail { get; set; } = string.Empty;
    public string CapacityRuleNote { get; set; } = string.Empty;
    public string InviteRoleDefault { get; set; } = "Member";
    public List<string> InviteRoleSuggestions { get; set; } = new();
    public List<RoleRequirementProgressViewModel> RoleBreakdown { get; set; } = new();
    public bool HasExplicitRoleCounts { get; set; }
    public int TotalRequiredRolesCount { get; set; }
    public bool IsFullNotice => IsFull;
}

public class RoleRequirementProgressViewModel
{
    public string RoleName { get; set; } = string.Empty;
    public int RequiredCount { get; set; }
    public int FilledCount { get; set; }
    public bool HasExplicitCount { get; set; }
    public int RemainingCount => Math.Max(0, RequiredCount - FilledCount);
    public bool IsSatisfied => HasExplicitCount && FilledCount >= RequiredCount;
    public int Percent => RequiredCount <= 0 ? 0 : (int)Math.Round(Math.Clamp(FilledCount / (double)RequiredCount, 0, 1) * 100);
}

public class RosterMemberViewModel
{
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public string Role { get; set; } = "Member";
    public int Semester { get; set; }
    public string RegistrationNo { get; set; } = string.Empty;
    public bool IsOwner { get; set; }
    public bool IsCurrentUser { get; set; }
}

public class RosterSlotViewModel
{
    public int Index { get; set; }
    public string Label { get; set; } = "Open spot";
}

public class PendingRequestViewModel
{
    public int MembershipId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public string RegistrationNo { get; set; } = string.Empty;
    public int Semester { get; set; }
    public string RequestedRole { get; set; } = "Member";
    public DateTime RequestedAtUtc { get; set; }
    public string RequestedAgo { get; set; } = string.Empty;
}

public class InviteCandidateViewModel
{
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string RegistrationNo { get; set; } = string.Empty;
    public int Semester { get; set; }
    public string StatusNote { get; set; } = string.Empty;
    public bool Disabled { get; set; }
}

public class SentInvitationViewModel
{
    public int MembershipId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Initials { get; set; } = "?";
    public int AvatarTone { get; set; }
    public string Role { get; set; } = "Member";
    public string SentAgo { get; set; } = string.Empty;
}
