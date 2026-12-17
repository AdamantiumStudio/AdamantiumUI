using System.Xml;

namespace Adamantium.UI.Core.Markup;

/// <summary>Finds the elements a place in a markup text is in: what a caret there stands on.</summary>
public static class AumlElementLocator
{
    /// <summary>The elements around a 1-based place, the innermost first, each where <see cref="AumlLoadResult.SourceMap"/>
    /// says it is; none before the root. A text that stops parsing gives those met until then.</summary>
    public static IReadOnlyList<AumlSourceSpan> FindEnclosing(string aumlText, int line, int position)
    {
        var open = new Stack<AumlSourceSpan>();
        using var reader = XmlReader.Create(new StringReader(aumlText), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        var lines = (IXmlLineInfo)reader;
        var closes = false;
        try
        {
            while (reader.Read() && IsReached(reader.NodeType, lines, line, position))
            {
                if (closes)
                {
                    open.Pop();
                }

                if (reader.NodeType == XmlNodeType.Element)
                {
                    open.Push(new AumlSourceSpan(lines.LineNumber, lines.LinePosition));
                }

                closes = reader.NodeType == XmlNodeType.EndElement || (reader.NodeType == XmlNodeType.Element && reader.IsEmptyElement);
            }
        }
        catch (XmlException)
        {
            // Mid-typing: what stands before the break is known all the same.
        }

        return [.. open];
    }

    // The reader says where a tag's name starts. A caret right before an element's '<' is on it; one right after a tag
    // is still on what the tag closed.
    private static bool IsReached(XmlNodeType node, IXmlLineInfo at, int line, int position)
    {
        if (at.LineNumber != line)
        {
            return at.LineNumber < line;
        }

        return node switch
        {
            XmlNodeType.Element => at.LinePosition - 1 <= position,
            XmlNodeType.EndElement => at.LinePosition - 2 < position,
            _ => at.LinePosition < position
        };
    }
}
