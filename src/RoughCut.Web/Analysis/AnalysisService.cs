using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RoughCut.Web.Data;
using RoughCut.Web.Jobs;
using RoughCut.Web.Models;

namespace RoughCut.Web.Analysis;

// The exact inputs of one analysis, carried in the job's request key so the worker analyses what was asked.
public sealed record AnalysisRequest(string SourceSha256, DetectorSettings Settings, int? TranscriptRevision, string Sections)
{
    public string Key => string.Join(':', "analyze", SourceSha256,
        Settings.ThresholdDbfs.ToString("R", CultureInfo.InvariantCulture),
        Settings.MinimumMs.ToString(CultureInfo.InvariantCulture), Settings.HandleMs.ToString(CultureInfo.InvariantCulture),
        TranscriptRevision?.ToString(CultureInfo.InvariantCulture) ?? "none", Sections);

    public static AnalysisRequest Parse(string key)
    {
        var parts = key.Split(':');
        if (parts.Length != 7 || parts[0] != "analyze") throw new FormatException("Not an analysis request key.");
        return new(parts[1],
            new DetectorSettings(double.Parse(parts[2], CultureInfo.InvariantCulture),
                long.Parse(parts[3], CultureInfo.InvariantCulture), long.Parse(parts[4], CultureInfo.InvariantCulture)),
            parts[5] == "none" ? null : int.Parse(parts[5], CultureInfo.InvariantCulture),
            parts[6]);
    }

    // A short fingerprint of the confirmed sections and takes; any change makes a different request.
    public static async Task<string> SectionsAsync(ApplicationDbContext db, Guid projectId, CancellationToken cancellation)
    {
        var sections = await db.Sections.AsNoTracking().Include(s => s.Takes)
            .Where(s => s.ProjectId == projectId).ToListAsync(cancellation);
        var text = string.Join(';', sections.SelectMany(s => s.Takes.Select(t => (s.Id, t.StartMs, t.EndMs)))
            .OrderBy(t => t.StartMs).Select(t => $"{t.Id:N}/{t.StartMs}-{t.EndMs}"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}

// F-003 for the owner: ask for suggestions with valid detector settings (Q:detector).
public sealed class AnalysisService(ApplicationDbContext db, JobQueue queue)
{
    const string CheckFields = "Check the highlighted fields or time ranges.";   // ERR-001
    const string NotYours = "Sign in or open a project you own.";                // ERR-004

    public async Task<SubmitResult> RequestAsync(string ownerId, Guid projectId, DetectorSettings settings,
        CancellationToken cancellation = default)
    {
        var sha = await (from project in db.Projects
                         join source in db.Sources on project.Id equals source.ProjectId
                         where project.Id == projectId && project.OwnerId == ownerId && project.State == SourceState.Ready
                         select source.Sha256).SingleOrDefaultAsync(cancellation);
        if (sha is null) return new(null, NotYours);
        if (settings.Problems().Count > 0) return new(null, CheckFields);   // refused, never clamped

        var transcript = await db.TranscriptRevisions.Where(r => r.ProjectId == projectId)
            .MaxAsync(r => (int?)r.Number, cancellation);
        var request = new AnalysisRequest(sha, settings, transcript, await AnalysisRequest.SectionsAsync(db, projectId, cancellation));
        // A finished analysis counts only while its run is the latest one; a later run replaced its suggestions.
        return await queue.SubmitAsync(ownerId, projectId, JobType.Analyze, request.Key, cancellation,
            stillCurrent: async done => await db.AnalysisRuns.Where(r => r.ProjectId == projectId)
                .OrderByDescending(r => r.Number).Select(r => r.JobId).FirstOrDefaultAsync(cancellation) == done.Id);
    }
}
