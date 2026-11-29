using System.Net.Mail;
using Microsoft.AspNetCore.Identity;

namespace RoughCut.Web.Data;

// Creates the single local owner account (FRD §5.3: local account bootstrap, no open registration).
public sealed class OwnerBootstrap(UserManager<IdentityUser> users)
{
    public sealed record Result(bool Succeeded, IReadOnlyList<string> Errors);

    public async Task<Result> CreateAsync(string email, string password)
    {
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email)
            return Failed("Enter a valid email address.");
        if (users.Users.Any())
            return Failed("An owner account already exists. This app has exactly one owner.");

        var owner = new IdentityUser { UserName = email, Email = email };
        var created = await users.CreateAsync(owner, password);   // Identity checks the password rules
        return created.Succeeded
            ? new Result(true, [])
            : new Result(false, [.. created.Errors.Select(e => e.Description)]);
    }

    static Result Failed(string error) => new(false, [error]);
}
