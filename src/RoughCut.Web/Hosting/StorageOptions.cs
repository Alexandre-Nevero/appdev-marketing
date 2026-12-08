using Microsoft.Extensions.Configuration;

namespace RoughCut.Web.Hosting;

// Storage:Root is the private storage folder (App_Data by default, never under wwwroot).
// Storage:AutoMigrate opts in to migrate-on-startup plus owner seeding (Owner:*).
public sealed class StorageOptions
{
    public const string Section = "Storage";

    public string? Root { get; set; }
    public bool AutoMigrate { get; set; }
    public long? ReserveBytes { get; set; }

    public static StorageOptions Bind(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);
        return new StorageOptions
        {
            Root = section["Root"],
            AutoMigrate = section.GetValue("AutoMigrate", false),
            ReserveBytes = section.GetValue<long?>("ReserveBytes"),
        };
    }
}
