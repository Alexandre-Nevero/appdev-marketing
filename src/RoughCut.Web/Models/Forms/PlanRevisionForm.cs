using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// F-004 "Keep the rest", bound by POST /Projects/{id}/Plan/KeepPending: keeps every pending suggestion of the plan
// revision the page showed. Any revision number is well formed; PlanService refuses a stale one (ERR-005).
public sealed class PlanRevisionForm
{
    [Required]
    public int? ExpectedRevision { get; set; }
}
