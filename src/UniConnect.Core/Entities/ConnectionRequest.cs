using System.ComponentModel.DataAnnotations;
using UniConnect.Core.Enums;

namespace UniConnect.Core.Entities;

/// <summary>
/// A request from one student to another to collaborate. MatchReason carries the
/// human-readable explanation from the matching engine into the recipient's inbox.
/// </summary>
public class ConnectionRequest
{
    public int Id { get; set; }

    public string FromStudentId { get; set; } = string.Empty;
    public Student? FromStudent { get; set; }

    public string ToStudentId { get; set; } = string.Empty;
    public Student? ToStudent { get; set; }

    public ConnectionType Type { get; set; }

    public ConnectionStatus Status { get; set; } = ConnectionStatus.Pending;

    [Required, StringLength(500)]
    public string MatchReason { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? RespondedAtUtc { get; set; }
}
