using Lite.Scripting.Runtime;
using Lite.Interaction;
using Lite.Models;

namespace Lite.Scripting.Dom;

/// <summary>CSS Selectors Level 3 engine for querySelector/querySelectorAll.</summary>
internal static class SelectorEngine
{
    internal static JsElement? QuerySelector(LayoutNode root, string selector, Engine engine)
    {
        var node = FindFirst(root, n => Matches(n, selector));
        return node is null ? null : JsElement.For(engine, node);
    }

    internal static JsElement[] QuerySelectorAll(LayoutNode root, string selector, Engine engine)
    {
        return FindAll(root, n => Matches(n, selector))
            .Select(n => JsElement.For(engine, n)).ToArray();
    }

    /// <summary>Tests whether a node matches a full selector string (with commas, combinators).</summary>
    internal static bool Matches(LayoutNode node, string selector)
    {
        // Handle comma-separated selectors
        var selectors = SplitOnCommas(selector);
        return selectors.Any(s => MatchesSingle(node, s.Trim()));
    }

    private static bool MatchesSingle(LayoutNode node, string selector)
    {
        if (string.IsNullOrWhiteSpace(selector)) return false;

        // Parse into a sequence of (combinator, simpleSelector) pairs
        var parts = ParseCombinatorSequence(selector);
        if (parts.Count == 0) return false;

        // Match right-to-left
        return MatchSequence(node, parts, parts.Count - 1);
    }

    private static bool MatchSequence(LayoutNode node, List<(char Combinator, string Selector)> parts, int index)
    {
        if (!MatchCompound(node, parts[index].Selector)) return false;
        if (index == 0) return true;

        var combinator = parts[index].Combinator;
        switch (combinator)
        {
            case ' ': // descendant
                for (var p = ParentOf(node); p != null; p = ParentOf(p))
                    if (MatchSequence(p, parts, index - 1)) return true;
                return false;

            case '>': // child
                return ParentOf(node) is { } parent && MatchSequence(parent, parts, index - 1);

            case '+': // adjacent sibling
                var prev = GetPreviousElementSibling(node);
                return prev != null && MatchSequence(prev, parts, index - 1);

            case '~': // general sibling
                for (var sibling = GetPreviousElementSibling(node); sibling != null; sibling = GetPreviousElementSibling(sibling))
                    if (MatchSequence(sibling, parts, index - 1)) return true;
                return false;

            default:
                return false;
        }
    }

    /// <summary>Matches a compound selector (e.g. "div.foo#bar[attr=val]:first-child").</summary>
    private static bool MatchCompound(LayoutNode node, string compound)
    {
        if (node.TagName == "#text" || node.TagName == "#document-fragment") return false;
        var parts = TokenizeCompound(compound);
        return parts.All(part => MatchSimple(node, part));
    }

