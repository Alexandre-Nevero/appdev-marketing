using Microsoft.Extensions.Configuration;

namespace RoughCut.Web.Hosting;

// Network:LoopbackOnly opts a cloud host out of the owner-local loopback gate.
// KnownProxies / KnownNetworks optionally pin ForwardedHeaders trust to known proxies;
// both accept indexed config ("Network:KnownProxies:0") or a single comma-separated value.
public sealed class NetworkOptions
{
    public const string Section = "Network";

    public bool LoopbackOnly { get; set; } = true;
    public string[] KnownProxies { get; set; } = [];
    public string[] KnownNetworks { get; set; } = [];
    public int ForwardLimit { get; set; } = 1;

    public static NetworkOptions Bind(IConfiguration configuration)
    {
        var section = configuration.GetSection(Section);
        return new NetworkOptions
        {
            LoopbackOnly = section.GetValue<bool?>("LoopbackOnly") ?? true,
            ForwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1,
            KnownProxies = ReadList(section.GetSection("KnownProxies")),
            KnownNetworks = ReadList(section.GetSection("KnownNetworks")),
        };
    }

    static string[] ReadList(IConfigurationSection section)
    {
        var children = section.GetChildren()
            .OrderBy(child => int.TryParse(child.Key, out var index) ? index : int.MaxValue)
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .SelectMany(value => Split(value!))
            .ToArray();
        return children.Length > 0 ? children : Split(section.Value);
    }

    static string[] Split(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
