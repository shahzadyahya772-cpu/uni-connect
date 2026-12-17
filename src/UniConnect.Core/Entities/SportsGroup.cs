using System.ComponentModel.DataAnnotations;

namespace UniConnect.Core.Entities;

/// <summary>A team or club for a sport, with a training/play schedule and venue.</summary>
public class SportsGroup : Group
{
    [Required, StringLength(60)]
    public string SportType { get; set; } = string.Empty;

    [Required, StringLength(150)]
    public string Schedule { get; set; } = string.Empty;

    [Required, StringLength(150)]
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// Comma-separated roles the team still needs, e.g. "Bowler, Wicket-keeper".
    /// Used to give meaning to empty roster slots.
    /// </summary>
    [StringLength(250)]
    public string NeededRoles { get; set; } = string.Empty;

    public override string GroupKind => "Sports group";

    public override string Tag => SportType;

    public override string ScheduleSummary => Schedule;

    public override string LocationSummary => Location;

    public override string CapacityUnit => "players";

    public override string GetOpenSlotLabel(int openSlotIndex)
    {
        var roles = NeededRoles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (roles.Length == 0)
        {
            return "Open spot";
        }

        var role = roles[Math.Abs(openSlotIndex) % roles.Length];
        return $"Needs a {role.ToLowerInvariant()}";
    }
}
