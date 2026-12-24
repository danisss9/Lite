using System.Text;
using AngleSharp.Dom;
using Lite.Extensions;
using Lite.Models;
using Visibility = Lite.Extensions.Visibility;

namespace Lite.Scripting.Dom;

/// <summary>The getter of HTMLElement.innerText: the text of an element as it is rendered, with
/// white space collapsed, hidden content left out, and line breaks and tabs where blocks, table rows
/// and cells end ("rendered text collection steps" of the HTML Standard).</summary>
internal sealed class RenderedText
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private readonly DocumentState _state;
    private readonly Func<INode, IEnumerable<INode>> _children;
    private readonly StringBuilder _text = new();
    /// <summary>Line breaks owed before the next text; those at either end of the result are dropped.</summary>
    private int _breaks;
    /// <summary>A collapsible space owed before the next text on this line.</summary>
    private bool _space;
    private bool _lineStart = true;

    private RenderedText(DocumentState state, Func<INode, IEnumerable<INode>> children) =>
        (_state, _children) = (state, children);

    /// <summary>The rendered text of <paramref name="element"/>, or null when it is not rendered:
    /// its text content is the answer then.</summary>
    internal static string? Of(IElement element, DocumentState state, Func<INode, IEnumerable<INode>> children)
    {
        var collector = new RenderedText(state, children);
        if (!collector.IsRendered(element)) return null;
        collector.CollectChildren(element);
        return collector._text.ToString();
    }

    private LayoutNode Layout(INode node) => _state.ForDomNode(node);

    private bool IsRendered(IElement element)
    {
        if (Layout(element).GetDisplay() == DisplayType.None) return false;
        INode top = element;
        for (var parent = element.ParentElement; parent is not null; parent = parent.ParentElement)
        {
            if (HidesChildren(parent) || Layout(parent).GetDisplay() == DisplayType.None) return false;
            top = parent;
        }
        return top.Parent is IDocument;
    }

    /// <summary>Whether the element shows something of its own in place of its children.</summary>
    private static bool HidesChildren(IElement element) => element.LocalName is "img" or "input" or "textarea"
        or "iframe" or "audio" or "video" or "canvas" or "object" or "embed" or "meter" or "progress";

    private void CollectChildren(IElement element)
    {
        if (HidesChildren(element)) return;
        var optionsOnly = element.LocalName is "select" or "optgroup";
        foreach (var child in _children(element))
        {
            if (child is IElement inner)
            {
                if (!optionsOnly || inner.LocalName is "option" or "optgroup" or "div") Collect(inner);
            }
            else if (!optionsOnly && child is IText text) CollectText(text, element);
        }
    }

    private void Collect(IElement element)
    {
        var node = Layout(element);
        var display = node.GetDisplay();
        if (display == DisplayType.None || element.NamespaceUri == SvgNamespace && element.LocalName is "defs" or "stop") return;
        if (node.GetVisibility() != Visibility.Visible)
        {
            CollectChildren(element);
            return;
        }
        if (element.LocalName == "br")
        {
            Write("\n");
            _lineStart = true;
            return;
        }

        var breaks = element.LocalName == "p" ? 2
            : element.LocalName is "option" or "optgroup"
                || display is DisplayType.Block or DisplayType.ListItem or DisplayType.Flex or DisplayType.Table ? 1 : 0;
        var isAtomic = display is DisplayType.InlineBlock or DisplayType.InlineFlex or DisplayType.InlineTable
            || HidesChildren(element);
        if (breaks > 0) Break(breaks);
        else if (isAtomic) FlushSpace();

        if (isAtomic || display == DisplayType.TableCell) _lineStart = true;
        CollectChildren(element);

        if (display == DisplayType.TableCell)
        {
            _space = false;
            if (HasLaterSibling(element, DisplayType.TableCell)) Write("\t");
            _lineStart = true;
        }
        else if (display == DisplayType.TableRow)
        {
            _space = false;
            if (HasLaterRow(element)) Write("\n");
            _lineStart = true;
        }

        if (breaks > 0) Break(breaks);
        else if (isAtomic) (_space, _lineStart) = (false, false);
    }

    private bool HasLaterSibling(IElement element, DisplayType display)
    {
        for (var next = element.NextElementSibling; next is not null; next = next.NextElementSibling)
            if (Layout(next).GetDisplay() == display) return true;
        return false;
    }

    /// <summary>Whether another row of the same table follows, in this row group or a later one.</summary>
    private bool HasLaterRow(IElement row)
    {
        if (HasLaterSibling(row, DisplayType.TableRow)) return true;
        if (row.ParentElement is not { } group || Layout(group).GetDisplay() != DisplayType.TableRowGroup) return false;
        for (var next = group.NextElementSibling; next is not null; next = next.NextElementSibling)
            switch (Layout(next).GetDisplay())
            {
                case DisplayType.TableRow:
                case DisplayType.TableRowGroup when next.Children.Any(c => Layout(c).GetDisplay() == DisplayType.TableRow):
                    return true;
            }
        return false;
    }

    private void CollectText(IText text, IElement parent)
    {
        var node = Layout(parent);
        if (node.GetVisibility() != Visibility.Visible) return;
        // White space between the parts of a table makes no box (CSS 2.1 §17.2.1).
        if (node.GetDisplay() is DisplayType.Table or DisplayType.InlineTable or DisplayType.TableRowGroup or DisplayType.TableRow
            && string.IsNullOrWhiteSpace(text.Data)) return;
        // Text straight inside an <svg> shape or container is not drawn.
        if (parent.NamespaceUri == SvgNamespace && parent.LocalName is not ("text" or "tspan" or "textPath" or "a")) return;

        var data = StyleExtensions.ApplyTextTransform(text.Data, node.GetTextTransform(), node.GetLanguage())
            .Replace("\r\n", "\n").Replace('\r', '\n');
        var whiteSpace = node.GetWhiteSpace();
        if (whiteSpace is WhiteSpace.Pre or WhiteSpace.PreWrap)
        {
            if (data.Length == 0) return;
            FlushSpace();
            Write(data);
            _lineStart = data[^1] == '\n';
            return;
        }

        var start = 0;
        for (var i = 0; i <= data.Length; i++)
        {
            if (i < data.Length && data[i] is not (' ' or '\t' or '\n' or '\f')) continue;
            if (i > start)
            {
                FlushSpace();
                Write(data[start..i]);
                _lineStart = false;
            }
            start = i + 1;
            if (i == data.Length) break;
            if (data[i] == '\n' && whiteSpace == WhiteSpace.PreLine)
            {
                Write("\n");
                _lineStart = true;
            }
            else if (!_lineStart) _space = true;
        }
    }

    /// <summary>Owes a break of <paramref name="lines"/> lines; adjoining breaks merge into the largest.</summary>
    private void Break(int lines)
    {
        _breaks = Math.Max(_breaks, lines);
        _space = false;
        _lineStart = true;
    }

    private void FlushSpace()
    {
        if (_space) Write(" ");
    }

    private void Write(string text)
    {
        if (_text.Length > 0) _text.Append('\n', _breaks);
        _breaks = 0;
        _space = false;
        _text.Append(text);
    }
}
