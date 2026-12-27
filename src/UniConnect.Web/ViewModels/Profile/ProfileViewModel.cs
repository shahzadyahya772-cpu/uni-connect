using UniConnect.Core.Enums;

namespace UniConnect.Web.ViewModels.Profile;

public class ProfileViewModel
{
    public string StudentId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string RegistrationNo { get; set; } = string.Empty;
    public int Semester { get; set; }
    public string? Bio { get; set; }
    public string? ProfilePhotoUrl { get; set; }
    public string? Email { get; set; }
    public string Initials { get; set; } = "?";
    public string FirstName { get; set; } = string.Empty;

    public bool IsOwnProfile { get; set; }
    public bool CanSeeContact { get; set; }
    public string? ContactEmail { get; set; }
    public string ContactHint { get; set; } = string.Empty;

    public ConnectionStatus? ConnectionStatus { get; set; }
    public int ConnectionRequestId { get; set; }
    public bool ConnectionInitiatedByMe { get; set; }
    public bool IsConnected { get; set; }

    public List<string> Interests { get; set; } = new();
    public List<string> SkillsOffered { get; set; } = new();
    public List<string> SkillsWanted { get; set; } = new();
    public List<string> StudySubjects { get; set; } = new();

    public List<AvailabilityDayViewModel> Availability { get; set; } = new();

    public int ProfileStrength { get; set; }
    public string ProfileStrengthLabel { get; set; } = string.Empty;
    public List<string> StrengthTips { get; set; } = new();

    public int SharedGroupsCount { get; set; }
}

public class AvailabilityDayViewModel
{
    public DayOfWeek Day { get; set; }
    public List<TimeSlot> Slots { get; set; } = new();
}
