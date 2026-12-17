using System.ComponentModel.DataAnnotations;

namespace UniConnect.Core.Entities;

/// <summary>A small study circle focused on one subject at one level.</summary>
public class StudyGroup : Group
{
    public int SubjectId { get; set; }
    public StudySubject? Subject { get; set; }

    [Required, StringLength(30)]
    public string Level { get; set; } = string.Empty;

    public override string GroupKind => "Study group";

    public override string Tag => Subject?.Name ?? "Study";

    public override string ScheduleSummary => "Flexible — arranged with the group";

    public override string LocationSummary => "Campus library or online";

    public override string CapacityUnit => "members";

    public override string GetOpenSlotLabel(int openSlotIndex) => "Needs a study buddy";
}
