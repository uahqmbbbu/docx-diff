using DocRefract.Core.Model;

namespace DocRefract.Core;

public sealed record ComparisonResult
{
    public required DiffReport Report { get; init; }
    public required DocumentSnapshot Before { get; init; }
    public required DocumentSnapshot After { get; init; }

    public required bool PolicyFailed { get; init; }
}
