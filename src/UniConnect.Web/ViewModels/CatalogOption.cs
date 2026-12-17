namespace UniConnect.Web.ViewModels;

/// <summary>Simple (Id, Label) pair used by chip editors and drop-downs.</summary>
public sealed record CatalogOption(int Id, string Label);

/// <summary>Checkbox option used by Browse filter panels.</summary>
public sealed class FilterOption
{
    public string Value { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public bool IsChecked { get; init; }
    public string Group { get; init; } = string.Empty;
}
