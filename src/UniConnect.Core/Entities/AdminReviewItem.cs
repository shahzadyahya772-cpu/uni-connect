using System.ComponentModel.DataAnnotations;
using UniConnect.Core.Enums;

namespace UniConnect.Core.Entities;

/// <summary>A report raised by a student for an administrator to approve or reject.</summary>
public class AdminReviewItem
{
    public int Id { get; set; }

    public string ReportedByStudentId { get; set; } = string.Empty;
    public Student? ReportedByStudent { get; set; }

    public ReviewTargetType TargetType { get; set; }

    /// <summary>
    /// Target identifier as text: Student IDs are GUID strings while Group IDs are
    /// integers, so a single string column can reference either target type.
    /// </summary>
    [Required, StringLength(64)]
    public string TargetId { get; set; } = string.Empty;

    [Required, StringLength(600)]
    public string Reason { get; set; } = string.Empty;

    public ReviewStatus Status { get; set; } = ReviewStatus.Pending;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ReviewedAtUtc { get; set; }

    public string? ReviewedByStudentId { get; set; }
}
