// Local change: separate comment paragraphs from body paragraphs.
namespace DocRefract.Core.Model;

public enum NodeKind
{
    Paragraph,
    TableCell,
    Header,
    Footer,
    Footnote,
    Endnote,
    Comment,
    Image,
    Section,
}
