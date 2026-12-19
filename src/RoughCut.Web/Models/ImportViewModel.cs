using System.ComponentModel.DataAnnotations;
using RoughCut.Web.Media;

namespace RoughCut.Web.Models;

// F-001 import form, bound by POST /Projects/Import. The annotations refuse a missing or malformed field (ERR-001)
// before the upload is read; ImportService still checks the same rules, then the file itself (byte cap, probe,
// tested list). Messages and the title limit come from ImportService, so both checks say the same thing.
public class ImportViewModel
{
    [Display(Name = "Video title")]
    [Required(ErrorMessage = ImportService.TitleRequired)]
    [StringLength(ImportService.TitleMaxLength, ErrorMessage = ImportService.TitleTooLong)]
    public string? Title { get; set; }

    [Display(Name = "Permission to process this recording")]
    [Range(typeof(bool), "true", "true", ErrorMessage = ImportService.ConsentRequired)]
    public bool Consent { get; set; }

    [Display(Name = "Recording")]
    [Required(ErrorMessage = ImportService.RecordingRequired)]
    public IFormFile? Recording { get; set; }
}
