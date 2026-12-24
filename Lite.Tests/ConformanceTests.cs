using System.Text.Json.Nodes;
using System.Text.Json;
using Lite.Conformance.Harness;
using Lite.Conformance.Profile;
using Lite.Conformance.Wpt;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

public static class ConformanceTests
{
    [Test]
    public static void WptCrashtests_RequireLoadAndDeferredPaint()
    {
        ConformanceServer.Start(cssRegressionMode: false);
        try
        {
            const string path = "lite/harness/crash-wait.html";
            var test = new WptCase(path, path, "crashtest", "window", false, false, []);
            var result = WptVisualPage.RunCrash(test);
            True(result.Passed, result.Detail);
            True(!WptVisualPage.RunCrash(test with { Path = "lite/harness/missing-crash-test.html" }).Passed);
            // Testdriver crashtests execute through the headless input bridge (Milestone 3):
            // the same load-and-deferred-paint protocol over the BrowserWindow path.
            True(WptVisualPage.RunCrash(test with { TestDriver = true }).Passed,
                 "testdriver crashtest loads and renders through the input bridge");
        }
        finally { ConformanceServer.Stop(); }
    }

    [Test]
    public static void WptReferences_UseAlternativePathsAndRejectCycles()
    {
        ConformanceServer.Start(cssRegressionMode: false);
        try
        {
            const string red = "lite/harness/reference-red.html";
            const string blue = "lite/harness/reference-blue.html";
            var test = new WptCase(red, red, "reftest", "window", false, false,
                [new("/" + blue, "=="), new("/" + red, "==")]);
            var result = WptRefTestRunner.Run(test, _ => null);
            True(result.Passed, result.Detail);
            True(result.Artifacts is { Count: >= 3 });
            True(!WptRefTestRunner.Run(test with { References = [new("/" + blue, "==")] }, _ => null).Passed);
            True(WptRefTestRunner.Run(test with { References = [new("/" + blue, "!=")] }, _ => null).Passed);
            True(!WptRefTestRunner.Run(test with { References = [new("/" + red, "==")] }, _ => test).Passed);
            True(!WptRefTestRunner.Run(test with { Path = "lite/harness/missing.html", References = [new("/lite/harness/also-missing.html", "==")] }, _ => null).Passed,
                "Two failed document loads must not compare as a passing blank page.");
            True(WptRefTestRunner.Run(test with
            {
                Options = new JsonObject { ["viewport_size"] = "320x240" },
                References = [new("/" + red, "==")]
            }, _ => null).Passed,
                "Reference documents inherit the root test viewport.");
            True(WptRefTestRunner.Run(test with { Path = "lite/harness/reference-wait.html", References = [new("/" + blue, "==")] }, _ => null).Passed,
                "TestRendered must release reftest-wait before comparison.");
        }
        finally { ConformanceServer.Stop(); }
    }

    [Test]
    public static void WptCatalog_IncludesVariantsWorkersReferencesAndManualTests()
    {
        var manifest = JsonNode.Parse("""
            {"version":9,"url_base":"/","items":{
              "testharness":{"html":{"sample.any.js":["hash",["html/sample.any.html?one",{}],
                ["html/sample.any.worker.html?one",{"timeout":"long","testdriver":true}]]}},
              "reftest":{"html":{"paint.html":["hash",[null,[["/html/reference.html","=="],["/html/not.html","!="]],{}]]}},
              "manual":{"html":{"input-manual.html":["hash",[null,{}]]}},
              "crashtest":{"html":{"layout-crash.html":["hash",[null,{}]]}},
              "support":{"html":{"reference.html":["hash",[]]}}
            }}
            """)!.AsObject();
        var catalog = WptCatalog.Parse(manifest);
        Equal(5, catalog.Count);
        var worker = catalog.Single(c => c.Context == "dedicatedworker");
        Equal("html/sample.any.js", worker.Source);
        True(worker.LongTimeout && worker.TestDriver);
        Equal(2, catalog.Single(c => c.Kind == "reftest").References.Count);
        True(catalog.Any(c => c.Kind == "manual"));
        True(catalog.Any(c => c.Kind == "crashtest"));
        True(!WptCatalog.ValidPath("html/%2e%2e/test.html"));
        True(!WptCatalog.ValidPath("C:/outside.html"));
    }

