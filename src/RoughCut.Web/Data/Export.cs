namespace RoughCut.Web.Data;

// FRD §6.3 "Artifact": one published, validated render of one approved snapshot. A row exists only after
// the render passed its checks and its files were moved into place, in the job's success save.
public sealed class ExportRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public Guid JobId { get; set; }
    public Guid ApprovalId { get; set; }
    public int PlanRevision { get; set; }
    public required string Digest { get; set; }
    public long OutputMs { get; set; }
    public int? Height { get; set; }              // output frame height when scaled down; null: the source size
    public required string Folder { get; set; }   // generated private folder holding the video and the package
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
