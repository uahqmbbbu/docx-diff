// Local changes: attach structured Word markup.
namespace DocRefract.Core.Model;

public sealed record DocumentNode
{
    public required string Anchor { get; init; }

    public required NodeKind Kind { get; init; }

    [System.Text.Json.Serialization.JsonIgnore] public int? HeadingLevel { get; init; }
    public string Text { get; init; } = string.Empty;

    public string Style { get; init; } = string.Empty;

    public string Layout { get; init; } = string.Empty;

    public BoundingBox? Box { get; init; }

    public int? Page { get; init; }

    public string? MediaHash { get; init; }
    public WordInfo? Info { get; init; }
    internal string? ImageUri { get; init; }
    internal string? TableKey { get; init; }
}
