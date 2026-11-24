namespace RoughCut.Web.Models;

// PROTOTYPE (throwaway): three variants of the Projects page, switchable via ?variant=A|B|C on the existing
// Development-only /preview/projects route. Delete this file and Views/Projects/Prototype/ once one is chosen.
public sealed record PrototypeDecision(int Number, string Kind, double Start, double Length, string State, string Detail);

public sealed record ProjectsPrototype(
    IReadOnlyList<ProjectSummary> Projects,
    IReadOnlyDictionary<string, PrototypeDecision[]> Decisions,
    string Variant,
    int Selected,
    int AllRows)
{
    public static readonly (string Key, string Name)[] Variants =
        [("A", "Timeline rows"), ("B", "Next step first"), ("C", "One recording in focus")];

    public string Name => Variants.First(v => v.Key == Variant).Name;

    public PrototypeDecision[] For(ProjectSummary project) => Decisions.GetValueOrDefault(project.Title, []);

    public string Url(string variant, int rows, int? selected = null) =>
        $"/preview/projects?variant={variant}&rows={rows}" + (selected is { } s ? $"&p={s}" : "");

    public string Step(int by)
    {
        var i = Array.FindIndex(Variants, v => v.Key == Variant);
        return Variants[(i + by + Variants.Length) % Variants.Length].Key;
    }

    // The longest ready recording sets the shared minute scale for the timeline bars.
    public double Scale => Projects.Max(p => p.Media?.Duration.TotalSeconds ?? 0) is var m and > 0 ? m : 60;

    public static string Time(double seconds) => FormattableString.Invariant($"{(int)(seconds / 60):00}:{seconds % 60:00.0}");

    public static string Pct(double part, double whole) => FormattableString.Invariant($"{part / whole * 100:0.###}%");
}
