// Local changes: expose original nodes for grouped edits.
namespace DocRefract.Core.Model;

public sealed record ChangeRecord
{
    public required string Id { get; init; }

    public required ChangeCategory Category { get; init; }

    public required ChangeOperation Operation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Bookmark? BeforeBookmark { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Bookmark? AfterBookmark { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NumberDelta? Numbers { get; init; }

    public string? BeforeAnchor { get; init; }

    public string? AfterAnchor { get; init; }

    public string? BeforeText { get; init; }

    public string? AfterText { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Diff.StyleChange[]? StyleChanges { get; init; }

    public string? BeforeStyle { get; init; }

    public string? AfterStyle { get; init; }

    public BoundingBox? BeforeBox { get; init; }

    public BoundingBox? AfterBox { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DocumentNode[]? BeforeParts { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DocumentNode[]? AfterParts { get; init; }

    public WordInfo? BeforeInfo { get; init; }
    public WordInfo? AfterInfo { get; init; }
    public string? BeforeMediaHash { get; init; }
    public string? AfterMediaHash { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string? BeforeImage { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public string? AfterImage { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<ChangeRecord>? CellChanges { get; init; }
    public string? CitationChange
    {
        get
        {
            var a=BeforeInfo?.Citations ?? [];
            var b=AfterInfo?.Citations ?? [];
            if (a.SequenceEqual(b)) return null;
            if (a.Concat(b).Any(c=>c.Key.StartsWith("unparsed:",StringComparison.Ordinal))) return "unknown";
            return a.Select(c=>(c.Source,c.Key)).SequenceEqual(b.Select(c=>(c.Source,c.Key)))
                ? "display" : "reference";
        }
    }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ParagraphContext? BeforeContext { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ParagraphContext? AfterContext { get; init; }
    public decimal Confidence { get; init; } = 1.0m;
}

public sealed record ParagraphContext(string[] Headings,string[] Previous,string[] Next);
