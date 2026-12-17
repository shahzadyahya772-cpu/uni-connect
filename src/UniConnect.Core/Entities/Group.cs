using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using UniConnect.Core.Interfaces;

namespace UniConnect.Core.Entities;

/// <summary>
/// Abstract base for every kind of collaboration group. Capacity rules live here so
/// every subtype shares the same enforcement, while presentation details such as the
/// tag, schedule and open-slot label are supplied polymorphically by each subtype.
/// </summary>
public abstract class Group : IJoinable, IMatchable
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Group name is required.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Group name must be between 3 and 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Description is required.")]
    [StringLength(1000, MinimumLength = 10, ErrorMessage = "Description must be between 10 and 1000 characters.")]
    public string Description { get; set; } = string.Empty;

    [Required]
    public string CreatedByStudentId { get; set; } = string.Empty;
    public Student? CreatedByStudent { get; set; }

    [Range(1, 50, ErrorMessage = "Capacity must be between 1 and 50.")]
    public int MaxCapacity { get; set; }

    public ICollection<GroupMembership> Memberships { get; set; } = new List<GroupMembership>();

    [NotMapped]
    public abstract string GroupKind { get; }

    [NotMapped]
    public abstract string Tag { get; }

    [NotMapped]
    public abstract string ScheduleSummary { get; }

    [NotMapped]
    public abstract string LocationSummary { get; }

    /// <summary>Unit label used in capacity text, e.g. "players" or "members".</summary>
    [NotMapped]
    public abstract string CapacityUnit { get; }

    /// <summary>Human-readable need for an empty roster slot (zero-based).</summary>
    public abstract string GetOpenSlotLabel(int openSlotIndex);

    public bool IsFull(int acceptedCount) => acceptedCount >= MaxCapacity;

    public bool CanAccept(int acceptedCount) => !IsFull(acceptedCount);

    public int RemainingCapacity(int acceptedCount) => Math.Max(0, MaxCapacity - acceptedCount);

    [NotMapped]
    public string MatchKey => $"group:{Id}";

    [NotMapped]
    public string MatchDisplayName => Name;
}
