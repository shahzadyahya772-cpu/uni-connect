using UniConnect.Core.Enums;

namespace UniConnect.Core.Entities;

/// <summary>
/// Explicit join entity between Student and Skill. Direction lets one student both
/// offer and want the same skill without losing either fact.
/// </summary>
public class StudentSkill
{
    public int Id { get; set; }

    public string StudentId { get; set; } = string.Empty;
    public Student? Student { get; set; }

    public int SkillId { get; set; }
    public Skill? Skill { get; set; }

    public SkillDirection Direction { get; set; }
}
