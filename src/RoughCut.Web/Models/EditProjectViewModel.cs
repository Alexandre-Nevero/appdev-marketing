using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using RoughCut.Web.Media;

namespace RoughCut.Web.Models;

// F-001 rename form, bound by POST /Projects/{id}/Edit. The title follows the import form's rules and messages
// (ImportService), so a project can never be renamed to a title it could not have been imported with.
public class EditProjectViewModel
{
    // Set from the route by the controller, never bound from the posted form.
    [BindNever]
    public Guid Id { get; set; }

    // The saved title, shown above the form. Read from the database, never from the request.
    [BindNever]
    public string? CurrentTitle { get; set; }

    [Display(Name = "Video title")]
    [Required(ErrorMessage = ImportService.TitleRequired)]
    [StringLength(ImportService.TitleMaxLength, ErrorMessage = ImportService.TitleTooLong)]
    public string? Title { get; set; }
}
