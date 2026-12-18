using System.ComponentModel.DataAnnotations;
using RoughCut.Web.Data;

namespace RoughCut.Web.Models.Forms;

// F-004 keep or remove one suggestion, bound by POST /Projects/{id}/Plan/Decide. PlanService.DecideAsync checks that
// the choice fits the suggestion and that a flagged removal is acknowledged (ERR-008).
public sealed class DecisionForm
{
    [Required]
    public int? ExpectedRevision { get; set; }

    [Required]
    public Guid? CandidateId { get; set; }

    [Required]
    [EnumDataType(typeof(DecisionChoice))]
    public DecisionChoice? Choice { get; set; }

    public bool AcknowledgeFlags { get; set; }

    // Where to land afterwards; the controller follows it only when it is a local address.
    public string? ReturnUrl { get; set; }
}
