using RoughCut.Web.Models;

namespace RoughCut.Web.Data;

// FRD §6.3 "Owner/project" record. The source columns arrive with the real import (task 2.3).
public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string OwnerId { get; set; }
    public required string Title { get; set; }
    public DateTime ConsentedAtUtc { get; set; }
    public SourceState State { get; set; } = SourceState.Uploading;
    public DateTime CreatedAtUtc { get; set; }

    // Concurrency revision. SQLite cannot generate one, so RoughCutDb raises it on every saved change.
    public long Revision { get; set; }
}
