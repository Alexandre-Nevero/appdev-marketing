using Microsoft.Extensions.Configuration;

namespace RoughCut.Web.Hosting;

// Owner:SeedUsername / Owner:SeedPassword seed the single owner on first start when
// Storage:AutoMigrate is on. The password is never logged.
public sealed class OwnerSeedOptions
{
    public const string Section = "Owner";

    public string? SeedUsername { get; set; }
    public string? SeedPassword { get; set; }

    public static OwnerSeedOptions Bind(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);
        return new OwnerSeedOptions
        {
            SeedUsername = section["SeedUsername"],
            SeedPassword = section["SeedPassword"],
        };
    }
}
