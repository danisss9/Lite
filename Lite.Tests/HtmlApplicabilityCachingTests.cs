using Lite.Conformance.Wpt;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// The reviewed applicability inventory is read on the hot path of every profile evaluation --
/// once per included entry and once per requirement mapping -- and it is a 6.8 MB document.
/// Re-parsing it per call is what made <c>--suite profile</c> run for tens of minutes with no
/// output at all: 5,455 entries x a 6.8 MB parse, each allocating hundreds of megabytes. These
/// tests pin the contract that made the run take seconds instead: one parse per process for
/// readers, a private parse for a mutator, and an index that is built once per list.
/// </summary>
public static class HtmlApplicabilityCachingTests
{
    [Test]
    public static void Read_HandsOutOneParsedInventory()
    {
        var first = HtmlApplicability.Read();
        var second = HtmlApplicability.Read();
        True(ReferenceEquals(first, second), "readers share one parse; a second parse per call is the stall");
        True(first["tests"] is System.Text.Json.Nodes.JsonArray { Count: > 1000 }, "the inventory is the reviewed one");
    }

    [Test]
    public static void ReadFresh_GivesAMutatorItsOwnCopy()
    {
        // The validation test edits `target` to prove Validate rejects the wrong REC. That must not
        // reach the shared inventory, or every later reader in the process sees the edit.
        var original = HtmlApplicability.Read()["target"]!.GetValue<string>();
        var fresh = HtmlApplicability.ReadFresh();
        True(!ReferenceEquals(fresh, HtmlApplicability.Read()), "a mutating caller gets its own parse");
        fresh["target"] = "https://www.w3.org/TR/2018/WD-html53-20181018/";
        var errors = new List<string>();
        HtmlApplicability.Validate(fresh, errors);
        True(errors.Count > 0, "the wrong target is rejected");
        Equal(original, HtmlApplicability.Read()["target"]!.GetValue<string>());
    }

    [Test]
    public static void Reviews_AreMaterialisedOnceAndIndexedByPathThenSource()
    {
        var first = HtmlApplicability.Reviews();
        var second = HtmlApplicability.Reviews();
        True(ReferenceEquals(first, second), "the entry list is materialised once");
        True(first.Count > 1000, "the reviewed entries are all there");

        var byPath = HtmlApplicability.FindReview(first, "dom/nodes/Node-constants.html");
        True(byPath is not null, "a reviewed path resolves");
        Equal("dom/nodes/Node-constants.html", byPath!["path"]!.GetValue<string>());

        // Path first, then the upstream source: the two-step order the scans had.
        True(ReferenceEquals(byPath, HtmlApplicability.FindReview(first, "no/such/variant.html",
            "dom/nodes/Node-constants.html")), "a path miss falls back to the upstream source");
        True(HtmlApplicability.FindReview(first, "no/such/path.html", "no/such/source.html") is null,
            "an unknown path and source resolve to nothing rather than to the first entry");
    }
}
