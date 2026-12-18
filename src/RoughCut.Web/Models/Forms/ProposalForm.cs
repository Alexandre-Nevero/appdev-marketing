using System.ComponentModel.DataAnnotations;
using RoughCut.Web.Analysis;

namespace RoughCut.Web.Models.Forms;

// F-003 one-click proposal confirmation, bound by POST /Projects/{id}/Source/Proposals. The key names the proposal's
// takes ("start-end|start-end", RetakeProposer.Ranges). SectionService.ConfirmProposalAsync works the proposal out
// again from the transcript revision the page showed and refuses a stale page (ERR-005).
public sealed class ProposalForm : IValidatableObject
{
    [Required]
    public int? TranscriptRevision { get; set; }

    [Required]
    public string? Key { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (RetakeProposer.Ranges(Key) is null)
            yield return new ValidationResult("The proposal key names no takes.", [nameof(Key)]);
    }

    // Where Review Source opens after the confirmation: the first take of the new section. A method, not a property:
    // MVC validation reads every property, including before the key is known to parse.
    public long FirstStartMs() => RetakeProposer.Ranges(Key)![0].StartMs;
}
