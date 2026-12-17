using System.ComponentModel.DataAnnotations;
using UniConnect.Core.Enums;

namespace UniConnect.Web.ViewModels.Profile;

public class ProfileEditViewModel
{
    public string RegistrationNo { get; set; } = string.Empty;
    public string? Email { get; set; }

    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Range(1, 8, ErrorMessage = "Semester must be between 1 and 8.")]
    public int Semester { get; set; }

    [StringLength(600, ErrorMessage = "Bio cannot exceed 600 characters.")]
    [DataType(DataType.MultilineText)]
    public string? Bio { get; set; }

    [StringLength(500)]
    [Url(ErrorMessage = "Profile photo URL must be a valid URL starting with http:// or https://.")]
    [Display(Name = "Profile photo URL (optional)")]
    public string? ProfilePhotoUrl { get; set; }

    public List<int> SelectedInterestIds { get; set; } = new();
    public List<int> SelectedOfferedSkillIds { get; set; } = new();
    public List<int> SelectedWantedSkillIds { get; set; } = new();
    public List<int> SelectedSubjectIds { get; set; } = new();

    /// <summary>Selected grid cells formatted as "Day|Slot", e.g. "Monday|Evening".</summary>
    public List<string> SelectedAvailability { get; set; } = new();

    public List<CatalogOption> InterestOptions { get; set; } = new();
    public List<CatalogOption> SkillOptions { get; set; } = new();
    public List<CatalogOption> SubjectOptions { get; set; } = new();

    public bool IsSlotSelected(DayOfWeek day, TimeSlot slot) =>
        SelectedAvailability.Contains($"{day}|{slot}", StringComparer.OrdinalIgnoreCase);
}
