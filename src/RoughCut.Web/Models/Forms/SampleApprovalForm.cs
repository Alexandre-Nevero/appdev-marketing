using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// "Approve this cut" on the sample plan, bound by POST /demo/plan and /preview/plan. Nothing is stored: the
// controllers refuse an unticked review box or an unreadable field here, then check the sample plan itself (every
// suggestion decided, something kept, each flagged cut listed in Acknowledged) before carrying "approved" in the URL.
public sealed class SampleApprovalForm
{
    [Range(typeof(bool), "true", "true")]
    public bool Reviewed { get; set; }

    // The numbers of the flagged suggestions whose cut the owner checked.
    public int[] Acknowledged { get; set; } = [];
}
