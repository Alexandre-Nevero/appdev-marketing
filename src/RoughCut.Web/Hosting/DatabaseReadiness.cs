using Microsoft.Extensions.Logging;

namespace RoughCut.Web.Hosting;

public enum DatabaseState { Asleep, Waking, Ready, Unavailable }

// Whether the database can be used yet. It is prepared in the background the first time something needs it
// (CutlistHostingExtensions: woken, migrated and the owner seeded in cloud mode; brought up to date locally). A free
// serverless cloud database pauses when idle and spends a monthly allowance while awake, so public pages never wait
// for it, and a visitor who only looks at them never wakes it. Without a preparation step it is ready from the start.
public sealed class DatabaseReadiness
{
    // After a failed attempt, the next one starts no sooner than this, so a broken or used-up database is not
    // hammered by every page view.
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);

    readonly Func<CancellationToken, Task>? prepare;
    readonly ILogger logger;
    readonly CancellationToken stopping;
    readonly TimeProvider time;
    readonly Lock sync = new();
    Task? attempt;
    DateTimeOffset failedAt;
    volatile DatabaseState state;

    // prepare: wakes, migrates and seeds; null when there is nothing to do before the database is used.
    public DatabaseReadiness(Func<CancellationToken, Task>? prepare, ILogger<DatabaseReadiness> logger,
        CancellationToken stopping = default, TimeProvider? time = null)
    {
        this.prepare = prepare;
        this.logger = logger;
        this.stopping = stopping;
        this.time = time ?? TimeProvider.System;
        state = prepare is null ? DatabaseState.Ready : DatabaseState.Asleep;
    }

    public DatabaseState State => state;
    public bool IsReady => state == DatabaseState.Ready;

    // Starts preparing the database unless that is done, under way, or failed less than RetryAfterFailure ago.
    // The returned task never faults: it completes when this attempt ends, ready or not.
    public Task WakeAsync()
    {
        if (state == DatabaseState.Ready) return Task.CompletedTask;
        lock (sync)
        {
            if (state == DatabaseState.Ready) return Task.CompletedTask;
            if (attempt is { IsCompleted: false }) return attempt;
            if (state == DatabaseState.Unavailable && time.GetUtcNow() - failedAt < RetryAfterFailure)
                return Task.CompletedTask;
            state = DatabaseState.Waking;
            attempt = Task.Run(PrepareAsync);
            return attempt;
        }
    }

    // Wakes the database if needed and waits at most `wait` for it. True when it is ready.
    public async Task<bool> WaitReadyAsync(TimeSpan wait, CancellationToken cancellation)
    {
        var current = WakeAsync();
        if (!current.IsCompleted)
        {
            try { await current.WaitAsync(wait, time, cancellation); }
            catch (TimeoutException) { }
        }
        return IsReady;
    }

    // For background work that cannot run without the database: waits however long it takes.
    public async Task EnsureReadyAsync(CancellationToken cancellation)
    {
        while (!IsReady)
        {
            await WakeAsync().WaitAsync(cancellation);
            if (!IsReady) await Task.Delay(RetryAfterFailure, time, cancellation);
        }
    }

    async Task PrepareAsync()
    {
        try
        {
            await prepare!(stopping);
            state = DatabaseState.Ready;
        }
        catch (Exception error)
        {
            failedAt = time.GetUtcNow();
            state = DatabaseState.Unavailable;
            if (!stopping.IsCancellationRequested)
                logger.LogError("The database could not be prepared ({ErrorType}). Pages that need it say so; the next attempt starts on a visit after {RetryMinutes} minute(s).",
                    error.GetType().Name, RetryAfterFailure.TotalMinutes);
        }
    }
}
