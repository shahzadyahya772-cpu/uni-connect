namespace UniConnect.Web.ViewModels.Profile;

/// <summary>Model for the reusable removable-chip editor used on the Edit Profile page.</summary>
public class ChipEditorViewModel
{
    public string FieldName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Icon { get; set; } = "＋";
    /// <summary>Editors with the same group name never share a tag (e.g. a skill is offered or wanted, not both).</summary>
    public string? ExclusiveGroup { get; set; }

    public List<CatalogOption> Options { get; set; } = new();
    public List<int> SelectedIds { get; set; } = new();

    public List<CatalogOption> SelectedOptions =>
        Options.Where(o => SelectedIds.Contains(o.Id)).ToList();
}
