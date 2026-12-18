using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// F-006 "Make my video", bound by POST /Projects/{id}/Export/Render. ExportService.RequestAsync renders only when this
// is still the current approval (ERR-005).
public sealed class RenderForm
{
    [Required]
    public Guid? ApprovalId { get; set; }
}
