using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// F-005 approval, bound by POST /Projects/{id}/Plan. Digest and Reviewed carry no annotations on purpose: a stale digest
// is ERR-005 and an unticked "I reviewed" is ERR-008, both shown on the plan page by PlanService.ApproveAsync, not the
// ERR-001 refusal a malformed form gets.
public sealed class ApprovalForm
{
    [Required]
    public int? ExpectedRevision { get; set; }

    public string? Digest { get; set; }

    public bool Reviewed { get; set; }
}
