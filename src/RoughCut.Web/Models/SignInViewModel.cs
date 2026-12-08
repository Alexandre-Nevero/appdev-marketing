namespace RoughCut.Web.Models;

// Backend contract for the sign-in page (FRD §5.3). Form fields: UserName, Password, ReturnUrl,
// plus the antiforgery token, posted to /Account/SignIn. The password is never sent back to the page.
public sealed class SignInViewModel
{
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string? ReturnUrl { get; set; }
}
