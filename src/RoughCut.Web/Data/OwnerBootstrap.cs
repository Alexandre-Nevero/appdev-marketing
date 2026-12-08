using Microsoft.AspNetCore.Identity;

namespace RoughCut.Web.Data;

// Creates the single local owner account (FRD §5.3: local account bootstrap, no open registration).
public sealed class OwnerBootstrap(UserManager<IdentityUser> users)
{
    public sealed record Result(bool Succeeded, IReadOnlyList<string> Errors);

    public async Task<Result> CreateAsync(string userName, string password)
    {
        userName = userName.Trim();
        if (userName.Length == 0)
            return Failed("Enter an owner name.");
        if (users.Users.Any())
            return Failed("An owner account already exists. This app has exactly one owner.");

        var owner = new IdentityUser { UserName = userName };
        var created = await users.CreateAsync(owner, password);   // Identity checks the password rules
        return created.Succeeded
            ? new Result(true, [])
            : new Result(false, [.. created.Errors.Select(e => e.Description)]);
    }

    static Result Failed(string error) => new(false, [error]);
}
