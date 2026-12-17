using UniConnect.Core.Enums;

namespace UniConnect.Web.ViewModels.Admin;

public class AdminIndexViewModel
{
    public string CurrentFilter { get; set; } = "Pending";
    public string ReturnUrl { get; set; } = "/Admin";
    public List<AdminReviewItemViewModel> Items { get; set; } = new();
    public int PendingCount { get; set; }
    public int ApprovedCount { get; set; }
    public int RejectedCount { get; set; }
    public int AllCount { get; set; }
}

public class AdminReviewItemViewModel
{
    public int Id { get; set; }
    public ReviewTargetType TargetKind { get; set; }
    public string TargetTypeLabel { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string TargetLabel { get; set; } = string.Empty;
    public bool TargetExists { get; set; }
    public string? TargetUrl { get; set; }
    public string Reason { get; set; } = string.Empty;
    public ReviewStatus Status { get; set; }
    public string StatusLabel { get; set; } = string.Empty;
    public string ReporterName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public string CreatedAgo { get; set; } = string.Empty;
    public string? ReviewedAgo { get; set; }
}
