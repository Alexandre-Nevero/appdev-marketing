using System.Text;

namespace RoughCut.Web.Jobs;

// Collects a tool's output for a job without ever keeping more than MaxBytes (FRD Q:jobs: 1 MiB).
// Once the cap is reached, later lines are dropped and a single marker says so.
public sealed class CappedLog(int maxBytes = 1_048_576)
{
    readonly StringBuilder text = new();
    int bytes;

    public int MaxBytes => maxBytes;
    public bool Truncated { get; private set; }

    public void Append(string line)
    {
        if (Truncated) return;
        var size = Encoding.UTF8.GetByteCount(line) + 1;   // + newline
        if (bytes + size > maxBytes)
        {
            Truncated = true;
            text.Append($"[log truncated at {maxBytes} bytes]\n");
            return;
        }
        bytes += size;
        text.Append(line).Append('\n');
    }

    public override string ToString() => text.ToString();
}
