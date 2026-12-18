using System.ComponentModel.DataAnnotations;
using RoughCut.Web.Plans;

namespace RoughCut.Web.Models.Forms;

// F-003 manual section, bound by POST /Projects/{id}/Source/Sections: take n is StartMs[n] to EndMs[n]. A section
// compares at least two takes (SectionService.ConfirmAsync), which checks again that they are in bounds, in source
// order and not overlapping.
public sealed class SectionForm : IValidatableObject
{
    [Display(Name = "Take start (ms)")]
    [Required]
    [MinLength(2)]
    public long[]? StartMs { get; set; }

    [Display(Name = "Take end (ms)")]
    [Required]
    [MinLength(2)]
    public long[]? EndMs { get; set; }

    // Every take needs its own start and end: lists of different lengths are never paired up.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartMs?.Length != EndMs?.Length)
            yield return new ValidationResult("Every take needs a start and an end.", [nameof(StartMs), nameof(EndMs)]);
    }

    public IReadOnlyList<PlanRange> Takes() => [.. StartMs!.Zip(EndMs!, (start, end) => new PlanRange(start, end))];
}
