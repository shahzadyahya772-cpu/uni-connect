using System.ComponentModel.DataAnnotations;

namespace UniConnect.Core.Entities;

/// <summary>An interest such as Cricket (Sport) or Photography (Hobby).</summary>
public class Interest
{
    public int Id { get; set; }

    [Required, StringLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required, StringLength(50)]
    public string Category { get; set; } = string.Empty;

    public ICollection<Student> Students { get; set; } = new List<Student>();
}
