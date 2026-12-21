// Local changes: represent paragraph splits and merges.
namespace DocRefract.Core.Model;

public enum ChangeOperation
{
    Insert,
    Delete,
    Replace,
    Move,
    Split,
    Merge,
}
