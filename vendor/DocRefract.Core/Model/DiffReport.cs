// Local schema 1.5 adds manuscript review data.
namespace DocRefract.Core.Model;

public sealed record DiffReport
{
    public const string CurrentSchemaVersion = "1.5";

    public string SchemaVersion { get; init; } = CurrentSchemaVersion;

    public EngineDescriptor Engine { get; init; } = new();

    public required SourceDescriptor Before { get; init; }

    public required SourceDescriptor After { get; init; }

    public required DiffSummary Summary { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Filter { get; init; }

    public IReadOnlyList<ChangeRecord> Changes { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Diff.StyleOrigin>? StyleOrigins { get; init; }
    public string? SupplementName { get; init; }
    public ReferenceCoverage? Coverage { get; init; }
    public IReadOnlyList<ReferenceIssue> ReferenceIssues { get; init; } = [];
    public IReadOnlyList<TableView> Tables { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public Dictionary<string,string> MatchedTables { get; init; } = new();
    [System.Text.Json.Serialization.JsonIgnore]
    public Dictionary<string,TableGridMatch> Grids { get; init; } = new();

    public IReadOnlyList<string> Warnings { get; init; } = [];
}

// Zero-based physical indices, -1 for a gap. JSON retains original coordinates.
public record AxisMatch(int Old,int New,bool Moved=false);
public record TableGridMatch(AxisMatch[] Rows,AxisMatch[] Columns);
