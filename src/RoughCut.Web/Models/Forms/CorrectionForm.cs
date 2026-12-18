using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// F-002 transcript correction, bound by POST /Projects/{id}/Source/Transcript/Correct (FRD F-002 "Segment text
// correction"). Numbers are nullable so a missing or unreadable one is refused, never read as 0 (ERR-001).
// TranscriptService.CorrectAsync still checks the rest: a stale revision is ERR-005, an unknown line is ERR-001.
public sealed class CorrectionForm
{
    [Required]
    public int? ExpectedRevision { get; set; }

    [Required]
    public int? LineIndex { get; set; }

    // Blank words are refused, as TranscriptService.CorrectAsync refuses them.
    [Display(Name = "Corrected words")]
    [Required]
    public string? Text { get; set; }
}
