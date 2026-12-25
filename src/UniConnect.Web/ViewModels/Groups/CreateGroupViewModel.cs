using System.ComponentModel.DataAnnotations;

namespace UniConnect.Web.ViewModels.Groups;

public class CreateGroupViewModel
{
    [Required(ErrorMessage = "Group name is required.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Group name must be between 3 and 100 characters.")]
    [Display(Name = "Group name")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Group type is required.")]
    public string GroupType { get; set; } = "Sports";

    [Required(ErrorMessage = "Description is required.")]
    [StringLength(1000, MinimumLength = 10, ErrorMessage = "Description must be between 10 and 1000 characters.")]
    public string Description { get; set; } = string.Empty;

    [Range(2, 30, ErrorMessage = "Capacity must be between 2 and 30.")]
    [Display(Name = "Maximum capacity")]
    public int MaxCapacity { get; set; } = 11;

    // SportsGroup fields
    [StringLength(60)]
    [Display(Name = "Sport")]
    public string? SportType { get; set; }

    [StringLength(150)]
    [Display(Name = "Schedule")]
    public string? Schedule { get; set; }

    [StringLength(150)]
    public string? Location { get; set; }

    [StringLength(250)]
    [Display(Name = "Roles still needed (comma separated)")]
    public string? NeededRoles { get; set; }

    /// <summary>Structured role rows submitted by the custom role-requirements builder.</summary>
    public List<string> RoleNames { get; set; } = new();

    /// <summary>Counts matching <see cref="RoleNames"/> by position.</summary>
    public List<int?> RoleCounts { get; set; } = new();

    // StudyGroup fields
    [Display(Name = "Subject")]
    public int? SubjectId { get; set; }

    [StringLength(30)]
    public string? Level { get; set; }

    public List<CatalogOption> SubjectOptions { get; set; } = new();
}
