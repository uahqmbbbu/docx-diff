namespace DocRefract.Core.Model;

public sealed record Bookmark(string Name,string Anchor,int Offset,string Preview,string Digest);
public sealed record NumberDelta(string[] Before,string[] After);
public sealed record ReferenceIssue(string Document,string Anchor,string Kind,string Target,string Message);
public sealed record ReferenceCoverage(int Bookmarks,int InternalLinks,int Labels,int Mentions,int UncheckedSI);
public sealed record TableView(string Anchor,string Side,string Pair,TableCellView[][] Rows);
public sealed record TableCellView(string Anchor,string Text,string? Merge,string[] Changes);
