using System.ComponentModel.DataAnnotations;

namespace UniConnect.Core.Entities;

/// <summary>A teachable or learnable skill used by the skill-exchange matcher.</summary>
public class Skill
{
    public int Id { get; set; }

    [Required, StringLength(80)]
    public string Name { get; set; } = string.Empty;

    public ICollection<StudentSkill> StudentSkills { get; set; } = new List<StudentSkill>();
}
