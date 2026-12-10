using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace RoughCut.Web.Transcription;

// FRD §5.1: the transcript records the exact model artifact and its checksum. The checksum is always taken from the
// model file itself; the configured LocalTools:WhisperModelSha256 is only what the owner expects it to be.
public static class WhisperModel
{
    sealed record Stamp(long Length, DateTime LastWriteUtc, string Sha256);

    // Request-time checksums by full path. A model is hundreds of megabytes, so a file with the same size and time
    // is not read again; the worker still hashes the bytes it actually runs (HoldAsync).
    static readonly ConcurrentDictionary<string, Stamp> Known = new(StringComparer.OrdinalIgnoreCase);

    // Null when no model file is configured or it is missing.
    public static async Task<string?> ChecksumAsync(string? path, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (Known.TryGetValue(full, out var known) && known.Length == info.Length && known.LastWriteUtc == info.LastWriteTimeUtc)
            return known.Sha256;
        await using var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        var sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellation));
        Known[full] = new Stamp(info.Length, info.LastWriteTimeUtc, sha);
        return sha;
    }

    // Opens the model for the run and hashes exactly those bytes. While the returned stream is open, other programs
    // may read the file but not change, replace or delete it (enforced on Windows), so the checksum is the model the
    // tool loads. The caller disposes the stream once the tool has exited.
    public static async Task<(FileStream Held, string Sha256)> HoldAsync(string path, CancellationToken cancellation)
    {
        var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        try
        {
            var sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(held, cancellation));
            return (held, sha);
        }
        catch
        {
            await held.DisposeAsync();
            throw;
        }
    }

    // The configured checksum, if any, must name this exact file.
    public static bool Expected(string? configured, string actual) =>
        string.IsNullOrWhiteSpace(configured) || string.Equals(configured.Trim(), actual, StringComparison.OrdinalIgnoreCase);
}
