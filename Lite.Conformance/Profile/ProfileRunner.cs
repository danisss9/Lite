using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lite.Conformance.Harness;
using Lite.Conformance.Wpt;
using Lite.Conformance.Css21;
using Lite.Conformance.Test262;

namespace Lite.Conformance.Profile;

/// <summary>
/// Validates the compatibility contract and emits a deterministic, machine-readable status report.
/// A valid contract is not the same as a conforming engine: incomplete, failing, excluded, and
/// dependency-exception entries are carried into the report and make releaseReady false.
/// </summary>
internal static class ProfileRunner
{
    private const string ProfileFile = ExecutionEvidence.ProfileFile;
    private const string SuiteLockFile = "test-suites.lock.json";

    private static readonly HashSet<string> Statuses = new(StringComparer.Ordinal)
    {
        "implemented", "failing", "untested", "profile-excluded", "dependency-exception",
    };

    private static readonly HashSet<string> SpecificationIds = new(StringComparer.Ordinal)
    {
        "html5", "css21", "es2020",
    };

    public static int Run(string? reportPath, bool requireReady, bool requireHtmlReady = false,
        IEnumerable<string>? evidencePaths = null, bool requireCssReady = false, bool requireEs2020Ready = false)
    {
        // A profile run that stalls used to stall silently: no stage, no partial output, nothing to
        // attach a conclusion to. LITE_PROFILE_TRACE=1 prints each stage with its elapsed time to
        // stderr, which is off in CI and enough to locate the next one.
        var clock = Stopwatch.StartNew();
        var traced = Environment.GetEnvironmentVariable("LITE_PROFILE_TRACE") == "1";
        void Stage(string name)
        {
            if (traced) Console.Error.WriteLine($"[profile] {name}: {clock.ElapsedMilliseconds} ms");
        }

        var profilePath = ConformancePaths.Manifest(ProfileFile);
        var lockPath = ConformancePaths.Manifest(SuiteLockFile);
        var errors = new List<string>();

        var profile = ReadObject(profilePath, "profile", errors);
        var suiteLock = ReadObject(lockPath, "suite lock", errors);
        if (profile is null || suiteLock is null)
            return ReportValidationErrors(errors);

        Stage("manifests read");
        ValidateProfile(profile, errors);
        ValidateSuiteLock(suiteLock, errors);
        ValidateExceptionManifests(profile, errors);
        Stage("profile and suite lock validated");
        var htmlApplicability = ReadObject(ConformancePaths.Manifest(HtmlApplicability.FileName), "HTML applicability", errors);
        if (htmlApplicability is not null) HtmlApplicability.Validate(htmlApplicability, errors);
        Stage("html applicability read");
        var sections = ReadObject(ConformancePaths.Manifest(HtmlSectionInventory.FileName), "HTML section inventory", errors);
        var sectionBlockers = sections is not null && errors.Count == 0
            ? HtmlSectionInventory.Evaluate(sections, profile, errors) : [];
        Stage("section inventory evaluated");
        if (errors.Count > 0)
            return ReportValidationErrors(errors);

        var requirements = profile["requirements"]!.AsArray()
            .Select(node => node!.AsObject())
            .ToArray();
        var counts = BuildCounts(requirements);
        var coverage = profile["coverage"]!.AsObject();
        var inventoryComplete = coverage["normativeClauseInventoryComplete"]!.GetValue<bool>();
        var blockerStatuses = new[] { "failing", "untested", "profile-excluded", "dependency-exception" };
        var blockers = new JsonArray();

        if (!inventoryComplete)
            blockers.Add("normative-clause-inventory-incomplete");
        foreach (var status in blockerStatuses)
        {
            var count = counts["total"]!.AsObject()[status]!.GetValue<int>();
            if (count > 0) blockers.Add($"{status}:{count}");
        }
        foreach (var suite in suiteLock["suites"]!.AsArray().OfType<JsonObject>())
        {
            if (suite["vendored"]?.GetValue<bool>() == false)
                blockers.Add($"suite-not-vendored:{Text(suite, "id")}");
            if (Text(suite, "scope") == "sparse")
                blockers.Add($"incomplete-suite-scope:{Text(suite, "id")}");
        }

        var claim = profile["claim"]!.GetValue<string>();
        Stage("counts and blockers");
        var identity = ExecutionEvidence.CaptureIdentity();
        Stage("identity captured");
        var evidenceBlockers = new List<string>();
        var evidence = ExecutionEvidence.ReadCurrent(evidencePaths ?? [], identity, evidenceBlockers);
        Stage("evidence read");
        var htmlBlockers = EvaluateHtmlReadiness(profile, evidence);
        Stage("html readiness evaluated");
        htmlBlockers.AddRange(sectionBlockers);
        if (htmlApplicability?["inventoryComplete"]?.GetValue<bool>() != true)
            htmlBlockers.Add("html5-applicability-review-incomplete");
        if (htmlApplicability?["tests"] is JsonArray applicabilityTests)
        {
            var reviewed = applicabilityTests.OfType<JsonObject>().Select(t => Text(t, "path")).ToHashSet(StringComparer.Ordinal);
            if (coverage["html5TestInventoryComplete"]?.GetValue<bool>() == true || htmlApplicability["inventoryComplete"]?.GetValue<bool>() == true)
            {
                // A hand-edited complete flag cannot turn omitted tests into passes.
                if (!File.Exists(WptCatalog.ManifestPath))
                    htmlBlockers.Add("html5-missing-upstream-manifest");
                else
                {
                    try
                    {
                        var catalog = WptCatalog.Read(WptCatalog.ManifestPath).Where(WptCatalog.IsHtmlCandidate).ToArray();
                        foreach (var directory in HtmlApplicability.CandidateRoots)
                        {
                            var candidates = catalog.Where(c => c.Source.StartsWith(directory + "/", StringComparison.Ordinal)).ToArray();
                            if (candidates.Length == 0) htmlBlockers.Add($"html5-missing-test-root:{directory}");
                            var missing = candidates.Count(c => !reviewed.Contains(c.Path) && !reviewed.Contains(c.Source));
                            if (missing > 0) htmlBlockers.Add($"html5-unclassified-tests:{directory}:{missing}");
                        }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                    { htmlBlockers.Add($"html5-invalid-upstream-manifest:{ex.Message}"); }
                }
            }
            foreach (var test in applicabilityTests.OfType<JsonObject>())
            {
                var classification = Text(test, "classification");
                if (classification == "unreviewed") htmlBlockers.Add($"html5-unreviewed-test:{Text(test, "path")}");
                if (HtmlApplicability.IsIncluded(test) && !HasMappedEvidence(evidence, "wpt", Text(test, "path"), null,
                        requireUpstream: !Text(test, "path").StartsWith("lite/", StringComparison.Ordinal)))
                    htmlBlockers.Add($"html5-missing-applicable-test:{Text(test, "path")}");
            }
        }
        htmlBlockers.AddRange(evidenceBlockers);
        var htmlReady = htmlBlockers.Count == 0;
        var cssScreen = Css21Inventory.Evaluate("screen", evidence);
        Stage("css evaluated");
        var cssPrint = Css21Inventory.Evaluate("print", evidence);
        // The 9 October 2026 scope decision removed print and paged media from the CSS 2.1
        // plan: css21ProfileReady is decided by the screen matrix alone. Print readiness
        // stays published separately as css21PrintReady with its own blocker list.
        var cssReady = cssScreen.Ready && evidenceBlockers.Count == 0;
        foreach (var blocker in cssScreen.Blockers.Concat(cssPrint.Blockers).Distinct()) blockers.Add(blocker);
        // The combined claim must also have executed evidence for every included requirement.
        // Keep those cross-standard requirements out of the independent language/CSS gates.
        var combinedEvidenceBlockers = new List<string>(evidenceBlockers);
        foreach (var requirement in requirements.Where(r => Text(r, "applicability") == "included"))
            AddEvidenceBlockers(requirement, evidence, combinedEvidenceBlockers);
        Stage($"combined evidence blockers ({combinedEvidenceBlockers.Count})");
        foreach (var blocker in combinedEvidenceBlockers.Distinct()) blockers.Add(blocker);
        Stage("css both media evaluated");
        var es2020 = Es2020Readiness.Evaluate(evidence);
        Stage("es2020 evaluated");
        var es2020Ready = es2020.Ready && evidenceBlockers.Count == 0;
        foreach (var blocker in es2020.Blockers) blockers.Add(blocker);
        var releaseReady = inventoryComplete && blockers.Count == 0 && claim == "conforming";
        var report = new JsonObject
        {
            ["reportFormatVersion"] = 4,
            ["profileName"] = profile["name"]!.GetValue<string>(),
            ["claim"] = claim,
            ["profileSha256"] = Sha256(profilePath),
            ["suiteLockSha256"] = Sha256(lockPath),
            ["platform"] = profile["platform"]!.DeepClone(),
            ["coverage"] = coverage.DeepClone(),
            ["counts"] = counts,
            ["releaseReady"] = releaseReady,
            ["es2020ProfileReady"] = es2020Ready,
            ["es2020Blockers"] = JsonSerializer.SerializeToNode(es2020.Blockers.Concat(evidenceBlockers).Distinct()),
            ["es2020Coverage"] = JsonSerializer.SerializeToNode(new { es2020.RequiredExecutions, es2020.PassedExecutions,
                es2020.RequiredHostTests, es2020.PassedHostTests, es2020.Features }, ExecutionEvidence.JsonOptions),
            ["css21ScreenReady"] = cssScreen.Ready && evidenceBlockers.Count == 0,
            ["css21PrintReady"] = cssPrint.Ready && evidenceBlockers.Count == 0,
            ["css21ProfileReady"] = cssReady,
            ["css21ScreenBlockers"] = JsonSerializer.SerializeToNode(cssScreen.Blockers.Concat(evidenceBlockers).Distinct()),
            ["css21PrintBlockers"] = JsonSerializer.SerializeToNode(cssPrint.Blockers.Concat(evidenceBlockers).Distinct()),
            // Cases excluded from the screen matrix, counted per kind: reviewed defective tests,
            // each with the replacements whose passing evidence keeps the exclusion valid, and
            // no-machine-oracle residue, each with the user ruling that accepted it.
            ["css21Exclusions"] = Css21Inventory.ExclusionsReport(cssScreen),
            ["css21Coverage"] = JsonSerializer.SerializeToNode(new { screen = new { cssScreen.Requirements, cssScreen.Tests },
                print = new { cssPrint.Requirements, cssPrint.Tests } }, ExecutionEvidence.JsonOptions),
            ["html5ProfileReady"] = htmlReady,
            ["html5Blockers"] = new JsonArray(htmlBlockers.Distinct().Select(b => JsonValue.Create(b)).ToArray()),
            ["evidenceIdentity"] = System.Text.Json.JsonSerializer.SerializeToNode(identity, ExecutionEvidence.JsonOptions),
            ["executedTestCount"] = evidence.Count,
            ["blockers"] = blockers,
            ["dependencyExceptions"] = new JsonArray(requirements
                .Where(r => Text(r, "status") == "dependency-exception")
                .Select(r => JsonValue.Create(Text(r, "id")))
                .ToArray()),
            ["profileExclusions"] = new JsonArray(requirements.Where(r => Text(r, "applicability") == "excluded")
                .Select(r => (JsonNode)new JsonObject { ["id"] = Text(r, "id"), ["reason"] = Text(r, "exclusionReason") }).ToArray()),
            ["suiteLock"] = suiteLock.DeepClone(),
        };

        var destination = string.IsNullOrWhiteSpace(reportPath)
            ? Path.Combine(ConformancePaths.EnsureArtifacts(), "compatibility-report.json")
            : Path.GetFullPath(reportPath);
        var parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
#if NET7_0_OR_GREATER
        var jsonOptions = new JsonSerializerOptions(JsonSerializerOptions.Default) { WriteIndented = true };
#else
        var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
#endif
        File.WriteAllText(destination, report.ToJsonString(jsonOptions) + Environment.NewLine,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Console.WriteLine($"  PASS  compatibility contract ({requirements.Length} classified entries)");
        foreach (var specification in SpecificationIds.OrderBy(static x => x))
        {
            var c = counts[specification]!.AsObject();
            Console.WriteLine($"        {specification}: implemented={c["implemented"]}, failing={c["failing"]}, " +
                              $"untested={c["untested"]}, excluded={c["profile-excluded"]}, dependencies={c["dependency-exception"]}");
        }
        Console.WriteLine($"        releaseReady={releaseReady.ToString().ToLowerInvariant()} " +
                          $"(normative inventory complete={inventoryComplete.ToString().ToLowerInvariant()})");
        Console.WriteLine($"        report: {destination}");
        Console.WriteLine($"        es2020ProfileReady={es2020Ready.ToString().ToLowerInvariant()} ({es2020.Blockers.Concat(evidenceBlockers).Distinct().Count()} blockers)");
        foreach (var blocker in evidenceBlockers.Distinct()) Console.WriteLine($"          {blocker}");
        if (requireEs2020Ready && !es2020Ready) return 1;
        Console.WriteLine($"        html5ProfileReady={htmlReady.ToString().ToLowerInvariant()} ({htmlBlockers.Count} blockers)");
        if (requireHtmlReady && !htmlReady)
        {
            Console.WriteLine("  FAIL  HTML 5.0 compatibility profile is not ready.");
            return 1;
        }
        Console.WriteLine($"        css21ProfileReady={cssReady.ToString().ToLowerInvariant()} (screen scope; " +
            $"css21ScreenReady={cssScreen.Ready.ToString().ToLowerInvariant()}; css21PrintReady={cssPrint.Ready.ToString().ToLowerInvariant()}, out of scope)");
        // Group the screen blockers by kind so a readiness read shows what is left at a glance.
        foreach (var group in cssScreen.Blockers.Concat(evidenceBlockers).Distinct()
                     .GroupBy(b => b.Split(':')[0]).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"          {group.Count(),6}  {group.Key}");
        if (requireCssReady && !cssReady)
        {
            Console.WriteLine("  FAIL  CSS 2.1 screen profile is not ready (print and paged media are out of scope).");
            return 1;
        }
        if (requireReady && !releaseReady)
        {
            Console.WriteLine("  FAIL  compatibility profile is not release-ready.");
            return 1;
        }
        return 0;
    }

    internal static List<string> EvaluateHtmlReadiness(JsonObject profile, IReadOnlyList<TestEvidence> evidence)
    {
        var blockers = new List<string>();
        var coverage = profile["coverage"]!.AsObject();
        if (coverage["html5ClauseInventoryComplete"]?.GetValue<bool>() != true)
            blockers.Add("html5-clause-inventory-incomplete");
        if (coverage["html5TestInventoryComplete"]?.GetValue<bool>() != true)
            blockers.Add("html5-test-inventory-incomplete");
        var dependencies = coverage["html5RequiredDependencies"]?.AsArray()
            .Select(n => n!.GetValue<string>()).ToHashSet(StringComparer.Ordinal) ?? [];
        var requirements = profile["requirements"]!.AsArray().OfType<JsonObject>().ToArray();
        if (!requirements.Any(r => Text(r, "specification") == "html5" && Text(r, "applicability") == "included"))
            blockers.Add("html5-no-included-requirements");
        foreach (var dependency in dependencies)
            if (!requirements.Any(r => Text(r, "id") == dependency && Text(r, "applicability") == "included"))
                blockers.Add($"html5-missing-dependency:{dependency}");
        foreach (var requirement in requirements.Where(r =>
                     (Text(r, "specification") == "html5" && Text(r, "applicability") == "included") ||
                     dependencies.Contains(Text(r, "id"))))
        {
            if (Text(requirement, "status") != "implemented")
                blockers.Add($"{Text(requirement, "status")}:{Text(requirement, "id")}");
            AddEvidenceBlockers(requirement, evidence, blockers);
        }
        return blockers;
    }

    private static void AddEvidenceBlockers(JsonObject requirement, IReadOnlyList<TestEvidence> evidence,
        ICollection<string> blockers)
    {
        var tests = requirement["tests"]!.AsArray().OfType<JsonObject>().ToArray();
        if (tests.Length == 0) blockers.Add($"no-mapped-evidence:{Text(requirement, "id")}");
        foreach (var test in tests)
            if (!HasMappedEvidence(evidence, Text(test, "suite"), Text(test, "path"), Text(test, "assertion"),
                    requireUpstream: Text(requirement, "specification") == "html5" && Text(test, "suite") == "wpt" &&
                        !Text(test, "path").StartsWith("lite/", StringComparison.Ordinal)))
                blockers.Add($"missing-or-failing-evidence:{Text(requirement, "id")}:{Text(test, "suite")}:{Text(test, "path")}");
    }

    internal static bool HasMappedEvidence(IReadOnlyList<TestEvidence> evidence, string suite, string path,
        string? assertion, bool requireUpstream = false)
    {
        var paths = suite == "wpt" ? WptRunner.Expand(path, requireUpstream).ToArray() : [path];
        // Worker-only or otherwise unexecutable mappings cannot pass vacuously.
        var reviews = suite == "wpt" ? HtmlApplicability.Reviews() : [];
        return paths.Length > 0 && paths.All(p =>
        {
            var test = suite == "wpt" ? WptRunner.CatalogCase(p) : null;
            return ExecutionEvidence.HasPassingEvidence(evidence, suite, p, assertion, requireUpstream,
                suite == "wpt" ? HtmlApplicability.FindReview(reviews, p, test?.Source ?? path) : null,
                suite == "wpt" ? WptCatalog.Context(p) : null, test?.Kind);
        });
    }

    private static JsonObject? ReadObject(string path, string label, List<string> errors)
    {
        if (!File.Exists(path))
        {
            errors.Add($"Missing {label}: {path}");
            return null;
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
            })?.AsObject();
        }
        catch (Exception ex)
        {
            errors.Add($"Invalid {label} JSON ({path}): {ex.Message}");
            return null;
        }
    }

