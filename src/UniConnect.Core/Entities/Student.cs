using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using UniConnect.Core.Interfaces;

namespace UniConnect.Core.Entities;

/// <summary>
/// The application user. Extending IdentityUser keeps authentication concerns in
/// ASP.NET Core Identity while adding the academic profile and collaboration graph.
/// </summary>
public class Student : IdentityUser, IMatchable
{
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Registration number is required.")]
    [StringLength(30, ErrorMessage = "Registration number cannot exceed 30 characters.")]
    public string RegistrationNo { get; set; } = string.Empty;

    [Range(1, 8, ErrorMessage = "Semester must be between 1 and 8.")]
    public int Semester { get; set; }

    [StringLength(600, ErrorMessage = "Bio cannot exceed 600 characters.")]
    public string? Bio { get; set; }

    [StringLength(500)]
    [Url(ErrorMessage = "Profile photo URL must be a valid URL.")]
    public string? ProfilePhotoUrl { get; set; }

    public ICollection<Interest> Interests { get; set; } = new List<Interest>();
    public ICollection<StudentSkill> StudentSkills { get; set; } = new List<StudentSkill>();
    public ICollection<StudySubject> StudySubjects { get; set; } = new List<StudySubject>();
    public ICollection<Availability> Availabilities { get; set; } = new List<Availability>();
    public ICollection<GroupMembership> GroupMemberships { get; set; } = new List<GroupMembership>();
    public ICollection<ConnectionRequest> SentConnectionRequests { get; set; } = new List<ConnectionRequest>();
    public ICollection<ConnectionRequest> ReceivedConnectionRequests { get; set; } = new List<ConnectionRequest>();
    public ICollection<Group> CreatedGroups { get; set; } = new List<Group>();

    [NotMapped]
    public string FirstName
    {
        get
        {
            var trimmed = FullName?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return "Student";
            }

            return trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        }
    }

    [NotMapped]
    public string Initials
    {
        get
        {
            var words = (FullName ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (words.Length == 0)
            {
                return "?";
            }

            var initials = string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
            return initials.Length == 0 ? "?" : initials;
        }
    }

    [NotMapped]
    public string MatchKey => Id ?? string.Empty;

    [NotMapped]
    public string MatchDisplayName => string.IsNullOrWhiteSpace(FullName) ? "Student" : FullName;
}
