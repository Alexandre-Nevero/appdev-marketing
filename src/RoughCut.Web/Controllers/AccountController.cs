using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using RoughCut.Web.Hosting;
using RoughCut.Web.Models;

namespace RoughCut.Web.Controllers;

// FRD §5.3: cookie sign-in, sign-out and account creation. Each account sees only its own projects (every query filters
// by the signed-in user's ID). Creating an account is open when Cutlist runs on this computer only; a hosted copy keeps
// it closed unless Account:AllowRegistration is true, so strangers cannot fill its storage.
[AllowAnonymous]
public sealed class AccountController(
    SignInManager<IdentityUser> signIn,
    UserManager<IdentityUser> users,
    IOptions<NetworkOptions> network,
    IConfiguration configuration) : Controller
{
    public static bool RegistrationOpen(NetworkOptions network, IConfiguration configuration) =>
        network.LoopbackOnly || configuration.GetValue<bool>("Account:AllowRegistration");

    bool CanRegister => RegistrationOpen(network.Value, configuration);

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

    [HttpGet("/Account/Register")]
    [WithoutDatabase]
    public IActionResult Register() => CanRegister ? View(new RegisterViewModel()) : NotFound();

    // Post/Redirect/Get: a new account is signed in and sent to its (empty) project list; a refused form is shown
    // again with each problem next to its field.
    [HttpPost("/Account/Register")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!CanRegister) return NotFound();
        if (ModelState.IsValid)
        {
            var user = new IdentityUser { UserName = model.UserName!.Trim() };
            var result = await users.CreateAsync(user, model.Password!);
            if (result.Succeeded)
            {
                await signIn.SignInAsync(user, isPersistent: false);
                return RedirectToAction(nameof(ProjectsController.Index), "Projects");
            }
            foreach (var error in result.Errors)
                ModelState.AddModelError(error.Code.StartsWith("Password", StringComparison.Ordinal)
                    ? nameof(RegisterViewModel.Password) : nameof(RegisterViewModel.UserName), error.Description);
        }
        model.Password = model.ConfirmPassword = null;   // never sent back to the page
        return View(model);
    }

    // Signing out only clears the cookie, so it works even while the database sleeps.
    [HttpPost("/Account/SignOut")]
    [ValidateAntiForgeryToken]
    [WithoutDatabase]
    public async Task<IActionResult> Leave()
    {
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(SignIn));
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