    private static void ValidateProfile(JsonObject profile, List<string> errors)
    {
        if (profile["schemaVersion"]?.GetValue<int>() != 2) errors.Add("profile.schemaVersion must be 2.");
        RequireText(profile, "name", errors);
        RequireText(profile, "claim", errors);
        if (Text(profile, "claim") is not ("development-non-conforming" or "compatibility-profile" or "conforming"))
            errors.Add("Unknown compatibility claim.");
        var coverage = profile["coverage"] as JsonObject;
        if (coverage is null)
            errors.Add("profile.coverage must be an object.");
        else
        {
            foreach (var property in new[] { "html5ClauseInventoryComplete", "html5TestInventoryComplete" })
                if (coverage[property] is not JsonValue value || !value.TryGetValue<bool>(out _))
                    errors.Add($"profile.coverage.{property} must be a boolean.");
            if (coverage["html5RequiredDependencies"] is not JsonArray)
                errors.Add("profile.coverage.html5RequiredDependencies must be an array.");
            if (coverage["normativeClauseInventoryComplete"] is not JsonValue)
                errors.Add("profile.coverage.normativeClauseInventoryComplete must be present.");
            if (Text(coverage, "unmappedApplicableClauseStatus") != "untested")
                errors.Add("Unmapped applicable clauses must be classified as untested.");
        }

        if (profile["targets"] is not JsonArray targets)
            errors.Add("profile.targets must be an array.");
        else
        {
            var ids = targets.OfType<JsonObject>().Select(t => Text(t, "id")).ToHashSet(StringComparer.Ordinal);
            foreach (var id in SpecificationIds)
                if (!ids.Contains(id)) errors.Add($"Missing specification target '{id}'.");
            if (targets.OfType<JsonObject>().SingleOrDefault(t => Text(t, "id") == "html5") is not { } htmlTarget ||
                Text(htmlTarget, "url") != HtmlSectionInventory.Target)
                errors.Add("HTML target must be the pinned 28 October 2014 Recommendation.");
        }

        if (profile["requirements"] is not JsonArray requirements || requirements.Count == 0)
        {
            errors.Add("profile.requirements must be a non-empty array.");
            return;
        }

        var idsSeen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in requirements)
        {
            if (item is not JsonObject requirement)
            {
                errors.Add("Every profile requirement must be an object.");
                continue;
            }

            var id = RequireText(requirement, "id", errors);
            var specification = RequireText(requirement, "specification", errors);
            var status = RequireText(requirement, "status", errors);
            var applicability = RequireText(requirement, "applicability", errors);
            RequireText(requirement, "clause", errors);
            RequireUri(requirement, "url", errors);
            RequireText(requirement, "title", errors);

            if (!string.IsNullOrEmpty(id) && !idsSeen.Add(id))
                errors.Add($"Duplicate requirement id '{id}'.");
            if (!SpecificationIds.Contains(specification))
                errors.Add($"{id}: unknown specification '{specification}'.");
            if (!Statuses.Contains(status))
                errors.Add($"{id}: unknown status '{status}'.");
            if (applicability is not ("included" or "excluded"))
                errors.Add($"{id}: applicability must be included or excluded.");
            if (status == "profile-excluded")
            {
                if (applicability != "excluded") errors.Add($"{id}: profile-excluded entries must be excluded.");
                RequireText(requirement, "exclusionReason", errors);
            }
            else if (applicability == "excluded")
                errors.Add($"{id}: excluded entries must have profile-excluded status.");

            if (status == "dependency-exception")
            {
                if (requirement["upstreamIssues"] is not JsonArray issues || issues.Count == 0)
                    errors.Add($"{id}: dependency exceptions require at least one upstream issue.");
                else foreach (var issue in issues)
                    if (!Uri.TryCreate(issue?.GetValue<string>(), UriKind.Absolute, out _))
                        errors.Add($"{id}: invalid upstream issue URI '{issue}'.");
                if (requirement["tests"] is not JsonArray dependencyTests || dependencyTests.Count == 0)
                    errors.Add($"{id}: dependency exceptions must name at least one exact test.");
            }

            if (requirement["implementationAreas"] is not JsonArray)
                errors.Add($"{id}: implementationAreas must be an array.");
            ValidateTests(id, requirement["tests"], errors);
            if (status == "implemented" && requirement["tests"] is JsonArray mapped && mapped.Count == 0)
                errors.Add($"{id}: implemented requirements must map executed assertions.");
        }

