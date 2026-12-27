using System.ComponentModel.DataAnnotations;

namespace UniConnect.Web.ViewModels.Account;

public class RegisterViewModel
{
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 100 characters.")]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Registration number is required.")]
    [StringLength(30, ErrorMessage = "Registration number cannot exceed 30 characters.")]
    [RegularExpression(@"^[A-Za-z0-9][A-Za-z0-9\-/()]*$", ErrorMessage = "Use letters, digits, hyphens, slashes or brackets only (e.g. 2026(S)-SE-01).")]
    [Display(Name = "Registration number")]
    public string RegistrationNo { get; set; } = string.Empty;

    [Range(1, 8, ErrorMessage = "Semester must be between 1 and 8.")]
    public int Semester { get; set; } = 1;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [Display(Name = "University email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters long.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please accept the community guidelines to continue.")]
    [Display(Name = "I agree to be respectful and share only accurate profile information.")]
    public bool AcceptGuidelines { get; set; }
}
