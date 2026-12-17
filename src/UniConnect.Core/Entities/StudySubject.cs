using System.ComponentModel.DataAnnotations;

namespace UniConnect.Core.Entities;

/// <summary>
/// A subject + level pair, e.g. Object-Oriented Programming (Intermediate). It is a
/// shared catalogue that students select and StudyGroups reference.
/// </summary>
public class StudySubject
{
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string Level { get; set; } = string.Empty;

    public ICollection<Student> Students { get; set; } = new List<Student>();
    public ICollection<StudyGroup> StudyGroups { get; set; } = new List<StudyGroup>();
}