        var claim = Text(profile, "claim");
        var hasNonConformingStatus = requirements.OfType<JsonObject>()
            .Any(r => Text(r, "status") != "implemented");
        var inventoryComplete = coverage?["normativeClauseInventoryComplete"]?.GetValue<bool>() ?? false;
        if (claim == "conforming" && (hasNonConformingStatus || !inventoryComplete))
            errors.Add("The profile cannot claim conformance while the inventory is incomplete or non-implemented statuses remain.");
    }

    private static void ValidateTests(string id, JsonNode? node, List<string> errors)
    {
        if (node is not JsonArray tests)
        {
            errors.Add($"{id}: tests must be an array.");
            return;
        }

        foreach (var item in tests)
        {
            if (item is not JsonObject test)
            {
                errors.Add($"{id}: every test reference must be an object.");
                continue;
            }
            var suite = RequireText(test, "suite", errors);
            var path = RequireText(test, "path", errors).Replace('\\', '/');
            if (path.Contains('*') || path.EndsWith('/'))
                errors.Add($"{id}: test references must identify exact tests, not patterns or directories: '{path}'.");
            if (suite == "unit" && !path.Contains('#'))
                errors.Add($"{id}: unit evidence must include the exact test name after '#': '{path}'.");
            if (path.Contains("..", StringComparison.Ordinal))
                errors.Add($"{id}: test reference escapes its suite root: '{path}'.");
            if (!string.IsNullOrEmpty(path) && !EvidenceExists(suite, path))
                errors.Add($"{id}: referenced {suite} evidence does not exist: '{path}'.");
        }
    }

    private static bool EvidenceExists(string suite, string path)
    {
        var filePath = path.Split(['?', '#'], 2)[0].Replace('/', Path.DirectorySeparatorChar);
        return suite switch
        {
            "unit" => File.Exists(Path.Combine(ConformancePaths.ProjectRoot, "..", filePath)),
            "wpt" => WptRunner.CatalogCase(path) is not null ||
                     File.Exists(Path.Combine(ConformancePaths.Vendor, "wpt", filePath)) ||
                     File.Exists(Path.Combine(ConformancePaths.Overrides, filePath)),
            "test262" => File.Exists(Path.Combine(ConformancePaths.Vendor, "test262", filePath)),
            "es2020-host" => Es2020HostRunner.TestNames.Contains(path, StringComparer.Ordinal),
            "acid" => File.Exists(Path.Combine(ConformancePaths.Vendor, filePath)),
            "css21-curated" => File.Exists(Path.Combine(ConformancePaths.Overrides, filePath)) ||
                               File.Exists(Path.Combine(ConformancePaths.Vendor, "wpt", filePath)),
            "css21-official" => File.Exists(Path.Combine(ConformancePaths.Vendor, "css21-official-20110323", filePath)),
            "manual" => true,
            _ => false,
        };
    }

    private static void ValidateSuiteLock(JsonObject suiteLock, List<string> errors)
    {
        if (suiteLock["schemaVersion"]?.GetValue<int>() != 1)
            errors.Add("suite lock schemaVersion must be 1.");
        if (suiteLock["suites"] is not JsonArray suites)
        {
            errors.Add("suite lock suites must be an array.");
            return;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in suites.OfType<JsonObject>())
        {
            var id = RequireText(item, "id", errors);
            if (!ids.Add(id)) errors.Add($"Duplicate suite id '{id}'.");
            RequireUri(item, "repository", errors);
            var revision = RequireText(item, "revision", errors);
            var destination = RequireText(item, "destination", errors);
            var destinationPath = Path.GetFullPath(Path.Combine(ConformancePaths.ProjectRoot,
                destination.Replace('/', Path.DirectorySeparatorChar)));
            var vendorRoot = Path.GetFullPath(ConformancePaths.Vendor).TrimEnd(Path.DirectorySeparatorChar) +
                             Path.DirectorySeparatorChar;
            if (!destinationPath.StartsWith(vendorRoot, StringComparison.OrdinalIgnoreCase))
                errors.Add($"{id}: destination must remain under Lite.Conformance/vendor: '{destination}'.");
            if (Text(item, "source") == "git" &&
                (revision.Length != 40 || revision.Any(c => !Uri.IsHexDigit(c))))
                errors.Add($"{id}: git revision must be a full 40-character SHA.");
            if (Text(item, "source") == "git")
            {
                var actual = ReadGitHead(destinationPath);
                if (actual is null)
                    errors.Add($"{id}: vendored git checkout is missing or unreadable at '{destination}'.");
                else if (!actual.Equals(revision, StringComparison.OrdinalIgnoreCase))
                    errors.Add($"{id}: vendored revision {actual} does not match lock {revision}.");
                else if (!ExecutionEvidence.IsPristineSuite(destinationPath))
                    errors.Add($"{id}: vendored checkout is modified; keep local regression changes in overrides.");
            }
            else if (item["vendored"]?.GetValue<bool>() == true && !Directory.Exists(destinationPath))
                errors.Add($"{id}: suite is marked vendored but its directory is missing: '{destination}'.");
            if (item["sparseCheckout"] is JsonArray directories)
            {
                foreach (var directory in directories)
                {
                    var value = directory?.GetValue<string>() ?? "";
                    if (value.Contains('*') || value.Contains("..", StringComparison.Ordinal))
                        errors.Add($"{id}: unsafe sparse-checkout entry '{value}'.");
                }
            }
        }
        foreach (var id in new[] { "wpt", "test262", "css21-official-20110323" })
            if (!ids.Contains(id)) errors.Add($"Missing locked suite '{id}'.");
    }

    private static void ValidateExceptionManifests(JsonObject profile, List<string> errors)
    {
        var requirements = profile["requirements"]?.AsArray().OfType<JsonObject>().ToArray() ?? [];
        var published = new HashSet<string>(StringComparer.Ordinal);
        var publishedDependencies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var requirement in requirements)
        {
            var status = Text(requirement, "status");
            if (status is not ("failing" or "dependency-exception" or "profile-excluded")) continue;
            foreach (var test in requirement["tests"]?.AsArray().OfType<JsonObject>() ?? [])
            {
                var key = $"{Text(test, "suite")}:{Text(test, "path")}";
                published.Add(key);
                if (status == "dependency-exception") publishedDependencies.Add(key);
            }
        }

        RequirePublishedExpectedFailures("wpt",
            Path.Combine("Wpt", "wpt-manifest.txt"), published, errors);
        RequirePublishedExpectedFailures("css21-curated",
            Path.Combine("Css21", "css21-manifest.txt"), published, errors);
        RequirePublishedExpectedFailures("es2020-host",
            Es2020HostRunner.ExpectedFailuresFile.Replace('/', Path.DirectorySeparatorChar), published, errors);
        RequirePublishedExpectedFailures("test262",
            Test262Runner.ExpectedFailuresFile.Replace('/', Path.DirectorySeparatorChar), published, errors);
        RequirePublishedSkipEntries("test262",
            Path.Combine("Test262", "skip-list.txt"), publishedDependencies, errors);
        RequirePublishedSkipEntries("wpt",
            Path.Combine("Wpt", "survey-skip.txt"), publishedDependencies, errors);
    }

    private static void RequirePublishedExpectedFailures(
        string suite,
        string manifestPath,
        HashSet<string> published,
        List<string> errors)
    {
        foreach (var entry in Manifest.Load(ConformancePaths.Manifest(manifestPath)).Where(e => e.ExpectedFail))
        {
            if (!published.Contains($"{suite}:{entry.Path}"))
                errors.Add($"{manifestPath}: expected failure is absent from the compatibility profile: '{entry.Path}'.");
        }
    }

    private static void RequirePublishedSkipEntries(
        string suite,
        string manifestPath,
        HashSet<string> publishedDependencies,
        List<string> errors)
    {
        foreach (var entry in Manifest.Load(ConformancePaths.Manifest(manifestPath)))
        {
            if (entry.Path.Contains('*') || entry.Path.EndsWith('/') || entry.Path.Contains("..", StringComparison.Ordinal))
                errors.Add($"{manifestPath}: skip must be an exact safe test path: '{entry.Path}'.");
            if (!publishedDependencies.Contains($"{suite}:{entry.Path}"))
                errors.Add($"{manifestPath}: dependency skip is absent from the compatibility profile: '{entry.Path}'.");
        }
    }

    private static JsonObject BuildCounts(IEnumerable<JsonObject> requirements)
    {
        var result = new JsonObject();
        foreach (var specification in SpecificationIds.Append("total"))
        {
            var source = specification == "total"
                ? requirements
                : requirements.Where(r => Text(r, "specification") == specification);
            var entries = source.ToArray();
            var counts = new JsonObject();
            foreach (var status in Statuses.OrderBy(static x => x))
                counts[status] = entries.Count(r => Text(r, "status") == status);
            counts["entries"] = entries.Length;
            result[specification] = counts;
        }
        return result;
    }

    private static string RequireText(JsonObject obj, string property, List<string> errors)
    {
        var value = Text(obj, property);
        if (string.IsNullOrWhiteSpace(value)) errors.Add($"Missing or empty string property '{property}'.");
        return value;
    }

    private static void RequireUri(JsonObject obj, string property, List<string> errors)
    {
        var value = RequireText(obj, property, errors);
        if (!Uri.TryCreate(value, UriKind.Absolute, out _))
            errors.Add($"Property '{property}' is not an absolute URI: '{value}'.");
    }

    private static string Text(JsonObject obj, string property) =>
        obj[property]?.GetValue<string>() ?? "";

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static string? ReadGitHead(string directory)
    {
        if (!Directory.Exists(directory)) return null;
        try
        {
            var start = new ProcessStartInfo("git")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("-C");
            start.ArgumentList.Add(directory);
            start.ArgumentList.Add("rev-parse");
            start.ArgumentList.Add("HEAD");
            using var process = Process.Start(start);
            if (process is null) return null;
            if (!process.WaitForExit(5_000))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }
            if (process.ExitCode != 0) return null;
            return process.StandardOutput.ReadToEnd().Trim();
        }
        catch
        {
            return null;
        }
    }

    private static int ReportValidationErrors(IEnumerable<string> errors)
    {
        foreach (var error in errors) Console.WriteLine($"  FAIL  {error}");
        return 1;
    }
}