    private static bool MatchSimple(LayoutNode node, string simple)
    {
        if (simple == "*") return true;

        // :not(...)
        if (simple.StartsWith(":not(") && simple.EndsWith(")"))
        {
            var inner = simple[5..^1];
            return !MatchCompound(node, inner);
        }

        // Pseudo-classes
        if (simple.StartsWith(':'))
        {
            return MatchPseudoClass(node, simple);
        }

        // Attribute selectors
        if (simple.StartsWith('[') && simple.EndsWith(']'))
        {
            return MatchAttribute(node, simple[1..^1]);
        }

        // Class selector
        if (simple.StartsWith('.'))
        {
            var cls = simple[1..];
            var nodeClasses = node.Attributes.GetValueOrDefault("class", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return nodeClasses.Contains(cls);
        }

        // ID selector
        if (simple.StartsWith('#'))
        {
            return node.Id == simple[1..];
        }

        // Tag selector. CSS 2.1 §5.1: type selector case-sensitivity follows the document
        // language — case-sensitive in XML documents (XHTML served as application/xhtml+xml).
        if (Parser.IsXmlDocument)
            return (node.SourceTagName ?? node.TagName).Equals(simple, StringComparison.Ordinal);
        return node.TagName.Equals(simple, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchPseudoClass(LayoutNode node, string pseudo)
    {
        // Non-structural pseudo-classes — valid even on a parentless (detached) element.
        switch (pseudo)
        {
            case ":empty": return node.Children.Count == 0 && string.IsNullOrEmpty(node.Text);
            case ":checked": return node.Attributes.ContainsKey("checked");
            case ":disabled": return node.Attributes.ContainsKey("disabled");
            case ":enabled":
                return !node.Attributes.ContainsKey("disabled") &&
                       node.TagName is "INPUT" or "BUTTON" or "SELECT" or "TEXTAREA";
            case ":hover": return AngleSharp.Dom.DynamicPseudoState.AssumeAll || node.IsHovered && !PseudoClassState.AtRest;
            case ":focus": return AngleSharp.Dom.DynamicPseudoState.AssumeAll || node.IsFocused && !PseudoClassState.AtRest;
            case ":active": return AngleSharp.Dom.DynamicPseudoState.AssumeAll || node.IsActive && !PseudoClassState.AtRest;
            // Links: :link = unvisited hyperlink; :visited is never matched (no history tracking).
            case ":link": return node.TagName == "A" && node.Attributes.ContainsKey("href");
            case ":visited": return false;
            case ":required": return node.Attributes.ContainsKey("required");
            case ":optional":
                return node.TagName is "INPUT" or "SELECT" or "TEXTAREA" && !node.Attributes.ContainsKey("required");
            case ":valid": return FormValidation.IsCandidate(node) && FormValidation.GetValidity(node).valid;
            case ":invalid": return FormValidation.IsCandidate(node) && !FormValidation.GetValidity(node).valid;
        }

        // Structural pseudo-classes — require a parent to inspect siblings. The document has the order:
        // layout puts anonymous boxes between a parent and its children, and leaves some out.
        int index, count, typeIndex, typeCount;
        if (node.DomNode is AngleSharp.Dom.IElement { ParentElement: { } domParent } element)
        {
            index = count = typeIndex = typeCount = 0;
            for (var i = 0; i < domParent.ChildNodes.Length; i++)
            {
                if (domParent.ChildNodes[i] is not AngleSharp.Dom.IElement sibling) continue;
                var sameName = sibling.LocalName == element.LocalName && sibling.NamespaceUri == element.NamespaceUri;
                if (ReferenceEquals(sibling, element)) (index, typeIndex) = (count, typeCount);
                count++;
                if (sameName) typeCount++;
            }
        }
        else
        {
            if (node.Parent == null) return false;
            var siblings = node.Parent.Children.Where(c => c.TagName != "#text").ToList();
            var sameType = siblings.Where(c => c.TagName == node.TagName).ToList();
            (index, count, typeIndex, typeCount) = (siblings.IndexOf(node), siblings.Count, sameType.IndexOf(node), sameType.Count);
        }

        return pseudo switch
        {
            ":first-child" => index == 0,
            ":last-child" => index == count - 1,
            ":only-child" => count == 1,
            ":first-of-type" => typeIndex == 0,
            ":last-of-type" => typeIndex == typeCount - 1,
            ":only-of-type" => typeCount == 1,
            _ when pseudo.StartsWith(":nth-child(") => MatchNth(pseudo[11..^1], index + 1),
            _ when pseudo.StartsWith(":nth-last-child(") => MatchNth(pseudo[16..^1], count - index),
            _ when pseudo.StartsWith(":nth-of-type(") => MatchNth(pseudo[13..^1], typeIndex + 1),
            _ when pseudo.StartsWith(":nth-last-of-type(") => MatchNth(pseudo[18..^1], typeCount - typeIndex),
            _ => false,
        };
    }

    private static bool MatchNth(string expr, int position) =>
        ParseNth(expr) is var (step, offset) && IsNth(step, offset, position);

    internal static bool IsNth(int step, int offset, int position) => step == 0
        ? position == offset
        : (position - offset) % step == 0 && (position - offset) / step >= 0;

    /// <summary>Reads An+B; null when it is something else.</summary>
    internal static (int Step, int Offset)? ParseNth(string expr)
    {
        expr = expr.Replace(" ", "").ToLowerInvariant();
        if (expr == "odd") return (2, 1);
        if (expr == "even") return (2, 0);
        if (int.TryParse(expr, out var number)) return (0, number);
        var n = expr.IndexOf('n');
        if (n < 0) return null;
        int step, offset = 0;
        if (expr[..n] is "" or "+") step = 1;
        else if (expr[..n] == "-") step = -1;
        else if (!int.TryParse(expr[..n], out step)) return null;
        if (n + 1 < expr.Length && !int.TryParse(expr[(n + 1)..], out offset)) return null;
        return (step, offset);
    }

    private static bool MatchAttribute(LayoutNode node, string attrSelector)
    {
        // [attr], [attr=val], [attr^=val], [attr$=val], [attr*=val], [attr~=val], [attr|=val]
        int opIdx = -1;
        string op = "exists";
        for (int i = 0; i < attrSelector.Length; i++)
        {
            if (attrSelector[i] == '=')
            {
                if (i > 0 && attrSelector[i - 1] is '^' or '$' or '*' or '~' or '|')
                {
                    opIdx = i - 1;
                    op = attrSelector[(i - 1)..(i + 1)];
                }
                else
                {
                    opIdx = i;
                    op = "=";
                }
                break;
            }
        }

        if (op == "exists")
        {
            return node.Attributes.ContainsKey(attrSelector.Trim());
        }

        var attrName = attrSelector[..opIdx].Trim();
        var rest = attrSelector[(opIdx + op.Length)..].Trim();
        // Selectors 4 §6.3: an attribute selector may carry a case-sensitivity flag after the
        // value ("[lang=\"en-after\" i]"). AngleSharp serializes HTML attribute selectors with
        // the 'i' flag, and leaving it in the value made every dynamic re-cascade of such a
        // rule fail (html[lang="en-after" i] > body never re-matched: background-root-103).
        var ignoreCase = false;
        if (rest.Length > 2 && rest[^1] is 'i' or 'I' && char.IsWhiteSpace(rest[^2]))
        {
            ignoreCase = true;
            rest = rest[..^2].TrimEnd();
        }
        else if (rest.Length > 2 && rest[^1] is 's' or 'S' && char.IsWhiteSpace(rest[^2]))
        {
            rest = rest[..^2].TrimEnd();
        }
        var attrValue = rest.Trim('"').Trim('\'');
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!node.Attributes.TryGetValue(attrName, out var nodeVal)) return false;

        return op switch
        {
            "=" => string.Equals(nodeVal, attrValue, comparison),
            "^=" => nodeVal.StartsWith(attrValue, comparison),
            "$=" => nodeVal.EndsWith(attrValue, comparison),
            "*=" => nodeVal.Contains(attrValue, comparison),
            "~=" => nodeVal.Split(' ').Contains(attrValue, ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal),
            "|=" => string.Equals(nodeVal, attrValue, comparison) ||
                    nodeVal.StartsWith(attrValue + "-", comparison),
            _ => false,
        };
    }

    // ---- Parsing helpers ----

    internal static List<string> SplitOnCommas(string selector)
    {
        var result = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < selector.Length; i++)
        {
            if (selector[i] == '(') depth++;
            else if (selector[i] == ')') depth--;
            else if (selector[i] == ',' && depth == 0)
            {
                result.Add(selector[start..i]);
                start = i + 1;
            }
        }
        result.Add(selector[start..]);
        return result;
    }

    /// <summary>Parses "div > p.foo + span" into [(nul, "div"), ('>', "p.foo"), ('+', "span")].</summary>
    internal static List<(char Combinator, string Selector)> ParseCombinatorSequence(string selector)
    {
        var result = new List<(char, string)>();
        var tokens = new List<string>();
        int i = 0;
        while (i < selector.Length)
        {
            if (char.IsWhiteSpace(selector[i])) { i++; continue; }
            if (selector[i] is '>' or '+' or '~')
            {
                tokens.Add(selector[i].ToString());
                i++;
                continue;
            }
            // Read compound selector
            int start = i;
            while (i < selector.Length && !char.IsWhiteSpace(selector[i]) && selector[i] is not ('>' or '+' or '~'))
            {
                if (selector[i] == '(')
                {
                    int depth = 1;
                    i++;
                    while (i < selector.Length && depth > 0)
                    {
                        if (selector[i] == '(') depth++;
                        else if (selector[i] == ')') depth--;
                        i++;
                    }
                }
                else if (selector[i] == '[')
                {
                    while (i < selector.Length && selector[i] != ']') i++;
                    if (i < selector.Length) i++;
                }
                else i++;
            }
            tokens.Add(selector[start..i]);
        }

        // Convert token list: selector [combinator selector]*
        if (tokens.Count == 0) return result;
        result.Add(('\0', tokens[0]));
        for (int t = 1; t < tokens.Count; t++)
        {
            if (tokens[t] is ">" or "+" or "~")
            {
                if (t + 1 < tokens.Count)
                {
                    result.Add((tokens[t][0], tokens[t + 1]));
                    t++;
                }
            }
            else
            {
                result.Add((' ', tokens[t])); // descendant combinator
            }
        }
        return result;
    }

    /// <summary>Tokenizes "div.foo#bar[attr]:pseudo" into ["div", ".foo", "#bar", "[attr]", ":pseudo"].</summary>
    private static List<string> TokenizeCompound(string compound)
    {
        var parts = new List<string>();
        int i = 0;
        while (i < compound.Length)
        {
            if (compound[i] == '.')
            {
                int start = i; i++;
                while (i < compound.Length && IsIdentChar(compound[i])) i++;
                parts.Add(compound[start..i]);
            }
            else if (compound[i] == '#')
            {
                int start = i; i++;
                while (i < compound.Length && IsIdentChar(compound[i])) i++;
                parts.Add(compound[start..i]);
            }
            else if (compound[i] == '[')
            {
                int start = i;
                while (i < compound.Length && compound[i] != ']') i++;
                if (i < compound.Length) i++;
                parts.Add(compound[start..i]);
            }
            else if (compound[i] == ':')
            {
                int start = i; i++;
                if (i < compound.Length && compound[i] == ':') i++; // skip ::
                while (i < compound.Length && IsIdentChar(compound[i])) i++;
                // Handle functional pseudo like :nth-child(...)
                if (i < compound.Length && compound[i] == '(')
                {
                    int depth = 1; i++;
                    while (i < compound.Length && depth > 0)
                    {
                        if (compound[i] == '(') depth++;
                        else if (compound[i] == ')') depth--;
                        i++;
                    }
                }
                parts.Add(compound[start..i]);
            }
            else if (compound[i] == '*')
            {
                parts.Add("*");
                i++;
            }
            else if (IsIdentChar(compound[i]))
            {
                int start = i;
                while (i < compound.Length && IsIdentChar(compound[i])) i++;
                parts.Add(compound[start..i]);
            }
            else i++;
        }
        return parts;
    }

    private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '-' || c == '_';

    /// <summary>The parent in the document, past the anonymous boxes layout puts in between.</summary>
    private static LayoutNode? ParentOf(LayoutNode node) =>
        node.DomNode?.ParentElement is { } parent && node.OwningDocument?.FindBound(parent) is { } bound ? bound : node.Parent;

    private static LayoutNode? GetPreviousElementSibling(LayoutNode node)
    {
        if (node.DomNode is AngleSharp.Dom.IElement { ParentElement: not null } element && node.OwningDocument is { RenderRoot: not null } owner)
            return element.PreviousElementSibling is { } previous ? owner.ForDomNode(previous) : null;
        if (node.Parent == null) return null;
        var siblings = node.Parent.Children;
        var idx = siblings.IndexOf(node);
        for (int i = idx - 1; i >= 0; i--)
            if (siblings[i].TagName != "#text") return siblings[i];
        return null;
    }

    private static LayoutNode? FindFirst(LayoutNode root, Func<LayoutNode, bool> predicate)
    {
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (predicate(node)) return node;
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return null;
    }

    private static List<LayoutNode> FindAll(LayoutNode root, Func<LayoutNode, bool> predicate)
    {
        var results = new List<LayoutNode>();
        var stack = new Stack<LayoutNode>();
        stack.Push(root);
        var visited = new HashSet<LayoutNode>(ReferenceEqualityComparer.Instance);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (!visited.Add(node)) continue;
            if (predicate(node)) results.Add(node);
            for (int i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);
        }
        return results;
    }
}
