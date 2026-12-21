namespace DocRefract.Core.Model;

public sealed record DiffSummary
{
    public int Total { get; init; }

    public int Content { get; init; }

    public int Format { get; init; }

    public int Layout { get; init; }

    public int Media { get; init; }

    public int Visual { get; init; }

    public int Structure { get; init; }
    public static DiffSummary From(IReadOnlyList<ChangeRecord> changes) => new()
    {
        Total = changes.Count,
        Content = changes.Count(change => change.Category == ChangeCategory.Content),
        Format = changes.Count(change => change.Category == ChangeCategory.Format),
        Layout = changes.Count(change => change.Category == ChangeCategory.Layout),
        Media = changes.Count(change => change.Category == ChangeCategory.Media),
        Visual = changes.Count(change => change.Category == ChangeCategory.Visual),
        Structure = changes.Count(change => change.Category == ChangeCategory.Structure),
    };
}
