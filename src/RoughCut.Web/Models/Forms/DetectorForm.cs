using System.ComponentModel.DataAnnotations;
using RoughCut.Web.Analysis;

namespace RoughCut.Web.Models.Forms;

// F-003 "Find suggestions", bound by POST /Projects/{id}/Source/Analyze. An empty field takes its default; a value
// outside FRD Q:detector is refused, never clamped (ERR-001). The limits are DetectorSettings.Problems(), which
// AnalysisService.RequestAsync checks again.
public sealed class DetectorForm
{
    // Range(double, double) refuses NaN and infinity too: they compare outside every bound. The ms limits are
    // typeof(long): an int range would throw converting a posted value above int.MaxValue.
    [Display(Name = "Quiet below (dB)")]
    [Range(-60.0, -20.0)]
    public double? ThresholdDbfs { get; set; }

    [Display(Name = "Shortest quiet section (ms)")]
    [Range(typeof(long), "500", "5000")]
    public long? MinimumMs { get; set; }

    [Display(Name = "Padding kept each side (ms)")]
    [Range(typeof(long), "100", "1000")]
    public long? HandleMs { get; set; }

    public DetectorSettings Settings()
    {
        var defaults = DetectorSettings.Default;
        return new DetectorSettings(ThresholdDbfs ?? defaults.ThresholdDbfs, MinimumMs ?? defaults.MinimumMs,
            HandleMs ?? defaults.HandleMs);
    }
}
