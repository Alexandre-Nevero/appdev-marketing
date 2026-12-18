using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using RoughCut.Web.Hosting;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// FRD §5.3: local cookie sign-in for the single owner. There is deliberately no registration action;
// the owner account is created once with `create-owner`.
[AllowAnonymous]
public sealed class AccountController(SignInManager<IdentityUser> signIn) : Controller
{
    // The form itself needs no database, so it shows at once even while a cloud database sleeps.
    [HttpGet("/Account/SignIn")]
    [WithoutDatabase]
    public IActionResult SignIn(string? returnUrl) => View(new SignInViewModel { ReturnUrl = returnUrl });

    // The sign-in page calls this when someone starts filling in the form: a paused cloud database takes about a
    // minute to wake, so starting now usually has it ready by the time they submit. It answers at once. The token stops
    // another site from waking it, which would spend the database's monthly allowance.
    [HttpPost("/Account/Wake")]
    [ValidateAntiForgeryToken]
    [WithoutDatabase]
    public IActionResult Wake([FromServices] DatabaseReadiness readiness)
    {
        _ = readiness.WakeAsync();
        return NoContent();
    }

    [HttpPost("/Account/SignIn")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignIn(SignInViewModel model)
    {
        if (ModelState.IsValid)
        {
            var result = await signIn.PasswordSignInAsync(model.UserName!.Trim(), model.Password!,
                isPersistent: false, lockoutOnFailure: true);
            if (result.Succeeded)
                return LocalRedirect(Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl! : "/Projects");
            if (result.IsLockedOut)
                return Refuse(model, "Too many attempts. Try again in a few minutes.");
        }
        // Same message for a wrong password, an unknown user name and an empty field, so the page never reveals which
        // accounts exist.
        return Refuse(model, "Username or password is incorrect.");
    }

    // Signing out only clears the cookie, so it works even while the database sleeps.
    [HttpPost("/Account/SignOut")]
    [ValidateAntiForgeryToken]
    [WithoutDatabase]
    public async Task<IActionResult> Leave()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/Account/SignIn");
    }

    ViewResult Refuse(SignInViewModel model, string message)
    {
        model.Password = null;
        // Drop the per-field errors: the page shows this one message and nothing that says which field was wrong.
        ModelState.Clear();
        ModelState.AddModelError("", message);
        return View(model);
    }
}
