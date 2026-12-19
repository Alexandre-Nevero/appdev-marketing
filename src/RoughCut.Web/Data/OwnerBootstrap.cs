using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace RoughCut.Web.Data;

// Creates the single local owner account (FRD §5.3: local account bootstrap, no open registration).
public sealed class OwnerBootstrap(UserManager<IdentityUser> users, ApplicationDbContext db)
{
    public sealed record Result(bool Succeeded, IReadOnlyList<string> Errors);

    public async Task<Result> CreateAsync(string userName, string password)
    {
        userName = userName.Trim();
        if (userName.Length == 0)
            return Failed("Enter an owner name.");
        // One write transaction (one writer at a time, WriteLock) from the check to the save: two bootstraps at once (a
        // command and a cloud seed) cannot both see no owner. UserManager saves through this same context.
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await users.Users.AnyAsync())
            return Failed("An owner account already exists. This app has exactly one owner.");

        var owner = new IdentityUser { UserName = userName };
        var created = await users.CreateAsync(owner, password);   // Identity checks the password rules
        if (!created.Succeeded) return new Result(false, [.. created.Errors.Select(e => e.Description)]);
        await transaction.CommitAsync();
        return new Result(true, []);
    }

    static Result Failed(string error) => new(false, [error]);
}
