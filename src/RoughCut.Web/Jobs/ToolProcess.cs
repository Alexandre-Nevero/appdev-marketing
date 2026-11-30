using System.Diagnostics;
using RoughCut.Web.Media;

namespace RoughCut.Web.Jobs;

// Runs a local tool for a job (FRD §5.3): trusted path, arguments one by one, no shell, both outputs
// read as they arrive into a capped log, and on cancel the whole process tree is stopped and its exit observed.
public static class ToolProcess
{
    public static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(5);   // Q:jobs: process-tree cancel within 5 s

    public static async Task<int> RunAsync(string path, IReadOnlyList<string> arguments, CappedLog log,
        CancellationToken cancellation, Action<int>? started = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new ToolUnavailableException("A configured tool is missing.");

        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = start };
        process.OutputDataReceived += (_, line) => Keep(log, line.Data);
        process.ErrorDataReceived += (_, line) => Keep(log, line.Data);
        if (!process.Start()) throw new ToolUnavailableException("A configured tool could not be started.");

        process.StandardInput.Close();   // tools never wait for keyboard input
        started?.Invoke(process.Id);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            using var grace = new CancellationTokenSource(ExitGrace);
            try
            {
                await process.WaitForExitAsync(grace.Token);   // observe the exit, never just assume it
            }
            catch (OperationCanceledException)
            {
                throw new InvalidOperationException("The tool did not stop after it was cancelled.");
            }
            throw;
        }

        process.WaitForExit();   // lets the last output lines reach the log
        return process.ExitCode;
    }

    static void Keep(CappedLog log, string? line)
    {
        if (line is null) return;
        lock (log) log.Append(line);   // output and error lines arrive on different threads
    }
}
