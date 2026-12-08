using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// FRD §5.3: local cookie sign-in for the single owner. There is deliberately no registration action;
// the owner account is created once with `create-owner`.
[AllowAnonymous]
public sealed class AccountController(SignInManager<IdentityUser> signIn) : Controller
{
    [HttpGet("/Account/SignIn")]
    public IActionResult SignIn(string? returnUrl) => View(new SignInViewModel { ReturnUrl = returnUrl });

    [HttpPost("/Account/SignIn")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignIn(SignInViewModel model)
    {
        if (!string.IsNullOrWhiteSpace(model.UserName) && !string.IsNullOrEmpty(model.Password))
        {
            var result = await signIn.PasswordSignInAsync(model.UserName.Trim(), model.Password,
                isPersistent: false, lockoutOnFailure: true);
            if (result.Succeeded)
                return LocalRedirect(Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl! : "/Projects");
            if (result.IsLockedOut)
                return Refuse(model, "Too many attempts. Try again in a few minutes.");
        }
        // Same message for a wrong password and an unknown user name, so the page never reveals which accounts exist.
        return Refuse(model, "Username or password is incorrect.");
    }

    [HttpPost("/Account/SignOut")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Leave()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/Account/SignIn");
    }

    ViewResult Refuse(SignInViewModel model, string message)
    {
        model.Password = null;
        ModelState.Remove(nameof(SignInViewModel.Password));
        ModelState.AddModelError("", message);
        return View(model);
    }
}
