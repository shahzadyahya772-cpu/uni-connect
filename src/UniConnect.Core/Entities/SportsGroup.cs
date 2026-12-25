using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace UniConnect.Core.Entities;

/// <summary>A role slot requirement inside a sports group, e.g. 4 Bowlers or 5 Batsmen.</summary>
public sealed record RoleRequirement(string RoleName, int Count, bool HasExplicitCount = true);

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
    /// Comma-separated roles the team still needs, with optional counts,
    /// e.g. "Batsman:5, Bowler:4, Wicket-keeper:1" or legacy "Bowler, Wicket-keeper".
    /// </summary>
    [StringLength(250)]
    public string NeededRoles { get; set; } = string.Empty;

    public override string GroupKind => "Sports group";

    public override string Tag => SportType;

    public override string ScheduleSummary => Schedule;

    public override string LocationSummary => Location;

    public override string CapacityUnit => "players";

    /// <summary>
    /// Parses <see cref="NeededRoles"/> into structured role requirements.
    /// Supports both "Role:Count" entries and legacy "Role" entries (count defaults to 1).
    /// </summary>
    [NotMapped]
    public IReadOnlyList<RoleRequirement> RoleRequirements => ParseRoleRequirements(NeededRoles);

    public static IReadOnlyList<RoleRequirement> ParseRoleRequirements(string? neededRoles)
    {
        if (string.IsNullOrWhiteSpace(neededRoles))
        {
            return Array.Empty<RoleRequirement>();
        }

        var result = new List<RoleRequirement>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawEntry in neededRoles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string roleName;
            var count = 1;
            var hasExplicit = false;

            var colonIndex = rawEntry.LastIndexOf(':');
            if (colonIndex > 0 && int.TryParse(rawEntry[(colonIndex + 1)..].Trim(), out var parsed) && parsed > 0)
            {
                roleName = rawEntry[..colonIndex].Trim();
                count = parsed;
                hasExplicit = true;
            }
            else
            {
                roleName = rawEntry.Trim();
            }

            if (roleName.Length == 0 || !seen.Add(roleName))
            {
                continue;
            }

            result.Add(new RoleRequirement(roleName, count, hasExplicit));
        }

        return result;
    }

    public static string FormatRoleRequirements(IEnumerable<RoleRequirement> requirements) =>
        string.Join(", ", requirements
            .Where(r => !string.IsNullOrWhiteSpace(r.RoleName) && r.Count > 0)
            .Select(r => $"{r.RoleName.Trim()}:{r.Count}"));

    /// <summary>
    /// Returns human-readable labels for the remaining open roster slots after
    /// accounting for roles already filled by accepted members.
    /// </summary>
    public IReadOnlyList<string> GetRemainingOpenSlotLabels(IEnumerable<string> filledRoles, int openSlots)
    {
        if (openSlots <= 0)
        {
            return Array.Empty<string>();
        }

        var requirements = RoleRequirements;
        if (requirements.Count == 0)
        {
            return Enumerable.Repeat("Open spot", openSlots).ToList();
        }

        var labels = new List<string>(openSlots);

        if (requirements.Any(r => r.HasExplicitCount))
        {
            var filledCounts = filledRoles
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .GroupBy(r => r.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            foreach (var req in requirements)
            {
                var filled = filledCounts.GetValueOrDefault(req.RoleName, 0);
                var remaining = Math.Max(0, req.Count - filled);
                for (var i = 0; i < remaining && labels.Count < openSlots; i++)
                {
                    labels.Add(FormatNeedLabel(req.RoleName));
                }
            }

            while (labels.Count < openSlots)
            {
                labels.Add("Open / flexible spot");
            }

            return labels;
        }

        for (var i = 0; i < openSlots; i++)
        {
            labels.Add(GetOpenSlotLabel(i));
        }

        return labels;
    }

    public override string GetOpenSlotLabel(int openSlotIndex)
    {
        var requirements = RoleRequirements;
        if (requirements.Count == 0)
        {
            return "Open spot";
        }

        var role = requirements[Math.Abs(openSlotIndex) % requirements.Count].RoleName;
        return FormatNeedLabel(role);
    }

    private static string FormatNeedLabel(string role)
    {
        var lower = role.Trim().ToLowerInvariant();
        if (lower.Length == 0)
        {
            return "Open spot";
        }

        var article = "aeiou".Contains(lower[0]) ? "an" : "a";
        return $"Needs {article} {lower}";
    }
}
