using UniConnect.Core.Enums;

namespace UniConnect.Core.Matching;

/// <summary>Whether a suggestion points at a peer or at a group.</summary>
public enum MatchTargetKind
{
    Student = 0,
    Group = 1
}

/// <summary>
/// A computed (never persisted) match result. Every suggestion carries a readable
/// Reason plus the components that produced the score, so the UI can be transparent
/// about why something was recommended.
/// </summary>
public sealed record MatchSuggestion
{
    public MatchTargetKind TargetKind { get; init; }
    public string TargetKey { get; init; } = string.Empty;

    /// <summary>Set for peer suggestions; empty for groups.</summary>
    public string StudentId { get; init; } = string.Empty;

    /// <summary>Set for group suggestions; zero for peers.</summary>
    public int GroupId { get; init; }

    public string DisplayName { get; init; } = string.Empty;
    public int Score { get; init; }
    public ConnectionType SuggestedConnectionType { get; init; }

    public IReadOnlyList<string> SharedInterests { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SharedSubjects { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SkillsTheyCanTeachMe { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SkillsICanTeachThem { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SharedAvailability { get; init; } = Array.Empty<string>();

    // Populated for group suggestions so cards can render capacity bars.
    public int AcceptedCount { get; init; }
    public int MaxCapacity { get; init; }
    public int OpenSpots { get; init; }
    public bool IsFull { get; init; }

    public string Reason { get; init; } = string.Empty;

    public bool HasSkillExchange =>
        SkillsTheyCanTeachMe.Count > 0 || SkillsICanTeachThem.Count > 0;

    public bool IsReciprocalSkillMatch =>
        SkillsTheyCanTeachMe.Count > 0 && SkillsICanTeachThem.Count > 0;
}
