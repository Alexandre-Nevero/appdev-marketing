using System.ComponentModel.DataAnnotations;

namespace RoughCut.Web.Models.Forms;

// F-008 delete, bound by POST /Projects/{id}/Delete: the ticked "I understand" box, or the hidden field of "Retry
// cleanup". Anything but true is refused before ProjectDeletion is asked to do anything.
public sealed class DeleteProjectForm
{
    public const string ConfirmRequired = "Confirm that you want to delete this project.";

    [Range(typeof(bool), "true", "true", ErrorMessage = ConfirmRequired)]
    public bool Confirm { get; set; }
}
