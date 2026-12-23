using System.Text.Json.Nodes;
using Lite.Conformance.Css21;
using Lite.Extensions;
using Lite.Conformance.Harness;
using Lite.Conformance.Wpt;
using Lite.Layout;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

public static class Css21CoverageTests
{
    [Test]
    public static void SpecificationIndexes_RejectOmissionsEvenWhenMarkedComplete()
    {
        var index = Css21Inventory.Read("Profile/css21-sections.json");
        Css21Inventory.ValidateIndex(index, properties: false);
        index["reviewComplete"] = true;
        index["sections"]!.AsArray().RemoveAt(0);
        Reject(() => Css21Inventory.ValidateIndex(index, properties: false));
        var properties = Css21Inventory.Read("Profile/css21-properties.json");
        Css21Inventory.ValidateIndex(properties, properties: true);
        properties["properties"]![0]!["initial"] = "invented";
        Reject(() => Css21Inventory.ValidateIndex(properties, properties: true));
    }

    [Test]
    public static void Evidence_SeparatesMediaAndRejectsConflictingRuns()
    {
        var pass = Evidence();
        True(Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "screen", "inventory"));
        True(!Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "print", "inventory"));
        True(!Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "screen", "changed"));
        True(!Css21Inventory.HasEvidence([pass, pass with { Outcome = "fail" }], pass.Suite, pass.Path, "screen", "inventory"));
        True(!Css21Inventory.HasEvidence([pass with { Environment = "local" }], pass.Suite, pass.Path, "screen", "inventory"));
        True(!Css21Inventory.HasEvidence([pass with { Css = null }], pass.Suite, pass.Path, "screen", "inventory"));
    }

    [Test]
    public static void Evidence_WholeCaseAssertionMatchesAnyPassingRoute()
    {
        var pass = Evidence();
        True(Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "screen", "inventory", Css21Inventory.WholeCase));
        True(Css21Inventory.HasEvidence([pass with { Subtests = [new("twin reftest", 0, null)] }], pass.Suite, pass.Path,
            "screen", "inventory", Css21Inventory.WholeCase));
        True(!Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "screen", "inventory", "a different route's sentence"));
        True(!Css21Inventory.HasEvidence([pass with { Outcome = "fail" }], pass.Suite, pass.Path, "screen", "inventory", Css21Inventory.WholeCase));
        True(!Css21Inventory.HasEvidence([pass with { Subtests = [new("twin reftest", 1, "diff")] }], pass.Suite, pass.Path,
            "screen", "inventory", Css21Inventory.WholeCase));
    }

    [Test]
    public static void Evidence_KindNamesTheRouteThatRan()
    {
        // A css/CSS2 "visual" page is decided by the selftest oracle; a manual case runs when
        // its stated condition has a machine check, or — reviewed manual-pending — through the
        // fail-closed self-test oracle, and otherwise has no route at all.
        Equal("selftest", WptRunner.EvidenceKind(new WptCase("css/CSS2/a.xht", "css/CSS2/a.xht", "visual", "window", false, false, []), "css/CSS2/a.xht"));
        Equal("reftest", WptRunner.EvidenceKind(RefCase("css/CSS2/b.xht", null), "css/CSS2/b.xht"));
        const string checkedManual = "css/CSS2/backgrounds/background-012.xht";
        True(WptRunner.IsMachineCheckedManual(new WptCase(checkedManual, checkedManual, "manual", "window", false, false, []), checkedManual));
        Equal("selftest", WptRunner.EvidenceKind(new WptCase(checkedManual, checkedManual, "manual", "window", false, false, []), checkedManual));
        const string noCheck = "css/CSS2/ui/no-such-manual-case.xht";
        Equal("unexecuted", WptRunner.EvidenceKind(new WptCase(noCheck, noCheck, "manual", "window", false, false, []), noCheck));

        // Evidence that names the executed route reads without a manual record; a catalog
        // "visual" kind still demands one, and an unexecuted route can never be a pass.
        var identity = ExecutionEvidence.CaptureIdentity();
        var path = Path.Combine(ConformancePaths.EnsureArtifacts(), $"css-kind-test-{Guid.NewGuid():N}.json");
        try
        {
            var row = Evidence() with { Kind = "selftest", CatalogKind = "visual" };
            row = row with { Css = row.Css! with { InventorySha256 = new string('a', 64) } };
            int Read(TestEvidence test)
            {
                var report = new EvidenceReport(ExecutionEvidence.FormatVersion, identity, DateTime.UtcNow.AddMinutes(-1).ToString("O"),
                    DateTime.UtcNow.ToString("O"), true, [test]);
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(report, ExecutionEvidence.JsonOptions));
                return ExecutionEvidence.ReadCurrent([path], identity, []).Count;
            }
            Equal(1, Read(row));
            Equal(0, Read(row with { Kind = "visual" }));
            Equal(0, Read(row with { Kind = "unexecuted" }));
            Equal(1, Read(row with { Kind = "unexecuted", Outcome = "unsupported" }));
        }
        finally { File.Delete(path); }
    }

    [Test]
    public static void Evidence_RequiresActualDocumentModeAndPaginatedArtifacts()
    {
        var pass = Evidence() with { Path = "css/CSS2/example.xht" };
        True(!Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "screen", "inventory"));
        pass = pass with { Css = pass.Css! with { DocumentMode = "xhtml" } };
        True(Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "screen", "inventory"));
        pass = pass with { Css = pass.Css! with { Media = "print" } };
        True(!Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "print", "inventory"));
        pass = pass with
        {
            Css = pass.Css! with { PageCount = 2, PageWidthPoints = 595, PageHeightPoints = 842 },
            Artifacts = [new("test.pdf", "hash", "pdf")]
        };
        True(Css21Inventory.HasEvidence([pass], pass.Suite, pass.Path, "print", "inventory"));
    }

    [Test]
    public static void Review_RejectsApplicableTestsWithoutObligationMappings()
    {
        var requirements = Css21Inventory.Read(Css21Inventory.RequirementsFile);
        var tests = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
        tests["tests"]!.AsArray().Add(new JsonObject
        {
            ["path"] = "css/CSS2/example.html",
            ["classification"] = "applicable",
            ["rationale"] = "Reviewed against 2011",
            ["media"] = new JsonArray("screen"),
            ["requirementIds"] = new JsonArray()
        });
        Reject(() => Css21Inventory.ValidateReviews(requirements, tests));
    }

    [Test]
    public static void Review_DefectiveTestsNeedAReviewedDefectAndAnEquivalentReplacement()
    {
        var requirements = Css21Inventory.Read(Css21Inventory.RequirementsFile);
        // The committed reviews, defective rows included, validate as they stand.
        Css21Inventory.ValidateReviews(requirements, Css21Inventory.Read(Css21Inventory.ApplicabilityFile));
        const string defective = "css21-official/html4/at-charset-008.htm";
        JsonObject Row(JsonObject file, string path) =>
            file["tests"]!.AsArray().OfType<JsonObject>().Single(t => t["path"]!.GetValue<string>() == path);
        void RejectMutation(Action<JsonObject> mutate)
        {
            var file = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
            mutate(Row(file, defective));
            Reject(() => Css21Inventory.ValidateReviews(requirements, file));
        }
        RejectMutation(r => r.Remove("replacements"));
        RejectMutation(r => r.Remove("defect"));
        RejectMutation(r => r["defect"]!["kind"] = "looks-wrong");
        RejectMutation(r => r["replacements"] = new JsonArray());
        RejectMutation(r => r["requirementIds"] = new JsonArray());
        // A replacement must be an applicable case of its own suite sharing the obligation.
        RejectMutation(r => r["replacements"]![0]!["path"] = "css/CSS2/bidi-overflow-scroll-001.xht");
        RejectMutation(r => r["replacements"]![0]!["suite"] = "css21-official");
        RejectMutation(r => r["replacements"]![0]!["path"] = defective);
        // A curated replacement must be a waiver-free entry of the curated gate.
        RejectMutation(r => r["replacements"] = new JsonArray(new JsonObject
            { ["suite"] = "css21-curated", ["path"] = "css21/not-in-the-manifest.html", ["relation"] = "authored-equivalent" }));
        // Defect fields belong to defective rows only, and a permitting sentence to optional ones.
        var other = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
        Row(other, "css/CSS2/syntax/at-charset-008.xht")["defect"] = Row(other, defective)["defect"]!.DeepClone();
        Reject(() => Css21Inventory.ValidateReviews(requirements, other));
        other = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
        Row(other, "css/CSS2/syntax/at-charset-008.xht")["permits"] = "a sentence";
        Reject(() => Css21Inventory.ValidateReviews(requirements, other));
    }

    [Test]
    public static void UpstreamProbe_AcceptsOnlyAServerThatServesThePinnedCheckout()
    {
        byte[] Vendored(string url) => File.ReadAllBytes(Path.Combine(ConformancePaths.Vendor, "wpt",
            url["http://127.0.0.1:8000/".Length..].Replace('/', Path.DirectorySeparatorChar)));
        Equal(null, Css21FullRunner.ProbeUpstream("http://127.0.0.1:8000", Vendored));
        True(Css21FullRunner.ProbeUpstream("http://127.0.0.1:8000",
            url => url.EndsWith(".xht", StringComparison.Ordinal) ? "stale"u8.ToArray() : Vendored(url))!.Contains("differs"));
        True(Css21FullRunner.ProbeUpstream("http://127.0.0.1:8000",
            _ => throw new HttpRequestException("connection refused"))!.Contains("could not be fetched"));
        True(Css21FullRunner.ProbeUpstream("file:///c:/wpt", Vendored) is not null);
    }

    [Test]
    public static void Review_RollUpsNameKnownObligationsWithoutCycles()
    {
        var applicability = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
        Css21Inventory.ValidateReviews(Css21Inventory.Read(Css21Inventory.RequirementsFile), applicability);
        void RejectRollUp(Action<Dictionary<string, JsonObject>> mutate)
        {
            var requirements = Css21Inventory.Read(Css21Inventory.RequirementsFile);
            mutate(requirements["requirements"]!.AsArray().OfType<JsonObject>().ToDictionary(r => r["id"]!.GetValue<string>()));
            Reject(() => Css21Inventory.ValidateReviews(requirements, applicability));
        }
        RejectRollUp(r => r["css21.4.1"]["rollUp"] = new JsonArray("css21.no-such-obligation"));
        RejectRollUp(r => r["css21.4.1"]["rollUp"] = new JsonArray("css21.4.1"));
        RejectRollUp(r => r["css21.4.1"]["rollUp"] = new JsonArray());
        RejectRollUp(r => r["css21.4.1"]["rollUp"] = new JsonArray("css21.4.1.1", "css21.4.1.1"));
        RejectRollUp(r => { r["css21.4.1.1"]["rollUp"] = new JsonArray("css21.4.1"); }); // 4.1 already rolls up 4.1.1
    }

    [Test]
    public static void Obligations_DeriveTheirCasesFromTheApplicabilityReviews()
    {
        JsonObject Review(string path, string classification, string[] media, string[] ids, JsonArray? replacements = null)
        {
            var row = new JsonObject
            {
                ["path"] = path, ["classification"] = classification, ["rationale"] = "r",
                ["media"] = new JsonArray(media.Select(m => (JsonNode)m).ToArray()),
                ["requirementIds"] = new JsonArray(ids.Select(i => (JsonNode)i).ToArray()),
            };
            if (replacements is not null) row["replacements"] = replacements;
            return row;
        }
        var derived = Css21Inventory.DerivedTests([
            Review("css/CSS2/a.xht", "applicable", ["screen"], ["css21.x", "css21.y"]),
            Review("css21-official/html4/a.htm", "applicable", ["screen", "print"], ["css21.x"]),
            Review("css/CSS2/paged.xht", "applicable", ["print"], ["css21.x"]),
            Review("css/CSS2/later.xht", "later-feature", [], []),
            Review("css21-official/html4/bad.htm", "defective", ["screen"], ["css21.x"],
                new JsonArray(new JsonObject { ["suite"] = "css21-wpt", ["path"] = "css/CSS2/a.xht", ["relation"] = "maintained-twin" })),
        ], "screen");
        Equal(2, derived["css21.x"].Count); // the replacement is already the applicable WPT case
        True(derived["css21.x"].Contains(("css21-wpt", "css/CSS2/a.xht")));
        True(derived["css21.x"].Contains(("css21-official", "css21-official/html4/a.htm")));
        Equal(1, derived["css21.y"].Count);
        // Every committed obligation is evaluated against its derived cases: a status that
        // claims implemented with no evidence at all is reported, never trusted.
        var readiness = Css21Inventory.Evaluate("screen", []);
        True(readiness.Blockers.Any(b => b.StartsWith("css21-missing-evidence:screen:css21.ua.stylesheets:")));
        True(!readiness.Blockers.Any(b => b.StartsWith("css21-untested:css21.4.1") && b.Length == "css21-untested:css21.4.1".Length),
            "a roll-up section is not untested for lacking its own tests");
    }

    [Test]
    public static void Readiness_PublishesExclusionsAndBlocksOnAFailingReplacement()
    {
        var readiness = Css21Inventory.Evaluate("screen", []);
        True(readiness.Exclusions!.Any(e => e.StartsWith("css21-official/html4/at-charset-008.htm (self-contradiction) -> css21-wpt:css/CSS2/syntax/at-charset-008.xht")));
        // No evidence: the defective case blocks through its replacement, not as a missing case.
        True(readiness.Blockers.Contains("css21-defective-without-passing-replacement:screen:css21-official/html4/at-charset-008.htm:css/CSS2/syntax/at-charset-008.xht"));
        True(!readiness.Blockers.Contains("css21-missing-case:screen:css21-official/html4/at-charset-008.htm"));
        // Print-only reclassifications leave the screen matrix entirely.
        True(!readiness.Blockers.Any(b => b.EndsWith(":css/CSS2/page-box/page-container-007.xht")));
    }

    [Test]
    public static void Readiness_NeedsEveryShardTheCurrentInventoryAndHonestStatuses()
    {
        if (!File.Exists(WptCatalog.ManifestPath)) return; // bare checkout: the catalog itself blocks
        // The official catalog is a build product: a fresh checkout has the suite but not the catalog.
        // Every evidence report hashes that file, so one made here goes again: left behind, it
        // changes the identity during this very run and the unit report counts as stale.
        var absent = !File.Exists(OfficialCatalog.CatalogPath);
        try { if (OfficialCatalog.Ensure() is not null) ReadinessNeedsHonestEvidence(); }
        finally { if (absent) File.Delete(OfficialCatalog.CatalogPath); }
    }

    private static void ReadinessNeedsHonestEvidence()
    {
        // Evidence as a complete, passing run would write it, and every obligation implemented.
        var requirements = Css21Inventory.Read(Css21Inventory.RequirementsFile);
        var obligations = requirements["requirements"]!.AsArray().OfType<JsonObject>().ToArray();
        foreach (var r in obligations) r["status"] = "implemented";
        var reviews = Css21Inventory.Read(Css21Inventory.ApplicabilityFile)["tests"]!.AsArray().OfType<JsonObject>();
        var cases = Css21Inventory.DerivedTests(reviews, "screen").Values.SelectMany(c => c).Distinct().ToArray();
        var hash = Css21Inventory.InventoryHash();
        TestEvidence Pass(string suite, string path, string assertion) => Evidence() with
        {
            Suite = suite, Path = path, Environment = suite == "css21-wpt" ? "upstream-wpt" : "local",
            Subtests = [new(assertion, 0, null)],
            Css = Evidence().Css! with
            {
                InventorySha256 = hash, DocumentMode = Path.GetExtension(path.Split('?', '#')[0]) is ".xht" or ".xhtml" or ".xml" ? "xhtml" : "html",
            },
        };
        var evidence = cases.Select(c => Pass(c.Suite, c.Path, "x"))
            .Concat(obligations.SelectMany(r => r["tests"]!.AsArray().OfType<JsonObject>())
                .Select(t => (Suite: t["suite"]!.GetValue<string>(), Path: t["path"]!.GetValue<string>(), Assertion: t["assertion"]?.GetValue<string>() ?? "x"))
                .Where(t => !cases.Contains((t.Suite, t.Path))).Distinct().Select(t => Pass(t.Suite, t.Path, t.Assertion))).ToList();
        IReadOnlyList<string> Blockers(IEnumerable<TestEvidence> run) => Css21Inventory.Evaluate("screen", run.ToList(), null, requirements).Blockers;
        Equal("", string.Join('\n', Blockers(evidence).Take(5)));
        // One shard of eight was never supplied.
        var shard = cases.Where((_, i) => i % 8 == 3).ToHashSet();
        var without = Blockers(evidence.Where(e => !shard.Contains((e.Suite, e.Path))));
        True(shard.All(c => without.Any(b => b.EndsWith($":{c.Path}", StringComparison.Ordinal))), "every case of the shard blocks");
        True(without.Any(b => b.StartsWith("css21-implemented-without-evidence:screen:", StringComparison.Ordinal)), "and so do the statuses over them");
        // The run predates an edit of the inventory; a status is part of it.
        True(Blockers(evidence.Select(e => e.Css is null ? e : e with { Css = e.Css with { InventorySha256 = new string('0', 64) } }))
            .Count(b => b.StartsWith("css21-missing-case:screen:", StringComparison.Ordinal)) > 10_000, "stale evidence proves nothing");
        // A single failing case keeps its obligations from counting as implemented.
        var failing = evidence.FindIndex(e => e.Path == "css/CSS2/syntax/at-charset-008.xht");
        evidence[failing] = evidence[failing] with { Outcome = "fail" };
        var failed = Blockers(evidence);
        True(failed.Contains("css21-missing-case:screen:css/CSS2/syntax/at-charset-008.xht"));
        True(failed.Any(b => b.StartsWith("css21-implemented-without-evidence:screen:", StringComparison.Ordinal)));
        obligations.Single(r => r["id"]!.GetValue<string>() == "css21.4.1")["status"] = "failing";
        True(Blockers(evidence).Contains("css21-unimplemented:css21.4.1"));
    }

    [Test]
    public static void Review_NoMachineOracleNeedsARecordedUserRulingAndCountsApart()
    {
        var requirements = Css21Inventory.Read(Css21Inventory.RequirementsFile);
        const string residue = "css/CSS2/abspos/abspos-containing-block-initial-001.xht";
        const string sheet = "docs/css21-phase6/rulings-batch7.md";
        // The fake sheet serves the residue row; any other sheet a real record names
        // (e.g. later batches' rulings) is read from the repository like the default reader.
        string? Sheet(string path) => path == sheet
            ? "| # | Ruling |\n|---|---|\n| 29 | the residue row |\n"
            : Css21Inventory.ReadRepositoryFile(path);
        JsonObject Row(JsonObject file, string path) =>
            file["tests"]!.AsArray().OfType<JsonObject>().Single(t => t["path"]!.GetValue<string>() == path);
        JsonObject Ruled(string row = "29")
        {
            var file = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
            var review = Row(file, residue);
            review["classification"] = "no-machine-oracle";
            review["rationale"] = review["rationale"]!.GetValue<string>() +
                $" Reviewed 2026-12-09 (user ruling, batch 7 sheet, row {row}): no machine check reads the sentence.";
            review["noMachineOracle"] = new JsonObject
            {
                ["sentence"] = "Test passes if the box is in the top-left corner.",
                ["reason"] = "the corner is the initial containing block's, which no paint-log fact records",
                ["attemptedChecks"] = new JsonArray("one-shape", "shape-relation"),
                ["ruling"] = new JsonObject { ["date"] = "2026-12-09", ["sheet"] = sheet, ["row"] = row },
            };
            return file;
        }
        Css21Inventory.ValidateReviews(requirements, Ruled(), Sheet);
        void RejectMutation(Action<JsonObject> mutate)
        {
            var file = Ruled();
            mutate(Row(file, residue));
            Reject(() => Css21Inventory.ValidateReviews(requirements, file, Sheet));
        }
        // Fail closed: no ruling, or a ruling the record cannot tie to a sheet row, is refused.
        RejectMutation(r => r.Remove("noMachineOracle"));
        RejectMutation(r => r["noMachineOracle"]!.AsObject().Remove("ruling"));
        RejectMutation(r => r["noMachineOracle"]!["ruling"]!["date"] = "9 December 2026");
        RejectMutation(r => r["noMachineOracle"]!["ruling"]!["date"] = "2026-02-30");
        RejectMutation(r => r["noMachineOracle"]!["ruling"]!["row"] = "30");
        RejectMutation(r => r["noMachineOracle"]!["ruling"]!["sheet"] = "docs/css21-phase6/rulings-batch99.md");
        RejectMutation(r => r["noMachineOracle"]!["ruling"]!["sheet"] = "docs/../secrets.md");
        RejectMutation(r => r["noMachineOracle"]!["ruling"]!["extra"] = "x");
        RejectMutation(r => r["rationale"] = "Reviewed 2026-12-09: lane J residue proposal.");
        RejectMutation(r => r["noMachineOracle"]!["attemptedChecks"] = new JsonArray());
        RejectMutation(r => r["noMachineOracle"]!["attemptedChecks"] = new JsonArray("one-shape", "one-shape"));
        RejectMutation(r => r["noMachineOracle"]!["sentence"] = " ");
        RejectMutation(r => r["noMachineOracle"]!.AsObject().Remove("reason"));
        RejectMutation(r => r["noMachineOracle"]!["extra"] = "x");
        RejectMutation(r => r["requirementIds"] = new JsonArray());
        RejectMutation(r => r["media"] = new JsonArray());
        // The record belongs to no-machine-oracle rows only.
        var stray = Ruled();
        Row(stray, "css/CSS2/abspos/abspos-containing-block-initial-004a.xht")["noMachineOracle"] =
            Row(stray, residue)["noMachineOracle"]!.DeepClone();
        Reject(() => Css21Inventory.ValidateReviews(requirements, stray, Sheet));
        // The default reader checks the repository's own sheet: row 29 is not ruled there.
        Reject(() => Css21Inventory.ValidateReviews(requirements, Ruled()));

        // Readiness: the case leaves the matrix (no missing-case blocker) and is listed and
        // counted apart from the defective exclusions. Residue rows other records carry
        // (later batches' rulings) are listed alongside, so the residue entry must be among
        // them and the report must count every no-machine-oracle screen row of the file.
        var ruled = Ruled("2");
        var readiness = Css21Inventory.Evaluate("screen", [], ruled);
        var residueEntry = $"{residue} (no-machine-oracle) ruled 2026-12-09 {sheet} row 2";
        True(readiness.NoMachineOracle!.Contains(residueEntry));
        True(!readiness.Exclusions!.Any(e => e.StartsWith(residue, StringComparison.Ordinal)));
        True(!readiness.Blockers.Contains($"css21-missing-case:screen:{residue}"));
        var report = Css21Inventory.ExclusionsReport(readiness);
        var expectedResidue = ruled["tests"]!.AsArray().OfType<JsonObject>()
            .Count(t => t["classification"]!.GetValue<string>() == "no-machine-oracle"
                && t["media"]!.AsArray().Any(m => m!.GetValue<string>() == "screen"));
        Equal(expectedResidue, report["counts"]!["noMachineOracle"]!.GetValue<int>());
        True(report["noMachineOracle"]!.AsArray().Any(e => e!.GetValue<string>() == residueEntry));
        Equal(readiness.Exclusions!.Count, report["counts"]!["defective"]!.GetValue<int>());
        Equal(readiness.Exclusions!.Count, report["defective"]!.AsArray().Count);
        True(readiness.Exclusions!.Count > 0);
    }

    [Test]
    public static void TableSpacing_UsesIndependentAxesAndPhysicalUnits()
    {
        var first = Node("TD", "table-cell");
        var second = Node("TD", "table-cell");
        var third = Node("TD", "table-cell");
        var fourth = Node("TD", "table-cell");
        var row1 = Node("TR", "table-row", first, second);
        var row2 = Node("TR", "table-row", third, fourth);
        var table = Node("TABLE", "table", row1, row2);
        table.StyleOverrides["border-spacing"] = "3pt 9px";
        var height = TableEngine.LayoutTable(table, 0, 0, 120, 800, 600);
        True(Math.Abs(first.Box.BorderBox.Left - 4) < .01f);
        True(Math.Abs(first.Box.BorderBox.Top - 9) < .01f);
        True(Math.Abs(second.Box.BorderBox.Left - first.Box.BorderBox.Right - 4) < .01f);
        True(Math.Abs(third.Box.BorderBox.Top - first.Box.BorderBox.Bottom - 9) < .01f);
        True(Math.Abs(height - fourth.Box.BorderBox.Bottom - 9) < .01f);
        table.StyleOverrides["border-collapse"] = "collapse";
        TableEngine.LayoutTable(table, 0, 0, 120, 800, 600);
        True(Math.Abs(first.Box.BorderBox.Top) < .01f);
        True(Math.Abs(second.Box.BorderBox.Left - first.Box.BorderBox.Right) < .01f);
    }

    [Test]
    public static void TableSpacing_RejectsTheEntireInvalidPair()
    {
        var table = Node("DIV", "table");
        foreach (var value in new[] { "4px -2px", "3px 50%", "4px 5px 6px", "4px NaNpx", "4px 2" })
        {
            table.StyleOverrides["border-spacing"] = value;
            var spacing = TableEngine.GetBorderSpacing(table);
            True(spacing == (0f, 0f), value);
        }
    }

    [Test]
    public static void DynamicInheritance_IncludesTableListsAndPaginationProperties()
    {
        var child = Node("SPAN", "inline");
        var parent = Node("DIV", "block", child);
        var values = new Dictionary<string, string>
        {
            ["border-spacing"] = "3px 7px",
            ["border-collapse"] = "collapse",
            ["caption-side"] = "bottom",
            ["empty-cells"] = "hide",
            ["list-style-image"] = "url(http://test/bullet.png)",
            ["quotes"] = "\"[\" \"]\"",
            ["orphans"] = "3",
            ["widows"] = "4"
        };
        foreach (var (property, value) in values) parent.StyleOverrides[property] = value;
        StyleResolver.Apply(child);
        foreach (var (property, value) in values) Equal(value, child.StyleOverrides.GetValueOrDefault(property));
        child.StyleOverrides["border-collapse"] = "initial";
        StyleResolver.ResolveCssWideKeyword(child, "border-collapse");
        Equal("separate", child.StyleOverrides["border-collapse"]);
    }

    [Test]
    public static void OfficialCounts_ReconcileAgainstThePublishedSuiteTotals()
    {
        True(OfficialCatalog.CountsReconcile(new OfficialCounts(9379, 9160, 219, 339, 9040, 9418, 9191, 39, ["xhtml1-screen"])));
        True(!OfficialCatalog.CountsReconcile(new OfficialCounts(9419, 9191, 228, 339, 9080, 9418, 9191, 0, [])));
        True(!OfficialCatalog.CountsReconcile(new OfficialCounts(9192, 9192, 0, 1, 9191, 9418, 9191, 2226, [])));
        True(!OfficialCatalog.CountsReconcile(new OfficialCounts(9418, 9190, 228, 339, 9079, 9418, 9191, 0, [])));
        True(!OfficialCatalog.CountsReconcile(new OfficialCounts(9000, 9000, 0, 0, 9000, 9418, 9191, 100, [])));
    }

    [Test]
    public static void OfficialVariants_VendoredClaimsRequireTheBuildDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "lite-css21-variants-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "html4"));
        Directory.CreateDirectory(Path.Combine(root, "other"));
        var availability = new JsonObject
        {
            ["html4-screen"] = "vendored",
            ["xhtml1-screen"] = "vendored",
            ["other-formats-screen"] = "vendored",
        };
        try
        {
            Equal("xhtml1-screen", string.Join(",", OfficialCatalog.MissingVendoredVariants(root, availability)));
            Directory.CreateDirectory(Path.Combine(root, "xhtml1"));
            True(!OfficialCatalog.MissingVendoredVariants(root, availability).Any());
            availability["xhtml1-screen"] = "unavailable";
            Directory.Delete(Path.Combine(root, "xhtml1"));
            True(!OfficialCatalog.MissingVendoredVariants(root, availability).Any());
            True(!OfficialCatalog.MissingVendoredVariants(root, null).Any());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Test]
    public static void FuzzyLimits_ComeOnlyFromManifestMetadata()
    {
        var current = RefCase("css/CSS2/a.htm", FuzzyEntry(null, 1, 15));
        var addressedToA = RefCase("css/CSS2/a-ref.xht", FuzzyEntry("a-ref.xht", 4, 40));
        var addressedToB = RefCase("css/CSS2/b-ref.xht", FuzzyEntry("a-ref.xht", 4, 40));
        True(WptRefTestRunner.FuzzyLimit(current, addressedToA, "css/CSS2/a-ref.xht") == (4, 40));
        True(WptRefTestRunner.FuzzyLimit(current, addressedToB, "css/CSS2/b-ref.xht") == (1, 15));
        True(WptRefTestRunner.FuzzyLimit(RefCase("css/CSS2/a.htm", null), null, "css/CSS2/a-ref.xht") is null);
    }

    [Test]
    public static void OfficialEvidence_AllowsLocalServingAndRequiresTheDocumentMode()
    {
        var official = new TestEvidence("css21-official", "css21-official/html4/example.htm", "pass", "ok",
            [new("assertion", 0, null)], 0, "local", Css: new("screen", "html", "inventory", 800, 600, 0, 1, null));
        True(Css21Inventory.HasEvidence([official], official.Suite, official.Path, "screen", "inventory"));
        True(!Css21Inventory.HasEvidence([official with { Css = official.Css! with { DocumentMode = "xhtml" } }],
            official.Suite, official.Path, "screen", "inventory"));
        True(!Css21Inventory.HasEvidence([official with { Outcome = "fail" }], official.Suite, official.Path, "screen", "inventory"));
    }

    [Test]
    public static void OfficialTwin_EquivalenceIgnoresSyntaxButNotRevisedValuesOrText()
    {
        const string html4 = "<html><head><style type=\"text/css\">\n  div { width: 2in }\n</style></head>" +
            "<body>\n<p>Test passes if there is no red.</p>\n<div><br></div></body></html>";
        const string xhtml = "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><style type=\"text/css\"><![CDATA[\ndiv { width: 2in }\n]]></style>" +
            "<!-- reviewed --></head><body><p>Test passes if there is no red.</p><div><br /></div></body></html>";
        True(OfficialTwinOracle.Normalize(html4) == OfficialTwinOracle.Normalize(xhtml));
        True(OfficialTwinOracle.Normalize(html4) != OfficialTwinOracle.Normalize(xhtml.Replace("2in", "200px")));
        True(OfficialTwinOracle.Normalize(html4) != OfficialTwinOracle.Normalize(xhtml.Replace("no red", "no red visible")));
    }

    [Test]
    public static void OfficialTwin_RetargetsReferencesOntoTheOfficialDocument()
    {
        var twin = RefCase("css/CSS2/floats/floats-001.xht", null) with
        {
            References = [new("floats-001-ref.xht", "=="), new("/css/reference/ref-filled-green-100px-square.xht", "!=")],
        };
        var subject = OfficialTwinOracle.Retarget("css21-official/html4/floats-001.htm", twin);
        True(subject.Path == "css21-official/html4/floats-001.htm");
        True(subject.References[0] == new WptReference("/css/CSS2/floats/floats-001-ref.xht", "=="));
        True(subject.References[1] == new WptReference("/css/reference/ref-filled-green-100px-square.xht", "!="));
    }

    [Test]
    public static void OfficialTwin_NeverTurnsARedScanFailureIntoAPassAndSkipsNonOfficialCases()
    {
        var failed = new WptRunner.RunResult(WptRunner.Cat.Fail, "3 red pixels (diagnostic)", 1, 1);
        var twin = new OfficialTwinOracle.Twin(RefCase("css/CSS2/floats/floats-001.xht", null), false);
        True(OfficialTwinOracle.Strengthen(twin, "css21-official/html4/floats-001.htm", failed, _ => null) == failed);
        True(OfficialTwinOracle.Find("css/CSS2/floats/floats-001.xht", [RefCase("css/CSS2/floats/floats-001.xht", null)]) is null);
    }

    [Test]
    public static void SelfTestOracle_RedScanPassesOnlyWhereNoRedIsTheWholeCondition()
    {
        const string path = "css21-official/html4/example.htm";
        var scanned = new WptRunner.RunResult(WptRunner.Cat.Pass, "Self-describing test shows no failure red (diagnostic)", 1, 0,
            [new("Self-describing test shows no failure red (diagnostic)", 0, null)], 0);
        True(SelfTestOracle.Decide(path, "no-red", scanned, null, _ => null).Passed);
        True(SelfTestOracle.Decide(path, "same-color", scanned, null, _ => null).Passed);
        foreach (var condition in new[] { "compound-no-red", "visual", "manual", "unstated" })
            True(SelfTestOracle.Decide(path, condition, scanned, null, _ => null).Cat == WptRunner.Cat.Unsupported);
        var failed = new WptRunner.RunResult(WptRunner.Cat.Fail, "3 red pixels (diagnostic)", 1, 1);
        True(SelfTestOracle.Decide(path, "no-red", failed, null, _ => null) == failed);
    }

    [Test]
    public static void VisualChecks_OneShapeIsStrictAboutCountShapeAndColor()
    {
        var green = new SkiaSharp.SKColor(0, 0x80, 0);
        // A box with nested text is one top-level shape; its fractional edge is antialiased.
        var boxed = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20.5f, 30, 120.5f, 130), Fill(green));
            c.DrawRect(new SkiaSharp.SKRect(40, 60, 60, 70), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(boxed, new VisualCheck("one-shape", "square", "green")).Passed);
        True(!Judge(boxed, new VisualCheck("one-shape", "box", "blue")).Passed);
        var twoBoxes = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 60), Fill(green));
            c.DrawRect(new SkiaSharp.SKRect(20, 80, 120, 110), Fill(green));
        });
        True(!Judge(twoBoxes, new VisualCheck("one-shape", "box")).Passed);
        True(!Judge(twoBoxes, new VisualCheck("one-shape", "square")).Passed);
        // A glyph-like blob (an L) does not cover its bounding box's perimeter.
        var blob = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 30, 130), Fill(green));
            c.DrawRect(new SkiaSharp.SKRect(20, 120, 120, 130), Fill(green));
        });
        True(!Judge(blob, new VisualCheck("one-shape", "box")).Passed);
        // Two adjacent bars merge into the single bar the border-spacing tests require.
        var oneBar = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(120, 30, 220, 50), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(oneBar, new VisualCheck("one-shape", "bar")).Passed);
    }

    [Test]
    public static void VisualChecks_ComparesDimensionsAndBarGaps()
    {
        var black = SkiaSharp.SKColors.Black;
        var same = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120.4f, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(20.6f, 80, 121, 140), Fill(black));
        });
        True(Judge(same, new VisualCheck("same-dimension", Dimension: "width", Count: 2)).Passed);
        True(!Judge(same, new VisualCheck("same-dimension", Dimension: "size", Count: 2)).Passed);
        True(!Judge(same, new VisualCheck("same-dimension", Dimension: "width", Count: 3)).Passed);
        var bars = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 30, 110, 50), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(206, 30, 306, 50), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(110, 90, 206, 110), Fill(black));
        });
        True(Judge(bars, new VisualCheck("bar-gap")).Passed);
        var shortBar = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 30, 110, 50), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(206, 30, 306, 50), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(110, 90, 190, 110), Fill(black));
        });
        True(!Judge(shortBar, new VisualCheck("bar-gap")).Passed);
        // border-spacing-029: the middle bar touches the outer bars only at their corners.
        var cornerTouching = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(4, 166, 124, 186), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(124, 146, 220, 166), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(220, 166, 340, 186), Fill(black));
        });
        True(Judge(cornerTouching, new VisualCheck("bar-gap")).Passed);
        // table-layout-applies-to-010: a black bar stacked edge to edge on a blue one.
        var stacked = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(8, 50, 328, 82.5f), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(8, 82.5f, 328, 114), Fill(SkiaSharp.SKColors.Blue));
        });
        True(Judge(stacked, new VisualCheck("same-dimension", Dimension: "width", Count: 2)).Passed);
        True(!Judge(stacked, new VisualCheck("one-shape", "bar")).Passed);
    }

    [Test]
    public static void VisualChecks_LookSameComparesPixels()
    {
        var black = SkiaSharp.SKColors.Black;
        var pair = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 120, 120), Fill(black));
        });
        True(Judge(pair, new VisualCheck("look-same"), pair).Passed);
        var different = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 120, 125), Fill(black));
        });
        True(!Judge(different, new VisualCheck("look-same"), different).Passed);
        var colors = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 120, 120), Fill(SkiaSharp.SKColors.Blue));
        });
        True(!Judge(colors, new VisualCheck("look-same"), colors).Passed);
    }

    [Test]
    public static void VisualChecks_SolidLineDemandsALineInTheStatedColor()
    {
        var greenLine = Render(c => c.DrawRect(new SkiaSharp.SKRect(20, 100, 320, 105), Fill(SkiaSharp.SKColors.Green)));
        True(Judge(greenLine, new VisualCheck("solid-line", Color: "green"), greenLine).Passed);
        True(!Judge(greenLine, new VisualCheck("solid-line", Color: "blue"), greenLine).Passed);
        True(Judge(greenLine, new VisualCheck("solid-line"), greenLine).Passed);
        var square = Render(c => c.DrawRect(new SkiaSharp.SKRect(20, 100, 120, 200), Fill(SkiaSharp.SKColors.Green)));
        True(!Judge(square, new VisualCheck("solid-line", Color: "green"), square).Passed);
    }

    [Test]
    public static void VisualChecks_BorderRingDemandsEverySideInTheStatedStyle()
    {
        // A dashed ring: three dashes per side with the corners clipped like the real thing.
        var dashed = Render(c =>
        {
            foreach (var (x, y, w, h) in new[] { (20, 30, 40, 5), (65, 30, 40, 5), (110, 30, 30, 5),
                (20, 125, 40, 5), (65, 125, 40, 5), (110, 125, 30, 5),
                (20, 30, 5, 40), (20, 75, 5, 40), (20, 120, 5, 10),
                (135, 30, 5, 40), (135, 75, 5, 40), (135, 120, 5, 10) })
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + w, y + h), Fill(SkiaSharp.SKColors.Lime));
        });
        True(Judge(dashed, new VisualCheck("border-ring", "dashed", "lime"), dashed).Passed);
        True(!Judge(dashed, new VisualCheck("border-ring", "dotted", "lime"), dashed).Passed);
        // A solid ring has one unbroken segment per side — it is not dashed.
        var solid = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 140, 35), Fill(SkiaSharp.SKColors.Lime));
            c.DrawRect(new SkiaSharp.SKRect(20, 125, 140, 130), Fill(SkiaSharp.SKColors.Lime));
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 25, 130), Fill(SkiaSharp.SKColors.Lime));
            c.DrawRect(new SkiaSharp.SKRect(135, 30, 140, 130), Fill(SkiaSharp.SKColors.Lime));
        });
        True(!Judge(solid, new VisualCheck("border-ring", "dashed", "lime"), solid).Passed);
        // A side missing entirely fails.
        var threeSides = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 140, 35), Fill(SkiaSharp.SKColors.Lime));
            c.DrawRect(new SkiaSharp.SKRect(20, 125, 140, 130), Fill(SkiaSharp.SKColors.Lime));
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 25, 130), Fill(SkiaSharp.SKColors.Lime));
        });
        True(!Judge(threeSides, new VisualCheck("border-ring", "dashed", "lime"), threeSides).Passed);
    }

    [Test]
    public static void VisualChecks_ShapeRelations()
    {
        var blue = SkiaSharp.SKColors.Blue;
        var orange = SkiaSharp.SKColors.Orange;
        var sizes = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 110), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 130, 70, 180), Fill(orange));
        });
        True(Judge(sizes, new VisualCheck("shape-relation", Relation: "larger", ColorA: "blue", ColorB: "orange"), sizes).Passed);
        True(Judge(sizes, new VisualCheck("shape-relation", Relation: "smaller", ColorA: "orange", ColorB: "blue"), sizes).Passed);
        True(!Judge(sizes, new VisualCheck("shape-relation", Relation: "larger", ColorA: "orange", ColorB: "blue"), sizes).Passed);
        // The inner square is flush right and vertically centered in the outer box.
        var nested = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 220, 130), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(180, 60, 220, 100), Fill(SkiaSharp.SKColors.Lime));
        });
        True(Judge(nested, new VisualCheck("shape-relation", Relation: "centered-right", ColorA: "lime", ColorB: "blue"), nested).Passed);
        True(!Judge(nested, new VisualCheck("shape-relation", Relation: "centered-right", ColorA: "blue", ColorB: "lime"), nested).Passed);
        // Two stacked squares with no vertical gap between them.
        var touching = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 80, 90), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 80, 150), Fill(orange));
        });
        True(Judge(touching, new VisualCheck("shape-relation", Relation: "no-vertical-gap", ColorA: "blue", ColorB: "orange"), touching).Passed);
        var gapped = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 80, 90), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 95, 80, 150), Fill(orange));
        });
        True(!Judge(gapped, new VisualCheck("shape-relation", Relation: "no-vertical-gap", ColorA: "blue", ColorB: "orange"), gapped).Passed);
    }

    [Test]
    public static void VisualChecks_SpaceBetweenReadsTheGapColor()
    {
        var pair = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 60), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 120, 120), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(pair, new VisualCheck("space-between", Color: "white"), pair).Passed);
        True(!Judge(pair, new VisualCheck("space-between", Color: "lime"), pair).Passed);
    }

    [Test]
    public static void VisualChecks_StackThreeAndTwoSize()
    {
        var stack = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 50, 120, 70), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 70, 120, 90), Fill(SkiaSharp.SKColors.Lime));
        });
        True(Judge(stack, new VisualCheck("stack-three"), stack).Passed);
        var uneven = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 50, 110, 70), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 70, 120, 90), Fill(SkiaSharp.SKColors.Lime));
        });
        True(!Judge(uneven, new VisualCheck("stack-three"), uneven).Passed);
        var sizes = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 110), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 130, 70, 180), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(sizes, new VisualCheck("two-size"), sizes).Passed);
        var equal = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 110), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 130, 120, 210), Fill(SkiaSharp.SKColors.Black));
        });
        True(!Judge(equal, new VisualCheck("two-size"), equal).Passed);
    }

    private static SkiaSharp.SKBitmap Render(Action<SkiaSharp.SKCanvas> draw)
    {
        var bitmap = new SkiaSharp.SKBitmap(400, 300);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        canvas.Clear(SkiaSharp.SKColors.White);
        draw(canvas);
        return bitmap;
    }

    private static SkiaSharp.SKPaint Fill(SkiaSharp.SKColor color) =>
        new() { Color = color, Style = SkiaSharp.SKPaintStyle.Fill, IsAntialias = true };

    private static WptRunner.RunResult Judge(SkiaSharp.SKBitmap bitmap, VisualCheck check, SkiaSharp.SKBitmap? render = null)
    {
        var components = VisualChecks.Components(bitmap, 0, out var clipped);
        True(!clipped);
        return VisualChecks.Judge(check, VisualChecks.TopLevel(components), render ?? bitmap, 0, components);
    }

    /// <summary>Judge without the clipped assertion — for checks whose stated condition is
    /// ink at the viewport edge itself (viewport-bottom).</summary>
    private static WptRunner.RunResult JudgeLenient(SkiaSharp.SKBitmap bitmap, VisualCheck check)
    {
        var components = VisualChecks.Components(bitmap, 0, out _);
        return VisualChecks.Judge(check, VisualChecks.TopLevel(components), bitmap, 0, components);
    }

    private static TestEvidence Evidence() => new("css21-wpt", "css/CSS2/example.html", "pass", "ok", [new("assertion", 0, null)],
        0, "upstream-wpt", Css: new("screen", "html", "inventory", 800, 600, 0, 1, null));

    private static WptCase RefCase(string path, JsonObject? options) => new(path, path, "reftest", "window", false, false, [], options);

    private static JsonObject FuzzyEntry(string? reference, int maxDifference, int maxPixels) => new()
    {
        ["fuzzy"] = new JsonArray(new JsonArray(
            reference is null ? null : JsonValue.Create(reference),
            new JsonArray(
                new JsonArray(JsonValue.Create(0), JsonValue.Create(maxDifference)),
                new JsonArray(JsonValue.Create(0), JsonValue.Create(maxPixels)))))
    };

    private static LayoutNode Node(string tag, string display, params LayoutNode[] children)
    {
        var style = Parser.ParseFragment("<div></div>")[0].Style;
        var node = new LayoutNode(null, tag, "", style);
        node.StyleOverrides["display"] = display;
        node.StyleOverrides["height"] = "15px";
        foreach (var side in new[] { "top", "right", "bottom", "left" })
        {
            node.StyleOverrides[$"margin-{side}"] = "0";
            node.StyleOverrides[$"padding-{side}"] = "0";
            node.StyleOverrides[$"border-{side}-width"] = "0";
        }
        foreach (var child in children) node.AddChild(child);
        return node;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Expected invalid CSS inventory to be rejected.");
    }

    // --- Probe batch 2 (2 November): judges for the next wave of formerly-unsupported cases. ---

    [Test]
    public static void VisualChecks_ShadeAndColouredSizeChecks()
    {
        // "the box below is a shade or shades of green": hue-preserving greens pass, blue fails.
        var shades = Render(c => c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 130), Fill(new SkiaSharp.SKColor(0, 0x90, 0x20))));
        True(Judge(shades, new VisualCheck("one-shape", "box", "green", Shades: true), shades).Passed);
        True(!Judge(shades, new VisualCheck("one-shape", "box", "blue", Shades: true), shades).Passed);
        True(!Judge(shades, new VisualCheck("one-shape", "box", "green"), shades).Passed);
        // "the blue box is the same size as the orange box".
        var sizes = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 30, 110, 100), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(10, 130, 110, 200), Fill(SkiaSharp.SKColors.Orange));
        });
        True(Judge(sizes, new VisualCheck("same-dimension", Dimension: "size", Count: 2, ColorA: "blue", ColorB: "orange"), sizes).Passed);
        var wrong = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 30, 120, 100), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(10, 130, 110, 200), Fill(SkiaSharp.SKColors.Orange));
        });
        True(!Judge(wrong, new VisualCheck("same-dimension", Dimension: "size", Count: 2, ColorA: "blue", ColorB: "orange"), wrong).Passed);
    }

    [Test]
    public static void VisualChecks_StackedPaintOrderReadsFromTheOverlap()
    {
        // Blue bottom-left, orange middle, yellow top-right: at each overlap the higher box wins.
        var stacked = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(0, 0, 96, 96), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(30, 30, 126, 126), Fill(SkiaSharp.SKColors.Orange));
            c.DrawRect(new SkiaSharp.SKRect(60, 60, 156, 156), Fill(SkiaSharp.SKColors.Yellow));
        });
        True(Judge(stacked, new VisualCheck("stack-order", Colors: ["blue", "orange", "yellow"]), stacked).Passed);
        True(!Judge(stacked, new VisualCheck("stack-order", Colors: ["yellow", "orange", "blue"]), stacked).Passed);
    }

    [Test]
    public static void VisualChecks_RelationsForSpacingAndCorners()
    {
        var blue = SkiaSharp.SKColors.Blue;
        var orange = SkiaSharp.SKColors.Orange;
        var apart = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 20, 120, 80), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 120, 120, 180), Fill(orange));
        });
        True(Judge(apart, new VisualCheck("shape-relation", Relation: "not-touching", ColorA: "blue", ColorB: "orange"), apart).Passed, "not-touching");
        True(!Judge(apart, new VisualCheck("shape-relation", Relation: "touching", ColorA: "blue", ColorB: "orange"), apart).Passed, "touching-neg");
        True(Judge(apart, new VisualCheck("shape-relation", Relation: "vertical-gap", ColorA: "blue", ColorB: "orange"), apart).Passed, "v-gap");
        var adjacent = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 20, 120, 80), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(120, 20, 220, 80), Fill(orange));
        });
        True(Judge(adjacent, new VisualCheck("shape-relation", Relation: "touching", ColorA: "blue", ColorB: "orange"), adjacent).Passed, "touching");
        True(!Judge(adjacent, new VisualCheck("shape-relation", Relation: "not-touching", ColorA: "blue", ColorB: "orange"), adjacent).Passed, "not-touching-neg");
        True(Judge(adjacent, new VisualCheck("shape-relation", Relation: "right-of", ColorA: "orange", ColorB: "blue"), adjacent).Passed, "right-of");
        True(!Judge(adjacent, new VisualCheck("shape-relation", Relation: "right-of", ColorA: "blue", ColorB: "orange"), adjacent).Passed, "right-of-neg");
        // Half-height: the blue and purple boxes are half the black box's height.
        var halves = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 210, 170), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(220, 10, 320, 90), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(330, 10, 395, 90), Fill(SkiaSharp.SKColors.Purple));
        });
        True(Judge(halves, new VisualCheck("shape-relation", Relation: "half-height", ColorA: "blue", ColorB: "purple", ColorC: "black"), halves).Passed, "half");
        True(!Judge(halves, new VisualCheck("shape-relation", Relation: "half-height", ColorA: "blue", ColorB: "purple", ColorC: "blue"), halves).Passed, "half-neg");
        // A filled square flush in the lower-right inner corner of a bordered box.
        var corner = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 210, 160), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(180, 130, 210, 160), Fill(blue));
        });
        True(Judge(corner, new VisualCheck("shape-relation", Relation: "corner-lower-right", ColorA: "blue", ColorB: "black"), corner).Passed, "corner-lr");
        True(!Judge(corner, new VisualCheck("shape-relation", Relation: "corner-upper-left", ColorA: "blue", ColorB: "black"), corner).Passed, "corner-ul-neg");
    }

    [Test]
    public static void VisualChecks_BoxCountsAndThreeBars()
    {
        var black = SkiaSharp.SKColors.Black;
        var two = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 110, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 80, 110, 130), Fill(black));
        });
        True(Judge(two, new VisualCheck("box-count", Count: 2), two).Passed);
        True(!Judge(two, new VisualCheck("box-count", Count: 3), two).Passed);
        var bars = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 110, 30), Fill(SkiaSharp.SKColors.Green));
            c.DrawRect(new SkiaSharp.SKRect(10, 40, 110, 60), Fill(SkiaSharp.SKColors.Yellow));
            c.DrawRect(new SkiaSharp.SKRect(10, 70, 110, 90), Fill(SkiaSharp.SKColors.Green));
        });
        True(Judge(bars, new VisualCheck("three-bars", ColorA: "green", ColorB: "yellow"), bars).Passed);
        var uneven = Render(c => c.DrawRect(new SkiaSharp.SKRect(10, 40, 90, 60), Fill(SkiaSharp.SKColors.Yellow)));
        True(!Judge(uneven, new VisualCheck("three-bars", ColorA: "green", ColorB: "yellow"), uneven).Passed);
        var stack = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 110, 50), Fill(SkiaSharp.SKColors.Green));
            c.DrawRect(new SkiaSharp.SKRect(10, 50, 110, 90), Fill(SkiaSharp.SKColors.Blue));
        });
        True(Judge(stack, new VisualCheck("bar-stack", ColorA: "green", ColorB: "blue"), stack).Passed);
        True(!Judge(stack, new VisualCheck("bar-stack", ColorA: "blue", ColorB: "green"), stack).Passed);
        var even = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 110, 40), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 60, 110, 90), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 110, 110, 140), Fill(black));
        });
        True(Judge(even, new VisualCheck("stack-three", Even: true), even).Passed);
        var lopsided = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 110, 40), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 45, 110, 75), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 110, 110, 140), Fill(black));
        });
        True(!Judge(lopsided, new VisualCheck("stack-three", Even: true), lopsided).Passed);
    }

    [Test]
    public static void VisualChecks_BarsMatchBoxesByColourAndHeight()
    {
        var yellow = SkiaSharp.SKColors.Yellow;
        var orange = SkiaSharp.SKColors.Orange;
        var matched = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(2, 10, 12, 60), Fill(yellow));   // thin bar, 50 tall
            c.DrawRect(new SkiaSharp.SKRect(40, 10, 190, 60), Fill(yellow)); // matching box
            c.DrawRect(new SkiaSharp.SKRect(2, 110, 7, 160), Fill(orange));  // second bar
            c.DrawRect(new SkiaSharp.SKRect(40, 110, 190, 160), Fill(orange));
        });
        True(Judge(matched, new VisualCheck("bars-match"), matched).Passed);
        var unmatched = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(2, 10, 12, 60), Fill(yellow));
            c.DrawRect(new SkiaSharp.SKRect(40, 10, 190, 80), Fill(yellow));
        });
        True(!Judge(unmatched, new VisualCheck("bars-match"), unmatched).Passed);
    }

    [Test]
    public static void VisualChecks_BarGridAndLinesSpaced()
    {
        var black = SkiaSharp.SKColors.Black;
        var grid = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 130, 30), Fill(black));
            for (var r = 0; r < 3; r++)
            for (var col = 0; col < 3; col++)
                c.DrawRect(new SkiaSharp.SKRect(10 + col * 40, 40 + r * 40, 46 + col * 40, 76 + r * 40), Fill(black));
        });
        True(Judge(grid, new VisualCheck("bar-grid", Rows: 3, Cols: 3), grid).Passed, "bg-3x3");
        True(!Judge(grid, new VisualCheck("bar-grid", Rows: 2, Cols: 2), grid).Passed, "bg-2x2");
        var spaced = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 15, 100), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(65, 10, 70, 100), Fill(SkiaSharp.SKColors.Orange));
        });
        True(Judge(spaced, new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange"), spaced).Passed, "ls-pass");
        True(!Judge(spaced, new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "green"), spaced).Passed, "ls-color");
        var adjacent = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 15, 100), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(15, 10, 20, 100), Fill(SkiaSharp.SKColors.Orange));
        });
        True(!Judge(adjacent, new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange"), adjacent).Passed, "ls-adjacent");
    }

    [Test]
    public static void VisualChecks_LinesSameComparesInkBands()
    {
        var pair = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 80, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(90, 30, 100, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 80, 110), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(90, 90, 100, 110), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(pair, new VisualCheck("lines-same", Count: 2), pair).Passed);
        var different = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 80, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 70, 110), Fill(SkiaSharp.SKColors.Black));
        });
        True(!Judge(different, new VisualCheck("lines-same", Count: 2), different).Passed);
        var three = Render(c =>
        {
            foreach (var y in new[] { 30, 90, 150 })
                c.DrawRect(new SkiaSharp.SKRect(20, y, 80, y + 20), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(three, new VisualCheck("lines-same", Count: 3), three).Passed);
        True(!Judge(three, new VisualCheck("lines-same", Count: 2), three).Passed);
        // "The following two pictograms should look identical" sits the pair SIDE BY SIDE: one
        // ink band, two column groups. A differently-coloured copy still fails.
        var pictograms = Render(c =>
        {
            foreach (var left in new[] { 20, 140 })
            {
                c.DrawRect(new SkiaSharp.SKRect(left, 30, left + 60, 110), Fill(SkiaSharp.SKColors.Teal));
                c.DrawRect(new SkiaSharp.SKRect(left + 10, 40, left + 50, 60), Fill(SkiaSharp.SKColors.Lime));
                c.DrawRect(new SkiaSharp.SKRect(left + 20, 70, left + 40, 90), Fill(SkiaSharp.SKColors.Yellow));
            }
        });
        True(Judge(pictograms, new VisualCheck("lines-same", Count: 2), pictograms).Passed);
        var mismatched = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 80, 110), Fill(SkiaSharp.SKColors.Teal));
            c.DrawRect(new SkiaSharp.SKRect(140, 30, 200, 110), Fill(SkiaSharp.SKColors.Teal));
            c.DrawRect(new SkiaSharp.SKRect(30, 70, 70, 90), Fill(SkiaSharp.SKColors.Yellow));
            c.DrawRect(new SkiaSharp.SKRect(150, 70, 190, 90), Fill(SkiaSharp.SKColors.Orange));
        });
        True(!Judge(mismatched, new VisualCheck("lines-same", Count: 2), mismatched).Passed, "cols-differ");
    }

    [Test]
    public static void VisualChecks_BarGapSplitsATouchingMarkerByItsColumns()
    {
        // border-spacing-003: a 1px bar fills the 1px gap and touches both 120px bars, so the
        // component read sees ONE shape. The bar's own column has a taller extent; the column
        // runs recover the three bars.
        var black = SkiaSharp.SKColors.Black;
        var touching = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 70, 130, 90), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(130, 51, 131, 90), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(131, 70, 251, 90), Fill(black));
        });
        True(Judge(touching, new VisualCheck("bar-gap"), touching).Passed);
        var wrongWidth = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 70, 130, 90), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(130, 51, 131, 90), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(133, 70, 253, 90), Fill(black));
        });
        True(!Judge(wrongWidth, new VisualCheck("bar-gap"), wrongWidth).Passed,
            "a 1px marker in a 3px gap is not as wide as the gap");
    }

    [Test]
    public static void VisualChecks_HangingIndentReadsUnderTheMarker()
    {
        // list-style-position-020/022: the marker is inside the item and hangs left of the
        // text, and the second line starts under the marker. The blue box's border encloses
        // both lines, so its component must not merge them into one band.
        const string sentence = "Test passes if the second line of text in the blue box is shifted to the left and is underneath the bullet.";
        const string boxed = "div{border:1px solid blue;padding-left:50px}";
        var (bmp, root) = RenderPage(boxed + " span{display:list-item;list-style-position:inside}",
            "<p>" + sentence + "</p>" +
            "<div><span>Filler Text Filler Text Filler Text<br>Filler Text Filler Text Filler Text</span></div>");
        var check = new VisualCheck("hanging-indent");
        var pass = VisualChecks.Evaluate(check, new RenderSet(bmp, null, null), root, sentence, "x");
        True(pass.Passed, pass.Detail);
        // Without the inside marker the second line starts at the first line's text: no hang.
        var (noHang, noHangRoot) = RenderPage(boxed + " span{display:block}",
            "<p>" + sentence + "</p>" +
            "<div><span>Filler Text Filler Text Filler Text<br>Filler Text Filler Text Filler Text</span></div>");
        var fail = VisualChecks.Evaluate(check, new RenderSet(noHang, null, null), noHangRoot, sentence, "x");
        True(!fail.Passed, fail.Detail);
    }

    [Test]
    public static void VisualChecks_TextColorWithoutAStatedColorFailsClosed()
    {
        // first-letter-punctuation-184: "all the characters below are green" reached the judge
        // with no captured colour. Once its glyph painted ink, Matches(null) threw and the case
        // crashed; it must fail instead.
        const string sentence = "Test passes if all the characters below are green.";
        var (bmp, root) = RenderPage("div{color:green;font-size:40px}",
            "<p>" + sentence + "</p><div>Filler Text</div>");
        var check = new VisualCheck("text-color", Scope: "following");
        var result = VisualChecks.Evaluate(check, new RenderSet(bmp, null, null), root, sentence, "x");
        True(!result.Passed, result.Detail);
    }

    [Test]
    public static void VisualChecks_RoundDotReadsCornerEmptiness()
    {
        // list-style-type-001: the engine's 7px disc has a 5x5 solid core whose bbox every edge
        // is inked (the perimeter test calls it rectangular); its antialiased rim is one pixel
        // outside, and the rim's top row is narrower than the dot's width. The real page shape
        // is reproduced with the same list-marker geometry.
        var (bitmap, root) = RenderPage("body{margin-left:50px} div{display:list-item;list-style-type:disc}",
            "<p>Test passes if there is a bullet (\u2022) below.</p><div>&nbsp;</div>");
        const string sentence = "Test passes if there is a bullet (\u2022) below.";
        var disc = VisualChecks.Evaluate(new VisualCheck("round-dot"), new RenderSet(bitmap, null, null), root, sentence, "x");
        True(disc.Passed, disc.Detail);
        // A large antialiased disc (its component already reaches the rim) passes too.
        var big = Render(c => c.DrawCircle(40, 40, 4, Fill(SkiaSharp.SKColors.Black)));
        True(Judge(big, new VisualCheck("round-dot"), big).Passed);
        // A square marker of the same size has full-width edge rows: not a round dot.
        var (squarePage, squareRoot) = RenderPage("body{margin-left:50px} div{display:list-item;list-style-type:square}",
            "<p>Test passes if there is a bullet (\u25A0) below.</p><div>&nbsp;</div>");
        var square = VisualChecks.Evaluate(new VisualCheck("round-dot"), new RenderSet(squarePage, null, null), squareRoot, sentence, "x");
        True(!square.Passed, square.Detail);
    }

    [Test]
    public static void VisualChecks_SolidLineReadsShadesAndTheStatedCount()
    {
        // A groove border paints two touching bands of one hue: "solid green or shades of
        // green" names ONE line (border-top-style-007).
        var groove = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 100, 320, 106), Fill(new SkiaSharp.SKColor(0, 0x64, 0)));
            c.DrawRect(new SkiaSharp.SKRect(20, 106, 320, 112), Fill(new SkiaSharp.SKColor(0, 0x80, 0)));
        });
        True(Judge(groove, new VisualCheck("solid-line", Color: "green"), groove).Passed);
        // border-left-width-047: "there are 2 green lines" — two parallel lines, count 2.
        var two = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 24, 80), Fill(SkiaSharp.SKColors.Green));
            c.DrawRect(new SkiaSharp.SKRect(28, 30, 32, 80), Fill(SkiaSharp.SKColors.Green));
        });
        True(Judge(two, new VisualCheck("solid-line", Color: "green", Count: 2), two).Passed);
        True(!Judge(two, new VisualCheck("solid-line", Color: "green"), two).Passed);
        // border-top-width-047: "a short green line" — a 50x8 line is a line in the short
        // variant; the plain read keeps demanding 8:1 to reject a box.
        var shortLine = Render(c => c.DrawRect(new SkiaSharp.SKRect(20, 100, 70, 108), Fill(SkiaSharp.SKColors.Green)));
        True(Judge(shortLine, new VisualCheck("solid-line", Color: "green", Variant: "short"), shortLine).Passed);
        True(!Judge(shortLine, new VisualCheck("solid-line", Color: "green"), shortLine).Passed);
    }

    [Test]
    public static void VisualChecks_BorderRingSplitsTwoNestedRings()
    {
        // border-016/017/018: two NESTED dashed boxes, not a vertical stack. The outer ring's
        // segments touch the union extent; the inner ring's sit strictly inside it.
        var lime = SkiaSharp.SKColors.Lime;
        var nested = Render(c =>
        {
            foreach (var (x, y, w, h) in new[]
            {
                (20, 30, 30, 5), (55, 30, 30, 5), (90, 30, 30, 5), (125, 30, 15, 5),
                (20, 125, 30, 5), (55, 125, 30, 5), (90, 125, 30, 5), (125, 125, 15, 5),
                (20, 39, 5, 30), (20, 73, 5, 30), (20, 107, 5, 14),
                (135, 39, 5, 30), (135, 73, 5, 30), (135, 107, 5, 14),
                (40, 45, 20, 3), (65, 45, 20, 3), (90, 45, 20, 3), (112, 45, 8, 3),
                (40, 107, 20, 3), (65, 107, 20, 3), (90, 107, 20, 3), (112, 107, 8, 3),
                (40, 52, 3, 20), (40, 76, 3, 20), (40, 99, 3, 8),
                (117, 52, 3, 20), (117, 76, 3, 20), (117, 99, 3, 8),
            })
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + w, y + h), Fill(lime));
        });
        var two = Judge(nested, new VisualCheck("border-ring", "dashed", "lime", Count: 2), nested);
        True(two.Passed, $"nested: {two.Detail}");
        // One ring is not two: the same outer ring alone fails the count-2 read.
        var single = Render(c =>
        {
            foreach (var (x, y, w, h) in new[]
            {
                (20, 30, 30, 5), (55, 30, 30, 5), (90, 30, 30, 5), (125, 30, 15, 5),
                (20, 125, 30, 5), (55, 125, 30, 5), (90, 125, 30, 5), (125, 125, 15, 5),
                (20, 39, 5, 30), (20, 73, 5, 30), (20, 107, 5, 14),
                (135, 39, 5, 30), (135, 73, 5, 30), (135, 107, 5, 14),
            })
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + w, y + h), Fill(lime));
        });
        True(!Judge(single, new VisualCheck("border-ring", "dashed", "lime", Count: 2), single).Passed, "one ring is not two");
    }

    [Test]
    public static void VisualChecks_BorderRingReadsShortDottedSidesOnTheirOuterEdge()
    {
        // outline-style-applies-to-008: a 10px dotted outline round one line of text. The
        // 38px sides fit only their two corner dots, and a glyph touching the ring's inner
        // edge bridges the right side's dots into one component. The outer edge line still
        // breaks: the side is dotted.
        var blue = SkiaSharp.SKColors.Blue;
        SkiaSharp.SKBitmap Ring(bool solidRight) => Render(c =>
        {
            foreach (var x in new[] { 20, 40, 60, 80, 100 })
            {
                c.DrawRect(new SkiaSharp.SKRect(x, 30, x + 10, 40), Fill(blue));
                c.DrawRect(new SkiaSharp.SKRect(x, 58, x + 10, 68), Fill(blue));
            }
            if (solidRight) c.DrawRect(new SkiaSharp.SKRect(100, 30, 110, 68), Fill(blue));
            // The glyph: inside the ring, touching both right-hand dots' inner edges.
            c.DrawRect(new SkiaSharp.SKRect(96, 39, 101, 59), Fill(SkiaSharp.SKColors.Black));
        });
        var dotted = Ring(solidRight: false);
        var read = Judge(dotted, new VisualCheck("border-ring", "dotted"), dotted);
        True(read.Passed, $"short dotted sides: {read.Detail}");
        // A solid right side is one run along its outer edge: not dotted.
        var solid = Ring(solidRight: true);
        True(!Judge(solid, new VisualCheck("border-ring", "dotted"), solid).Passed, "a solid side is not dotted");
        True(VisualChecks.EdgeRuns(dotted, "right", 20, 30, 110, 68, blue) == 2);
        True(VisualChecks.EdgeRuns(solid, "right", 20, 30, 110, 68, blue) == 1);
    }

    [Test]
    public static void VisualChecks_LineMarkerReadsDashedLinesAndAnyBulletSide()
    {
        // border-bottom-style-applies-to-010: the dashed line is a row of segments and the
        // bullet sits above-left — the sentence says it need not be vertically aligned.
        var dashed = Render(c =>
        {
            for (var x = 40; x < 140; x += 14)
                c.DrawRect(new SkiaSharp.SKRect(x, 60, x + 8, 63), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(25, 45, 30, 50), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(dashed, new VisualCheck("line-marker", Shape: "dashed"), dashed).Passed);
        var noBullet = Render(c =>
        {
            for (var x = 40; x < 140; x += 14)
                c.DrawRect(new SkiaSharp.SKRect(x, 60, x + 8, 63), Fill(SkiaSharp.SKColors.Black));
        });
        True(!Judge(noBullet, new VisualCheck("line-marker", Shape: "dashed"), noBullet).Passed);
    }

    [Test]
    public static void VisualChecks_FirstLineColorJustifyAndViewportBottom()
    {
        var first = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 100, 50), Fill(SkiaSharp.SKColors.Green));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 100, 110), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(first, new VisualCheck("first-line-color", Color: "green"), first).Passed);
        True(!Judge(first, new VisualCheck("first-line-color", Color: "black"), first).Passed);
        var justified = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 180, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 180, 110), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 150, 100, 170), Fill(SkiaSharp.SKColors.Black));
        });
        True(Judge(justified, new VisualCheck("justify"), justified).Passed);
        var ragged = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 170, 50), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, 90, 180, 110), Fill(SkiaSharp.SKColors.Black));
        });
        True(!Judge(ragged, new VisualCheck("justify"), ragged).Passed);
        var bottom = Render(c => c.DrawRect(new SkiaSharp.SKRect(20, 240, 300, 300), Fill(SkiaSharp.SKColors.Blue)));
        True(JudgeLenient(bottom, new VisualCheck("viewport-bottom", Color: "blue")).Passed);
        True(!JudgeLenient(bottom, new VisualCheck("viewport-bottom", Color: "orange")).Passed);
    }

    [Test]
    public static void VisualChecks_BorderSidesReadPerSideStylesAndColours()
    {
        // Four solid sides, each a different colour: the "distinct" mode passes.
        var distinct = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 210, 18), Fill(SkiaSharp.SKColors.Blue));    // top
            c.DrawRect(new SkiaSharp.SKRect(10, 162, 210, 170), Fill(SkiaSharp.SKColors.Orange)); // bottom
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 18, 170), Fill(SkiaSharp.SKColors.Green));   // left
            c.DrawRect(new SkiaSharp.SKRect(202, 10, 210, 170), Fill(SkiaSharp.SKColors.Purple)); // right
        });
        True(Judge(distinct, new VisualCheck("border-sides", Mode: "distinct"), distinct).Passed);
        var uniform = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 210, 18), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(10, 162, 210, 170), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 18, 170), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(202, 10, 210, 170), Fill(SkiaSharp.SKColors.Blue));
        });
        True(!Judge(uniform, new VisualCheck("border-sides", Mode: "distinct"), uniform).Passed);
        True(Judge(uniform, new VisualCheck("border-sides", Sides: new Dictionary<string, SideSpec>
        {
            ["top"] = new("solid", "blue"), ["bottom"] = new("solid", "blue"),
            ["left"] = new("solid", "blue"), ["right"] = new("solid", "blue"),
        }), uniform).Passed);
        True(!Judge(uniform, new VisualCheck("border-sides", Sides: new Dictionary<string, SideSpec>
        {
            ["top"] = new("solid", "blue"), ["bottom"] = new("solid", "orange"),
            ["left"] = new("solid", "blue"), ["right"] = new("solid", "blue"),
        }), uniform).Passed);
        // One side missing entirely: not readable as four different edges.
        var threeSides = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 210, 18), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(10, 162, 210, 170), Fill(SkiaSharp.SKColors.Orange));
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 18, 170), Fill(SkiaSharp.SKColors.Green));
        });
        True(!Judge(threeSides, new VisualCheck("border-sides", Mode: "distinct"), threeSides).Passed);
    }

    [Test]
    public static void VisualChecks_TextInkBulletReadsThePaintedWord()
    {
        // bidi-override-003/004: "the word PASS appears below (followed by a bullet on the
        // right)". The paint log's visual text locates the word; the bullet must sit right of
        // the word's own ink.
        const string face = "Arial";
        SkiaSharp.SKBitmap Page(string painted, int bulletX) => Render(c =>
        {
            using var typeface = SkiaSharp.SKTypeface.FromFamilyName(face);
            using var font = new SkiaSharp.SKFont(typeface, 16);
            using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, IsAntialias = true };
            c.DrawText(painted, 100, 60, font, ink);
            if (bulletX > 0) c.DrawCircle(bulletX, 55, 3, ink);
        });
        IReadOnlyList<Lite.Rendering.PaintLog.Entry> Log(string painted) =>
            [new(painted, 100, 60, face, 16, "Left", false, false)];
        var root = Node("BODY", "block");
        var check = new VisualCheck("text-ink", Needle: "pass", Bullet: "right");
        True(VisualChecks.TextInk(check, Page("PASS", 160), root, 0, "", Log("PASS")).Passed, "PASS, then a bullet");
        True(!VisualChecks.TextInk(check, Page("PASS", 0), root, 0, "", Log("PASS")).Passed, "no bullet");
        True(!VisualChecks.TextInk(check, Page("PASS", 90), root, 0, "", Log("PASS")).Passed, "the bullet is on the left");
        // The override not applied: 'SSAP' is painted, the word is not found, and the tree
        // fallback finds no element rendering it.
        True(!VisualChecks.TextInk(check, Page("SSAP", 160), root, 0, "", Log("SSAP")).Passed, "the word is reversed");
        var box = VisualChecks.PaintedWordBox(Log("xx PASS"), 0, "pass");
        True(box is { } b && b.Left > 105 && b.Right > b.Left + 20, "the word's box starts after its prefix");
        True(VisualChecks.PaintedWordBox(Log("PASS"), 80, "pass") is null, "a word above the instructions is not read");
    }

    [Test]
    public static void VisualChecks_FirstLineColorReadsTheGlyphsCoreInk()
    {
        // first-line-selector-001: antialiased green text blends toward white, so a component's
        // own colour can read #219021; the core ink is the stated green.
        SkiaSharp.SKBitmap Lines(SkiaSharp.SKColor first, SkiaSharp.SKColor rest) => Render(c =>
        {
            using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 16);
            using var a = new SkiaSharp.SKPaint { Color = first, IsAntialias = true };
            using var b = new SkiaSharp.SKPaint { Color = rest, IsAntialias = true };
            c.DrawText("Filler Text Filler Text", 8, 40, font, a);
            c.DrawText("Filler Text Filler Text", 8, 60, font, b);
            c.DrawText("Filler Text", 8, 80, font, b);
        });
        var green = new SkiaSharp.SKColor(0, 0x80, 0);
        var check = new VisualCheck("first-line-color", Color: "green");
        var good = Lines(green, SkiaSharp.SKColors.Black);
        True(Judge(good, check, good).Passed, "green first line, black rest");
        var allGreen = Lines(green, green);
        True(!Judge(allGreen, check, allGreen).Passed, "the other lines are green too");
        var black = Lines(SkiaSharp.SKColors.Black, SkiaSharp.SKColors.Black);
        True(!Judge(black, check, black).Passed, "the first line is not green");
    }

    [Test]
    public static void VisualChecks_SameWidthCornerReadsTheBoxesInsideTheBlackContainer()
    {
        // block-replaced-width-003: a black-bordered container encloses a blue box in its upper
        // left and an orange box of the same width below it; neither box is top-level.
        SkiaSharp.SKBitmap Page(int blueLeft, int blueWidth, int orangeWidth, bool inside = true) => Render(c =>
        {
            using var ring = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 3 };
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 290, 290), ring);
            var y = inside ? 13 : 0;
            c.DrawRect(new SkiaSharp.SKRect(blueLeft, y, blueLeft + blueWidth, y + 60), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(13, 73, 13 + orangeWidth, 133), Fill(SkiaSharp.SKColors.Orange));
        });
        var check = new VisualCheck("same-width-corner", ColorB: "orange");
        var good = Page(13, 150, 150);
        True(VisualChecks.SameWidthCorner(check, good, 0).Passed, "same widths, blue in the upper-left corner");
        var narrow = Page(13, 150, 100);
        True(!VisualChecks.SameWidthCorner(check, narrow, 0).Passed, "the orange box is narrower");
        var centred = Page(130, 150, 150);
        True(!VisualChecks.SameWidthCorner(check, centred, 0).Passed, "the blue box is not in the upper-left corner");
        var outside = Render(c =>
        {
            using var ring = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 3 };
            c.DrawRect(new SkiaSharp.SKRect(10, 150, 290, 290), ring);
            c.DrawRect(new SkiaSharp.SKRect(13, 10, 163, 70), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(13, 80, 163, 140), Fill(SkiaSharp.SKColors.Orange));
        });
        True(!VisualChecks.SameWidthCorner(check, outside, 0).Passed, "no container encloses the blue box");
    }

    [Test]
    public static void VisualChecks_CornersNeedFourSquaresOnAllCorners()
    {
        var corner = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 40, 240, 240), Fill(SkiaSharp.SKColors.Yellow));
            foreach (var (x, y) in new[] { (30, 30), (230, 30), (30, 230), (230, 230) })
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + 20, y + 20), Fill(SkiaSharp.SKColors.Blue));
        });
        True(Judge(corner, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), corner).Passed);
        var missing = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 40, 240, 240), Fill(SkiaSharp.SKColors.Yellow));
            foreach (var (x, y) in new[] { (30, 30), (230, 30), (30, 230) })
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + 20, y + 20), Fill(SkiaSharp.SKColors.Blue));
        });
        True(!Judge(missing, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), missing).Passed);
        // box-offsets-*-pos-001: a white label cuts each 25px square into touching pieces; each
        // square still counts once.
        SkiaSharp.SKBitmap Labelled(Action<SkiaSharp.SKCanvas>? extra = null) => Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 40, 240, 240), Fill(SkiaSharp.SKColors.Yellow));
            foreach (var (x, y) in new[] { (28, 28), (228, 28), (28, 228), (228, 228) })
            {
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + 25, y + 25), Fill(SkiaSharp.SKColors.Blue));
                // A 'T': its bar reaches the square's left edge and its stem splits the rest.
                c.DrawRect(new SkiaSharp.SKRect(x, y + 6, x + 18, y + 8), Fill(SkiaSharp.SKColors.White));
                c.DrawRect(new SkiaSharp.SKRect(x + 8, y + 6, x + 10, y + 25), Fill(SkiaSharp.SKColors.White));
            }
            extra?.Invoke(c);
        });
        var labelled = Labelled();
        True(Judge(labelled, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), labelled).Passed,
            "labelled squares count once each");
        // Fail closed: a fifth, separate square is still one too many, and a blue strip that
        // grows a corner past the 40px square bound is no square.
        var fifth = Labelled(c => c.DrawRect(new SkiaSharp.SKRect(130, 130, 150, 150), Fill(SkiaSharp.SKColors.Blue)));
        True(!Judge(fifth, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), fifth).Passed, "five squares");
        var grown = Labelled(c => c.DrawRect(new SkiaSharp.SKRect(53, 28, 80, 53), Fill(SkiaSharp.SKColors.Blue)));
        True(!Judge(grown, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), grown).Passed, "a 52px corner");
        // Squares inside the corners (offsets 0 in the padding box) sit at the corners; a square
        // moved 20px along an edge does not.
        SkiaSharp.SKBitmap Inside(int shift) => Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 40, 240, 240), Fill(SkiaSharp.SKColors.Yellow));
            foreach (var (x, y) in new[] { (40 + shift, 40), (215, 40), (40, 215), (215, 215) })
                c.DrawRect(new SkiaSharp.SKRect(x, y, x + 25, y + 25), Fill(SkiaSharp.SKColors.Blue));
        });
        var inside = Inside(0);
        True(Judge(inside, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), inside).Passed, "squares inside the corners");
        var moved = Inside(20);
        True(!Judge(moved, new VisualCheck("corners", Color: "blue", BoxColor: "yellow"), moved).Passed, "a square off its corner");
    }

    // ------------------------------------------------------------------
    // Probe batch 3: the scroll protocol, the paint-log judges and the new
    // long-tail component judges.
    // ------------------------------------------------------------------

    [Test]
    public static void VisualChecks_BorderSampleRingSurvivesAConnectedGridComponent()
    {
        // border-conflict-style-001's shape: a 3x3 collapsed table whose cells all declare
        // the same border (5px dashed lime). Every shared grid line paints the same winner,
        // so the whole grid is ONE connected ink component whose bounding box spans the
        // table — far beyond the #center crop. The border-sample judge must read the center
        // ring's sides from the ink inside the crop (all four sides read dashed) instead of
        // excluding every side as crop-truncated because the component's bbox exceeds it,
        // which read the ring "unclassified" and failed the case regardless of the engine.
        var bitmap = Render(c =>
        {
            using var p = new SkiaSharp.SKPaint
            {
                Color = SkiaSharp.SKColors.Lime,
                StrokeWidth = 5,
                IsAntialias = true,
            };
            p.PathEffect = SkiaSharp.SKPathEffect.CreateDash([15, 10], 0);
            // The 3x3 grid: four vertical and four horizontal dashed lines, all touching.
            foreach (var x in new[] { 40, 120, 200, 280 }) c.DrawLine(x, 60, x, 240, p);
            foreach (var y in new[] { 60, 120, 180, 240 }) c.DrawLine(40, y, 280, y, p);
            // The standalone sample box (#table1's cell): one dashed ring on its own.
            c.DrawLine(315, 25, 385, 25, p);
            c.DrawLine(315, 85, 385, 85, p);
            c.DrawLine(315, 25, 315, 85, p);
            c.DrawLine(385, 25, 385, 85, p);
        });
        var verdict = VisualChecks.Evaluate(new VisualCheck("border-sample"),
            new RenderSet(bitmap, null, bitmap), RingNodeTree(), Sentence, "p");
        True(verdict.Passed, $"the center ring should read dashed like the sample, got: {verdict.Detail}");

        // The hidden variant: 'hidden' wins every conflict and paints nothing (§17.6.2.1),
        // so the center's shared edges carry no ink while the rest of the grid still paints.
        var hidden = Render(c =>
        {
            using var p = new SkiaSharp.SKPaint
            {
                Color = SkiaSharp.SKColors.Lime,
                StrokeWidth = 5,
                IsAntialias = true,
            };
            p.PathEffect = SkiaSharp.SKPathEffect.CreateDash([15, 10], 0);
            foreach (var x in new[] { 40, 280 }) c.DrawLine(x, 60, x, 240, p);
            foreach (var y in new[] { 60, 240 }) c.DrawLine(40, y, 280, y, p);
            // The center's own grid lines are suppressed; the segments bounding the center
            // cell stop short so their stroke half-width stays clear of the center ring band
            // (the band reaches 6px out from the padding box; strokes end 8px out).
            c.DrawLine(120, 60, 120, 112, p);
            c.DrawLine(200, 60, 200, 112, p);
            c.DrawLine(120, 188, 120, 240, p);
            c.DrawLine(200, 188, 200, 240, p);
            c.DrawLine(40, 120, 112, 120, p);
            c.DrawLine(288, 120, 280, 120, p);
            c.DrawLine(40, 180, 112, 180, p);
            c.DrawLine(288, 180, 280, 180, p);
        });
        var hiddenVerdict = VisualChecks.Evaluate(new VisualCheck("border-sample", Variant: "none"),
            new RenderSet(hidden, null, hidden), RingNodeTree(), Sentence, "p");
        True(hiddenVerdict.Passed, $"a hidden-won center ring should read none, got: {hiddenVerdict.Detail}");
    }

    private const string Sentence = "Test passes if the center box has a dashed border.";

    /// <summary>The border-sample judge's tree: #center between the middle grid lines and
    /// #table1 as the standalone sample cell (FirstLeafCell reads its display).</summary>
    private static Lite.Models.LayoutNode RingNodeTree()
    {
        var style = Parser.ParseFragment("<div></div>")[0].Style;
        var root = new Lite.Models.LayoutNode(null, "DIV", "", style);
        // The instruction paragraph the self-describing prelude anchors to.
        var instructions = new Lite.Models.LayoutNode(null, "P", Sentence, style);
        instructions.Box = new Lite.Layout.BoxDimensions { ContentBox = new SkiaSharp.SKRect(8, 4, 380, 20) };
        var center = new Lite.Models.LayoutNode(null, "DIV", "", style);
        center.Attributes["id"] = "center";
        center.Box = new Lite.Layout.BoxDimensions
        {
            ContentBox = new SkiaSharp.SKRect(125, 125, 195, 175),
            Border = new Lite.Layout.EdgeSizes { Top = 5, Right = 5, Bottom = 5, Left = 5 },
        };
        var sample = new Lite.Models.LayoutNode(null, "DIV", "", style);
        sample.Attributes["id"] = "table1";
        sample.StyleOverrides["display"] = "table-cell";
        sample.Box = new Lite.Layout.BoxDimensions
        {
            ContentBox = new SkiaSharp.SKRect(320, 30, 380, 80),
            Border = new Lite.Layout.EdgeSizes { Top = 5, Right = 5, Bottom = 5, Left = 5 },
        };
        root.AddChild(instructions);
        root.AddChild(center);
        root.AddChild(sample);
        return root;
    }

    private static Lite.Models.LayoutNode ScrollBoxNode()
    {
        var style = Parser.ParseFragment("<div></div>")[0].Style;
        var root = new Lite.Models.LayoutNode(null, "HTML", "", style);
        var body = new Lite.Models.LayoutNode(null, "BODY", "", style);
        var box = new Lite.Models.LayoutNode(null, "DIV", "", style);
        root.Children.Add(body);
        body.Children.Add(box);
        var dimensions = box.Box;
        dimensions.ContentBox = new SkiaSharp.SKRect(100, 100, 300, 300);
        box.Box = dimensions;
        box.ScrollState = new ElementScrollState { ContentHeight = 400, ContainerHeight = 200 };
        return root;
    }

    /// <summary>A cat line-art tile: black strokes on a white body — the corpus's image ink
    /// (the tile's white body is part of what the two-tone detector reads against a colored
    /// box background).</summary>
    private static void DrawCatTiles(SkiaSharp.SKCanvas canvas, int fromY, int toY)
    {
        using var black = Fill(SkiaSharp.SKColors.Black);
        using var white = Fill(SkiaSharp.SKColors.White);
        for (var y = fromY; y < toY; y += 99)
            for (var x = 20; x < 380; x += 98)
            {
                canvas.DrawRect(new SkiaSharp.SKRect(x, y, x + 98, y + 99), white);           // tile body
                canvas.DrawRect(new SkiaSharp.SKRect(x, y, x + 98, y + 8), black);            // ears band
                canvas.DrawRect(new SkiaSharp.SKRect(x, y + 40, x + 98, y + 44), black);      // whiskers band
                canvas.DrawRect(new SkiaSharp.SKRect(x + 10, y + 80, x + 88, y + 84), black); // paws band
            }
    }

    private static (SkiaSharp.SKBitmap Bitmap, LayoutNode Root) RenderPage(string css, string body)
    {
        var page = Parser.ParseChildPage(
            $"<!DOCTYPE html><html><head><style>{css}</style></head><body>{body}</body></html>",
            isSrcdoc: true, "http://test/", 800, 600);
        var bitmap = Drawer.DrawToBitmap(800, 600, page.Root, new Viewport { ViewportHeight = 600 });
        return (bitmap, page.Root);
    }

    [Test]
    public static void VisualChecks_InteractionJudgesNeedTheStateChange()
    {
        // The interaction protocol judges the interacted render with the stated check and the
        // at-rest render with its negation: a condition that already holds at rest is not
        // produced by the state change, and one missing while interacting fails outright.
        const string sentence = "Test passes if there is a box around the \"Filler Text\" below when the text is hovered over.";
        var body = $"<p>{sentence.Replace("\"", "&quot;")}</p><div><span>Filler Text</span></div>";
        var (ringed, root) = RenderPage("span { outline: 10px solid black }", body);
        var (plain, _) = RenderPage("", body);
        var box = new VisualCheck("no-ring", Variant: "present", Needle: "filler text",
            Interaction: new InteractionSpec("hover", "filler text"));
        True(VisualChecks.Evaluate(box, new RenderSet(ringed, null, plain), root, sentence, "p").Passed,
            "a ring while hovered and none at rest passes");
        True(!VisualChecks.Evaluate(box, new RenderSet(plain, null, plain), root, sentence, "p").Passed,
            "no ring while hovered fails");
        True(!VisualChecks.Evaluate(box, new RenderSet(ringed, null, ringed), root, sentence, "p").Passed,
            "a ring already at rest fails: the hover did not produce it");

        const string colorSentence = "Test passes if the \"Filler Text\" below is initially black, when it is activated it turns green, and it returns to black when it is deactivated.";
        var colorBody = $"<p>{colorSentence.Replace("\"", "&quot;")}</p><div>Filler Text</div>";
        var (green, colorRoot) = RenderPage("div { color: green }", colorBody);
        var (black, _) = RenderPage("", colorBody);
        var cycle = new VisualCheck("text-color", Color: "green", Needle: "filler text",
            Interaction: new InteractionSpec("active", "filler text", "black"));
        True(VisualChecks.Evaluate(cycle, new RenderSet(green, black, black), colorRoot, colorSentence, "p").Passed,
            "green while pressed, black before and after the release passes");
        True(!VisualChecks.Evaluate(cycle, new RenderSet(green, green, black), colorRoot, colorSentence, "p").Passed,
            "still green after the release fails the 'returns to black' phase");

        // text-on-background: the stated background AND ink, absent at rest.
        const string bgSentence = "The next paragraph should have a green background color and a white text color on :hover.";
        var bgBody = $"<p>{bgSentence}</p><p>Hover me</p>";
        var (painted, bgRoot) = RenderPage("p + p { background-color: green; color: white }", bgBody);
        var (whiteOnly, _) = RenderPage("p + p { color: white }", bgBody);
        var (unstyled, _) = RenderPage("", bgBody);
        var onBackground = new VisualCheck("text-on-background", Color: "white", BoxColor: "green", Anchor: "next",
            Interaction: new InteractionSpec("hover", "next"));
        True(VisualChecks.Evaluate(onBackground, new RenderSet(painted, null, unstyled), bgRoot, bgSentence, "p").Passed,
            "white on green while hovered, plain at rest passes");
        True(!VisualChecks.Evaluate(onBackground, new RenderSet(whiteOnly, null, unstyled), bgRoot, bgSentence, "p").Passed,
            "white text with no green background fails");

        // bolder: the subject's own ink must grow; an unchanged render is not bold.
        const string boldSentence = "When you hover over these lines they should go bold:";
        var boldBody = $"<p>{boldSentence}</p><p>| <span>test test</span> |</p>";
        var (bolded, boldRoot) = RenderPage("span { font-weight: bold }", boldBody);
        var (regular, _) = RenderPage("", boldBody);
        var bolder = new VisualCheck("bolder", Needle: "test test",
            Interaction: new InteractionSpec("hover", "test test", Each: true));
        True(VisualChecks.Evaluate(bolder, new RenderSet(bolded, null, regular), boldRoot, boldSentence, "p").Passed,
            "a bold run while hovered passes");
        True(!VisualChecks.Evaluate(bolder, new RenderSet(regular, null, regular), boldRoot, boldSentence, "p").Passed,
            "an unchanged weight fails");

        // 'every' with rest 'same': each state must keep the stated colour.
        const string stay = "Whatever you do to this link, it should stay green. (hover, focus, activate, follow)";
        var linkBody = $"<p><a href=''>{stay[..48]}</a> (hover, focus, activate, follow)</p>";
        var (greenLink, linkRoot) = RenderPage("a { color: green }", linkBody);
        var (redLink, _) = RenderPage("a { color: red }", linkBody);
        var every = new VisualCheck("text-color", Color: "green", Anchor: "link",
            Interaction: new InteractionSpec("every", "link", "same"));
        True(VisualChecks.Evaluate(every, new RenderSet(greenLink, greenLink, greenLink, null,
            [("focused", greenLink), ("activated", greenLink)]), linkRoot, stay, "p").Passed, "green in every state passes");
        True(!VisualChecks.Evaluate(every, new RenderSet(greenLink, greenLink, greenLink, null,
            [("focused", redLink), ("activated", greenLink)]), linkRoot, stay, "p").Passed, "red while focused fails");
    }

    [Test]
    public static void ApprovedRenders_DecideByHashAndNeverOnAStaleApproval()
    {
        using var render = new SkiaSharp.SKBitmap(10, 10);
        render.Erase(SkiaSharp.SKColors.Green);
        var approved = new ApprovedRenders.Entry("p", ApprovedRenders.Platform, "10x10", ApprovedRenders.Hash(render), "s", "op", "2026-11-19");
        True(ApprovedRenders.Judge(approved, render).Passed, "the approved pixels pass");
        using var drifted = render.Copy();
        drifted.SetPixel(3, 3, SkiaSharp.SKColors.Red);
        True(ApprovedRenders.Judge(approved, drifted).Cat == WptRunner.Cat.ManualPending, "a one-pixel drift needs re-review");
        True(ApprovedRenders.Judge(approved with { Platform = "other-arch" }, render).Cat == WptRunner.Cat.ManualPending,
            "an approval on another platform is not evidence here");
        True(ApprovedRenders.Judge(approved with { Viewport = "800x600" }, render).Cat == WptRunner.Cat.ManualPending,
            "an approval at another viewport is not evidence here");
    }

    [Test]
    public static void VisualChecks_BorderSampleReadsTheResolvedEdges()
    {
        // border-conflict-style: the center cell's §17.6.2.1 winners against the one-cell sample.
        var lime = new SkiaSharp.SKColor(0, 0xff, 0);
        Dictionary<string, EdgeBorder> Edges(BorderStyle style, float width, SkiaSharp.SKColor color) =>
            new[] { "top", "right", "bottom", "left" }.ToDictionary(s => s, _ => new EdgeBorder(width, style, color));
        var inked = new VisualChecks.Ring("dotted", 5, lime, [lime], 1, 4, 20);
        var blank = new VisualChecks.Ring("none", 0, SkiaSharp.SKColors.White, [], 0, 0, 0);
        var sample = Edges(BorderStyle.Dotted, 5, lime);
        True(VisualChecks.BorderSampleFromEngine("a", Edges(BorderStyle.Dotted, 5, lime), sample, inked).Passed,
            "a matching resolution that paints the winning color passes");
        True(!VisualChecks.BorderSampleFromEngine("a", Edges(BorderStyle.Double, 5, lime), sample, inked).Passed,
            "a different winning style fails");
        True(!VisualChecks.BorderSampleFromEngine("a", Edges(BorderStyle.Dotted, 3, lime), sample, inked).Passed,
            "a different winning width fails");
        True(!VisualChecks.BorderSampleFromEngine("a", Edges(BorderStyle.Dotted, 5, lime), sample, blank).Passed,
            "a visible winner that paints nothing fails");
        True(VisualChecks.BorderSampleFromEngine("a", Edges(BorderStyle.Hidden, 5, lime), Edges(BorderStyle.None, 0, lime), blank).Passed,
            "hidden against none (both absent) with no ink passes");
    }

    [Test]
    public static void VisualChecks_CenteredCatVariantMatchesTheCasesOwnTile()
    {
        // background-089 family: "after scrolling to the bottom of the box, there is a cat image
        // that is not cut off, and it is centered at the bottom of the box". The tile's own
        // strokes reach its edges (its feet fill ~19% of its bottom rows), so the judge matches
        // the case's support/cat.png rather than reading the edges as "cut".
        const string path = "css21-official/html4/background-089.htm";
        var catFile = Path.Combine(ConformancePaths.Vendor, "css21-official-20110323", "html4", "support", "cat.png");
        using var cat = SkiaSharp.SKBitmap.Decode(catFile);
        True(cat is not null, "the vendored cat.png must exist");
        var root = ScrollBoxNode();  // content box 100..300 on both axes; a vertical bar only
        var cx = (100 + 300 - (int)(ElementScrollState.BarWidth + ElementScrollState.BarMargin)) / 2;
        SkiaSharp.SKBitmap Tiled(int phaseX, int phaseY) => Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(100, 100, 300, 300), Fill(SkiaSharp.SKColors.Green));
            c.Save();
            c.ClipRect(new SkiaSharp.SKRect(100, 100, 300, 300));
            for (var y = 300 - cat!.Height + phaseY; y > 100 - cat.Height; y -= cat.Height)
                for (var x = cx - cat.Width / 2 + phaseX - 3 * cat.Width; x < 300; x += cat.Width)
                    c.DrawBitmap(cat, x, y);
            c.Restore();
        });
        var check = new VisualCheck("scroll-cats-moved", Variant: "center", Scroll: new ScrollSpec("bottom-center"));
        var whole = VisualChecks.Evaluate(check, new RenderSet(Tiled(0, 0), null, Tiled(0, 50)), root, "x", path);
        True(whole.Passed, whole.Detail);
        var cut = VisualChecks.Evaluate(check, new RenderSet(Tiled(cat!.Width / 2, 0), null, Tiled(0, 50)), root, "x", path);
        True(!cut.Passed, "a tile cut at the bottom center must fail");
    }

    [Test]
    public static void VisualChecks_ScrollJudgesDecideTheCatCorpus()
    {
        // scroll-cats-bottom: the bottom band must gain image ink after scrolling. The box's
        // own background is green — the cat tile is black line art on white, which only reads
        // as image ink against a non-white background (exactly the corpus's construction).
        var root = ScrollBoxNode();
        var before = Render(c => c.DrawRect(new SkiaSharp.SKRect(100, 100, 300, 300), Fill(SkiaSharp.SKColors.Green)));
        var after = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(100, 100, 300, 300), Fill(SkiaSharp.SKColors.Green));
            DrawCatTiles(c, 230, 300);
        });
        var scrolled = VisualChecks.ApplyScroll(new ScrollSpec("bottom"), root);
        True(scrolled is not null && scrolled.ScrollState!.ScrollY == 200);
        var bottom = VisualChecks.Evaluate(new VisualCheck("scroll-cats-bottom", Scroll: new ScrollSpec("bottom")),
            new RenderSet(after, null, before), root, "x", "p");
        True(bottom.Passed);
        var beforeToo = VisualChecks.Evaluate(new VisualCheck("scroll-cats-bottom", Scroll: new ScrollSpec("bottom")),
            new RenderSet(after, null, after), root, "x", "p");
        True(!beforeToo.Passed);  // ink already present before scrolling fails the "appears" read

        // scroll-cats-moved: ink before and after, and the renders differ.
        var movedBefore = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(100, 100, 300, 300), Fill(SkiaSharp.SKColors.Green));
            c.Save();
            c.ClipRect(new SkiaSharp.SKRect(100, 100, 300, 300));
            DrawCatTiles(c, 100, 300);
            c.Restore();
        });
        var movedAfter = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(100, 100, 300, 300), Fill(SkiaSharp.SKColors.Green));
            c.Save();
            c.ClipRect(new SkiaSharp.SKRect(100, 100, 300, 300));
            c.Translate(0, -50);
            DrawCatTiles(c, 100, 350);
            c.Restore();
        });
        var moved = VisualChecks.Evaluate(new VisualCheck("scroll-cats-moved", Scroll: new ScrollSpec("bottom")),
            new RenderSet(movedAfter, null, movedBefore), root, "x", "p");
        True(moved.Passed);
        var unmoved = VisualChecks.Evaluate(new VisualCheck("scroll-cats-moved", Scroll: new ScrollSpec("bottom")),
            new RenderSet(movedBefore, null, movedBefore), root, "x", "p");
        True(!unmoved.Passed);

        // scroll-cats-still: fixed attachment — ink present and the render unchanged.
        var still = VisualChecks.Evaluate(new VisualCheck("scroll-cats-still", Scroll: new ScrollSpec("bottom")),
            new RenderSet(movedBefore, null, movedBefore), root, "x", "p");
        True(still.Passed);
    }

    [Test]
    public static void VisualChecks_PaintedLinesReadBandsTopToBottomFragmentsLeftToRight()
    {
        var paint = new List<Lite.Rendering.PaintLog.Entry>
        {
            new("world", 100, 100, "Ahem", 16, "Left", false, false),
            new("hello ", 20, 100, "Ahem", 16, "Left", false, false),
            new("second", 20, 200, "Ahem", 16, "Left", false, false),
        };
        var lines = VisualChecks.PaintedLines(paint);
        True(lines.Count == 2);
        True(lines[0] == "hello world");
        True(lines[1] == "second");
    }

    [Test]
    public static void VisualChecks_PaintedFontReadsSizeStyleAndPitch()
    {
        var paint = new List<Lite.Rendering.PaintLog.Entry>
        {
            new("dummy", 20, 100, "CSSTest", 18, "Left", true, true),
            new("dummy", 20, 127, "CSSTest", 18, "Left", true, true),
            new("dummy", 20, 154, "CSSTest", 18, "Left", true, true),
        };
        const string sentence = "This text should be 18px. dummy text dummy text dummy text";
        var pass = VisualChecks.Evaluate(new VisualCheck("painted-font", Count: 18, Mode: "italic", Edge: "27"),
            new RenderSet(Render(_ => { }), null, null, paint), ScrollRootWithInstructions(), sentence, "p");
        True(pass.Passed);
        var wrongSize = VisualChecks.Evaluate(new VisualCheck("painted-font", Count: 13),
            new RenderSet(Render(_ => { }), null, null, paint), ScrollRootWithInstructions(), sentence, "p");
        True(!wrongSize.Passed);
        var wrongPitch = VisualChecks.Evaluate(new VisualCheck("painted-font", Edge: "36"),
            new RenderSet(Render(_ => { }), null, null, paint), ScrollRootWithInstructions(), sentence, "p");
        True(!wrongPitch.Passed);
        var wrongStyle = VisualChecks.Evaluate(new VisualCheck("painted-font", Mode: "normal"),
            new RenderSet(Render(_ => { }), null, null, paint), ScrollRootWithInstructions(), sentence, "p");
        True(!wrongStyle.Passed);
    }

    /// <summary>A root whose first paragraph is the instruction text, so the layout-anchored
    /// judges find the region top (the paint-log judges only read entries below it).</summary>
    private static Lite.Models.LayoutNode ScrollRootWithInstructions()
    {
        var root = ScrollBoxNode();
        var p = new Lite.Models.LayoutNode(null, "P", "This text should be 18px. dummy text dummy text dummy text", root.Style);
        p.Box = new BoxDimensions { ContentBox = new SkiaSharp.SKRect(0, 0, 400, 20) };
        root.Children[0].Children.Add(p);
        return root;
    }

    [Test]
    public static void VisualChecks_SlantPairAndLineBelowReadShapeGeometry()
    {
        var slant = Render(c =>
        {
            using var path = new SkiaSharp.SKPath();
            path.MoveTo(20, 30); path.LineTo(120, 30); path.LineTo(110, 80); path.LineTo(10, 80); path.Close();
            c.DrawPath(path, Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(140, 30, 240, 80), Fill(SkiaSharp.SKColors.Blue));
        });
        True(Judge(slant, new VisualCheck("slant-pair")).Passed);
        True(!Judge(Render(c => c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 80), Fill(SkiaSharp.SKColors.Blue))),
            new VisualCheck("slant-pair")).Passed);

        var lineBelow = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 40, 160, 140), Fill(SkiaSharp.SKColors.Orange));
            c.DrawRect(new SkiaSharp.SKRect(40, 145, 160, 149), Fill(SkiaSharp.SKColors.Green));
        });
        True(Judge(lineBelow, new VisualCheck("line-below", ColorA: "orange", ColorB: "green")).Passed);
        True(!Judge(lineBelow, new VisualCheck("line-below", ColorA: "orange", ColorB: "blue")).Passed);
    }

    [Test]
    public static void VisualChecks_GradientLighterReadsIncreasingLightness()
    {
        var ramp = Render(c =>
        {
            byte[] tones = [40, 90, 140];
            for (var i = 0; i < 3; i++)
                c.DrawRect(new SkiaSharp.SKRect(20 + i * 60, 30, 70 + i * 60, 90), Fill(new SkiaSharp.SKColor(0, 0, tones[i])));
        });
        True(Judge(ramp, new VisualCheck("gradient-lighter", Color: "blue")).Passed);
        var inverted = Render(c =>
        {
            byte[] tones = [140, 90, 40];
            for (var i = 0; i < 3; i++)
                c.DrawRect(new SkiaSharp.SKRect(20 + i * 60, 30, 70 + i * 60, 90), Fill(new SkiaSharp.SKColor(0, 0, tones[i])));
        });
        True(!Judge(inverted, new VisualCheck("gradient-lighter", Color: "blue")).Passed);
    }

    [Test]
    public static void VisualChecks_SpansStackRequiresCoverageOfTheWholeStack()
    {
        var spans = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 40, 230), Fill(SkiaSharp.SKColors.Blue));
            foreach (var y in new[] { 30, 110, 190 })
                c.DrawRect(new SkiaSharp.SKRect(120, y, 180, y + 40), Fill(SkiaSharp.SKColors.Orange));
        });
        True(Judge(spans, new VisualCheck("spans-stack", ColorA: "blue", ColorB: "orange")).Passed);
        var shortSpan = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 40, 120), Fill(SkiaSharp.SKColors.Blue));
            foreach (var y in new[] { 30, 110, 190 })
                c.DrawRect(new SkiaSharp.SKRect(120, y, 180, y + 40), Fill(SkiaSharp.SKColors.Orange));
        });
        True(!Judge(shortSpan, new VisualCheck("spans-stack", ColorA: "blue", ColorB: "orange")).Passed);
    }

    [Test]
    public static void VisualChecks_InsetTopSidesReadsTheInsetFamily()
    {
        var inset = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 20, 300, 200), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(24, 24, 150, 60), Fill(SkiaSharp.SKColors.Teal));
            c.DrawRect(new SkiaSharp.SKRect(154, 24, 296, 60), Fill(SkiaSharp.SKColors.Teal));
        });
        True(Judge(inset, new VisualCheck("shape-relation", Relation: "inset-top-sides", ColorA: "teal", ColorB: "blue")).Passed);
        var crossing = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 20, 300, 200), Fill(SkiaSharp.SKColors.Blue));
            c.DrawRect(new SkiaSharp.SKRect(10, 24, 150, 60), Fill(SkiaSharp.SKColors.Teal));
        });
        True(!Judge(crossing, new VisualCheck("shape-relation", Relation: "inset-top-sides", ColorA: "teal", ColorB: "blue")).Passed);
    }

    [Test]
    public static void VisualChecks_HeightBandRelaxesSimilarityToAFactorOfTwo()
    {
        var band = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 80), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(140, 30, 200, 110), Fill(SkiaSharp.SKColors.Blue));
        });
        True(Judge(band, new VisualCheck("shape-relation", Relation: "height-band", ColorA: "blue", ColorB: "black")).Passed);
        var far = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 120, 80), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(140, 30, 200, 200), Fill(SkiaSharp.SKColors.Blue));
        });
        True(!Judge(far, new VisualCheck("shape-relation", Relation: "height-band", ColorA: "blue", ColorB: "black")).Passed);
    }

    [Test]
    public static void ScrollState_ClampsHorizontalScroll()
    {
        var ss = new ElementScrollState { ContentHeight = 400, ContainerHeight = 200, ContentWidth = 600, ContainerWidth = 200 };
        ss.ScrollXTo(1000);
        True(ss.ScrollX == 400);
        ss.ScrollXTo(-5);
        True(ss.ScrollX == 0);
        True(ss.NeedsHorizontalScrollbar && !new ElementScrollState().NeedsHorizontalScrollbar);
    }

    [Test]
    public static void WptRunner_ManualPendingRouteRunsTheOracleButCannotPass()
    {
        // A reviewed manual-pending entry with no machine check (link-visited-selector-001 needs
        // a browsing history) runs its WPT manual-kind copy through the fail-closed oracle: failure
        // red fails it, a clean render stays manual-pending. It is never "unexecuted".
        const string pending = "css/CSS2/selectors/link-visited-selector-001.xht";
        var manual = new WptCase(pending, pending, "manual", "window", false, false, []);
        True(SelfTestOracle.Condition(pending) is { ManualPending: true, Check: null });
        True(WptRunner.IsManualPendingRoute(manual, pending));
        Equal("selftest", WptRunner.EvidenceKind(manual, pending));
        // A machine-checked manual copy already has the stronger route; a visual copy is the
        // selftest route; an unreviewed manual case still has none.
        const string checkedManual = "css/CSS2/backgrounds/background-012.xht";
        True(!WptRunner.IsManualPendingRoute(new WptCase(checkedManual, checkedManual, "manual", "window", false, false, []), checkedManual));
        True(!WptRunner.IsManualPendingRoute(new WptCase(pending, pending, "visual", "window", false, false, []), pending));
        const string noCheck = "css/CSS2/ui/no-such-manual-case.xht";
        True(!WptRunner.IsManualPendingRoute(new WptCase(noCheck, noCheck, "manual", "window", false, false, []), noCheck));
        // The oracle can only leave it pending, never a pass.
        var clean = new WptRunner.RunResult(WptRunner.Cat.Pass, "no failure red", 1, 0,
            [new("no failure red", 0, null)], 0);
        var decided = SelfTestOracle.Decide(pending, "manual", clean, null, _ => null, manualPending: true);
        True(decided.Cat == WptRunner.Cat.ManualPending && !decided.Passed);
        // A reviewed state-dependent entry turns the at-rest red scan off (its subject is red
        // BY DESIGN until the stated hover/removal state); an ordinary entry scans.
        True(!SelfTestOracle.Condition("css/CSS2/selectors/dom-hover-001.xht").RedScan);
        True(SelfTestOracle.Condition(pending).RedScan);
    }

    [Test]
    public static void VisualChecks_FirstLineMarkerReadsThePlainAndFlowBelowVariants()
    {
        // list-style-001/016: "the text below has a square bullet" is satisfied by a single
        // line whose bullet starts it; the longer "second line flows below that bullet"
        // sentence still needs the second line.
        const string sentence = "Test passes if the text below has a square bullet.";
        using var oneLine = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 28, 38), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(36, 30, 120, 40), Fill(SkiaSharp.SKColors.Black));
        });
        var root = Node("html", "block");
        var instructions = Node("p", "block");
        instructions.TextOverride = sentence;
        instructions.Box = new Lite.Layout.BoxDimensions { ContentBox = new SkiaSharp.SKRect(0, 0, 400, 20) };
        root.AddChild(instructions);
        var plain = VisualChecks.Evaluate(new VisualCheck("first-line-marker"),
            new RenderSet(oneLine, null, null), root, sentence, "x");
        True(plain.Passed);
        var flowBelow = VisualChecks.Evaluate(new VisualCheck("first-line-marker", Mode: "flow-below"),
            new RenderSet(oneLine, null, null), root, sentence, "x");
        True(flowBelow.Cat == WptRunner.Cat.Unsupported);
    }

    [Test]
    public static void VisualChecks_PaintedFontReadsTheInstructionParagraphAndFailsClosed()
    {
        // c527: the instruction paragraph IS the tested face, so with nothing painted below
        // the instructions the judge reads the runs inside the instruction node. A run set
        // that honours size, pitch and family passes; a later baseline fails; the two
        // unreadable families (small-caps, an unconstrained sentence) stay unsupported.
        const string sentence = "This text should be 18px serif.";
        var root = Node("html", "block");
        var paragraph = Node("p", "block");
        paragraph.TextOverride = sentence;
        paragraph.Box = new Lite.Layout.BoxDimensions
        {
            ContentBox = new SkiaSharp.SKRect(0, 0, 400, 60),
        };
        root.AddChild(paragraph);
        using var bitmap = Render(_ => { });
        var paint = new List<Lite.Rendering.PaintLog.Entry>
        {
            new(sentence, 0, 18, "Liberation Serif", 18, "left", false, false),
            new("second line", 0, 45, "Liberation Serif", 18, "left", false, false),
        };
        var faithful = new VisualCheck("painted-font", Count: 18, Edge: "27", Shape: "serif");
        True(VisualChecks.Evaluate(faithful, new RenderSet(bitmap, null, null, paint), root, sentence, "x").Passed);
        var strained = new List<Lite.Rendering.PaintLog.Entry> { paint[0], paint[1] with { BaselineY = 60 } };
        True(!VisualChecks.Evaluate(faithful, new RenderSet(bitmap, null, null, strained), root, sentence, "x").Passed);
        var smallCaps = new VisualCheck("painted-font", Count: 18, Mode: "small-caps");
        True(VisualChecks.Evaluate(smallCaps, new RenderSet(bitmap, null, null, paint), root, sentence, "x").Cat == WptRunner.Cat.Unsupported);
        var empty = new VisualCheck("painted-font");
        True(VisualChecks.Evaluate(empty, new RenderSet(bitmap, null, null, paint), root, sentence, "x").Cat == WptRunner.Cat.Unsupported);
        // The strict decoration templates keep their stated polarity and subject route.
        True(SelfTestOracle.Condition("css21-official/html4/text-decoration-propagation-003.htm").Check is { Under: true });
        True(SelfTestOracle.Condition("css21-official/html4/text-decoration-071.htm").Check is { Through: false, Anchor: "next" });
    }

    [Test]
    public static void VisualChecks_PaintedBulletAndColumnsReadThePaintLog()
    {
        const string sentence = "Test passes if there is a bullet (\u25A0) in the box below.";
        static LayoutNode RootFor(string text)
        {
            var root = Node("html", "block");
            var instructions = Node("p", "block");
            instructions.TextOverride = text;
            instructions.Box = new Lite.Layout.BoxDimensions { ContentBox = new SkiaSharp.SKRect(0, 0, 400, 20) };
            root.AddChild(instructions);
            return root;
        }
        var root = RootFor(sentence);
        using var bitmap = Render(_ => { });
        var bullet = new VisualCheck("painted-bullet", Variant: "square");
        var drawn = new List<Lite.Rendering.PaintLog.Entry> { new("\u25AA", 10, 40, "Arial", 16, "left", false, false) };
        var drewBullet = VisualChecks.Evaluate(bullet, new RenderSet(bitmap, null, null, drawn), root, sentence, "x");
        True(drewBullet.Passed, $"bullet: {drewBullet.Detail}");
        var words = new List<Lite.Rendering.PaintLog.Entry> { new("AB", 10, 40, "Arial", 16, "left", false, false) };
        True(!VisualChecks.Evaluate(bullet, new RenderSet(bitmap, null, null, words), root, sentence, "x").Passed, "words");
        True(!VisualChecks.Evaluate(bullet, new RenderSet(bitmap, null, null, []), root, sentence, "x").Passed, "empty");

        // list-style-type-017: two columns of painted numbers; the glyphs rasterize a
        // subpixel apart, so the TEXT sequences compare.
        const string columns = "The following two columns of numbers should be identical.";
        var columnRoot = RootFor(columns);
        var columnCheck = new VisualCheck("painted-columns", Count: 2);
        var pairs = new List<Lite.Rendering.PaintLog.Entry>();
        for (var k = 0; k < 3; k++)
        {
            pairs.Add(new($"{k}.", 42, 40 + 18 * k, "Arial", 16, "left", false, false));
            pairs.Add(new($"{k}.", 48, 40.4f + 18 * k, "Arial", 16, "left", false, false));
        }
        var columnsPass = VisualChecks.Evaluate(columnCheck, new RenderSet(bitmap, null, null, pairs), columnRoot, columns, "x");
        True(columnsPass.Passed, $"columns: {columnsPass.Detail}");
        var differing = pairs.ToList();
        differing[3] = differing[3] with { Text = "9." };
        True(!VisualChecks.Evaluate(columnCheck, new RenderSet(bitmap, null, null, differing), columnRoot, columns, "x").Passed, "columns differ");
    }

    [Test]
    public static void VisualChecks_CrossSectionMatchesBarsToBlocksInSourceOrder()
    {
        // c5525-fltmult-000: four colour blocks (the fourth wraps), then one row of bars whose
        // colours repeat the blocks'. The green bar need not sit under the green block.
        const string sentence = "Below you should see four blocks side by side followed by a matching cross section of the four blocks.";
        const string css = "body{margin:8px} .b{display:inline-block;width:60px;height:60px;margin:2px}" +
            " .bars{display:block;margin-top:40px} .r{background:#ff0000} .y{background:#ffff00}" +
            " .u{background:#0000ff} .g{background:#008000} .bar{display:inline-block;width:60px;height:12px;margin:2px}";
        const string blocks = "<div class='b y'></div><div class='b u'></div><div class='b r'></div><div class='b g'></div>";
        var matched = RenderPage(css, "<p>" + sentence + "</p>" + blocks +
            "<div class='bars'><div class='bar y'></div><div class='bar u'></div><div class='bar r'></div><div class='bar g'></div></div>");
        var check = new VisualCheck("cross-section");
        var pass = VisualChecks.Evaluate(check, new RenderSet(matched.Bitmap, null, null), matched.Root, sentence, "x");
        True(pass.Passed, pass.Detail);
        var swapped = RenderPage(css, "<p>" + sentence + "</p>" + blocks +
            "<div class='bars'><div class='bar y'></div><div class='bar r'></div><div class='bar u'></div><div class='bar g'></div></div>");
        var fail = VisualChecks.Evaluate(check, new RenderSet(swapped.Bitmap, null, null), swapped.Root, sentence, "x");
        True(!fail.Passed, "a bar whose colour does not match its block fails");
    }

    [Test]
    public static void VisualChecks_AlignCenterStopsAtTheContentBox()
    {
        // text-align-bidi-002: the instruction paragraph IS the centered line. The body's
        // content box is 8..792 (the 8px default margin); the slider box (0..800) is not the
        // container. Ink side bearings may differ by a few px, not the 8px body margin.
        var (bitmap, root) = RenderPage(
            "body { margin: 8px; } p { text-align: center; margin: 0; }",
            "<p id=\"center\">This text should be centered horizontally on the page</p>");
        const string sentence = "This text should be centered horizontally on the page";
        var centered = VisualChecks.Evaluate(new VisualCheck("align-center", Anchor: "instruction"),
            new RenderSet(bitmap, null, null), root, sentence, "x");
        True(centered.Passed, centered.Detail);
        var leftAligned = RenderPage(
            "body { margin: 8px; } p { text-align: left; margin: 0; }",
            "<p>This text should be centered horizontally on the page</p>");
        var off = VisualChecks.Evaluate(new VisualCheck("align-center", Anchor: "instruction"),
            new RenderSet(leftAligned.Bitmap, null, null), leftAligned.Root, sentence, "x");
        True(!off.Passed);
    }

    [Test]
    public static void VisualChecks_AlignRightReadsTheBorderedTableBox()
    {
        // text-align-applies-to-012/015: the box the sentence names is the bordered cell or
        // caption that holds the line, not the page. Its content edge is the line edge; its
        // own border is not text ink.
        const string right = "Test passes if the \"Filler Text\" below is aligned to the right side of the box.";
        const string left = "Test passes if the \"Filler Text\" below is aligned to the left side of the box.";
        const string table = "#t{display:table;width:100%} #r{display:table-row} #c{display:table-cell}";
        var caption = RenderPage(table + " #cap{display:table-caption;border:solid;text-align:right}",
            "<p>" + right + "</p><div id=\"t\"><div id=\"cap\">Filler Text Filler Text</div><div id=\"r\"><div id=\"c\"></div></div></div>");
        var flush = VisualChecks.Evaluate(new VisualCheck("align-right"), new RenderSet(caption.Bitmap, null, null), caption.Root, right, "x");
        True(flush.Passed, flush.Detail);
        var unaligned = RenderPage(table + " #cap{display:table-caption;border:solid;text-align:left}",
            "<p>" + right + "</p><div id=\"t\"><div id=\"cap\">Filler Text Filler Text</div><div id=\"r\"><div id=\"c\"></div></div></div>");
        True(!VisualChecks.Evaluate(new VisualCheck("align-right"), new RenderSet(unaligned.Bitmap, null, null), unaligned.Root, right, "x").Passed,
            "left-aligned caption text is not flush with the caption's right edge");
        var cell = RenderPage(table + " #c{border:solid black}",
            "<p>" + left + "</p><div id=\"t\"><div id=\"r\"><div id=\"c\">Filler Text Filler Text</div></div></div>");
        var leftFlush = VisualChecks.Evaluate(new VisualCheck("align-right", Side: "left"), new RenderSet(cell.Bitmap, null, null), cell.Root, left, "x");
        True(leftFlush.Passed, leftFlush.Detail);
        var centered = RenderPage(table + " #c{border:solid black;text-align:center}",
            "<p>" + left + "</p><div id=\"t\"><div id=\"r\"><div id=\"c\">Filler Text Filler Text</div></div></div>");
        True(!VisualChecks.Evaluate(new VisualCheck("align-right", Side: "left"), new RenderSet(centered.Bitmap, null, null), centered.Root, left, "x").Passed,
            "centered cell text is not flush with the cell's left edge");
    }

    [Test]
    public static void VisualChecks_TileLatticeReadsTheNamedCornerTile()
    {
        // background-013/023 ("not cut off at the bottom") and -028 ("the one in the right top
        // corner is not cut off"): a box two tiles wide or two rows tall holds too few periods
        // for the profile read, so the lattice read matches the tile image itself.
        var tile = new SkiaSharp.SKBitmap(20, 21);
        using (var tc = new SkiaSharp.SKCanvas(tile))
        {
            tc.Clear(SkiaSharp.SKColors.White);
            tc.DrawRect(new SkiaSharp.SKRect(2, 1, 9, 4), Fill(SkiaSharp.SKColors.Black));   // an ear
            tc.DrawRect(new SkiaSharp.SKRect(12, 8, 14, 18), Fill(SkiaSharp.SKColors.Black)); // a tail
            tc.DrawRect(new SkiaSharp.SKRect(3, 17, 10, 21), Fill(SkiaSharp.SKColors.Black)); // the feet, on the edge
        }
        var crop = new SkiaSharp.SKRectI(40, 30, 80, 63); // two tiles wide, 33px tall
        SkiaSharp.SKBitmap Tiled(int originX, int originY, bool repeat) => Render(c =>
        {
            c.Save();
            c.ClipRect(new SkiaSharp.SKRect(crop.Left, crop.Top, crop.Right, crop.Bottom));
            for (var y = originY - 21 * 3; y < crop.Bottom; y += 21)
                for (var x = originX - 20 * 3; x < crop.Right; x += 20)
                    if (repeat || (x == originX && y == originY)) c.DrawBitmap(tile, x, y);
            c.Restore();
        });
        // 'bottom left': the bottom-left tile is whole and the lattice repeats up and right.
        True(VisualChecks.TileLattice(Tiled(40, 63 - 21, true), tile, crop, right: false, bottom: true) is null);
        // The bottom row cut (the lattice anchored 8px low) fails the stated bottom corner.
        True(VisualChecks.TileLattice(Tiled(40, 63 - 13, true), tile, crop, right: false, bottom: true) is not null);
        // One whole tile, not repeated: the rest of the lattice disagrees with the image.
        True(VisualChecks.TileLattice(Tiled(40, 63 - 21, false), tile, crop, right: false, bottom: true) is not null);
        // 'right top': the top-right tile is whole.
        True(VisualChecks.TileLattice(Tiled(60, 30, true), tile, crop, right: true, bottom: false) is null);
        True(VisualChecks.TileLattice(Tiled(66, 30, true), tile, crop, right: true, bottom: false) is not null);
    }

    [Test]
    public static void VisualChecks_CellBorderReadsOnlyTheStatedTopEdge()
    {
        // collapsing-table-borders-008: a column's 10px blue top border wins the conflict on
        // the table's top edge only; the column's other cell edges stay black (§17.6.2).
        const string sentence = "Test passes if there is a blue border across the top of the middle column in the three-by-three table below.";
        const string cells = "<tr><td></td><td></td><td></td></tr><tr><td></td><td></td><td></td></tr><tr><td></td><td></td><td></td></tr>";
        const string css = "table { border-collapse: collapse } td { border: 1px solid black; width: 50px; height: 50px }";
        var check = new VisualCheck("cell-border", Color: "blue", Edge: "top", Target: "column");
        var blue = RenderPage(css + " #col { border-top: 10px solid blue }",
            $"<p>{sentence}</p><table><col><col id=\"col\"><col>{cells}</table>");
        var read = VisualChecks.Evaluate(check, new RenderSet(blue.Bitmap, null, null), blue.Root, sentence, "x");
        True(read.Passed, read.Detail);
        var plain = RenderPage(css, $"<p>{sentence}</p><table><col><col><col>{cells}</table>");
        True(!VisualChecks.Evaluate(check, new RenderSet(plain.Bitmap, null, null), plain.Root, sentence, "x").Passed,
            "a black top edge is not blue");
        var first = RenderPage(css + " #col { border-top: 10px solid blue }",
            $"<p>{sentence}</p><table><col id=\"col\"><col><col>{cells}</table>");
        True(!VisualChecks.Evaluate(check, new RenderSet(first.Bitmap, null, null), first.Root, sentence, "x").Passed,
            "the first column's blue edge is not the middle column's");
    }

    [Test]
    public static void VisualChecks_AlignCenterReadsTheBorderedCell()
    {
        // column-horizontal-alignment-003/005: "centered within the box" names the bordered
        // cell, not the page; the cell's own border is not text ink.
        const string sentence = "Test passes if \"Filler Text\" below is horizontally centered within the box.";
        var body = $"<p>{sentence.Replace("\"", "&quot;")}</p><table><tr><td>Filler Text</td></tr></table>";
        var centered = RenderPage("td { border: 2px solid blue; width: 120px; height: 120px; text-align: center }", body);
        var read = VisualChecks.Evaluate(new VisualCheck("align-center"), new RenderSet(centered.Bitmap, null, null), centered.Root, sentence, "x");
        True(read.Passed, read.Detail);
        var left = RenderPage("td { border: 2px solid blue; width: 120px; height: 120px; text-align: left }", body);
        True(!VisualChecks.Evaluate(new VisualCheck("align-center"), new RenderSet(left.Bitmap, null, null), left.Root, sentence, "x").Passed,
            "left-aligned cell text is not centered in the cell");
    }

    [Test]
    public static void VisualChecks_LookSameComparesLinesSplitIntoTwoBands()
    {
        // first-letter-selector-014: each line's tall, top-aligned first letter sits below the
        // rest of its line, so two identical lines read as four bands; the halves compare.
        void Line(SkiaSharp.SKCanvas c, int y, int letter)
        {
            c.DrawRect(new SkiaSharp.SKRect(30, y, 130, y + 10), Fill(SkiaSharp.SKColors.Black));
            c.DrawRect(new SkiaSharp.SKRect(20, y + 16, 20 + letter, y + 36), Fill(SkiaSharp.SKColors.Green));
        }
        var same = Render(c => { Line(c, 20, 14); Line(c, 100, 14); });
        var read = Judge(same, new VisualCheck("look-same"), same);
        True(read.Passed, read.Detail);
        var different = Render(c => { Line(c, 20, 14); Line(c, 100, 20); });
        True(!Judge(different, new VisualCheck("look-same"), different).Passed, "a wider second letter differs");
        // An odd band count is not two equal lines.
        var odd = Render(c => { Line(c, 20, 14); c.DrawRect(new SkiaSharp.SKRect(30, 100, 130, 110), Fill(SkiaSharp.SKColors.Black)); });
        True(!Judge(odd, new VisualCheck("look-same"), odd).Passed, "three bands");
    }

    [Test]
    public static void VisualChecks_CatsOnBarAcceptsTheStrutBarUnderTheImage()
    {
        // inlines-011/012: the green bar under the cat is the strut's descent, 3-4px tall; the
        // cat's feet sit directly on it.
        const string sentence = "Test passes if there is a cat sitting on a green bar below.";
        var check = new VisualCheck("cats-on-bar", Color: "green");
        (SkiaSharp.SKBitmap Bitmap, LayoutNode Root) Page(int gap) => RenderPage(
            "div { width: 98px } .cat { height: 40px; background: black } .gap { height: " + gap + "px } .bar { height: 3px; background: green }",
            $"<p>{sentence}</p><div class=\"cat\"></div><div class=\"gap\"></div><div class=\"bar\"></div>");
        var on = Page(0);
        var read = VisualChecks.Evaluate(check, new RenderSet(on.Bitmap, null, null), on.Root, sentence, "x");
        True(read.Passed, read.Detail);
        var apart = Page(12);
        True(!VisualChecks.Evaluate(check, new RenderSet(apart.Bitmap, null, null), apart.Root, sentence, "x").Passed,
            "a cat 12px above the bar is not sitting on it");
    }

    [Test]
    public static void VisualChecks_TextColorReadsTheFillerAboveTheInstructions()
    {
        // pseudo-007 (official): "Test passes if the "Filler Text" above is green".
        const string sentence = "Test passes if the \"Filler Text\" above is green.";
        var check = new VisualCheck("text-color", Color: "green", Anchor: "above");
        var green = RenderPage("div { color: green }", $"<div>Filler Text</div><p>{sentence.Replace("\"", "&quot;")}</p>");
        var read = VisualChecks.Evaluate(check, new RenderSet(green.Bitmap, null, null), green.Root, sentence, "x");
        True(read.Passed, read.Detail);
        var black = RenderPage("", $"<div>Filler Text</div><p>{sentence.Replace("\"", "&quot;")}</p>");
        True(!VisualChecks.Evaluate(check, new RenderSet(black.Bitmap, null, null), black.Root, sentence, "x").Passed,
            "black filler text is not green");
    }

    [Test]
    public static void VisualChecks_LookSameColumnsCompareSideBySideColumns()
    {
        // margin-collapse-145..148: "the following two columns should look the same" — two
        // table cells side by side, each a stack of touching aqua/fuchsia/purple bands, so no
        // row split exists; the columns split on the 2px gap between them.
        void Column(SkiaSharp.SKCanvas c, int x, SkiaSharp.SKColor bottom)
        {
            c.DrawRect(new SkiaSharp.SKRect(x, 20, x + 48, 36), Fill(new SkiaSharp.SKColor(0, 255, 255)));
            c.DrawRect(new SkiaSharp.SKRect(x, 36, x + 48, 52), Fill(new SkiaSharp.SKColor(255, 0, 255)));
            c.DrawRect(new SkiaSharp.SKRect(x, 52, x + 48, 68), Fill(bottom));
        }
        var purple = new SkiaSharp.SKColor(128, 0, 128);
        var columns = new VisualCheck("look-same", Variant: "columns");
        var same = Render(c => { Column(c, 10, purple); Column(c, 60, purple); });
        var read = Judge(same, columns, same);
        True(read.Passed, read.Detail);
        var different = Render(c => { Column(c, 10, purple); Column(c, 60, SkiaSharp.SKColors.Red); });
        True(!Judge(different, columns, different).Passed, "a red band is not the control's purple");
        var three = Render(c => { Column(c, 10, purple); Column(c, 60, purple); Column(c, 110, purple); });
        True(!Judge(three, columns, three).Passed, "three columns are not the stated two");
        // Without the stated columns the line reading is unchanged: one band, not two lines.
        True(!Judge(same, new VisualCheck("look-same"), same).Passed, "two lines are not two columns");
    }

    [Test]
    public static void VisualChecks_ScrollToTextAnchorsOnTheNamedTextNotTheInstructions()
    {
        var style = Parser.ParseFragment("<div></div>")[0].Style;
        LayoutNode Text(string text) => new(null, "#text", text, style);
        var instructions = Text("Test passes if this page can be scrolled to the words \"Bottom of page\".");
        var named = Text("Bottom of  page");
        var root = Node("BODY", "block", Node("P", "block", instructions), Node("DIV", "block", named));
        // viewport-002/003: the instruction line quotes the words first; the named text wins.
        True(ReferenceEquals(VisualChecks.FindTextBelow(root, "Bottom of page"), named), "the exact text is the anchor");
        // Without an exact node the first containing one still anchors, and nothing matches nothing.
        var only = Node("BODY", "block", Node("P", "block", instructions));
        True(ReferenceEquals(VisualChecks.FindTextBelow(only, "Bottom of page"), instructions), "containing fallback");
        True(VisualChecks.FindTextBelow(root, "Top of page") is null, "absent text finds no anchor");
        True(VisualChecks.FindTextBelow(root, "  ") is null, "an empty needle finds no anchor");
    }

    [Test]
    public static void VisualChecks_LinesSpacedReadsHorizontalLines()
    {
        // padding-top/bottom-applies-to-008/010: the blue and orange lines are border-top
        // strips, horizontal; the stated space is read across them (§8.4).
        var blue = new SkiaSharp.SKColor(0, 0, 255);
        var orange = new SkiaSharp.SKColor(255, 165, 0);
        var check = new VisualCheck("lines-spaced", ColorA: "blue", ColorB: "orange");
        var spaced = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 20, 240, 30), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(40, 80, 240, 90), Fill(orange));
        });
        var read = Judge(spaced, check, spaced);
        True(read.Passed, read.Detail);
        var flush = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 20, 240, 30), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(40, 31, 240, 41), Fill(orange));
        });
        True(!Judge(flush, check, flush).Passed, "lines 1px apart have no space between them");
        var bulleted = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 20, 240, 30), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(40, 80, 240, 90), Fill(orange));
            c.DrawCircle(28, 86, 3, Fill(SkiaSharp.SKColors.Black));
        });
        var marker = check with { Marker = true };
        read = Judge(bulleted, marker, bulleted);
        True(read.Passed, read.Detail);
        True(!Judge(spaced, marker, spaced).Passed, "no marker bullet left of the lines");
        // A vertical line of one colour and a horizontal one of the other are not a pair.
        var crossed = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(40, 20, 50, 120), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(80, 80, 280, 90), Fill(orange));
        });
        True(!Judge(crossed, check, crossed).Passed, "a vertical blue line and a horizontal orange one");
    }

    [Test]
    public static void VisualChecks_BarsMatchAcceptsANarrowLevelStripInTheBox()
    {
        // margin-collapse-clear-000: the silver box is the parent's 10px padding-right strip
        // beside its orange child, inside the black box, level with the 5px silver bar.
        var yellow = new SkiaSharp.SKColor(255, 255, 0);
        var silver = new SkiaSharp.SKColor(192, 192, 192);
        var orange = new SkiaSharp.SKColor(255, 165, 0);
        SkiaSharp.SKBitmap Page(int stripTop) => Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(14, 20, 24, 70), Fill(yellow));                // yellow bar
            c.DrawRect(new SkiaSharp.SKRect(14, 120, 19, 170), Fill(orange));              // orange bar
            c.DrawRect(new SkiaSharp.SKRect(19, 120, 24, 170), Fill(silver));              // silver bar
            using var ring = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 1 };
            c.DrawRect(new SkiaSharp.SKRect(28.5f, 19.5f, 180.5f, 171.5f), ring);         // the black box
            c.DrawRect(new SkiaSharp.SKRect(29, 20, 180, 70), Fill(yellow));               // yellow box
            c.DrawRect(new SkiaSharp.SKRect(29, 120, 170, 170), Fill(orange));             // orange box
            c.DrawRect(new SkiaSharp.SKRect(170, stripTop, 180, stripTop + 50), Fill(silver)); // silver strip
        });
        var check = new VisualCheck("bars-match");
        var level = Page(120);
        var read = Judge(level, check, level);
        True(read.Passed, read.Detail);
        var shifted = Page(70);
        True(!Judge(shifted, check, shifted).Passed, "a narrow strip 50px above its bar does not match it");
    }

    [Test]
    public static void VisualChecks_BarGridReadsTheCellsOfOneBorderLattice()
    {
        // basic-css-table-001: touching 1px gray cell borders inside the table's gray border
        // make one lattice; its nine black holes are the grid's boxes.
        var gray = new SkiaSharp.SKColor(128, 128, 128);
        SkiaSharp.SKBitmap Page(int cells) => Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 20, 178, 38), Fill(SkiaSharp.SKColors.Black)); // caption bar
            c.DrawRect(new SkiaSharp.SKRect(10, 38, 178, 98), Fill(gray));                     // lattice
            for (var k = 0; k < cells; k++)
            {
                int r = k / 3, col = k % 3;
                c.DrawRect(new SkiaSharp.SKRect(12 + col * 56, 40 + r * 20, 12 + col * 56 + 52, 40 + r * 20 + 16),
                    Fill(SkiaSharp.SKColors.Black));
            }
        });
        var check = new VisualCheck("bar-grid", Rows: 3, Cols: 3);
        var grid = Page(9);
        var read = Judge(grid, check, grid);
        True(read.Passed, read.Detail);
        var missing = Page(8);
        True(!Judge(missing, check, missing).Passed, "eight cells are not a three-by-three grid");
    }

    [Test]
    public static void VisualChecks_JustifyReadsEachPaintedLineInTheBox()
    {
        // text-align-bidi-008/009/010: each painted line is read inside the justified box,
        // whole (a 'T' whose 1px strokes split into thin pieces, Arabic dots, uneven letter
        // tops all belong to their line).
        const string sentence = "The text in the box below should be justified: the text should line up with the box edges on both the left and right sides.";
        var body = $"<p>{sentence}</p><div>The text in this box should be justified. The text in this box should be justified. The text in this box should be justified.</div>";
        (SkiaSharp.SKBitmap Bitmap, LayoutNode Root, List<Lite.Rendering.PaintLog.Entry> Paint) Page(string css)
        {
            Lite.Rendering.PaintLog.Begin();
            var (bitmap, root) = RenderPage("div { width: 10em; border: 1px solid black } " + css, body);
            return (bitmap, root, Lite.Rendering.PaintLog.End());
        }
        var check = new VisualCheck("justify");
        foreach (var css in new[] { "div { text-align: justify }", "body { direction: rtl } div { text-align: justify }" })
        {
            var justified = Page(css);
            var read = VisualChecks.Evaluate(check, new RenderSet(justified.Bitmap, null, null, justified.Paint), justified.Root, sentence, "x");
            True(read.Passed, $"{css}: {read.Detail}");
        }
        var ragged = Page("div { text-align: left }");
        True(!VisualChecks.Evaluate(check, new RenderSet(ragged.Bitmap, null, null, ragged.Paint), ragged.Root, sentence, "x").Passed,
            "left-aligned lines do not share the right edge");
        var centered = Page("div { text-align: center }");
        True(!VisualChecks.Evaluate(check, new RenderSet(centered.Bitmap, null, null, centered.Paint), centered.Root, sentence, "x").Passed,
            "centred lines do not share either edge");
    }

    [Test]
    public static void SelfTestOracle_ManualPendingIsASupportedVerdictRoute()
    {
        const string path = "css21-official/html4/example.htm";
        var scanned = new WptRunner.RunResult(WptRunner.Cat.Pass, "Self-describing test shows no failure red (diagnostic)", 1, 0,
            [new("Self-describing test shows no failure red (diagnostic)", 0, null)], 0);
        var manual = SelfTestOracle.Decide(path, "manual", scanned, null, _ => null, manualPending: true);
        True(manual.Cat == WptRunner.Cat.ManualPending);
        True(!manual.Passed);
        // Unreviewed manual stays unsupported, never a silent pass.
        True(SelfTestOracle.Decide(path, "manual", scanned, null, _ => null).Cat == WptRunner.Cat.Unsupported);
    }

    [Test]
    public static void PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute()
    {
        var conditions = JsonNode.Parse(File.ReadAllText(ConformancePaths.Manifest("Css21/css21-pass-conditions.json")))!;
        var applicability = Css21Inventory.Read(Css21Inventory.ApplicabilityFile);
        var reviews = applicability["tests"]!.AsArray().OfType<JsonObject>()
            .ToDictionary(t => Css21Inventory.Text(t, "path"));
        bool ScreenRunnable(string path)
        {
            if (!reviews.TryGetValue(path, out var review)) return true;
            var classification = Css21Inventory.Text(review, "classification");
            return classification == "unreviewed" ||
                classification == "applicable" && Css21Inventory.Strings(review, "media").Contains("screen");
        }
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kind in new[] { "one-shape", "same-dimension", "bar-gap", "line-style", "look-same", "solid-line",
                     "border-ring", "border-sample", "text-color", "text-visible", "text-on-background", "bolder", "line-align", "scrollbars", "text-color-pairs", "text-decoration", "align-right",
                     "scrollbox-same-size", "scrollbar-gap", "twin-squares", "page-scroll-text", "grid-aligned", "tile-centered", "outline-around", "first-line-case", "page-horizontal-bar", "cursor-marker", "word-boxes", "viewport-half-square", "resize-no-red", "image-animates",
                     "shape-relation", "space-between", "stack-three", "two-size", "line-pair", "marker-bullet",
                     "round-dot", "double-line", "slanted-box", "line-marker", "bullet-beside", "bar-stack", "bars-match",
                     "bar-grid", "viewport-bottom", "cell-border", "corners", "box-count", "three-bars", "lines-same",
                     "first-line-color", "justify", "stack-order", "border-sides", "lines-spaced", "letter-x",
                     "outline-text", "text-baseline", "one-line", "first-line-marker", "numbers-present", "text-ink",
                     "words-and-box", "align-center", "image-tiled", "first-letter-color", "edge-letter", "text-band",
                     "no-ring", "text-below-box", "text-marker-match", "text-marker", "painted-text", "painted-order",
                     "painted-font", "painted-only", "painted-bullet", "painted-columns", "painted-sequence",
                     "cross-section", "striped-fill", "same-alignment", "page-background",
                     "presence", "cats-on-bar", "middle-cell-color", "gradient-lighter", "spans-stack", "text-in-corner",
                     "text-in-box", "first-line-wider", "box-beside-text", "hanging-indent", "no-scrollbar", "scrollbar-visible",
                     "same-width-corner", "slant-pair", "line-below", "hollow-circle", "tiny-square", "first-letter-color",
                     "scroll-cats-bottom", "scroll-cats-moved", "scroll-cats-bottom-moved", "scroll-cats-top-moved",
                     "scroll-cats-still", "scroll-box-text", "scroll-box-edges-visible", "scroll-no-red",
                     "scroll-page-text", "scroll-page-edges-visible", "scroll-page-always-visible",
                     "scroll-page-stuck-top", "scroll-page-box-still", "scroll-page-fixed-below", "scroll-page-square-visible", "scroll-page-line-and-box", "scroll-page-no-red", "cursor", ReferenceCheck.Kind })
            known.Add(kind);
        // Batch 7 route lane R1: the table kinds Evaluate dispatches into VisualChecks.Tables.cs.
        known.UnionWith(VisualChecks.TableKinds);
        // Batch 7 route lane R3: the border/outline/background kinds dispatched into VisualChecks.Visual.cs.
        known.UnionWith(VisualChecks.VisualKinds);
        // Batch 7 route lane R4: the flow kinds Evaluate dispatches into VisualChecks.Flow.cs.
        known.UnionWith(VisualChecks.FlowKinds);
        known.UnionWith(VisualChecks.GeneratedKinds);
        known.UnionWith(VisualChecks.PlainKinds);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in conditions["cases"]!.AsArray())
        {
            var path = entry!["path"]!.GetValue<string>();
            True(seen.Add(path), $"duplicate pass-conditions entry {path}");
            var check = entry["check"] as JsonObject;
            var condition = entry["condition"]!.GetValue<string>();
            var reviewed = entry["reviewed"]?.GetValue<bool>() ?? false;
            if (check is not null)
                True(known.Contains(check["kind"]!.GetValue<string>()),
                    $"unknown visual check kind '{check["kind"]}' on {path}");
            // No red-scan-pass can stand without a decided route: a twin, a check, a
            // sufficient scan condition, a reviewed verdict route, or a published
            // applicability exclusion from screen execution (print-only, optional, …).
            var routed = entry["twin"] is not null || check is not null || reviewed ||
                         condition is "no-red" or "same-color" || !ScreenRunnable(path);
            True(routed, $"case without a verdict route: {path} ({condition})");
        }
    }
    /// <summary>Lane 6.M: "a picture of a cat repeated across the bottom" reads the line art's
    /// dark ink and its column spread — a blank white band (which the two-tone share counts as
    /// image) and a single unrepeated tile both fall short; a repeated row passes.</summary>
    [Test]
    public static void ScrollCatsBottomMoved_NeedsRepeatedDarkLineArt()
    {
        var band = new SkiaSharp.SKRectI(0, 0, 192, 48);
        SkiaSharp.SKBitmap Paint(params int[] tileLefts)
        {
            var bmp = new SkiaSharp.SKBitmap(192, 48);
            bmp.Erase(SkiaSharp.SKColors.White);
            foreach (var left in tileLefts)
                for (var x = Math.Max(0, left); x < Math.Min(192, left + 94); x++)
                    for (var y = 0; y < 48; y++)
                        // Line art: a sparse dark hatch that still reaches every column, as
                        // the cat tile's strokes do.
                        if ((x + y) % 5 == 0) bmp.SetPixel(x, y, SkiaSharp.SKColors.Black);
            return bmp;
        }
        using var blank = Paint();
        True(VisualChecks.DarkInkSpread(blank, band).Dark == 0, "a blank white band has no line art");
        using var single = Paint(40);
        True(VisualChecks.DarkInkSpread(single, band).Spread < 0.75, "one 94px tile must not read as a repeated row");
        using var row = Paint(-50, 48, 146);
        var (dark, spread) = VisualChecks.DarkInkSpread(row, band);
        True(dark >= 0.05 && spread >= 0.75, $"a repeated row reads dark {dark:F2}, spread {spread:F2}");
    }

    /// <summary>Lane 6.M: "the green text is visible. It can be partially obscured by the
    /// black text" (font-weight-010…014) counts the stated colour's own pixels. A run covered
    /// exactly by the obscuring copy leaves none; a bold/offset copy leaves a visible share.
    /// </summary>
    [Test]
    public static void TextVisible_CountsTheStatedColourNotTheDominantInk()
    {
        var box = new SkiaSharp.SKRectI(0, 0, 40, 20);
        SkiaSharp.SKBitmap Paint(bool offset)
        {
            var bmp = new SkiaSharp.SKBitmap(40, 20);
            bmp.Erase(SkiaSharp.SKColors.White);
            // Four 4px-wide glyph strokes; the black copy is the same width, at the same
            // columns (exactly covering the green) or shifted two pixels (a bolder face).
            foreach (var start in new[] { 4, 12, 20, 28 })
            for (var y = 0; y < 20; y++)
            for (var i = 0; i < 4; i++)
            {
                bmp.SetPixel(start + i, y, new SkiaSharp.SKColor(0x00, 0x80, 0x00));
                bmp.SetPixel(start + (offset ? 2 : 0) + i, y, SkiaSharp.SKColors.Black);
            }
            return bmp;
        }
        using var covered = Paint(offset: false);  // black exactly on the green
        var hidden = VisualChecks.ColorShare(covered, box, "green");
        True(hidden.Stated == 0, $"a run covered exactly shows no green (got {hidden.Stated})");
        using var showing = Paint(offset: true);   // black stroke shifted two pixels
        var visible = VisualChecks.ColorShare(showing, box, "green");
        True(visible.Stated > 0 && visible.Stated * 20 >= visible.Ink,
            $"a partly obscured run keeps green visible ({visible.Stated} of {visible.Ink})");
    }

    /// <summary>Lane 6.M: "there is a tiny box below" at font-size 1px/1pt — the single
    /// antialiased dot the component read drops. Ink elsewhere on the page, or no ink, fails.
    /// </summary>
    [Test]
    public static void TinyInk_AcceptsOnlyOneSmallMarkBelowTheInstructions()
    {
        using var bmp = new SkiaSharp.SKBitmap(60, 60);
        bmp.Erase(SkiaSharp.SKColors.White);
        True(VisualChecks.TinyInk(bmp, 20) == "no ink below the instructions", "a blank page has no tiny box");
        bmp.SetPixel(30, 30, SkiaSharp.SKColors.Black);
        True(VisualChecks.TinyInk(bmp, 20) is null, "one 1px Ahem glyph is the tiny box");
        bmp.SetPixel(50, 50, SkiaSharp.SKColors.Black);
        True(VisualChecks.TinyInk(bmp, 20) is not null, "a second mark far away is not one tiny box");
        using var above = new SkiaSharp.SKBitmap(60, 60);
        above.Erase(SkiaSharp.SKColors.White);
        above.SetPixel(30, 10, SkiaSharp.SKColors.Black);
        True(VisualChecks.TinyInk(above, 20) == "no ink below the instructions", "ink above the instructions is not the box");
    }

    /// <summary>Lane 6.M: the slanted-box judge accepts a sheared Ahem box (one glyph at the
    /// initial size) but not a slanted letter: the rows must be single runs of equal length
    /// drifting one way.
    /// </summary>
    [Test]
    public static void Parallelogram_AcceptsAShearedBoxAndRejectsALetter()
    {
        using var bmp = new SkiaSharp.SKBitmap(60, 40);
        bmp.Erase(SkiaSharp.SKColors.White);
        // A 24x16 parallelogram sheared right by 6px over its height.
        for (var y = 0; y < 16; y++)
            for (var x = 0; x < 24; x++)
                bmp.SetPixel(10 + x + y * 6 / 16, 5 + y, SkiaSharp.SKColors.Black);
        var shape = new VisualChecks.Component(10, 5, 40, 21, false, SkiaSharp.SKColors.Black);
        True(VisualChecks.Parallelogram(bmp, shape) is null, $"a sheared box reads as a parallelogram: {VisualChecks.Parallelogram(bmp, shape)}");
        // A letter x: two crossing strokes, several runs on most rows.
        using var letter = new SkiaSharp.SKBitmap(60, 40);
        letter.Erase(SkiaSharp.SKColors.White);
        for (var i = 0; i < 12; i++)
        {
            letter.SetPixel(12 + i, 5 + i, SkiaSharp.SKColors.Black);
            letter.SetPixel(23 - i, 5 + i, SkiaSharp.SKColors.Black);
        }
        var glyph = new VisualChecks.Component(12, 5, 24, 17, false, SkiaSharp.SKColors.Black);
        True(VisualChecks.Parallelogram(letter, glyph) is not null, "a letter's crossing strokes are not a sheared box");
    }

    /// <summary>Lane R2: ColorBlendMatches admits pure and antialiased blends of the stated
    /// colour over the background, and fails closed on wrong hues or background.</summary>
    [Test]
    public static void ColorBlendMatches_AdmitsAntialiasedBlendsAndRejectsWrongHues()
    {
        var white = SkiaSharp.SKColors.White;
        var orange = new SkiaSharp.SKColor(0xff, 0xa5, 0x00);
        var halfOrange = new SkiaSharp.SKColor(0xff, 0xd2, 0x80);
        var blue = new SkiaSharp.SKColor(0x00, 0x00, 0xff);
        True(VisualChecks.ColorBlendMatches("orange", orange, white), "pure orange matches");
        True(VisualChecks.ColorBlendMatches("orange", halfOrange, white), "50% blended orange matches");
        True(!VisualChecks.ColorBlendMatches("orange", blue, white), "blue must not match orange");
        True(!VisualChecks.ColorBlendMatches("orange", SkiaSharp.SKColors.Black, white), "black must not match orange");
        True(!VisualChecks.ColorBlendMatches("orange", white, white), "background must not match");
        True(VisualChecks.ColorBlendMatches("green", new SkiaSharp.SKColor(0x00, 0xff, 0x00), white), "lime matches green");
    }

    /// <summary>Lane R2: CheckContiguousUnderline requires an unbroken, uniform-thickness
    /// underline across the whole text span; gaps or thickness steps fail closed.</summary>
    [Test]
    public static void CheckContiguousUnderline_RejectsGapsAndThicknessSteps()
    {
        var w = 60;
        var h = 30;
        var white = SkiaSharp.SKColors.White;
        var black = SkiaSharp.SKColors.Black;
        SkiaSharp.SKColor[] Blank() => Enumerable.Repeat(white, w * h).ToArray();

        // Solid 2px-thick underline across x=10..50 at y=22..23.
        var solid = Blank();
        for (var y = 22; y <= 23; y++)
            for (var x = 10; x < 50; x++)
                solid[y * w + x] = black;
        True(VisualChecks.CheckContiguousUnderline(solid, w, h, 10, 50, 20, white, null) is null, "solid uniform underline passes");

        // Broken underline (gap at x=30).
        var broken = (SkiaSharp.SKColor[])solid.Clone();
        broken[22 * w + 30] = white;
        broken[23 * w + 30] = white;
        True(VisualChecks.CheckContiguousUnderline(broken, w, h, 10, 50, 20, white, null) is not null, "broken underline must fail");

        // Thickness jump (2px on left half, 5px on right half).
        var stepped = (SkiaSharp.SKColor[])solid.Clone();
        for (var y = 24; y <= 26; y++)
            for (var x = 30; x < 50; x++)
                stepped[y * w + x] = black;
        True(VisualChecks.CheckContiguousUnderline(stepped, w, h, 10, 50, 20, white, null) is not null, "varying thickness must fail");

        // Wrong color when color is stated.
        True(VisualChecks.CheckContiguousUnderline(solid, w, h, 10, 50, 20, white, "orange") is not null, "black line must not pass orange check");
    }

    /// <summary>Lane R2: BandDarkness measures per-line ink density; SlantPair and LineBelow
    /// variants enforce vertical gaps, top alignment, and width ordering fail-closed.</summary>
    [Test]
    public static void R2_LineBoxAndFontVariants_FailClosedOnMisalignedOrInvertedShapes()
    {
        var orange = new SkiaSharp.SKColor(0xff, 0xa5, 0x00);
        var blue = new SkiaSharp.SKColor(0x00, 0x00, 0xff);
        var black = SkiaSharp.SKColors.Black;

        // BandDarkness: denser band scores strictly higher than sparse band.
        var bands = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 10, 40, 12), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 30, 40, 38), Fill(black));
        });
        True(VisualChecks.BandDarkness(bands, 28, 40) > VisualChecks.BandDarkness(bands, 8, 16) * 2,
            "darker band must measure higher darkness");

        // LineBelow 'above': orange above blue passes even without horizontal overlap; inverted fails.
        var above = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(60, 20, 100, 60), Fill(orange));
            c.DrawRect(new SkiaSharp.SKRect(10, 70, 30, 90), Fill(blue));
        });
        True(Judge(above, new VisualCheck("line-below", Variant: "above", ColorA: "orange", ColorB: "blue")).Passed);
        True(!Judge(above, new VisualCheck("line-below", Variant: "above", ColorA: "blue", ColorB: "orange")).Passed);

        // LineBelow 'gap-below': vertical white space between blue line and orange square.
        var gap = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(20, 20, 80, 22), Fill(blue));
            c.DrawRect(new SkiaSharp.SKRect(20, 30, 60, 70), Fill(orange));
        });
        True(Judge(gap, new VisualCheck("line-below", Variant: "gap-below", ColorA: "orange", ColorB: "blue")).Passed);
        True(!Judge(gap, new VisualCheck("line-below", Variant: "gap-above", ColorA: "orange", ColorB: "blue")).Passed);

        // SlantPair 'same-height-tops': equal heights with aligned tops pass; shifted top fails.
        var aligned = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 20, 50, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(70, 20, 110, 60), Fill(black));
        });
        True(Judge(aligned, new VisualCheck("slant-pair", Variant: "same-height-tops")).Passed);
        var shifted = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 20, 50, 60), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(70, 30, 110, 70), Fill(black));
        });
        True(!Judge(shifted, new VisualCheck("slant-pair", Variant: "same-height-tops")).Passed);

        // SlantPair 'wider-or-equal': black wider than blue passes; narrower fails.
        var wider = Render(c =>
        {
            c.DrawRect(new SkiaSharp.SKRect(10, 20, 90, 40), Fill(black));
            c.DrawRect(new SkiaSharp.SKRect(10, 50, 60, 70), Fill(blue));
        });
        True(Judge(wider, new VisualCheck("slant-pair", Variant: "wider-or-equal", ColorA: "black", ColorB: "blue")).Passed);
        True(!Judge(wider, new VisualCheck("slant-pair", Variant: "wider-or-equal", ColorA: "blue", ColorB: "black")).Passed);
    }

    /// <summary>Lane R2: GroupWordClusters splits horizontally separated words cleanly and
    /// merges close glyph components within a word.</summary>
    [Test]
    public static void R2_GroupWordClusters_SplitsSeparatedWordsAndMergesGlyphs()
    {
        var black = SkiaSharp.SKColors.Black;
        var blue = new SkiaSharp.SKColor(0, 0, 0xff);
        var comps = new List<VisualChecks.Component>
        {
            new(10, 10, 18, 24, false, black),
            new(20, 10, 28, 24, false, black), // gap 2 <= 4 -> word 1
            new(40, 10, 52, 24, false, blue),  // gap 12 > 4 -> word 2
            new(65, 10, 75, 24, false, black), // word 3
            new(90, 10, 105, 24, false, blue), // word 4
        };
        var words = VisualChecks.GroupWordClusters(comps, gap: 4);
        True(words.Count == 4, $"expected 4 words, got {words.Count}");
        True(words[0].Left == 10 && words[0].Right == 28, "word 1 spans merged glyphs");
        True(words[1].Members.All(m => m.Color == blue), "word 2 is blue");
        True(words[3].Members.All(m => m.Color == blue), "word 4 is blue");
    }
}
