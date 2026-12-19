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

    // F-008 lifecycle. Only an Active project can be opened, edited, processed or downloaded.
    public ProjectLifecycle Lifecycle { get; set; } = ProjectLifecycle.Active;
    public DateTime? DeletionRequestedAtUtc { get; set; }
    public DateTime? DeletedAtUtc { get; set; }

    // Concurrency revision, raised by ApplicationDbContext on every saved change (a plain number, readable in SSMS).
    public long Revision { get; set; }
}

// F-008 states. Deleting and CleanupFailed already deny all access. Deleted is reported when the cleanup finished: by then
// every managed file and every row of the project, the project row included, is gone.
public enum ProjectLifecycle { Active, Deleting, Deleted, CleanupFailed }
