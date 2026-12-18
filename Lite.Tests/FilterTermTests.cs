using Lite.Conformance.Wpt;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The suite filter grammar the three HTML5 lanes depend on (docs/html5-three-lane-plan.md).
/// A lane's filter must select its own directories exactly: "dom/" as a substring also matches
/// "html/editing/dnd/dom/draggable.html", so the lane router emits '^'-anchored terms and reads
/// them from a file with '@'.
/// </summary>
public static class FilterTermTests
{
    [Test]
    public static void AnchoredTerm_MatchesOnlyFromTheStart()
    {
        var terms = FilterTerms.Parse("^dom/", out var error);
        True(error is null && terms is not null, "an anchored term parses");
        True(terms!.Single().Matches("dom/nodes/Document-createElement.html"));
        True(!terms.Single().Matches("html/editing/dnd/dom/draggable.html"),
             "an anchored prefix must not match a same-named directory deeper in the tree");
    }

    [Test]
    public static void PlainTerm_StaysASubstring()
    {
        // The baseline phases and CI use plain substrings; the grammar change must not move them.
        var terms = FilterTerms.Parse("lite/|dom/collections", out var error);
        True(error is null && terms is not null);
        True(terms!.Length == 2);
        True(terms[0].Matches("html/semantics/lite/whatever.html"), "plain terms are substrings");
        True(terms[1].Matches("dom/collections/HTMLCollection-as-prototype.html"));
    }

    [Test]
    public static void FileTerms_ReadOnePerLineAndSkipComments()
    {
        var file = Path.Combine(Path.GetTempPath(), $"lite-lane-{Guid.NewGuid():N}.terms");
        File.WriteAllLines(file, ["# a lane filter", "", "^dom/", "^html/syntax/", "  # indented comment", "lite/"]);
        try
        {
            var terms = FilterTerms.Parse("@" + file, out var error);
            True(error is null && terms is not null, "the file is read");
            True(terms!.Length == 3, "comments and blank lines are skipped");
            True(terms[0].Matches("dom/events/Event-initEvent.html"));
            True(!terms[0].Matches("html/dom/elements/x.html"), "^dom/ is anchored");
            True(terms[2].Matches("lite/harness/crash-wait.html"), "an unanchored file line is a substring");
        }
        finally { File.Delete(file); }
    }

    [Test]
    public static void MissingFile_FailsWithAnErrorRatherThanSelectingEverything()
    {
        var terms = FilterTerms.Parse("@does/not/exist.terms", out var error);
        True(terms is null, "a missing filter file yields no terms");
        True(error is not null && error.Contains("not found"), "the error names the missing file");
    }

    [Test]
    public static void EmptyExpression_SelectsTheWholeQueue()
    {
        True(FilterTerms.Parse(null, out _) is null);
        True(FilterTerms.Parse("   ", out _) is null);
        True(FilterTerms.Parse("||", out _) is null);
    }

    [Test]
    public static void LaneFilters_PartitionTheReviewedQueue()
    {
        // The real lane filters, against the real reviewed manifest: no path may belong to two
        // lanes, and every included path must belong to one. This is the guarantee the split
        // relies on, so it is checked against the tracked manifest rather than a fixture.
        var applicability = HtmlApplicability.Read();
        var paths = applicability["tests"]!.AsArray().OfType<System.Text.Json.Nodes.JsonObject>()
            .Where(HtmlApplicability.IsIncluded)
            .Select(t => t["path"]!.GetValue<string>())
            .ToArray();
        var lanes = new Dictionary<string, FilterTerms.Term[]>();
        foreach (var lane in new[] { "A", "B", "C" })
        {
            var file = Path.Combine(LaneDirectory(), lane + ".terms");
            if (!File.Exists(file)) return; // the router has not been run in this checkout
            var terms = FilterTerms.Parse("@" + file, out var error);
            True(error is null && terms is not null, $"{lane}.terms parses");
            lanes[lane] = terms!;
        }

        var unclaimed = new List<string>();
        var doubled = new List<string>();
        foreach (var path in paths)
        {
            var owners = lanes.Where(l => l.Value.Any(t => t.Matches(path))).Select(l => l.Key).ToArray();
            if (owners.Length == 0) unclaimed.Add(path);
            else if (owners.Length > 1) doubled.Add($"{path} -> {string.Join("+", owners)}");
        }
        True(doubled.Count == 0, "no path belongs to two lanes: " + string.Join("; ", doubled.Take(5)));
        True(unclaimed.Count == 0, "every included path belongs to a lane: " + string.Join("; ", unclaimed.Take(5)));
    }

    private static string LaneDirectory()
    {
        // The tests run with Lite.Tests as the working directory; the repository root is two up.
        var root = Directory.GetCurrentDirectory();
        for (var i = 0; i < 4 && root is not null; i++)
        {
            var candidate = Path.Combine(root, "Lite.Conformance", "artifacts", "lanes", "html5");
            if (Directory.Exists(candidate)) return candidate;
            root = Path.GetDirectoryName(root);
        }
        return Path.Combine("Lite.Conformance", "artifacts", "lanes", "html5");
    }
}
