using UniConnect.Core.Enums;

namespace UniConnect.Web.Helpers;

/// <summary>Small presentation helpers shared by views and view-model builders.</summary>
public static class UiConstants
{
    public static readonly DayOfWeek[] Days =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    };

    public static readonly TimeSlot[] Slots =
    {
        TimeSlot.Morning, TimeSlot.Afternoon, TimeSlot.Evening
    };

    public static readonly string[] Levels = { "Beginner", "Intermediate", "Advanced" };

    public static readonly string[] SportsRoles = { "Batsman", "Bowler", "All-rounder", "Wicket-keeper", "Fielder" };

    public static string Initials(string? name)
    {
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "?";
        }

        var initials = string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
        return initials.Length == 0 ? "?" : initials;
    }

    /// <summary>Stable 0-5 bucket for avatar colour classes (deterministic across runs).</summary>
    public static int Tone(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return 0;
        }

        var sum = 0;
        foreach (var ch in key)
        {
            sum = (sum + ch) % 9973;
        }

        return sum % 6;
    }

    public static int CapacityPercent(int accepted, int max) =>
        max <= 0 ? 0 : (int)Math.Round(Math.Clamp(accepted / (double)max, 0, 1) * 100);

    public static string CapacityTone(int accepted, int max)
    {
        if (max > 0 && accepted >= max)
        {
            return "danger";
        }

        var percent = CapacityPercent(accepted, max);
        return percent >= 80 ? "warning" : "success";
    }

    public static string ConnectionTypeLabel(ConnectionType type) => type switch
    {
        ConnectionType.SkillExchange => "Skill exchange",
        ConnectionType.SportsTeammate => "Sports teammate",
        _ => "Study partner"
    };

    public static string ReviewTargetLabel(ReviewTargetType type) => type switch
    {
        ReviewTargetType.Student => "Student profile",
        ReviewTargetType.Group => "Group",
        ReviewTargetType.ConnectionRequest => "Connection request",
        _ => "Content"
    };

    public static string StatusLabel(ReviewStatus status) => status switch
    {
        ReviewStatus.Approved => "Approved",
        ReviewStatus.Rejected => "Rejected",
        _ => "Pending"
    };

    public static string StatusBadgeClass(ReviewStatus status) => status switch
    {
        ReviewStatus.Approved => "text-bg-success",
        ReviewStatus.Rejected => "text-bg-secondary",
        _ => "text-bg-warning"
    };

    public static string StatusBadgeClass(ConnectionStatus status) => status switch
    {
        ConnectionStatus.Accepted => "text-bg-success",
        ConnectionStatus.Declined => "text-bg-secondary",
        _ => "text-bg-warning"
    };

    public static string ConnectionStatusLabel(ConnectionStatus status) => status switch
    {
        ConnectionStatus.Accepted => "Connected",
        ConnectionStatus.Declined => "Declined",
        _ => "Pending"
    };

    public static string TimeAgo(DateTime utc)
    {
        var span = DateTime.UtcNow - DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        if (span.TotalSeconds < 60)
        {
            return "just now";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{(int)span.TotalMinutes}m ago";
        }

        if (span.TotalHours < 24)
        {
            return $"{(int)span.TotalHours}h ago";
        }

        if (span.TotalDays < 7)
        {
            return $"{(int)span.TotalDays}d ago";
        }

        return utc.ToString("dd MMM yyyy");
    }

    public static string Truncate(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..(maxLength - 1)].TrimEnd() + "…";
    }
}
