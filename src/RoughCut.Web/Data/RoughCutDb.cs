using Microsoft.EntityFrameworkCore;

namespace RoughCut.Web.Data;

// The app's SQLite database (FRD §5.1, §6.3).
public sealed class RoughCutDb(DbContextOptions<RoughCutDb> options) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Project>(project =>
        {
            project.Property(p => p.State).HasConversion<string>();   // readable in the database: "Ready", not 2
            project.Property(p => p.Revision).IsConcurrencyToken();   // UPDATE ... WHERE Revision = <the one we loaded>
            project.HasIndex(p => p.OwnerId);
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

    // FRD §4 "Compare expected revision in one transaction": an edit made from an older copy then fails
    // with DbUpdateConcurrencyException instead of silently overwriting the newer one.
    void RaiseRevisions()
    {
        foreach (var entry in ChangeTracker.Entries<Project>().Where(e => e.State == EntityState.Modified))
            entry.Entity.Revision++;
    }
}
