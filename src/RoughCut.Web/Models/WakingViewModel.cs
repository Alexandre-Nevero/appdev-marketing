namespace RoughCut.Web.Models;

// The page shown while a paused cloud database wakes up, or when it cannot be reached (Hosting/DatabaseGate).
public sealed class WakingViewModel
{
    public bool Unavailable { get; init; }

    // Seconds before the page reloads itself; null for a form post, which a reload cannot repeat.
    public int? ReloadSeconds { get; init; }

    // Where "Try again" goes: this page for a GET, otherwise the same-site page the visitor came from.
    public string RetryHref { get; init; } = "/";
}
