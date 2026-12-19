using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;


namespace RoughCut.Web.Data;

// The app's Microsoft SQL Server database (FRD §5.1, §6.3, ADR-0003).
public sealed class ApplicationDbContext : IdentityDbContext<IdentityUser>
{
    // Every save runs in a transaction, even a one-command save EF Core would otherwise send bare, so every write
    // takes the app's write lock first (WriteLock): writes run one at a time.
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) =>
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<AppEvent> Events => Set<AppEvent>();
    public DbSet<JobRecord> Jobs => Set<JobRecord>();
    public DbSet<TranscriptRevision> TranscriptRevisions => Set<TranscriptRevision>();
    public DbSet<PlanRevision> PlanRevisions => Set<PlanRevision>();
    public DbSet<Approval> Approvals => Set<Approval>();
    public DbSet<ExportRecord> Exports => Set<ExportRecord>();
    public DbSet<TakeSection> Sections => Set<TakeSection>();
    public DbSet<AnalysisRun> AnalysisRuns => Set<AnalysisRun>();
    public DbSet<Candidate> Candidates => Set<Candidate>();


    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);   // Identity's own tables and keys; must come first

        model.Entity<Project>(project =>
        {
            // Every project belongs to a real account. Removing an account never silently deletes projects.
            project.HasOne<IdentityUser>().WithMany().HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Restrict);
            project.Property(p => p.State).HasConversion<string>();   // readable in the database: "Ready", not 2
            project.Property(p => p.Lifecycle).HasConversion<string>();
            project.Property(p => p.Revision).IsConcurrencyToken();   // UPDATE ... WHERE Revision = <the one we loaded>
            project.HasIndex(p => p.OwnerId);
        });


        model.Entity<AppEvent>(e => e.Property(x => x.Kind).HasConversion<string>());

        model.Entity<JobRecord>(job =>
        {
            job.Property(j => j.Type).HasConversion<string>().HasMaxLength(32);   // indexed: bounded, not nvarchar(max)
            job.Property(j => j.State).HasConversion<string>().HasMaxLength(32);
            job.Property(j => j.RequestKey).HasMaxLength(200);
            job.Property(j => j.Revision).IsConcurrencyToken();
            job.HasOne<Project>().WithMany().HasForeignKey(j => j.ProjectId).OnDelete(DeleteBehavior.Restrict);
            // FRD §4: at most one active job per exact input; a duplicate submit gets the existing one.
            job.HasIndex(j => new { j.ProjectId, j.Type, j.RequestKey }).IsUnique()
                .HasFilter("[State] IN ('Queued', 'Running', 'CancelRequested')");
            job.HasIndex(j => new { j.State, j.CreatedAtUtc });
        });

        model.Entity<TranscriptRevision>(revision =>
        {
            revision.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
            revision.HasIndex(r => new { r.ProjectId, r.Number }).IsUnique();   // two saves of "revision 3" cannot both win
            revision.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RevisionId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<TranscriptLine>().HasIndex(l => new { l.RevisionId, l.Index }).IsUnique();

        model.Entity<PlanRevision>(revision =>
        {
            revision.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
            revision.HasIndex(r => new { r.ProjectId, r.Number }).IsUnique();   // two edits from one revision cannot both win
            revision.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16).HasDefaultValue(PlanEditKind.Edit);
            revision.HasMany(r => r.Removed).WithOne().HasForeignKey(c => c.RevisionId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<PlanCut>().HasIndex(c => new { c.RevisionId, c.Index }).IsUnique();
        model.Entity<PlanRevision>().HasMany(r => r.Decisions).WithOne().HasForeignKey(d => d.RevisionId)
            .OnDelete(DeleteBehavior.Cascade);
        model.Entity<PlanDecision>(decision =>
        {
            decision.Property(d => d.Choice).HasConversion<string>();
            decision.HasIndex(d => new { d.RevisionId, d.CandidateId }).IsUnique();   // one decision per candidate
        });

        model.Entity<TakeSection>(section =>
        {
            section.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
            section.HasMany(s => s.Takes).WithOne().HasForeignKey(t => t.SectionId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<AnalysisRun>(run =>
        {
            run.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
            run.HasIndex(r => new { r.ProjectId, r.Number }).IsUnique();
            run.HasMany(r => r.Candidates).WithOne().HasForeignKey(c => c.RunId).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<Candidate>(candidate =>
        {
            candidate.Property(c => c.Kind).HasConversion<string>();
            candidate.HasIndex(c => new { c.ProjectId, c.Superseded });
        });

        model.Entity<Approval>(approval =>
        {
            approval.HasOne<Project>().WithMany().HasForeignKey(a => a.ProjectId).OnDelete(DeleteBehavior.Restrict);
            approval.HasIndex(a => a.ProjectId);
        });

        model.Entity<ExportRecord>(export =>
        {
            export.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Restrict);
            export.HasOne<Approval>().WithMany().HasForeignKey(e => e.ApprovalId).OnDelete(DeleteBehavior.Restrict);
            export.HasIndex(e => e.JobId).IsUnique();   // one visible artifact per job (FRD §4)
            export.HasIndex(e => e.ProjectId);
        });

        model.Entity<Source>(source =>
        {
            // One original per project; deleting a project is the deliberate cleanup in F-008.
            source.HasOne<Project>().WithOne().HasForeignKey<Source>(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });

    }


    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RaiseRevisions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RaiseRevisions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // F-008: a write that belongs to a project commits only while the project is still Active. Deletion blocks
    // access in its own write first and writes run one at a time (WriteLock), so either this save commits
    // before deletion starts (and the purge removes it) or it sees the project is no longer Active and saves
    // nothing. Joins the caller's transaction when there is one.
    public async Task<bool> SaveIfActiveAsync(Guid projectId, CancellationToken cancellation = default)
    {
        await using var transaction = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(cancellation) : null;
        if (!await Projects.AnyAsync(p => p.Id == projectId && p.Lifecycle == ProjectLifecycle.Active, cancellation))
        {
            ChangeTracker.Clear();
            return false;
        }
        await SaveChangesAsync(cancellation);
        if (transaction is not null) await transaction.CommitAsync(cancellation);
        return true;
    }

    // A bulk ExecuteUpdate/ExecuteDelete runs without a transaction unless it is given one; this gives it one when
    // the caller has none, so it too waits for the write lock (WriteGuard refuses a write without one).
    public async Task<int> WriteAsync(Func<Task<int>> write, CancellationToken cancellation = default)
    {
        if (Database.CurrentTransaction is not null) return await write();
        await using var transaction = await Database.BeginTransactionAsync(cancellation);
        var written = await write();
        await transaction.CommitAsync(cancellation);
        return written;
    }

    // FRD §4 "Compare expected revision in one transaction": an edit made from an older copy then fails
    // with DbUpdateConcurrencyException instead of silently overwriting the newer one.
    void RaiseRevisions()
    {
        foreach (var entry in ChangeTracker.Entries<Project>().Where(e => e.State == EntityState.Modified))
            entry.Entity.Revision++;
        foreach (var entry in ChangeTracker.Entries<JobRecord>().Where(e => e.State == EntityState.Modified))
            entry.Entity.Revision++;
    }
}
