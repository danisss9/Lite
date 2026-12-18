using System.Text;

namespace Lite.Conformance.Wpt;

/// <summary>
/// Parses a suite filter expression into matchable terms.
///
/// The historical form is a '|'-separated set of substrings, which is fine for a one-off
/// baseline phase but cannot express a lane: "dom/" as a substring also matches
/// "html/editing/dnd/dom/...". Two additions keep the lanes exact without changing the old
/// behaviour:
///
///   ^prefix       the path must START WITH the prefix (no leading '^' = substring, as before)
///   @file         read terms from a file, one per line; '#' starts a comment, blank lines are
///                 skipped, and each line may be anchored with '^'. Relative paths resolve
///                 against the current directory.
///
/// Terms separated by '|' may mix both forms: <c>^dom/nodes/|lite/</c>.
/// </summary>
internal static class FilterTerms
{
    internal readonly record struct Term(string Text, bool Anchored)
    {
        public bool Matches(string path) => Anchored
            ? path.StartsWith(Text, StringComparison.Ordinal)
            : path.Contains(Text, StringComparison.Ordinal);

        public override string ToString() => Anchored ? "^" + Text : Text;
    }

    /// <summary>Null when no filter was given (every reviewed path is in scope).</summary>
    public static Term[]? Parse(string? expression, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(expression)) return null;
        var terms = new List<Term>();
        foreach (var raw in Split(expression))
        {
            if (raw.StartsWith('@'))
            {
                var path = raw[1..];
                if (!File.Exists(path)) { error = $"html5: filter file not found: {path}"; return null; }
                foreach (var line in File.ReadAllLines(path))
                {
                    var text = line.Trim();
                    if (text.Length == 0 || text.StartsWith('#')) continue;
                    terms.Add(ToTerm(text));
                }
                continue;
            }
            terms.Add(ToTerm(raw));
        }
        return terms.Count == 0 ? null : terms.ToArray();
    }

    private static Term ToTerm(string text) => text.StartsWith('^')
        ? new Term(text[1..], Anchored: true)
        : new Term(text, Anchored: false);

    private static IEnumerable<string> Split(string expression)
    {
        var builder = new StringBuilder();
        var inFile = false;
        for (var i = 0; i < expression.Length; i++)
        {
            var c = expression[i];
            // A '|' inside an @file path is part of the path, not a separator. Only the segment
            // that follows '@' until the next '|' or end of expression is a file reference.
            if (c == '|' && !inFile)
            {
                if (builder.Length > 0) { yield return builder.ToString().Trim(); builder.Clear(); }
                continue;
            }
            if (c == '@' && builder.Length == 0) inFile = true;
            builder.Append(c);
        }
        if (builder.Length > 0) yield return builder.ToString().Trim();
    }
}
