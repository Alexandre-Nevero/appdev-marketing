using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// F-004 manual cut, bound by POST /Projects/{id}/Plan/Remove and /Plan/Restore: the source range [StartMs, EndMs).
// Source times are never negative; PlanService checks again that the range is positive and inside the recording.
public sealed class PlanRangeForm
{
    [Required]
    public int? ExpectedRevision { get; set; }

    [Display(Name = "From (source ms)")]
    [Required]
    [Range(0, long.MaxValue)]
    public long? StartMs { get; set; }

    [Display(Name = "To (source ms)")]
    [Required]
    [Range(0, long.MaxValue)]
    public long? EndMs { get; set; }

    // Where to land afterwards (the editor or the final-cut page); followed only when it is a local address.
    public string? ReturnUrl { get; set; }
}