    [Test]
    public static void MixedEvidence_RequiresEveryReviewedTargetAssertion()
    {
        var review = JsonNode.Parse("""
            {"classification":"mixed","assertionInventoryComplete":true,"assertions":[
              {"name":"required","classification":"included","reason":"HTML 5.0 obligation"},
              {"name":"later","classification":"post-target","reason":"Introduced after target"}]}
            """)!.AsObject();
        var evidence = Pass() with { Outcome = "fail", Subtests = [new("required", 0, null), new("later", 1, "unsupported")] };
        True(ExecutionEvidence.HasPassingEvidence([evidence], "wpt", evidence.Path, "required", true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence], "wpt", evidence.Path, "later", true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence with { HarnessStatus = 2 }], "wpt", evidence.Path, null, true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence with { Outcome = "timeout" }], "wpt", evidence.Path, null, true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence with { Subtests = [new("required", 0, null), new("later", 2, "timeout")] }], "wpt", evidence.Path, null, true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence with { Subtests = [new("required", 0, null)] }], "wpt", evidence.Path, null, true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence with { Subtests = [new("required", 1, null), new("later", 0, null)] }], "wpt", evidence.Path, null, true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence with { Subtests = [new("required", 0, null), new("unknown", 0, null)] }], "wpt", evidence.Path, null, true, review));
        True(!ExecutionEvidence.HasPassingEvidence([evidence], "wpt", evidence.Path, null, true, review, "dedicatedworker"));
        True(!ExecutionEvidence.HasPassingEvidence([evidence], "wpt", evidence.Path, null, true, review, "window", "reftest"));
    }

    [Test]
    public static void WptBaseline_LoadsReviewedPassListAndRejectsMissingFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lite-baseline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var list = Path.Combine(directory, "passes.txt");
            File.WriteAllText(list, "# reviewed\n\n  dom/a.html  \nhtml/b.html\n");
            var passes = WptRunner.LoadBaselinePasses(list);
            Equal(2, passes.Count);
            True(passes.Contains("dom/a.html"));
            True(passes.Contains("html/b.html"));
            True(Throws<InvalidDataException>(() => WptRunner.LoadBaselinePasses(Path.Combine(directory, "missing.txt"))));
            File.WriteAllText(list, "# only comments\n");
            True(Throws<InvalidDataException>(() => WptRunner.LoadBaselinePasses(list)));
        }
        finally { Directory.Delete(directory, recursive: true); }

        static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }
    }

    [Test]
    public static void WptBaseline_ChecksOnlyListedPathsAndShardCoverage()
    {
        static TestEvidence Outcome(string path, string outcome) =>
            new("wpt", path, outcome, outcome, [new("assertion", outcome == "pass" ? 0 : 1, null)]);
        var baseline = new HashSet<string>(StringComparer.Ordinal) { "a.html", "b.html" };
        var entries = new[] { "a.html", "b.html", "c.html" };
        Equal(0, WptRunner.CheckBaseline(entries,
            [Outcome("a.html", "pass"), Outcome("b.html", "pass"), Outcome("c.html", "fail")], baseline));
        Equal(1, WptRunner.CheckBaseline(entries,
            [Outcome("a.html", "fail"), Outcome("b.html", "pass"), Outcome("c.html", "pass")], baseline));
        Equal(1, WptRunner.CheckBaseline(entries,
            [Outcome("a.html", "pass"), Outcome("c.html", "pass")], baseline));
        Equal(2, WptRunner.CheckBaseline(["c.html"], [Outcome("c.html", "pass")], baseline));
    }

    [Test]
    public static void WptBaseline_SelectsVariantsAndReportsPathsOutsideTheQueue()
    {
        var baseline = new HashSet<string>(StringComparer.Ordinal) { "a.html?1-1000", "b.html", "gone.html" };
        var selected = WptRunner.SelectBaseline(["a.html?1-1000", "a.html?1001-last", "b.html", "c.html"],
            baseline, out var unqueued);
        Equal("a.html?1-1000|b.html", string.Join('|', selected));
        Equal("gone.html", string.Join('|', unqueued));
    }

    [Test]
    public static void ShardSpec_WeightedSplitCoversEveryPathOnceAndBalances()
    {
        var paths = Enumerable.Range(0, 500).Select(i => $"t{i:D3}.html").ToArray();
        long Weight(string path) => int.Parse(path[1..4]) is var i && i % 25 == 0 ? 60_000 + i : 500;
        var shards = Enumerable.Range(0, 7).Select(i => new ShardSpec(i, 7).ApplyWeighted(paths, Weight)).ToArray();
        Equal(string.Join('|', paths), string.Join('|', shards.SelectMany(s => s).OrderBy(p => p, StringComparer.Ordinal)));
        // The input order must not change the split: every runner computes it alone.
        Equal(string.Join('|', shards[3]), string.Join('|',
            new ShardSpec(3, 7).ApplyWeighted(Enumerable.Reverse(paths).ToArray(), Weight).OrderBy(p => p, StringComparer.Ordinal)));
        var loads = shards.Select(s => s.Sum(Weight)).ToArray();
        True(loads.Max() - loads.Min() <= 60_500, string.Join(',', loads));
        Equal(500, ShardSpec.All.ApplyWeighted(paths, Weight).Count);
    }

    [Test]
    public static void ManualEvidence_RequiresArtifactsAndRejectsTampering()
    {
        var identity = ExecutionEvidence.CaptureIdentity();
        var root = ConformancePaths.EnsureArtifacts();
        var id = Guid.NewGuid().ToString("N");
        var attachment = Path.Combine(root, id + ".txt");
        var path = Path.Combine(root, id + ".json");
        try
        {
            File.WriteAllText(attachment, "Observed native keyboard navigation.");
            var test = new TestEvidence("manual", "keyboard/tab", "pass", "Observed", [new("tab order", 0, null)],
                Kind: "manual", Artifacts: [ExecutionEvidence.Artifact(attachment, "observation")],
                Manual: new("tester", "keyboard/tab", "Windows x64 native host", DateTimeOffset.UtcNow.ToString("O")));
            var report = new EvidenceReport(ExecutionEvidence.FormatVersion, identity, DateTimeOffset.UtcNow.AddMinutes(-1).ToString("O"),
                DateTimeOffset.UtcNow.ToString("O"), true, [test]);
            File.WriteAllText(path, JsonSerializer.Serialize(report, ExecutionEvidence.JsonOptions));
            Equal(1, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
            var missingContext = JsonSerializer.SerializeToNode(report, ExecutionEvidence.JsonOptions)!;
            missingContext["tests"]![0]!.AsObject().Remove("context");
            File.WriteAllText(path, missingContext.ToJsonString());
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
            File.WriteAllText(path, JsonSerializer.Serialize(report with { Tests = [test with { Suite = "wpt", Manual = null }] }, ExecutionEvidence.JsonOptions));
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
            File.WriteAllText(path, JsonSerializer.Serialize(report, ExecutionEvidence.JsonOptions));
            File.WriteAllText(attachment, "changed");
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
            File.WriteAllText(path, JsonSerializer.Serialize(report with { Tests = [test with { Manual = null, Artifacts = [] }] }, ExecutionEvidence.JsonOptions));
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
            File.WriteAllText(path, JsonSerializer.Serialize(report with { FormatVersion = 2 }, ExecutionEvidence.JsonOptions));
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
        }
        finally { File.Delete(path); File.Delete(attachment); }
    }

    private static TestEvidence Pass(string name = "required") => new("wpt", "html/test.html", "pass", "ok", [new(name, 0, null)], 0, "upstream-wpt");

    [Test]
    public static void Evidence_RequiresMatchingPassingAssertions()
    {
        True(ExecutionEvidence.HasPassingEvidence([Pass()], "wpt", "html/test.html", "required"));
        True(!ExecutionEvidence.HasPassingEvidence([Pass()], "wpt", "html/test.html", "different"));
        True(!ExecutionEvidence.HasPassingEvidence([Pass()], "wpt", "html/other.html", null));
        True(!ExecutionEvidence.HasPassingEvidence([Pass() with { HarnessStatus = 2 }], "wpt", "html/test.html", null));
        True(!ExecutionEvidence.HasPassingEvidence([Pass(), Pass() with { Outcome = "timeout" }], "wpt", "html/test.html", null));
        True(!ExecutionEvidence.HasPassingEvidence([Pass() with { Subtests = [] }], "wpt", "html/test.html", null));
        True(!ExecutionEvidence.HasPassingEvidence([Pass() with { Environment = "local" }], "wpt", "html/test.html", null, requireUpstream: true));
    }

    [Test]
    public static void Evidence_RejectsStaleAndIncompleteReports()
    {
        var identity = ExecutionEvidence.CaptureIdentity();
        var path = Path.Combine(ConformancePaths.EnsureArtifacts(), $"evidence-test-{Guid.NewGuid():N}.json");
        try
        {
            var report = new EvidenceReport(ExecutionEvidence.FormatVersion, identity, DateTime.UtcNow.ToString("O"), DateTime.UtcNow.ToString("O"), true, [Pass()]);
            File.WriteAllText(path, JsonSerializer.Serialize(report, ExecutionEvidence.JsonOptions));
            var blockers = new List<string>();
            Equal(1, ExecutionEvidence.ReadCurrent([path], identity, blockers).Count);
            Equal(0, blockers.Count);
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity with { SourceSha256 = "different" }, blockers).Count);
            True(blockers.Any(b => b.StartsWith("stale-or-incomplete-evidence:")));
            File.WriteAllText(path, JsonSerializer.Serialize(report with { Completed = false }, ExecutionEvidence.JsonOptions));
            Equal(0, ExecutionEvidence.ReadCurrent([path], identity, []).Count);
        }
        finally { File.Delete(path); }
    }

    [Test]
    public static void HtmlSectionReview_CannotOmitSectionsOrUseCompleteFlagAlone()
    {
        // The guard runs against the REAL profile (the section mapping's requirement ids must
        // resolve) and the REAL reviewed index: the clean evaluation carries zero blockers,
        // and reviewComplete alone can never clear a blanked review.
        var profile = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest(ExecutionEvidence.ProfileFile)))!.AsObject();
        var inventory = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest(HtmlSectionInventory.FileName)))!.AsObject();
        var errors = new List<string>();
        var clean = HtmlSectionInventory.Evaluate(inventory, profile, errors);
        Equal(0, errors.Count);
        Equal(0, clean.Count);
        // A single blanked review re-blocks readiness even with the flag set.
        var firstSection = inventory["sections"]!.AsArray().OfType<JsonObject>().First();
        var savedClassification = firstSection["classification"]!.GetValue<string>();
        firstSection["classification"] = "unreviewed";
        inventory["reviewComplete"] = true;
        True(HtmlSectionInventory.Evaluate(inventory, profile, errors)
            .Any(b => b.StartsWith("html5-unreviewed-sections:")));
        firstSection["classification"] = savedClassification;
        // Omitting a section breaks the pinned index hash — omissions are detected mechanically.
        inventory["sections"]!.AsArray().RemoveAt(0);
        HtmlSectionInventory.Evaluate(inventory, profile, errors);
        True(errors.Any(e => e.Contains("index differs")));
    }

    [Test]
    public static void Html5Contract_Uses2014ClausesAndDoesNotCountExtensions()
    {
        var profile = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest(ExecutionEvidence.ProfileFile)))!.AsObject();
        var inventory = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest(HtmlSectionInventory.FileName)))!.AsObject();
        Equal("https://www.w3.org/TR/2014/REC-html5-20141028/", HtmlSectionInventory.Target);
        Equal(762, inventory["sections"]!.AsArray().Count);
        var sections = inventory["sections"]!.AsArray().OfType<JsonObject>()
            .ToDictionary(s => s["clause"]!.GetValue<string>());
        var requirements = profile["requirements"]!.AsArray().OfType<JsonObject>()
            .Where(r => r["specification"]!.GetValue<string>() == "html5" && r["applicability"]!.GetValue<string>() == "included").ToArray();
        foreach (var requirement in requirements)
        {
            var clause = requirement["clause"]!.GetValue<string>().Split(' ')[0];
            if (requirement["id"]!.GetValue<string>().StartsWith("html5.dependency.", StringComparison.Ordinal))
            {
                // An external pinned dependency (for example the HTML Editing APIs draft) is not a REC
                // section: its clause names the dependency and its URL is the pinned draft, not the REC
                // anchor. The namespace is explicit, and readiness requires these ids through
                // coverage.html5RequiredDependencies, so nothing here can smuggle an extension in.
                Equal("Dependency:", clause);
                continue;
            }
            True(sections.ContainsKey(clause), $"Unmapped HTML5 clause: {clause}");
            Equal(sections[clause]["url"]!.GetValue<string>(), requirement["url"]!.GetValue<string>());
        }
        True(requirements.Any(r => r["clause"]!.GetValue<string>() == "5.7")); // Application cache.
        True(requirements.Any(r => r["clause"]!.GetValue<string>() == "4.10.12")); // keygen.
        var reviews = HtmlApplicability.Read()["tests"]!.AsArray().OfType<JsonObject>().ToArray();
        var details = reviews.Where(r => r["path"]!.GetValue<string>().StartsWith("lite/html5/details-", StringComparison.Ordinal)).ToArray();
        Equal(2, details.Length);
        True(details.All(r => !HtmlApplicability.IsIncluded(r)));
        True(HtmlApplicability.IsIncluded(reviews.Single(r => r["path"]!.GetValue<string>() == "lite/html5/iframe-initial-document.html")));
        // A mutating caller takes its own parse: Read() hands out the shared, cached inventory.
        var invalid = HtmlApplicability.ReadFresh();
        invalid["target"] = "https://www.w3.org/TR/2018/WD-html53-20181018/";
        var errors = new List<string>();
        HtmlApplicability.Validate(invalid, errors);
        True(errors.Count > 0);
    }

    [Test]
    public static void HtmlEvidence_RequiresEveryDeclaredVariant()
    {
        const string path = "lite/harness/variants.window.js";
        var one = Pass() with { Path = path + "?one" };
        var two = Pass() with { Path = path + "?two" };
        True(!ProfileRunner.HasMappedEvidence([one], "wpt", path, "required"));
        True(ProfileRunner.HasMappedEvidence([one, two], "wpt", path, "required"));
    }

    [Test]
    public static void Fetch_UsesItsOwningDocumentBaseUrl()
    {
        ConformanceServer.Start();
        try
        {
            var first = Parser.ParseChildPage("<!doctype html><base href='/lite/harness/owner-a/'>", true,
                ConformanceServer.BaseUrl + "/first.html", 400, 200);
            var second = Parser.ParseChildPage("<!doctype html><base href='/lite/harness/owner-b/'>", true,
                ConformanceServer.BaseUrl + "/second.html", 400, 200);
            foreach (var page in new[] { first, second })
                page.Engine.RawEngine.Execute("fetch('value.txt').then(function(r){return r.text();}).then(function(t){globalThis.__fetched=t.trim();});");
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline &&
                   (first.Engine.RawEngine.GetValue("__fetched").IsUndefined() || second.Engine.RawEngine.GetValue("__fetched").IsUndefined()))
            {
                first.Engine.DrainTasks();
                second.Engine.DrainTasks();
                Thread.Sleep(10);
            }
            Equal("owner A", first.Engine.RawEngine.GetValue("__fetched").ToString());
            Equal("owner B", second.Engine.RawEngine.GetValue("__fetched").ToString());
        }
        finally { ConformanceServer.Stop(); }
    }

    private static JsonObject Profile() => JsonNode.Parse("""
        {"coverage":{"html5ClauseInventoryComplete":true,"html5TestInventoryComplete":true,"html5RequiredDependencies":[]},
         "requirements":[
          {"id":"html5.test","specification":"html5","applicability":"included","status":"implemented",
           "tests":[{"suite":"wpt","path":"html/test.html","assertion":"required"}]},
          {"id":"html5.chrome","specification":"html5","applicability":"excluded","status":"profile-excluded","tests":[]},
          {"id":"css21.unrelated","specification":"css21","applicability":"included","status":"failing","tests":[]}]}
        """)!.AsObject();

    [Test]
    public static void HtmlReadiness_SeparatesExplicitExclusionsAndUnrelatedStandards()
    {
        Equal(0, ProfileRunner.EvaluateHtmlReadiness(Profile(), [Pass()]).Count);
        True(ProfileRunner.EvaluateHtmlReadiness(Profile(), []).Count > 0);
        var profile = Profile();
        profile["coverage"]!["html5ClauseInventoryComplete"] = false;
        True(ProfileRunner.EvaluateHtmlReadiness(profile, [Pass()]).Contains("html5-clause-inventory-incomplete"));
        profile = Profile();
        profile["coverage"]!["html5RequiredDependencies"]!.AsArray().Add("css21.unrelated");
        True(ProfileRunner.EvaluateHtmlReadiness(profile, [Pass()]).Any(b => b.Contains("css21.unrelated")));
    }

    [Test]
    public static void WptMetadata_PreservesScriptsVariantsAndWindowApplicability()
    {
        var metadata = WptMetadata.Parse("// META: script=../helper.js\n// META: variant=?one\n// META: variant=?two\n// META: timeout=long\n// META: global=window,dedicatedworker\n");
        Equal(2, metadata.Variants.Count);
        True(metadata.Window && metadata.LongTimeout);
        Contains("../helper.js", metadata.Wrapper("/test.any.js"));
        Equal("test.any.html?one", WptMetadata.UrlPath("test.any.js?one"));
        Equal("test.window.html#two", WptMetadata.UrlPath("test.window.js#two"));
        True(!WptMetadata.Parse("// META: global=dedicatedworker\n").Window);
        var html = WptMetadata.Parse("<meta content='?a&amp;b' name='variant'><meta name=timeout content=long>");
        Equal("?a&b", html.Variants.Single());
        True(html.LongTimeout);
    }

    [Test]
    public static void WptReport_RejectsEmptyAndHarnessFailure()
    {
        True(!WptRunner.ParseReport("{\"status\":0,\"tests\":[]}").Passed);
        True(!WptRunner.ParseReport("{\"status\":2,\"tests\":[{\"name\":\"x\",\"status\":0}]}").Passed);
        var result = WptRunner.ParseReport("{\"status\":0,\"tests\":[{\"name\":\"x\",\"status\":0},{\"name\":\"y\",\"status\":1,\"message\":\"broken\"}]}");
        Equal(2, result.Subtests!.Count);
        Equal("broken", result.Subtests[1].Message);
        True(!result.Passed);
    }

    [Test]
    public static void ServerPaths_CannotEscapeTestRoots()
    {
        True(ConformanceServer.ResolveFile("../../Directory.Packages.props") is null);
        True(ConformanceServer.ResolveFile("../Profile/lite-html5-css21-es2020-profile.json") is null);
    }

    [Test]
    public static void WptWorker_RetriesACrashButNotAnExpiredBudget()
    {
        var retries = 0;
        WptRunner.RunResult Isolated() { retries++; return new(WptRunner.Cat.Crash, "isolated", 0, 0); }
        var timeout = WptRunner.AfterWorkerFailure(deadlineExpired: true, 300_000, Isolated);
        True(timeout.Cat == WptRunner.Cat.Timeout, timeout.Cat.ToString());
        True(timeout.Detail.Contains("300000 ms", StringComparison.Ordinal), timeout.Detail);
        Equal(0, retries);
        Equal("isolated", WptRunner.AfterWorkerFailure(deadlineExpired: false, 300_000, Isolated).Detail);
        Equal(1, retries);
    }

    [Test]
    public static void WptWorker_ContainsLoadHangsAndRejectsChildReports()
    {
        ConformanceServer.Start();
        try
        {
            foreach (var fixture in new[] { "hangs-during-load", "child-report-only" })
            {
                var path = $"lite/harness/{fixture}.html";
                var outcome = WptRunner.RunIsolated(path, $"{ConformanceServer.BaseUrl}/{path}", 4000);
                True(outcome.Cat == WptRunner.Cat.Timeout, $"{fixture}: expected timeout, got {outcome.Cat}: {outcome.Detail}");
            }
            True(WptRunner.RunIsolated("lite/smoke.html", $"{ConformanceServer.BaseUrl}/lite/smoke.html", 20_000).Passed,
                "A timed-out worker must not prevent a subsequent test from passing.");
        }
        finally { ConformanceServer.Stop(); }
    }

    [Test]
    public static void DpiOptions_ScaleTheRenderInsteadOfRefusing()
    {
        ConformanceServer.Start(cssRegressionMode: false);
        try
        {
            // The seam: a scaled render rasterizes scale× the CSS viewport with layout
            // unchanged — the 100px CSS box paints 200 device px at dpr 2.
            var (scaled, _, _, _, _, _) = WptVisualPage.Render("lite/harness/dpi-scale.html", scale: 2f);
            using (scaled)
            {
                Equal(1600, scaled.Width);
                Equal(1200, scaled.Height);
                Equal(200 * 200, CountRed(scaled));
            }
            var (unit, _, _, _, _, _) = WptVisualPage.Render("lite/harness/dpi-scale.html");
            using (unit)
            {
                Equal(800, unit.Width);
                Equal(100 * 100, CountRed(unit));
            }

            // Option parsing: dpr wins over dpi, strings parse, junk and absence are scale 1.
            var (dprScale, dprNote) = WptVisualPage.DeviceScale(new JsonObject { ["dpr"] = 2, ["dpi"] = 96 });
            True(dprScale == 2f && dprNote.Contains("dpr=2"), $"{dprScale} {dprNote}");
            var (dpiScale, dpiNote) = WptVisualPage.DeviceScale(new JsonObject { ["dpi"] = "192" });
            True(dpiScale == 2f && dpiNote.Contains("dpi=192"), $"{dpiScale} {dpiNote}");
            True(WptVisualPage.DeviceScale(new JsonObject { ["dpi"] = "nonsense" }).Scale == 1f);
            True(WptVisualPage.DeviceScale(new JsonObject { ["dpr"] = 0 }).Scale == 1f);
            True(WptVisualPage.DeviceScale(null).Scale == 1f);

            // The visual runners execute DPI-flagged cases instead of refusing them, and the
            // evidence names what was honored.
            const string path = "lite/harness/dpi-scale.html";
            var crash = WptVisualPage.RunCrash(new WptCase(path, path, "crashtest", "window", false, false, [],
                new JsonObject { ["dpr"] = 2 }));
            True(crash.Passed, crash.Detail);
            True(crash.Detail.Contains("dpr=2"), crash.Detail);
            var self = WptVisualPage.RunSelfTest(new WptCase(path, path, "selftest", "window", false, false, [],
                new JsonObject { ["dpi"] = "192" }));
            True(self.Cat != WptRunner.Cat.Unsupported, self.Detail);

            // The root test's device scale governs the whole reference graph; a target with its
            // own DPI option is superseded, and the evidence note says so.
            var reftest = new WptCase(path, path, "reftest", "window", false, false,
                [new("/lite/harness/dpi-scale-ref.html", "==")], new JsonObject { ["dpr"] = 2 });
            var result = WptRefTestRunner.Run(reftest, _ => null);
            True(result.Passed && result.Detail.Contains("dpr=2"), result.Detail);
            var superseded = WptRefTestRunner.Run(reftest with
            {
                Options = new JsonObject { ["dpi"] = 96 },
                References = [new("/lite/harness/dpi-scale-ref.html", "==")],
            }, p => p == "lite/harness/dpi-scale-ref.html"
                ? new WptCase(p, p, "reftest", "window", false, false, [], new JsonObject { ["dpr"] = 2 })
                : null);
            True(superseded.Passed && superseded.Detail.Contains("superseded"), superseded.Detail);

            // A scaled pair whose bitmaps cannot line up must fail, never pass: the diff
            // rejects mismatched dimensions outright.
            using var small = new SkiaSharp.SKBitmap(10, 10);
            using var large = new SkiaSharp.SKBitmap(20, 20);
            True(!PixelDiff.Compare(large, small, tolerance: 255, pixelBudget: 1000).Match);
        }
        finally { ConformanceServer.Stop(); }
    }

    [Test]
    public static void OneRowShiftAllowance_AcceptsExactlyOneDeviceRowAndNothingElse()
    {
        // Batch-10 ruling row 9 (numbers-units-011): the vertical mirror of the column
        // allowance — a band that sits one device row away is the same layout, anything more
        // is a different one.
        var navy = new SkiaSharp.SKColor(0, 0, 128);
        var white = new SkiaSharp.SKColor(255, 255, 255);
        SkiaSharp.SKColor[] Bar(int offset, SkiaSharp.SKColor? tone = null)
        {
            var pixels = new SkiaSharp.SKColor[20 * 10];
            for (int y = 0; y < 10; y++)
                for (int x = 0; x < 20; x++)
                    pixels[y * 20 + x] = y >= 3 + offset && y < 5 + offset ? tone ?? navy : white;
            return pixels;
        }
        using var expected = new SkiaSharp.SKBitmap(20, 10);
        expected.Pixels = Bar(0);
        using var oneRow = new SkiaSharp.SKBitmap(20, 10);
        oneRow.Pixels = Bar(1);
        using var twoRows = new SkiaSharp.SKBitmap(20, 10);
        twoRows.Pixels = Bar(2);
        using var otherTone = new SkiaSharp.SKBitmap(20, 10);
        otherTone.Pixels = Bar(1, new SkiaSharp.SKColor(0, 128, 0));

        True(!PixelDiff.Compare(expected, oneRow, tolerance: 0, pixelBudget: 0).Match,
            "a one-row move is not equal without the allowance");
        True(PixelDiff.CompareOneRowShift(expected, oneRow, -1, tolerance: 0, pixelBudget: 0).Match,
            "the allowance matches a one-row move");
        True(!PixelDiff.CompareOneRowShift(expected, oneRow, 1, tolerance: 0, pixelBudget: 0).Match,
            "the allowance only matches the direction that lines the ink up");
        True(!PixelDiff.CompareOneRowShift(expected, twoRows, -1, tolerance: 0, pixelBudget: 0).Match,
            "a two-row move is a different layout");
        True(!PixelDiff.CompareOneRowShift(expected, otherTone, -1, tolerance: 0, pixelBudget: 0).Match,
            "a different tone is not a move");
        True(PixelDiff.CompareOneRowShift(expected, expected, 1, tolerance: 0, pixelBudget: 0).Match,
            "identical renders differ by no ink to move");
    }

    [Test]
    public static void OneColumnShiftAllowance_AcceptsExactlyOneDeviceColumnAndNothingElse()
    {
        // The governed allowance behind the CSS1 c55xx "HI" references: a bar that sits one
        // device column away is the same layout, anything more is a different one.
        var navy = new SkiaSharp.SKColor(0, 0, 128);
        var white = new SkiaSharp.SKColor(255, 255, 255);
        SkiaSharp.SKColor[] Bar(int offset, SkiaSharp.SKColor? tone = null)
        {
            var pixels = new SkiaSharp.SKColor[20 * 10];
            for (int y = 0; y < 10; y++)
                for (int x = 0; x < 20; x++)
                    pixels[y * 20 + x] = x >= 5 + offset && x < 7 + offset ? tone ?? navy : white;
            return pixels;
        }
        using var expected = new SkiaSharp.SKBitmap(20, 10);
        expected.Pixels = Bar(0);
        using var oneColumn = new SkiaSharp.SKBitmap(20, 10);
        oneColumn.Pixels = Bar(1);
        using var twoColumns = new SkiaSharp.SKBitmap(20, 10);
        twoColumns.Pixels = Bar(2);
        using var otherTone = new SkiaSharp.SKBitmap(20, 10);
        otherTone.Pixels = Bar(1, new SkiaSharp.SKColor(0, 128, 0));

        True(!PixelDiff.Compare(expected, oneColumn, tolerance: 0, pixelBudget: 0).Match,
            "a one-column move is not equal without the allowance");
        True(PixelDiff.CompareOneColumnShift(expected, oneColumn, -1, tolerance: 0, pixelBudget: 0).Match,
            "the allowance matches a one-column move");
        True(!PixelDiff.CompareOneColumnShift(expected, oneColumn, 1, tolerance: 0, pixelBudget: 0).Match,
            "the allowance only matches the direction that lines the ink up");
        True(!PixelDiff.CompareOneColumnShift(expected, twoColumns, -1, tolerance: 0, pixelBudget: 0).Match,
            "a two-column move is a different layout");
        True(!PixelDiff.CompareOneColumnShift(expected, otherTone, -1, tolerance: 0, pixelBudget: 0).Match,
            "a different tone is not a move");
        True(PixelDiff.CompareOneColumnShift(expected, expected, 1, tolerance: 0, pixelBudget: 0).Match,
            "identical renders differ by no ink to move");
    }

    [Test]
    public static void CoverageUnderlayerAllowance_AcceptsOnlyEdgeDarkening()
    {
        // Batch-10 ruling row 2 (vertical-align-sub/super-001): text painted over text may show
        // the underlayer through the covering ink's antialiased edges. Every differing pixel must
        // be the expected darkened channel-wise, off the page background, and outside
        // full-coverage interiors; anything brighter, on the background, or interior still fails.
        var white = new SkiaSharp.SKColor(255, 255, 255);
        var green = new SkiaSharp.SKColor(0, 128, 0);
        var darker = new SkiaSharp.SKColor(0, 100, 0);
        // expected: a 6x6 green block (x/y 2..7) on white; interior = x/y 3..6.
        SkiaSharp.SKColor[] Render(bool darkenRing = false, bool brightenRing = false,
            bool darkenInterior = false, bool darkenBackground = false)
        {
            var pixels = new SkiaSharp.SKColor[10 * 10];
            for (int y = 0; y < 10; y++)
                for (int x = 0; x < 10; x++)
                {
                    bool ink = x >= 2 && x <= 7 && y >= 2 && y <= 7;
                    bool interior = x >= 3 && x <= 6 && y >= 3 && y <= 6;
                    var c = ink ? green : white;
                    if (darkenRing && ink && !interior) c = darker;
                    if (brightenRing && ink && !interior) c = new SkiaSharp.SKColor(0, 200, 0);
                    if (darkenInterior && interior) c = darker;
                    if (darkenBackground && !ink) c = new SkiaSharp.SKColor(200, 200, 200);
                    pixels[y * 10 + x] = c;
                }
            return pixels;
        }
        using var expected = new SkiaSharp.SKBitmap(10, 10);
        expected.Pixels = Render();
        using var edgeDarkened = new SkiaSharp.SKBitmap(10, 10);
        edgeDarkened.Pixels = Render(darkenRing: true);
        using var brightened = new SkiaSharp.SKBitmap(10, 10);
        brightened.Pixels = Render(brightenRing: true);
        using var interiorDarkened = new SkiaSharp.SKBitmap(10, 10);
        interiorDarkened.Pixels = Render(darkenInterior: true);
        using var backgroundDarkened = new SkiaSharp.SKBitmap(10, 10);
        backgroundDarkened.Pixels = Render(darkenBackground: true);

        True(!PixelDiff.Compare(expected, edgeDarkened, tolerance: 0, pixelBudget: 0).Match,
            "edge darkening is not equal without the allowance");
        True(PixelDiff.CompareCoverageUnderlayer(expected, edgeDarkened, tolerance: 0).Match,
            "the allowance matches an underlayer showing through the covering ink's edges");
        True(!PixelDiff.CompareCoverageUnderlayer(expected, brightened, tolerance: 0).Match,
            "a pixel brighter than the expected in any channel still fails");
        True(!PixelDiff.CompareCoverageUnderlayer(expected, interiorDarkened, tolerance: 0).Match,
            "a differing pixel inside a full-coverage interior still fails");
        True(!PixelDiff.CompareCoverageUnderlayer(expected, backgroundDarkened, tolerance: 0).Match,
            "a differing pixel on the page background (underlayer fully visible) still fails");
        True(PixelDiff.CompareCoverageUnderlayer(expected, expected, tolerance: 0).Match,
            "identical renders have no differing pixel to disallow");
    }

    [Test]
    public static void FaintFringeComparison_AcceptsOnlyBoundedFaintPixelsHuggingAnIdenticalEdge()
    {
        // User ruling 2026-12-21 (row-13 follow-up, white-space-collapsing-breaks-001): a hinted
        // glyph's antialiased edge may bleed a fraction of a device pixel past an integer box
        // edge the reference's ink keeps inside. Every differing pixel must be faint (largest
        // channel deviation ≤ 38/255 — derived from the measured 31/255 fringe at (7,63) with
        // headroom for rasterizer rounding) and must 4-adjoin a pixel identical in both renders
        // whose expected colour steps from the fringe pixel's expected colour (the otherwise
        // identical edge it hugs); at most 4 differing pixels. Anything else still fails.
        var white = new SkiaSharp.SKColor(255, 255, 255);
        var green = new SkiaSharp.SKColor(0, 128, 0);
        var fringe = new SkiaSharp.SKColor(224, 240, 224); // the measured (7,63): delta 31/255
        // expected: white page with a green box at columns 8..15, rows 2..7 (left edge col 8).
        SkiaSharp.SKColor[] Box(params (int X, int Y, SkiaSharp.SKColor C)[] extra)
        {
            var pixels = new SkiaSharp.SKColor[20 * 10];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = white;
            for (var y = 2; y <= 7; y++)
                for (var x = 8; x <= 15; x++) pixels[y * 20 + x] = green;
            foreach (var (x, y, c) in extra) pixels[y * 20 + x] = c;
            return pixels;
        }
        SkiaSharp.SKBitmap Render(SkiaSharp.SKColor[] pixels)
        {
            var bmp = new SkiaSharp.SKBitmap(20, 10);
            bmp.Pixels = pixels;
            return bmp;
        }
        using var expected = Render(Box());
        using var valid = Render(Box((7, 4, fringe)));
        using var strong = Render(Box((7, 4, green)));
        using var aboveBound = Render(Box((7, 4, new SkiaSharp.SKColor(210, 230, 210)))); // delta 45
        using var isolated = Render(Box((2, 2, fringe))); // faint, uniform white all around
        using var insideInk = Render(Box((9, 4, new SkiaSharp.SKColor(30, 150, 30)))); // faint, inside the green
        using var overBudget = Render(Box((7, 2, fringe), (7, 3, fringe), (7, 4, fringe), (7, 5, fringe), (7, 6, fringe)));

        True(!PixelDiff.Compare(expected, valid, tolerance: 0, pixelBudget: 0).Match,
            "the fringe pair is not equal without the allowance (the allowance is load-bearing)");
        True(PixelDiff.CompareFaintFringeAtEdge(expected, valid, 38, 4, tolerance: 0).Match,
            "the measured faint fringe hugging the identical edge column is accepted");
        True(!PixelDiff.CompareFaintFringeAtEdge(expected, strong, 38, 4, tolerance: 0).Match,
            "a strong-colour diff pixel (full ink) still fails");
        True(!PixelDiff.CompareFaintFringeAtEdge(expected, aboveBound, 38, 4, tolerance: 0).Match,
            "a fringe above the 38/255 coverage bound still fails");
        True(!PixelDiff.CompareFaintFringeAtEdge(expected, isolated, 38, 4, tolerance: 0).Match,
            "a faint pixel hugging no otherwise identical edge still fails");
        True(!PixelDiff.CompareFaintFringeAtEdge(expected, insideInk, 38, 4, tolerance: 0).Match,
            "a faint pixel inside uniform ink (no colour step at any neighbour) still fails");
        True(!PixelDiff.CompareFaintFringeAtEdge(expected, overBudget, 38, 4, tolerance: 0).Match,
            "more faint fringe pixels than the 4-pixel budget still fails");
        True(PixelDiff.CompareFaintFringeAtEdge(expected, expected, 38, 4, tolerance: 0).Match,
            "identical renders have no differing pixel to disallow");
    }

    [Test]
    public static void FaintFringeEdgeAllowance_ScopedToTheTwoRuledPathsWithExactGeometry()
    {
        // User ruling 2026-12-21 (row-13 follow-up): the runner-level allowance fires only for
        // the two ruled white-space-collapsing-breaks-001 root paths, only when the painted
        // element geometry — the border-box rects of every element painting a background or
        // border — is identical between the two renders, and only within the faint-fringe bounds.
        var white = new SkiaSharp.SKColor(255, 255, 255);
        var green = new SkiaSharp.SKColor(0, 128, 0);
        var fringe = new SkiaSharp.SKColor(224, 240, 224);
        const string ruledWpt = "css/CSS2/text/white-space-collapsing-breaks-001.xht";
        const string ruledOfficial = "css21-official/html4/white-space-collapsing-breaks-001.htm";

        SkiaSharp.SKBitmap Render(params (int X, int Y, SkiaSharp.SKColor C)[] extra)
        {
            var pixels = new SkiaSharp.SKColor[20 * 10];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = white;
            for (var y = 2; y <= 7; y++)
                for (var x = 8; x <= 15; x++) pixels[y * 20 + x] = green;
            foreach (var (x, y, c) in extra) pixels[y * 20 + x] = c;
            var bmp = new SkiaSharp.SKBitmap(20, 10);
            bmp.Pixels = pixels;
            return bmp;
        }
        Lite.Models.LayoutNode Tree(params (string Tag, string Style, SkiaSharp.SKRect Rect)[] boxes)
        {
            var root = new Lite.Models.LayoutNode(null, "HTML", "",
                Lite.Parser.ParseFragment("<div></div>")[0].Style);
            foreach (var (tag, style, rect) in boxes)
            {
                var node = new Lite.Models.LayoutNode(null, tag, "",
                    Lite.Parser.ParseFragment($"<div style=\"{style}\"></div>")[0].Style);
                node.Parent = root;
                node.Box = new Lite.Layout.BoxDimensions { ContentBox = rect };
                root.Children.Add(node);
            }
            return root;
        }
        using var expected = Render();
        using var valid = Render((7, 4, fringe));
        using var strong = Render((7, 4, green));
        using var aboveBound = Render((7, 4, new SkiaSharp.SKColor(210, 230, 210)));

        var greenRect = new SkiaSharp.SKRect(8, 50.3984f, 792, 82.3984f);
        bool Allow(string path, SkiaSharp.SKBitmap actual, Lite.Models.LayoutNode expectedRoot,
            Lite.Models.LayoutNode actualRoot, out string note) =>
            WptRefTestRunner.TryFaintFringeEdgeAllowance(path, expected, actual,
                expectedRoot, actualRoot, 0, out note);

        // expected: the reference's single green div. actual: the test's control(red) + cover(green)
        // nesting around the SAME rect (the rect set dedups), plus an anonymous #text fragment
        // sharing the cover's style object — §9.2.1.1: it paints no decoration of its own.
        var expectedTree = Tree(("DIV", "background-color: green", greenRect));
        var actualTree = Tree(("DIV", "background-color: red", greenRect),
            ("DIV", "background-color: green", greenRect));
        var anonymous = new Lite.Models.LayoutNode(null, "#text", " ", actualTree.Children[1].Style);
        anonymous.Parent = actualTree.Children[1];
        actualTree.Children[1].Children.Add(anonymous);

        True(Allow(ruledWpt, valid, expectedTree, actualTree, out var note) && note.Contains("faint fringe"),
            "the ruled WPT path with identical geometry and the measured fringe is accepted");
        True(Allow(ruledOfficial, valid, expectedTree, actualTree, out _),
            "the ruled official path is accepted too");
        True(!Allow("css/CSS2/text/white-space-collapsing-breaks-001-ref.xht", valid, expectedTree, actualTree, out _),
            "the shared reference path is not in scope");
        True(!Allow("css/CSS2/text/white-space-collapsing-breaks-002.xht", valid, expectedTree, actualTree, out _),
            "a sibling path is out of scope — with the allowance not applicable the strict verdict stands");
        True(!PixelDiff.Compare(expected, valid, tolerance: 0, pixelBudget: 0).Match,
            "the strict comparison fails on the fringe pair — the allowance is load-bearing");

        // Geometry mutations fail closed.
        var movedCover = Tree(("DIV", "background-color: red", greenRect),
            ("DIV", "background-color: green", new SkiaSharp.SKRect(9, 50.3984f, 793, 82.3984f)));
        True(!Allow(ruledWpt, valid, expectedTree, movedCover, out _),
            "a painted rect moved by one device pixel fails the geometry gate");
        var extraPainted = Tree(("DIV", "background-color: red", greenRect),
            ("DIV", "background-color: green", greenRect),
            ("DIV", "background-color: blue", new SkiaSharp.SKRect(100, 100, 120, 120)));
        True(!Allow(ruledWpt, valid, expectedTree, extraPainted, out _),
            "an extra painted element fails the geometry gate");
        True(!Allow(ruledWpt, valid, expectedTree, Tree(), out _),
            "no painted element on the actual side (ambiguous geometry) fails closed");
        True(!Allow(ruledWpt, valid, Tree(), Tree(), out _),
            "no painted element on either side fails closed");

        // Pixel mutations through the runner-level helper fail closed too.
        True(!Allow(ruledWpt, strong, expectedTree, actualTree, out _),
            "a strong-colour diff pixel still fails at the runner level");
        True(!Allow(ruledWpt, aboveBound, expectedTree, actualTree, out _),
            "a fringe above the coverage bound still fails at the runner level");
    }

    [Test]
    public static void FauxBoldFringeAllowance_AcceptsOnlyTheRuledSizeMatchedSymmetricFrame()
    {
        // Batch-10 ruling row 3 (font-weight-016): Skia's faux-bold widens the green run's ink
        // symmetrically around the white box that hides the red run, so the green peeks out as
        // a thin U-fringe instead of one narrow vertical line. The allowance accepts only a
        // render whose covered red ink reads 0 px, whose green fringe fits the covered run's
        // ink size + 2 device columns per side, and whose pixels form a thin symmetric frame.
        var white = new SkiaSharp.SKColor(255, 255, 255);
        var green = new SkiaSharp.SKColor(0, 128, 0);
        var red = new SkiaSharp.SKColor(255, 0, 0);
        var black = new SkiaSharp.SKColor(0, 0, 0);
        const int top = 10;
        const string path = "css/CSS2/fonts/font-weight-016.xht";
        var check = new Lite.Conformance.Css21.VisualCheck("solid-line", Color: "green", Dimension: "vertical");
        // The covered red run's ink dimensions come from the layout tree: 12x10, so the fringe
        // may extend to 16x14 (2 device columns per side). Exactly one red own-text run must exist.
        Lite.Models.LayoutNode Tree(int redRuns)
        {
            var style = Lite.Parser.ParseFragment("<div style=\"color: red\"></div>")[0].Style;
            var root = new Lite.Models.LayoutNode(null, "HTML", "", style);
            for (var i = 0; i < redRuns; i++)
            {
                var run = new Lite.Models.LayoutNode(null, "DIV", "500", style);
                run.OwnTextWidth = 12f;
                run.Box = new Lite.Layout.BoxDimensions { ContentBox = new SkiaSharp.SKRect(0, 0, 12, 10) };
                root.Children.Add(run);
            }
            return root;
        }
        // Renders are 40x40 on white; the ruled U-fringe is the left column x=4, the right
        // column x=17 and the bottom row y=25 (bbox (4,14)..(17,25) = 14x12, inside 16x14).
        SkiaSharp.SKBitmap Render(Action<SkiaSharp.SKColor[]> paint)
        {
            var pixels = new SkiaSharp.SKColor[40 * 40];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = white;
            paint(pixels);
            var bmp = new SkiaSharp.SKBitmap(40, 40);
            bmp.Pixels = pixels;
            return bmp;
        }
        void U(SkiaSharp.SKColor[] p, int l = 4, int r = 17, int t = 14, int b = 25, int leftWidth = 1, int rightWidth = 1)
        {
            for (var y = t; y <= b; y++)
                for (var x = l; x < l + leftWidth; x++) p[y * 40 + x] = green;
            for (var y = t; y <= b; y++)
                for (var x = r - rightWidth + 1; x <= r; x++) p[y * 40 + x] = green;
            for (var x = l; x <= r; x++) p[b * 40 + x] = green;
        }
        bool Allow(SkiaSharp.SKBitmap bmp, Lite.Models.LayoutNode tree, string at = path)
        {
            var components = Lite.Conformance.Css21.VisualChecks.Components(bmp, top, out _, keepThin: true);
            return Lite.Conformance.Css21.VisualChecks.TryRulingAllowance(check, bmp, top, tree, at, components, out _);
        }

        using var valid = Render(p => U(p));
        True(Allow(valid, Tree(1)), "the ruled U-fringe (red hidden, size-matched, symmetric) is accepted");

        using var redAbove = Render(p => { U(p); p[5 * 40 + 20] = red; });
        True(!Allow(redAbove, Tree(1)), "a red pixel anywhere in the render (even above the instructions) still fails");

        using var tooWide = Render(p => U(p, l: 2, r: 19));
        True(!Allow(tooWide, Tree(1)), "a fringe wider than the covered run + 2 columns per side still fails");

        using var asymmetric = Render(p => U(p, leftWidth: 2));
        True(!Allow(asymmetric, Tree(1)), "unequal left/right slivers (a one-sided spill) still fail");

        using var block = Render(p =>
        {
            for (var y = 20; y <= 25; y++)
                for (var x = 4; x <= 17; x++) p[y * 40 + x] = green;
        });
        True(!Allow(block, Tree(1)), "green ink inside the frame (not hugging the left/right/bottom edges) still fails");

        using var stray = Render(p => { U(p); p[30 * 40 + 30] = black; });
        True(!Allow(stray, Tree(1)), "stray non-green ink below the instructions still fails");

        True(!Allow(valid, Tree(1), at: "css/CSS2/fonts/font-weight-015.xht"),
            "the allowance is scoped to font-weight-016.xht only");
        True(!Allow(valid, Tree(2)), "two red own-text runs make the reference ambiguous and fail closed");
        True(!Allow(valid, Tree(0)), "no red own-text run in the layout tree fails closed");
    }

    [Test]
    public static void UserStyleSession_ReadsAnInlinePrerequisiteSheetOnlyFromItsStatedPre()
    {
        // html-precedence-004/005: the sheet is the text of the pre right after the statement.
        const string page = "<div class=\"instructions\">\n <p>For this test, set your user stylesheet to the following:</p>\n" +
            "<pre>\n/* User Stylesheet */\n#t .instructions { display: none; }\n#t &gt; .green { color: green; }\n</pre>\n</div>";
        var sheet = WptVisualPage.InlineUserSheet(page);
        True(sheet is not null && sheet.Contains("#t .instructions { display: none; }") && sheet.Contains("#t > .green"), sheet ?? "null");
        // No statement, a pre that is not right after it, or a pre holding markup: no sheet.
        True(WptVisualPage.InlineUserSheet("<pre>p { color: green }</pre>") is null);
        True(WptVisualPage.InlineUserSheet("<p>Set your user stylesheet to the following:</p><div>x</div><pre>p { }</pre>") is null);
        True(WptVisualPage.InlineUserSheet("<p>Set your user style sheet to the following:</p><pre><b>p</b> { }</pre>") is null);
        True(WptVisualPage.InlineUserSheet("<p>Set your user style sheet to the following:</p><pre>  </pre>") is null);
        // The two-word spelling reads too.
        True(WptVisualPage.InlineUserSheet("<p>Set your user style sheet to the following:</p>\n<pre>p { color: green }</pre>") == "p { color: green }");
    }

    [Test]
    public static void FuzzyBudgets_DecideTheComparisonBothWays()
    {
        ConformanceServer.Start(cssRegressionMode: false);
        try
        {
            const string path = "lite/harness/fuzzy-offset.html";
            WptCase Test(JsonObject? options) => new(path, path, "reftest", "window", false, false,
                [new("/lite/harness/fuzzy-offset-ref.html", "==")], options);

            // The pair differs by exactly 200 device pixels (the two 1px columns of the
            // 100px box), each by the full channel range — so maxDifference must sit below
            // the channel range for the pixel budget to count anything (255 would swallow
            // every difference and the budget would decide nothing).
            True(WptRefTestRunner.Run(Test(Fuzzy(32, 200)), _ => null).Passed);
            True(!WptRefTestRunner.Run(Test(Fuzzy(32, 199)), _ => null).Passed);
            // Without metadata the budget is zero — a differing pair must fail even though
            // one exists elsewhere; a default budget would let a broken harness pass it.
            True(!WptRefTestRunner.Run(Test(null), _ => null).Passed);
        }
        finally { ConformanceServer.Stop(); }

        static JsonObject Fuzzy(int maxDifference, int maxPixels) => new()
        {
            ["fuzzy"] = new JsonArray(new JsonArray(null,
                new JsonArray(new JsonArray(0, maxDifference), new JsonArray(0, maxPixels))))
        };
    }

    private static int CountRed(SkiaSharp.SKBitmap bitmap)
    {
        int red = 0;
        foreach (var pixel in bitmap.Pixels)
            if (pixel.Red == 255 && pixel.Green == 0 && pixel.Blue == 0) red++;
        return red;
    }
}
