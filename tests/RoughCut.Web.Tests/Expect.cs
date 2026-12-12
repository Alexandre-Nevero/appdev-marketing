namespace RoughCut.Web.Tests;

// Assertions that hand back what they checked, so a test can go on with it (NUnit's Assert.That returns nothing).
public static class Expect
{
    // Exactly one item (optionally: exactly one that matches), returned.
    public static T Single<T>(IEnumerable<T> items)
    {
        var all = items.ToList();
        Assert.That(all, Has.Count.EqualTo(1), "Expected exactly one item.");
        return all[0];
    }

    public static T Single<T>(IEnumerable<T> items, Func<T, bool> match)
    {
        var matching = items.Where(match).ToList();
        Assert.That(matching, Has.Count.EqualTo(1), "Expected exactly one matching item.");
        return matching[0];
    }

    public static T Type<T>(object? value)
    {
        Assert.That(value, Is.TypeOf<T>());
        return (T)value!;
    }

    public static void Some<T>(IEnumerable<T> items, Func<T, bool> match) =>
        Assert.That(items.Any(match), Is.True, "Expected at least one matching item.");

    public static void None<T>(IEnumerable<T> items, Func<T, bool> match) =>
        Assert.That(items.Any(match), Is.False, "Expected no matching item.");

    // Every item passes the check; all failures are reported together.
    public static void Each<T>(IEnumerable<T> items, Action<T> check) =>
        Assert.Multiple(() =>
        {
            foreach (var item in items) check(item);
        });
}
