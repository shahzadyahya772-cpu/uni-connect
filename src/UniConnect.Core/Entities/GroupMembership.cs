using System.ComponentModel.DataAnnotations;
using UniConnect.Core.Enums;

namespace UniConnect.Core.Entities;

/// <summary>
/// Links a student to a group. One row per (group, student); Status tracks the
/// request lifecycle and Role holds positions such as Captain or Batsman.
/// </summary>
public class GroupMembership
{
    public int Id { get; set; }

    public int GroupId { get; set; }
    public Group? Group { get; set; }

    public string StudentId { get; set; } = string.Empty;
    public Student? Student { get; set; }

    [Required, StringLength(40)]
    public string Role { get; set; } = "Member";

    public MembershipStatus Status { get; set; } = MembershipStatus.Pending;

    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? RespondedAtUtc { get; set; }
}
