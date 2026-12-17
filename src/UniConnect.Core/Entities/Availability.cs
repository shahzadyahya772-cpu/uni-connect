using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using UniConnect.Core.Enums;

namespace UniConnect.Core.Entities;

/// <summary>A single free day/time slot in a student's weekly timetable.</summary>
public class Availability
{
    public int Id { get; set; }

    public string StudentId { get; set; } = string.Empty;
    public Student? Student { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeSlot TimeSlot { get; set; }

    [NotMapped]
    public string Label => $"{DayOfWeek} {TimeSlot}";
}
