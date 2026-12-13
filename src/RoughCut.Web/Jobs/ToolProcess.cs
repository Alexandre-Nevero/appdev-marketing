using System.Diagnostics;
using RoughCut.Web.Media;

namespace RoughCut.Web.Jobs;

// Runs a local tool for a job (FRD §5.3): trusted path, arguments one by one, no shell, both outputs
// read as they arrive into a capped log, and on cancel the whole process tree is stopped and its exit observed.
public static class ToolProcess
{
    public static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(5);   // Q:jobs: process-tree cancel within 5 s

    public static async Task<int> RunAsync(string path, IReadOnlyList<string> arguments, CappedLog log,
        CancellationToken cancellation, Action<int>? started = null, Action<Process>? kill = null, ToolWatch? watch = null,
        Action<string>? onOutput = null)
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
        process.OutputDataReceived += (_, line) =>
        {
            Keep(log, line.Data);
            if (line.Data is not null) onOutput?.Invoke(line.Data);
        };
        process.ErrorDataReceived += (_, line) => Keep(log, line.Data);
        if (!process.Start()) throw new ToolUnavailableException("A configured tool could not be started.");

        process.StandardInput.Close();   // tools never wait for keyboard input
        started?.Invoke(process.Id);
        return await SuperviseAsync(process, watch, async () =>
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await process.WaitForExitAsync(cancellation);
            process.WaitForExit();   // lets the last output lines reach the log
            return process.ExitCode;
        }, kill);
    }

    // The tracked life of one started tool, for every tool a job runs (FRD §5.3). The watch records this exact
    // process (ID and start time) before `work` reads any of its output. If that record cannot be made, or `work`
    // ends early (cancel, time limit, failure), the tool is killed and its exit observed. `work` returns only after
    // the tool's exit. Only an observed exit releases the record; a tool that outlives the kill and the grace period
    // throws ToolStuckException and stays recorded, which the runner turns into a quarantine.
    public static async Task<T> SuperviseAsync<T>(Process process, ToolWatch? watch, Func<Task<T>> work,
        Action<Process>? kill = null)
    {
        var startedAtUtc = process.StartTime.ToUniversalTime();   // with the ID, names this exact process later
        if (watch is not null)
        {
            try
            {
                await watch.StartedAsync(process.Id, startedAtUtc);
            }
            catch
            {
                // Never leave a tool running that no record names: stop it and see it exit, then report the failure.
                await StopAsync(process, startedAtUtc, kill);
                throw;
            }
        }

        var exited = false;
        try
        {
            var result = await work();
            exited = true;
            return result;
        }
        catch (Exception error) when (error is not ToolStuckException)
        {
            await StopAsync(process, startedAtUtc, kill);
            exited = true;
            throw;
        }
        finally
        {
            // Only an exit that was seen releases the record; a stuck tool stays recorded (quarantine).
            if (exited && watch is not null) await watch.ExitedAsync(process.Id);
        }
    }

    // Kills the tool and observes its exit, never just assumes it. Tests pass a kill that does nothing.
    static async Task StopAsync(Process process, DateTime startedAtUtc, Action<Process>? kill)
    {
        (kill ?? (p => p.Kill(entireProcessTree: true)))(process);
        using var grace = new CancellationTokenSource(ExitGrace);
        try
        {
            await process.WaitForExitAsync(grace.Token);
        }
        catch (OperationCanceledException)
        {
            throw new ToolStuckException(process.Id, startedAtUtc);   // the runner quarantines the job
        }
    }

    static void Keep(CappedLog log, string? line)
    {
        if (line is null) return;
        lock (log) log.Append(line);   // output and error lines arrive on different threads
    }
}

// A tool still alive after its kill and the grace period (FRD §5.3: verify termination, otherwise quarantine).
public sealed class ToolStuckException(int processId, DateTime startedAtUtc)
    : Exception("The tool did not stop after it was cancelled.")
{
    public int ProcessId { get; } = processId;
    public DateTime StartedAtUtc { get; } = startedAtUtc;
}

// The computer this copy of the app runs on, recorded beside every tool it starts (FRD §5.3). A process ID means
// something only on its own computer, so a tool recorded by another computer cannot be looked up here: it counts as
// alive until that computer sees it exit and clears its record. That holds in every network mode: loopback-only says
// who may connect over HTTP, not whether another computer shares this database and storage. A record without a
// computer (saved by an older version) or with another name (also an old name of this computer) is never this
// computer's: a process here with the same ID and start time cannot tell which computer started the tool. Such a
// record is held until the operator releases it (see JobRunner.RecoverAsync).
public sealed class ToolHost(string name)
{
    public string Name { get; } = name;

    public bool IsLocal(string? host) => host == Name;

    public bool IsAlive(string? host, int processId, DateTime? startedAtUtc) =>
        !IsLocal(host) || StuckProcess.IsAlive(processId, startedAtUtc);
}

public static class StuckProcess
{
    // True while that exact process (same ID and start time) still runs. A process the app may not inspect
    // counts as alive: holding a job too long is safe, releasing it under a live tool is not. Without a start time
    // (a record from an older version) a live process with that ID cannot be told apart, so it counts as alive.
    public static bool IsAlive(int processId, DateTime? startedAtUtc)
    {
        // Never a tool: an invalid record. Windows' Idle (0) and System (4) processes cannot be inspected, so without
        // this they would count as alive and hold a job forever.
        if (processId <= 0 || (OperatingSystem.IsWindows() && processId == 4)) return false;
        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.HasExited) return false;
            if (startedAtUtc is not { } started) return true;
            return Math.Abs((process.StartTime.ToUniversalTime() - started).TotalMilliseconds) < 1000;
        }
        catch (ArgumentException)
        {
            return false;   // no process with that ID
        }
        catch (InvalidOperationException)
        {
            return false;   // it exited while being looked at
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }
}
