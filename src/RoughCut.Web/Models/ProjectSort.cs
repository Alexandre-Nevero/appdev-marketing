using System.Globalization;

namespace RoughCut.Web.Models;

public enum ProjectSortKey { Date, Title }

// How the Projects page is ordered. Newest first unless the owner picks something else.
public readonly record struct ProjectOrder(ProjectSortKey Key, bool Descending)
{
    public static readonly ProjectOrder Default = new(ProjectSortKey.Date, Descending: true);

    // Reads ?sort=title&dir=asc. Anything unknown falls back to the default order.
    public static ProjectOrder Parse(string? sort, string? dir) => sort switch
    {
        "title" => new(ProjectSortKey.Title, dir == "desc"),
        "date" => new(ProjectSortKey.Date, dir != "asc"),
        _ => Default,
    };

    // The order a click on a key's link gives: the other direction when it is already the current key.
    public ProjectOrder Next(ProjectSortKey key) =>
        key == Key ? this with { Descending = !Descending } : new(key, Descending: key == ProjectSortKey.Date);

    public string Query => $"?sort={(Key == ProjectSortKey.Title ? "title" : "date")}&dir={(Descending ? "desc" : "asc")}";

    public string Label => (Key, Descending) switch
    {
        (ProjectSortKey.Title, false) => "A to Z",
        (ProjectSortKey.Title, true) => "Z to A",
        (_, true) => "newest first",
        _ => "oldest first",
    };
}

// Merge sort, written out rather than taken from LINQ: the course project asks for an implemented sorting algorithm.
public static class ProjectSort
{
    // "Lesson 2" comes before "Lesson 10", and capital letters make no difference.
    static readonly StringComparer Titles =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    public static IReadOnlyList<ProjectSummary> Apply(IEnumerable<ProjectSummary> projects, ProjectOrder order)
    {
        Comparison<ProjectSummary> ascending = order.Key == ProjectSortKey.Title
            ? (a, b) => Titles.Compare(a.Title, b.Title)
            : (a, b) => a.ImportedAt.CompareTo(b.ImportedAt);
        // Descending swaps the arguments instead of reversing the result, so equal projects keep their order.
        return MergeSort(projects, order.Descending ? (a, b) => ascending(b, a) : ascending);
    }

    // O(n log n) time in every case, O(n) extra memory, stable. The input is copied, never changed.
    public static T[] MergeSort<T>(IEnumerable<T> items, Comparison<T> compare)
    {
        var sorted = items.ToArray();
        Sort(sorted, new T[sorted.Length], 0, sorted.Length, compare);
        return sorted;
    }

    // Sorts items[start..end): split in half, sort each half, merge them.
    static void Sort<T>(T[] items, T[] buffer, int start, int end, Comparison<T> compare)
    {
        if (end - start < 2) return;   // zero or one item is already sorted
        var middle = start + (end - start) / 2;
        Sort(items, buffer, start, middle, compare);
        Sort(items, buffer, middle, end, compare);
        Merge(items, buffer, start, middle, end, compare);
    }

    // Takes the smaller front item of the two sorted halves until both are empty. A tie takes the left one (stable).
    static void Merge<T>(T[] items, T[] buffer, int start, int middle, int end, Comparison<T> compare)
    {
        var (left, right) = (start, middle);
        for (var i = start; i < end; i++)
        {
            var takeLeft = left < middle && (right == end || compare(items[left], items[right]) <= 0);
            buffer[i] = takeLeft ? items[left++] : items[right++];
        }
        Array.Copy(buffer, start, items, start, end - start);
    }
}
