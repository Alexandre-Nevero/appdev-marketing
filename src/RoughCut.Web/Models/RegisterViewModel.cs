using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models;

// The create-account form, posted to /Account/Register. Each field is checked here first (Data Annotations);
// ASP.NET Identity then applies its own password rules and refuses a username that is already taken.
public sealed class RegisterViewModel
{
    public const int UserNameMinLength = 3;
    public const int UserNameMaxLength = 64;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;

    [Required(ErrorMessage = "Enter a username.")]
    [StringLength(UserNameMaxLength, MinimumLength = UserNameMinLength, ErrorMessage = "Use 3 to 64 characters for the username.")]
    [RegularExpression(@"^[A-Za-z0-9._@+-]+$", ErrorMessage = "Use only letters, digits and . _ @ + - in the username.")]
    [Display(Name = "Username")]
    public string? UserName { get; set; }

    [Required(ErrorMessage = "Enter a password.")]
    [StringLength(PasswordMaxLength, MinimumLength = PasswordMinLength, ErrorMessage = "Use at least 8 characters for the password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string? Password { get; set; }

    [Required(ErrorMessage = "Type the password again.")]
    [Compare(nameof(Password), ErrorMessage = "The two passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string? ConfirmPassword { get; set; }
}
