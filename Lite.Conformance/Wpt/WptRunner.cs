using System.Text.Json;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Diagnostics;
using Lite;
using Lite.Conformance.Css21;
using Lite.Conformance.Harness;
using Lite.Platform;
using Lite.Scripting;

namespace Lite.Conformance.Wpt;

/// <summary>
/// Runs Web Platform Tests through the real Lite pipeline. Each test page loads the
/// vendored testharness.js plus a custom testharnessreport.js (overrides\resources\)
/// whose completion callback calls the host function <c>__lite_report(json)</c>.
/// </summary>
internal static class WptRunner
{
    public static int RunHtml(string? filter, ShardSpec shard, string? reportPath, string? baselinePath = null, int parallel = 1,
        bool baselineOnly = false, string? listQueuePath = null)
    {
        var applicability = HtmlApplicability.Read();
        var errors = new List<string>();
        HtmlApplicability.Validate(applicability, errors);
        if (errors.Count > 0) { foreach (var error in errors) Console.WriteLine(error); return 2; }
        // A worktree that has never been provisioned has neither the vendored corpus nor the
        // manifest (both live in gitignored directories). Running anyway is worse than failing:
        // without the manifest the runner cannot read a case's kind, so every reftest executes as
        // a testharness page and burns its whole budget -- four `encoding/eof-*.html` paths read
        // as timeouts that way and are ~60 ms passes with the manifest present. Refuse instead.
        if (!Directory.Exists(Path.Combine(ConformancePaths.Vendor, "wpt")))
        {
            Console.WriteLine($"html5: the vendored WPT corpus is missing at '{Path.Combine(ConformancePaths.Vendor, "wpt")}'.");
            Console.WriteLine("       run scripts/fetch-tests.ps1 first (Windows tar must precede Git Bash tar on PATH).");
            return 2;
        }
        if (!File.Exists(WptCatalog.ManifestPath))
        {
            Console.WriteLine($"html5: the WPT manifest is missing at '{WptCatalog.ManifestPath}'.");
            Console.WriteLine("       without it every reftest runs as a testharness page and burns its budget; run");
            Console.WriteLine("       scripts/build-wpt-manifest.ps1 -Python <real python> first.");
            return 2;
        }
        // '|' separates alternative terms. A plain term is a substring match (the historical
        // behaviour); '^prefix' anchors to the start of the path and '@file' reads one term per
        // line, which is how the three lanes select exactly their own directories (docs/
        // html5-three-lane-plan.md). Substring terms remain valid so the memory-bounded baseline
        // phases (the encoding legacy-mb pages hold ~4 GB each) keep working unchanged.
        var terms = FilterTerms.Parse(filter, out var filterError);
        if (filterError is not null) { Console.WriteLine(filterError); return 2; }
        var paths = applicability["tests"]!.AsArray().OfType<System.Text.Json.Nodes.JsonObject>()
            .Where(HtmlApplicability.IsIncluded)
            .Select(t => t["path"]!.GetValue<string>())
            .Where(p => terms is null || terms.Length == 0 || terms.Any(term => term.Matches(p)))
            .OrderBy(static x => x, StringComparer.Ordinal);
        IReadOnlyList<string> queue = paths.SelectMany(Expand).Distinct(StringComparer.Ordinal).ToArray();
        if (listQueuePath is not null)
        {
            File.WriteAllLines(listQueuePath, queue);
            Console.WriteLine($"html5: {queue.Count} queued paths written to {listQueuePath}");
            return 0;
        }
        // The reviewed baseline lists paths that passed in a banked run. Under --baseline the
        // gate asks only that none of those in-scope paths regress, instead of demanding that
        // every reviewed path in the queue pass (the queue is ~30% green, so the all-pass rule
        // could never be satisfied). Paths outside the run's filter/shard are not checked; the
        // shard aggregator performs the full-queue completeness check.
        var baseline = baselinePath is null ? null : LoadBaselinePasses(baselinePath);
        if (baselineOnly)
        {
            queue = SelectBaseline(queue, baseline!, out var unqueued);
            // A filter narrows the queue on purpose, so only an unfiltered run can tell that a
            // listed path left it (a reclassification that forgot the baseline list).
            if (terms is null && unqueued.Count > 0)
            {
                foreach (var path in unqueued) Console.WriteLine($"  BASELINE-MISSING {path} — listed but not in the reviewed queue");
                return 1;
            }
        }
        var durations = LoadDurations();
        var entries = shard.ApplyWeighted(queue, durations).ToArray();
        if (entries.Length == 0) { Console.WriteLine("html5: no reviewed applicable tests match."); return 2; }
        var identity = ExecutionEvidence.CaptureIdentity();
        var started = DateTime.UtcNow;
        var outcomes = new List<TestEvidence>();
        var accepted = 0;
        var destination = reportPath ?? DefaultReport("html5", shard);
        // Checkpoints + the last-chance handler exist so a parent death (an OOM escaping a
        // Kestrel request thread used to kill the shard and its whole queue) loses minutes,
        // not hours. They skip the identity re-capture and are recorded not-completed, so
        // evidence reads keep rejecting them; the final write below does the real check.
        ShardCheckpoint.Activate(destination, identity, started, outcomes);
        ConformanceServer.Start(cssRegressionMode: false);
        try
        {
            void RecordOutcome(string path, RunResult result)
            {
                var evidence = ToEvidence(path, result);
                outcomes.Add(evidence);
                var review = HtmlApplicability.FindReview(applicability["tests"]!.AsArray().OfType<System.Text.Json.Nodes.JsonObject>(), path,
                    CatalogCase(path)?.Source ?? path.Split(['?', '#'])[0]);
                if (evidence.HarnessStatus == 0 && review is not null && HtmlApplicability.HasPassingAssertions(evidence, review, null)) accepted++;
                Console.WriteLine($"  {result.Cat.ToString().ToUpperInvariant(),-7} {path} ({result.Detail}, {result.DurationMs} ms)");
                if (outcomes.Count % 100 == 0)
                {
                    // A checkpoint failure must not kill the shard: the runs whose parents died
                    // silently mid-queue all stopped at a 100-outcome checkpoint boundary, so
                    // the write path itself was killing the run. Log and continue — the final
                    // (verifying) write is the evidence that matters. The write drops the subtest
                    // arrays (ExecutionEvidence.WriteCheckpoint): they were the largest
                    // allocation in the run, and a lane rotating several workers at ~1.6 GB each
                    // gets killed at exactly these boundaries with no trace and no summary.
                    try
                    {
                        ExecutionEvidence.WriteCheckpoint(destination, identity, started, outcomes);
                        var bytes = new FileInfo(destination).Length;
                        Console.Error.WriteLine($"[checkpoint] {outcomes.Count} outcomes, {bytes / 1024} KiB (subtests trimmed)");
                    }
                    catch (Exception checkpointError) { Console.Error.WriteLine($"[checkpoint] write failed: {checkpointError}"); }
                }
            }

            if (parallel > 1)
            {
                // K persistent workers drain one queue on K threads, longest expected case first, so
                // no worker idles while another still holds a backlog; the engine state
                // is per-worker-process, so the parent-side concurrency shares only the HTTP
                // server and the read-only applicability/catalog caches. Outcomes land through
                // the main thread (checkpoints and the evidence list stay single-threaded) and
                // are sorted by path before the write, so the report is deterministic in
                // content and order regardless of completion order.
                var workerCount = Math.Min(parallel, entries.Length);
                var queued = new ConcurrentQueue<string>(entries.OrderByDescending(durations)
                    .ThenBy(static path => path, StringComparer.Ordinal));
                var completed = new ConcurrentQueue<(string Path, RunResult Result)>();
                var clients = new WorkerClient?[workerCount];
                var threads = new Thread[workerCount];
                for (var i = 0; i < workerCount; i++)
                {
                    var index = i;
                    threads[i] = new Thread(() =>
                    {
                        var client = new WorkerClient();
                        clients[index] = client;
                        try { while (queued.TryDequeue(out var path)) completed.Enqueue((path, RunOneCore(path, client))); }
                        catch (Exception error) { Console.Error.WriteLine($"[parallel {index}] queue aborted: {error.Message}"); }
                        finally { client.Dispose(); }
                    });
                    threads[i].Start();
                }
                while (threads.Any(t => t.IsAlive))
                {
                    while (completed.TryDequeue(out var done)) RecordOutcome(done.Path, done.Result);
                    Thread.Sleep(20);
                }
                foreach (var t in threads) t.Join();
                while (completed.TryDequeue(out var done)) RecordOutcome(done.Path, done.Result);
            }
            else
            {
                foreach (var path in entries)
                {
                    var result = RunOne(path);
                    RecordOutcome(path, result);
                }
            }
        }
        catch (Exception)
        {
            // The finally below removes the last-chance handler before the exception reaches
            // the AppDomain handler, so write the checkpoint here — an OOM unwinding the queue
            // must still leave every completed outcome on disk.
            ShardCheckpoint.WriteNow();
            throw;
        }
        finally { ShardCheckpoint.Deactivate(); }
        // Parallel completion order varies run to run; the evidence file is the identity the
        // audits diff, so it is written path-ordered in both modes.
        if (outcomes.Count > 1) outcomes.Sort((a, b) => StringComparer.Ordinal.Compare(a.Path, b.Path));
        ExecutionEvidence.Write(destination, identity, started, outcomes);
        PrintSlowest(outcomes);
        Console.WriteLine($"html5: {accepted}/{outcomes.Count} reviewed tests passed; this is not a profile-readiness claim.");
        if (baseline is not null) return CheckBaseline(entries, outcomes, baseline);
        return accepted == outcomes.Count ? 0 : 1;
    }

    /// <summary>The queued paths the baseline lists, plus the listed paths the queue lacks.
    /// Matches expanded paths, so a variant (<c>?1-1000</c>) is selected on its own.</summary>
    internal static IReadOnlyList<string> SelectBaseline(IReadOnlyList<string> queue, HashSet<string> baseline,
        out IReadOnlyList<string> unqueued)
    {
        var known = queue.ToHashSet(StringComparer.Ordinal);
        unqueued = baseline.Where(path => !known.Contains(path)).OrderBy(static path => path, StringComparer.Ordinal).ToArray();
        return queue.Where(baseline.Contains).ToArray();
    }

    /// <summary>What a path costs when Wpt\html5-durations.json does not list it.</summary>
    private const long DefaultDurationMs = 500;

    /// <summary>Expected wall time per path, from the last measured full run (written by
    /// scripts\aggregate-html5-baseline.py --write-durations; only slow paths are listed). It
    /// decides how work is split and ordered, never what runs or how it is judged.</summary>
    private static Func<string, long> LoadDurations()
    {
        var file = ConformancePaths.Manifest(Path.Combine("Wpt", "html5-durations.json"));
        var known = File.Exists(file)
            ? JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(file)) ?? [] : [];
        return path => known.TryGetValue(path, out var ms) ? ms : DefaultDurationMs;
    }

    /// <summary>Loads Wpt\html5-baseline-passes.txt (or another review-approved list): exact
    /// expanded WPT paths that passed in a banked run. The no-regression gate compares a new
    /// run against this set, so unexpected passes and still-red reviewed paths do not paint
    /// the gate green or red on their own.</summary>
    internal static HashSet<string> LoadBaselinePasses(string path)
    {
        var file = Path.IsPathRooted(path) ? path : ConformancePaths.Manifest(path);
        if (!File.Exists(file) && File.Exists(path)) file = Path.GetFullPath(path);
        if (!File.Exists(file)) throw new InvalidDataException($"HTML5 baseline list not found: {path}");
        var passes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            passes.Add(line);
        }
        if (passes.Count == 0) throw new InvalidDataException($"HTML5 baseline list is empty: {file}");
        return passes;
    }

    /// <summary>Compares this run's outcomes with the reviewed baseline-pass set and returns
    /// the gate exit code. <paramref name="entries"/> is the shard's selected queue, so a
    /// baseline path that should have run but produced no outcome (a lost result) also fails.
    /// </summary>
    internal static int CheckBaseline(IReadOnlyList<string> entries, IReadOnlyList<TestEvidence> outcomes,
        HashSet<string> baseline)
    {
        var inScope = entries.Count(path => baseline.Contains(path));
        if (inScope == 0)
        {
            Console.WriteLine("html5: the baseline check selected no reviewed passing paths; check --filter and --baseline.");
            return 2;
        }
        var executed = outcomes.Where(test => baseline.Contains(test.Path)).ToArray();
        var regressions = executed.Where(test => test.Outcome != "pass")
            .OrderBy(test => test.Path, StringComparer.Ordinal).ToArray();
        var missing = entries.Where(path => baseline.Contains(path))
            .Where(path => outcomes.All(test => test.Path != path))
            .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        foreach (var test in regressions)
            Console.WriteLine($"  BASELINE-REGRESSION {test.Path} — {test.Outcome}: {test.Detail}");
        foreach (var path in missing)
            Console.WriteLine($"  BASELINE-MISSING {path} — selected but produced no outcome");
        var held = executed.Length - regressions.Length;
        Console.WriteLine($"html5: baseline {held}/{inScope} in-scope passing paths held " +
            $"({regressions.Length} regressed, {missing.Length} missing).");
        return regressions.Length == 0 && missing.Length == 0 ? 0 : 1;
    }

    private const int TestTimeoutMs = 10_000;

    // testharness.js status codes
    private const int SubtestPass = 0;

    /// <summary>How a single test run turned out, independent of whether the manifest
    /// expected it. <see cref="Cat.Pass"/> means every subtest passed and there was at
    /// least one subtest.</summary>
    internal enum Cat { Pass, Fail, Crash, Timeout, Empty, Unsupported, ManualPending }

    internal readonly record struct RunResult(Cat Cat, string Detail, int Total, int Failures,
        IReadOnlyList<SubtestEvidence>? Subtests = null, int? HarnessStatus = null,
        IReadOnlyList<EvidenceArtifact>? Artifacts = null, long? DurationMs = null)
    {
        public bool Passed => Cat == Cat.Pass;
    }

    public static int Run(string? filter, ShardSpec shard, string? reportPath = null)
    {
        var entries = shard.Apply(Manifest.Filter(Manifest.Load(ConformancePaths.Manifest(Path.Combine("Wpt", "wpt-manifest.txt"))), filter, ShardSpec.All)
            .SelectMany(e => Expand(e.Path).Select(p => e with { Path = p })).OrderBy(e => e.Path, StringComparer.Ordinal)).ToList();
        if (entries.Count == 0)
        {
            Console.WriteLine("wpt: no manifest entries match.");
            return 2;
        }

        ConformanceServer.Start(cssRegressionMode: false);
        var result = new SuiteResult();
        var identity = ExecutionEvidence.CaptureIdentity();
        var started = DateTime.UtcNow;
        var outcomes = new List<TestEvidence>();
        if (shard.Count > 1) Console.WriteLine($"  shard {shard}");

        foreach (var entry in entries)
        {
            var outcome = RunOne(entry.Path);
            outcomes.Add(ToEvidence(entry.Path, outcome));
            Record(result, entry, outcome.Passed, outcome.Detail);
        }

        ExecutionEvidence.Write(reportPath ?? DefaultReport("results", shard), identity, started, outcomes);
        PrintSlowest(outcomes);
        return result.Report("wpt");
    }

    /// <summary>
    /// Surveys every testharness test under a vendored directory (e.g. <c>dom/nodes</c>):
    /// runs each through the real Lite pipeline and reports a pass/fail/crash/timeout
    /// breakdown. Any failure, timeout, crash, empty result or skip returns a failing exit
    /// code; an empty selection returns 2. Outcomes remain available in the evidence report.
    /// </summary>
    public static int Survey(string relDir, int limit = 0, string? reportPath = null, ShardSpec? shard = null)
    {
        var wptRoot = Path.Combine(ConformancePaths.Vendor, "wpt");
        var root = Path.GetFullPath(Path.Combine(wptRoot, relDir.Replace('/', Path.DirectorySeparatorChar)));
        if (!root.StartsWith(wptRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(root))
        {
            Console.WriteLine($"survey: directory not found: {root}");
            return 2;
        }

        var discovered = File.Exists(WptCatalog.ManifestPath)
            ? Catalog().Where(c => c.Source.StartsWith(relDir.TrimEnd('/') + "/", StringComparison.Ordinal)).Select(c => c.Path)
            : Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories).Where(IsCandidateTest)
                .Select(f => Path.GetRelativePath(wptRoot, f).Replace('\\', '/')).SelectMany(Expand);
        var tests = discovered.Distinct(StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        return RunSurveyQueue(tests, $"survey {relDir}", limit, reportPath, shard);
    }

    /// <summary>
    /// Surveys an explicit list of catalog test paths (one per line; blank lines and
    /// <c>#</c> comments ignored) — the Workstream 0 full-catalog baseline queue, whose
    /// files span many roots and whose unclassified set no single directory names. Paths
    /// run in the order the file lists them, so the queue author controls the schedule.
    /// Same skip, tracing, and exit-code rules as the directory survey; the evidence
    /// report is rewritten every 100 outcomes so an interrupted multi-hour run keeps its
    /// results.
    /// </summary>
    public static int SurveyList(string listPath, int limit = 0, string? reportPath = null, ShardSpec? shard = null)
    {
        if (!File.Exists(listPath))
        {
            Console.WriteLine($"survey: list not found: {listPath}");
            return 2;
        }
        var tests = File.ReadAllLines(listPath)
            .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return RunSurveyQueue(tests, $"survey-list {Path.GetFileName(listPath)}", limit, reportPath, shard);
    }

    private static int RunSurveyQueue(List<string> discovered, string label, int limit,
        string? reportPath, ShardSpec? shard)
    {
        ConformanceServer.Start(cssRegressionMode: false);

        var skip = LoadSurveySkips();
        var selectedShard = shard ?? ShardSpec.All;
        var identity = ExecutionEvidence.CaptureIdentity();
        var started = DateTime.UtcNow;
        var outcomes = new List<TestEvidence>();
        var destination = reportPath ?? DefaultReport("survey", selectedShard);

        var tests = discovered.ToList();
        if (limit > 0) tests = tests.Take(limit).ToList();
        tests = selectedShard.Apply(tests).ToList();
        if (tests.Count == 0)
        {
            Console.WriteLine($"{label}: no tests match.");
            return 2;
        }

        int pass = 0, fail = 0, crash = 0, timeout = 0, empty = 0, skipped = 0, unsupported = 0, manualPending = 0;
        ShardCheckpoint.Activate(destination, identity, started, outcomes);
        try
        {
        foreach (var file in tests)
        {
            var urlPath = file;
            // Skip is a struct, so an unmatched FirstOrDefault yields default(Skip) (Path == null);
            // a real match always has a non-null Path.
            var match = skip.FirstOrDefault(s => urlPath.Equals(s.Path, StringComparison.Ordinal));
            if (match.Path is not null)
            {
                skipped++;
                outcomes.Add(new TestEvidence("wpt", urlPath, "skipped", match.Reason, []));
                Console.WriteLine($"  SKIP    {urlPath} — {match.Reason}");
                continue;
            }
            // Trace each test before running it: a test that triggers an uncatchable CLR
            // StackOverflow (deep JS recursion — an engine limitation, like the test262 tco-* skips)
            // terminates the whole process. The result line is streamed (not buffered), so a
            // crash never loses the passing tests gathered so far; the last [run] line on stderr
            // names the culprit to add to survey-skip.txt.
            Console.Error.WriteLine($"[run] {urlPath}");
            Console.Error.Flush();
            var r = RunOne(urlPath);
            outcomes.Add(ToEvidence(urlPath, r));
            switch (r.Cat)
            {
                case Cat.Pass: pass++; Console.WriteLine($"  PASS    {urlPath}"); break;
                case Cat.Fail: fail++; Console.WriteLine($"  FAIL    {urlPath} — {r.Detail}"); break;
                case Cat.Crash: crash++; Console.WriteLine($"  CRASH   {urlPath} — {r.Detail}"); break;
                case Cat.Timeout: timeout++; Console.WriteLine($"  TIMEOUT {urlPath}"); break;
                case Cat.Empty: empty++; Console.WriteLine($"  EMPTY   {urlPath} — {r.Detail}"); break;
                case Cat.Unsupported: unsupported++; Console.WriteLine($"  UNSUPPORTED {urlPath} — {r.Detail}"); break;
                case Cat.ManualPending: manualPending++; Console.WriteLine($"  MANUAL-PENDING {urlPath} — {r.Detail}"); break;
            }
            Console.Out.Flush();
            // Checkpoints exist for crash recovery only: they skip the identity re-capture
            // (a hash over every tracked repository file) and are recorded not-completed, so
            // evidence reads keep rejecting them; the final write below does the real check.
            if (outcomes.Count % 100 == 0)
                {
                    // A checkpoint failure must not kill the shard: the runs whose parents died
                    // silently mid-queue all stopped at a 100-outcome checkpoint boundary, so
                    // the write path itself was killing the run. Log and continue — the final
                    // (verifying) write is the evidence that matters.
                    try { ExecutionEvidence.WriteCheckpoint(destination, identity, started, outcomes); }
                    catch (Exception checkpointError) { Console.Error.WriteLine($"[checkpoint] write failed: {checkpointError}"); }
                }
            }
        }
        finally { ShardCheckpoint.Deactivate(); }

        int total = tests.Count;
        Console.WriteLine();
        Console.WriteLine($"=== {label}: {pass}/{total} fully passed " +
                          $"({(total == 0 ? 0 : 100.0 * pass / total):F1}%) — " +
                          $"{fail} partial-fail, {crash} crash, {timeout} timeout, {empty} no-subtests, {skipped} skipped, {unsupported} unsupported, {manualPending} manual-pending ===");
        Console.WriteLine("  (grep '  PASS    ' for the fully-passing tests to promote into wpt-manifest.txt)");
        ExecutionEvidence.Write(destination, identity, started, outcomes);
        return total == 0 ? 2 : fail + crash + timeout + empty + skipped + unsupported > 0 ? 1 : 0;
    }

    private readonly record struct Skip(string Path, string Reason);

    /// <summary>Loads Wpt\survey-skip.txt: exact paths the survey must not run,
    /// each with a reason. These are tests that crash the whole process (uncatchable CLR
    /// StackOverflow from deep JS recursion — an engine limitation), so they can't simply fail.</summary>
    private static List<Skip> LoadSurveySkips()
    {
        var file = ConformancePaths.Manifest(Path.Combine("Wpt", "survey-skip.txt"));
        var skips = new List<Skip>();
        if (!File.Exists(file)) return skips;
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var bar = line.IndexOf('|');
            skips.Add(bar >= 0
                ? new Skip(line[..bar].Trim(), line[(bar + 1)..].Trim())
                : new Skip(line, "process-crasher"));
        }
        return skips;
    }

    /// <summary>True for files that look like runnable window-context testharness tests:
    /// a <c>.html</c> that pulls in testharness.js, or a <c>.any.js</c> (served via its
    /// generated <c>.any.html</c> wrapper). Excludes references, manual tests, support
    /// files, and worker-only variants Lite can't host.</summary>
    internal static bool IsCandidateTest(string path)
    {
        var name = Path.GetFileName(path);
        var lower = name.ToLowerInvariant();

        // Support docs and non-window variants Lite's headless window can't run.
        if (path.Replace('\\', '/').Contains("/support/")) return false;
        if (lower.Contains("-manual.")) return false;
        if (lower.EndsWith(".worker.js") || lower.EndsWith(".serviceworker.js") ||
            lower.EndsWith(".sharedworker.js")) return false;

        if (lower.EndsWith(".any.js") || lower.EndsWith(".window.js")) return true;

        if (lower.EndsWith(".html") || lower.EndsWith(".xht") || lower.EndsWith(".xhtml"))
        {
            // Skip reference/companion files and anything that isn't a testharness test.
            var stem = Path.GetFileNameWithoutExtension(name);
            if (stem.EndsWith("-ref", StringComparison.OrdinalIgnoreCase) ||
                stem.EndsWith("-notref", StringComparison.OrdinalIgnoreCase) ||
                stem.StartsWith("ref-", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                return File.ReadAllText(path).Contains("testharness.js", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        return false;
    }

    /// <summary>A WPT "visual" test has no reference: a person reads the page. Under
    /// css/CSS2 these are the CSS 2.1 suite's self-describing tests, whose stated
    /// convention (any red means failure) the official suite's selftest route already
    /// checks, so they run through it. Elsewhere no such convention is promised and a
    /// red scan could pass a test it does not understand, so they stay unsupported.</summary>
    internal static bool IsSelfDescribingVisual(WptCase? test) =>
        test is { Kind: "visual" } && test.Path.Replace('\\', '/').StartsWith("css/CSS2/", StringComparison.Ordinal);

    /// <summary>A manual-kind case whose stated pass condition has a reviewed machine check
    /// (the scroll protocol, the user-stylesheet text colour, text ink) performs the stated
    /// interaction mechanically, so it runs through the self-describing oracle instead of
    /// waiting for a person.</summary>
    internal static bool IsMachineCheckedManual(WptCase? test, string path) =>
        test is { Kind: "manual" } && (SelfTestOracle.Condition(path).Check is not null || Css21.ApprovedRenders.Find(path) is not null);

    /// <summary>A css/CSS2 manual-kind case whose reviewed entry awaits manual evidence runs
    /// the selftest oracle like its official copy: failure red fails it, otherwise it is
    /// manual-pending. It can never pass (<see cref="SelfTestOracle.AwaitsManualEvidence"/>).</summary>
    internal static bool IsManualPendingRoute(WptCase? test, string path) =>
        test is { Kind: "manual" } && test.Path.Replace('\\', '/').StartsWith("css/CSS2/", StringComparison.Ordinal) &&
        !IsMachineCheckedManual(test, path) && SelfTestOracle.AwaitsManualEvidence(path);

    /// <summary>A reftest whose own reference cannot judge it (content-counter-001 links
    /// about:blank) and that has a reviewed authored reference instead.</summary>
    internal static bool HasAuthoredReference(string path) =>
        SelfTestOracle.Condition(path).Check is { Kind: ReferenceCheck.Kind };

    /// <summary>The kind of route that actually decides a case, for evidence: the catalog
    /// kind names what the suite promised, this names what ran. Self-describing visual
    /// pages and machine-checked manual cases are decided by the selftest oracle, never by
    /// a person; a case with no route is <c>unexecuted</c> and can never be a pass.</summary>
    internal static string EvidenceKind(WptCase? test, string path) => test?.Kind switch
    {
        null => "testharness",
        // A self-describing case with no machine reading, decided by its approved render's hash.
        "selftest" or "visual" or "manual" when SelfTestOracle.Condition(path).Check is null &&
            Css21.ApprovedRenders.Find(path) is not null &&
            (test.Kind == "selftest" || IsSelfDescribingVisual(test) || IsMachineCheckedManual(test, path)) => "approved-render",
        "reftest" when HasAuthoredReference(path) => "selftest",
        "testharness" or "reftest" or "crashtest" or "selftest" => test.Kind,
        _ when IsSelfDescribingVisual(test) || IsMachineCheckedManual(test, path) || IsManualPendingRoute(test, path) => "selftest",
        _ => "unexecuted",
    };


    private const int DefaultTestBudgetMs = 300_000;
    // Ceiling for a reviewed headroom entry in Wpt\test-timeouts.txt: a raised budget buys a
    // slow-but-completing page room on a loaded runner, never an open-ended wait.
    private const int MaxTestBudgetMs = 900_000;
    private const string IsolatedModeEnv = "LITE_WPT_ISOLATED";

    internal static RunResult RunOne(string testPath) => RunOneCore(testPath, null);

    /// <summary>One test through a caller-owned worker (the parallel route keeps one client
    /// per orchestration thread); null runs through the shared serial-mode worker.</summary>
    private static RunResult RunOneCore(string testPath, WorkerClient? client)
    {
        var test = CatalogCase(testPath);
        // testdriver-based testharness pages execute headlessly through the real input
        // pipeline (BrowserWindow + TestDriverBridge); testdriver reftest/crashtest/selftest
        // kinds stay refused inside their own runners until those routes gain the capability.
        if (WptCatalog.Context(testPath) != "window" ||
            test is { Kind: not ("testharness" or "reftest" or "crashtest" or "selftest") } && !IsSelfDescribingVisual(test) &&
            !IsMachineCheckedManual(test, testPath) && !IsManualPendingRoute(test, testPath))
            return new(Cat.Unsupported, $"Execution support required: {test?.Kind ?? "testharness"}/{WptCatalog.Context(testPath)}", 0, 0);
        // The kill budget must exceed the worker's own report pump (TestTimeoutMs * 6 = 60s),
        // and must fit the heaviest legitimate page: named-character-references carries
        // ~2,231 subtests and needs the better part of three minutes through the engine
        // (upstream browsers run it in well under a second — engine JS speed, not a spec
        // obligation). Wpt\test-timeouts.txt lowers the budget for reviewed known-slow paths
        // whose outcome is timeout under any budget (engine-perf queue findings), and raises
        // it for the few reviewed slow-but-completing pages whose normal time sits too close
        // to the default on a loaded CI runner; one default for everything else.
        var budget = TimeoutBudgetFor(testPath);
        var clock = Stopwatch.StartNew();
        var result = Environment.GetEnvironmentVariable(IsolatedModeEnv) == "1"
            ? RunIsolated(testPath, ConformanceServer.TestUrl(WptMetadata.UrlPath(testPath)), budget)
            : RunBatched(testPath, budget, client);
        return result with { DurationMs = clock.ElapsedMilliseconds };
    }

    /// <summary>One test through the persistent worker. A worker that died falls back to a
    /// fresh single-shot process, so a crash verdict keeps the attribution a per-test spawn
    /// gave it: the captured stderr tail from an isolation the rest of the run never shared.
    /// An expired budget does not: the case already had its whole allowance, and a second one
    /// only doubled the cost (measured on the 21 and 23 December 2026 nightly runs: 32 pages
    /// spent 300 s + 300 s each and timed out both times).</summary>
    private static RunResult RunBatched(string testPath, int budgetMs, WorkerClient? client = null)
    {
        var url = ConformanceServer.TestUrl(WptMetadata.UrlPath(testPath));
        var deadlineExpired = false;
        if (client is not null)
        {
            if (client.Run(testPath, url, budgetMs) is { } result) return result;
            deadlineExpired = client.LastDeadlineExpired;
        }
        else
        {
            _worker ??= new WorkerClient();
            if (_worker.Run(testPath, url, budgetMs) is { } result) return result;
            deadlineExpired = _worker.LastDeadlineExpired;
        }
        return AfterWorkerFailure(deadlineExpired, budgetMs, () =>
        {
            Console.Error.WriteLine($"[worker] recycled after failure on {testPath}");
            return RunIsolated(testPath, url, budgetMs);
        });
    }

    /// <summary>The verdict for a case whose worker returned no result: an expired budget is the
    /// timeout, and only a dead worker earns the isolated re-run.</summary>
    internal static RunResult AfterWorkerFailure(bool deadlineExpired, int budgetMs, Func<RunResult> isolated) =>
        deadlineExpired
            ? new RunResult(Cat.Timeout, $"exceeded the {budgetMs} ms kill budget (no re-run)", 0, 0)
            : isolated();

    private static WorkerClient? _worker;
    /// <summary>Takes down the persistent WPT worker, if one is running (called from the
    /// harness entry point's finally, before the shared server stops).</summary>
    internal static void StopWorker()
    {
        _worker?.Dispose();
        _worker = null;
    }

    private static List<(string Prefix, int BudgetMs)>? _timeouts;
    private static readonly object TimeoutsLock = new();

    /// <summary>The kill budget for one test path: the longest matching prefix from
    /// Wpt\test-timeouts.txt, else <see cref="DefaultTestBudgetMs"/>.</summary>
    internal static int TimeoutBudgetFor(string path)
    {
        if (_timeouts is null)
            lock (TimeoutsLock) { _timeouts ??= LoadTimeoutBudgets(); }
        var best = 0;
        var budget = DefaultTestBudgetMs;
        foreach (var (prefix, ms) in _timeouts)
            if (prefix.Length > best && path.StartsWith(prefix, StringComparison.Ordinal)) { best = prefix.Length; budget = ms; }
        return budget;
    }

    /// <summary>Loads Wpt\test-timeouts.txt: reviewed per-path kill budgets. Most lower the
    /// budget for known-slow executions whose outcome cannot change with more time —
    /// engine-perf queue findings where the engine loops during load. A few raise it (up to
    /// <see cref="MaxTestBudgetMs"/>) for slow-but-completing pages whose normal time leaves
    /// too little headroom under the default on a loaded runner. Format:
    /// <c>path-prefix | budgetMs | reason</c>. An entry must be removed once the tracked engine
    /// work lands, so a now-fast test is never masked as a timeout by a stale budget.</summary>
    private static List<(string Prefix, int BudgetMs)> LoadTimeoutBudgets()
    {
        var file = ConformancePaths.Manifest(Path.Combine("Wpt", "test-timeouts.txt"));
        var budgets = new List<(string, int)>();
        if (!File.Exists(file)) return budgets;
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split('|');
            if (parts.Length != 3 || !int.TryParse(parts[1].Trim(), out var budget) || budget is < 1000 or > MaxTestBudgetMs)
                throw new InvalidDataException($"Invalid test-timeouts.txt entry: {line}");
            budgets.Add((parts[0].Trim(), budget));
        }
        return budgets;
    }

    private static readonly TimeSpan DrainGrace = TimeSpan.FromSeconds(30);

    /// <summary>Drain results only when the task finished inside its grace; an orphaned
    /// grandchild can hold a redirected pipe open forever (measured: a worker died and
    /// the unbounded wait blocked the whole survey for hours).</summary>
    private static string TailOrNote(Task<string> drain) =>
        drain.IsCompleted ? drain.Result : "<worker output pipe left open by a child process>";

    /// <summary>A ProcessStartInfo for a Lite.Conformance worker entry point on the host
    /// running THIS process (see Harness.WorkerHost).</summary>
    private static ProcessStartInfo WorkerStart(string entryPoint, params string[] arguments)
    {
        var start = WorkerHost.Start(entryPoint, arguments);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        return start;
    }

    internal static RunResult RunIsolated(string path, string url, int timeoutMs)
    {
        var output = Path.Combine(ConformancePaths.EnsureArtifacts(), $"worker-{Guid.NewGuid():N}.json");
        var start = WorkerStart("--wpt-worker", path, url, output);
        try
        {
            using var process = Process.Start(start) ?? throw new IOException("Cannot start WPT worker.");
            var stdout = Drain(process.StandardOutput);
            var stderr = Drain(process.StandardError);
            if (!process.WaitForExit(timeoutMs))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                Task.WaitAll(new Task[] { stdout, stderr }, DrainGrace);
                return WithLogs(new(Cat.Timeout, $"Loading/execution exceeded {timeoutMs} ms", 0, 0), TailOrNote(stdout), TailOrNote(stderr));
            }
            Task.WaitAll(new Task[] { stdout, stderr }, DrainGrace);
            if (process.ExitCode != 0 || !File.Exists(output))
                return WithLogs(new(Cat.Crash, $"Worker exited {process.ExitCode}: {TailOrNote(stderr)}", 0, 0), TailOrNote(stdout), TailOrNote(stderr));
            var result = JsonSerializer.Deserialize<RunResult>(File.ReadAllText(output), ExecutionEvidence.JsonOptions);
            return result.Passed ? result : WithLogs(result, TailOrNote(stdout), TailOrNote(stderr));
        }
        catch (Exception ex) when (ex is IOException or JsonException or System.ComponentModel.Win32Exception)
        { return new(Cat.Crash, ex.Message, 0, 0); }
        finally { if (File.Exists(output)) File.Delete(output); }

        RunResult WithLogs(RunResult result, string stdout, string stderr)
        {
            var artifacts = new List<EvidenceArtifact>(result.Artifacts ?? []);
            foreach (var (suffix, text) in new[] { ("stdout", stdout), ("stderr", stderr) })
            {
                var file = output + "." + suffix + ".log";
                File.WriteAllText(file, text);
                artifacts.Add(ExecutionEvidence.Artifact(file, suffix + "-tail"));
            }
            return result with { Artifacts = artifacts };
        }
    }

    private static async Task<string> Drain(StreamReader reader)
    {
        var tail = new System.Text.StringBuilder();
        var buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer)) > 0)
        {
            tail.Append(buffer, 0, count);
            if (tail.Length > 8192) tail.Remove(0, tail.Length - 8192);
        }
        return tail.ToString();
    }

    internal static int Worker(string path, string url, string output)
    {
        ConformanceServer.SetWorkerBaseUrl(url);
        // Workers reuse the parent's server and never run Start, so they must provision the
        // vendored test fonts (Ahem, CSSTest) themselves before rendering anything.
        ConformanceServer.EnsureTestFontsProvisioned();
        File.WriteAllText(output, JsonSerializer.Serialize(ExecuteOne(path), ExecutionEvidence.JsonOptions));
        return 0;
    }

    /// <summary>Persistent batch worker: one test per stdin request line, one RunResult JSON
    /// line per reply (mirrors Test262Runner.Worker). Each request carries the test's own
    /// URL so <c>SetWorkerBaseUrl</c> sees exactly what the single-shot worker saw, per test.
    /// Console.Out is silenced so the reply stream stays parseable; engine diagnostics still
    /// flow on stderr, and the parent drains that pipe for crash attribution.</summary>
    internal static int WorkerServer(string url)
    {
        // Redirect BEFORE anything that can print: test-font provisioning (and anything else
        // writing through Console) must not pollute the reply pipe the parent parses.
        var output = Console.Out;
        Console.SetOut(TextWriter.Null);
        ConformanceServer.SetWorkerBaseUrl(url);
        // Workers reuse the parent's server and never run Start, so they must provision the
        // vendored test fonts (Ahem, CSSTest) themselves before rendering anything.
        ConformanceServer.EnsureTestFontsProvisioned();
        string? line;
        while ((line = Console.ReadLine()) is not null)
        {
            RunResult result;
            try
            {
                var request = JsonSerializer.Deserialize<Request>(line, Wire) ?? throw new InvalidDataException("Missing request");
                ConformanceServer.SetWorkerBaseUrl(request.Url);
                result = ExecuteOne(request.Path);
            }
            catch (Exception error) { result = new(Cat.Crash, $"Worker fault: {error.Message}", 0, 0); }
            output.WriteLine(JsonSerializer.Serialize(result, Wire));
            output.Flush();
        }
        return 0;
    }

    /// <summary>Executes one test in this process: missing-input gating followed by the
    /// per-kind dispatch. Shared by the single-shot worker and the persistent batch worker,
    /// so a test runs identically whichever isolation hosts it. The last engine the case
    /// created is disposed on the way out — the reftest/selftest/crashtest routes render
    /// pages whose native QuickJS runtimes are freed only by Dispose, and the persistent
    /// worker would otherwise retain them until its recycle.</summary>
    private static RunResult ExecuteOne(string path)
    {
        try
        {
            return ExecuteOneCore(path);
        }
        finally
        {
            try { JsEngine.Instance?.Dispose(); }
            catch { /* a disposed engine must never mask the case's outcome */ }
        }
    }

    private static RunResult ExecuteOneCore(string path)
    {
        var test = CatalogCase(path);
        // A page referencing a resource that never made it into the vendored tree cannot be
        // executed meaningfully; report it as an execution blocker instead of a failure.
        var missingInput = test is null ? null : SuiteInputs.FindMissing(path);
        if (missingInput is null && test is { Kind: "reftest" })
            foreach (var reference in test.References)
            {
                var targetPath = reference.Url.StartsWith('/') ? reference.Url[1..] : reference.Url;
                if (!SuiteInputs.FileExists(targetPath.Split('?')[0].Split('#')[0]))
                { missingInput = $"{path} -> reference {reference.Url}"; break; }
            }
        if (missingInput is not null)
            return new(Cat.Unsupported, $"Missing suite input: {missingInput}", 0, 0);
        // The parent owns the server. Workers only need its address for reference URLs.
        var url = ConformanceServer.TestUrl(WptMetadata.UrlPath(path));
        return test?.Kind switch
        {
            "reftest" when HasAuthoredReference(path) => SelfTestOracle.Run(test, Catalog(), CatalogCase),
            "reftest" => WptRefTestRunner.Run(test, CatalogCase),
            "crashtest" => WptVisualPage.RunCrash(test),
            "selftest" => SelfTestOracle.Run(test, Catalog(), CatalogCase),
            // A manual-kind case whose stated pass condition is machine-checked (the scroll
            // protocol performs the stated interaction mechanically) runs through the
            // self-describing oracle; the rest stay unsupported below.
            _ when IsMachineCheckedManual(test, path) || IsManualPendingRoute(test, path) => SelfTestOracle.Run(test!, Catalog(), CatalogCase),
            _ when IsSelfDescribingVisual(test) => SelfTestOracle.Run(test!, Catalog(), CatalogCase),
            _ when NeedsInputBridge(test, path) => RunInProcess(url, testDriver: true),
            _ => RunInProcess(url),
        };
    }

    /// <summary>LITE_WPT_STALLS: unset or "stop" ends a stalled page early, "wait" waits out its timeout,
    /// and "audit" waits and records whether the page did anything after it was called stalled
    /// (artifacts\stall-audit-*.tsv; a BROKEN line is a gap in JsEngine.PendingActivity).</summary>
    private static readonly StallMode Stalls = Environment.GetEnvironmentVariable("LITE_WPT_STALLS") switch
    {
        null or "" or "stop" => StallMode.Stop,
        "audit" => StallMode.Audit,
        "wait" => StallMode.Wait,
        var other => throw new InvalidDataException($"LITE_WPT_STALLS: unknown mode '{other}'"),
    };

    private static string StallAuditFile =>
        Path.Combine(ConformancePaths.EnsureArtifacts(), $"stall-audit-{Environment.ProcessId}.tsv");

    private static RunResult RunInProcess(string url, bool testDriver = false)
    {
        string? reportJson = null;
        var reports = new Dictionary<JsEngine, string>();
        var reporter = File.ReadAllText(Path.Combine(ConformancePaths.Overrides, "resources", "testharnessreport.js"));
        BrowserWindow? window = null;
        JsEngine? engine = null;
        void Hook(JsEngine engine)
        {
            engine.RawEngine.SetValue("__lite_report", new Action<string>(json => reports.TryAdd(engine, json)));
            if (window is not null) TestDriverBridge.Register(engine, window);
            void Attach(JsEngine owner)
            {
                if (owner.RawEngine.Evaluate("typeof add_completion_callback === 'function'").AsBoolean())
                {
                    owner.ScriptExecuted -= Attach;
                    owner.RawEngine.Execute(reporter);
                }
            }
            engine.ScriptExecuted += Attach;
        }

        JsEngine.OnCreated += Hook;
        try
        {
            if (testDriver)
            {
                // testdriver pages drive the engine's real input pipeline: the same
                // BrowserWindow callbacks the native window hosts translate OS input into,
                // against a headless host (no window, synchronous navigations).
                window = new BrowserWindow(url);
                engine = window.RunHeadless(new HeadlessHost());
            }
            else
            {
                var (_, loaded) = HeadlessPage.Load(url);
                engine = loaded;
            }
            if (engine is null)
                return new RunResult(Cat.Crash, "page load produced no JS engine", 0, 0);
            HeadlessPage.PumpUntilStalled(engine, () => reports.ContainsKey(engine), TestTimeoutMs * 6, Stalls,
                Stalls == StallMode.Audit ? line => File.AppendAllText(StallAuditFile, $"{line}\t{url}\n") : null);
            reports.TryGetValue(engine, out reportJson);
        }
        catch (Exception ex)
        {
            var topFrame = ex.StackTrace?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            var detail = string.IsNullOrEmpty(topFrame) ? ex.Message : $"{ex.Message} ({topFrame})";
            return new RunResult(Cat.Crash, $"page load crashed: {detail}", 0, 0);
        }
        finally
        {
            JsEngine.OnCreated -= Hook;
            // The page's QuickJS runtime is native memory freed only by Dispose — without it a
            // persistent worker leaks one whole engine (JS heap + nested frame engines) per
            // case, and the encoding megavariants ballooned workers past 17 GB within their
            // 200-case recycle window. The report JSON was already extracted above.
            try { engine?.Dispose(); }
            catch (Exception ex) { Console.Error.WriteLine($"[worker] engine dispose failed: {ex.Message}"); }
        }

        if (reportJson is null)
            return new RunResult(Cat.Timeout, "timed out without reporting results", 0, 0);

        return ParseReport(reportJson);
    }

    internal static RunResult ParseReport(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var rootEl = doc.RootElement;
            var harnessStatus = rootEl.GetProperty("status").GetInt32();
            var failures = new List<string>();
            var subtests = new List<SubtestEvidence>();
            int total = 0;

            foreach (var test in rootEl.GetProperty("tests").EnumerateArray())
            {
                total++;
                var status = test.GetProperty("status").GetInt32();
                subtests.Add(new(test.GetProperty("name").GetString() ?? "", status,
                    test.TryGetProperty("message", out var subtestMessage) ? subtestMessage.GetString() : null));
                if (status != SubtestPass)
                {
                    var name = test.GetProperty("name").GetString();
                    var message = test.TryGetProperty("message", out var m) ? m.GetString() : null;
                    failures.Add($"{name}: status {status}{(message is null ? "" : $" — {message}")}");
                }
            }

            var harnessMessage = rootEl.TryGetProperty("message", out var hm) ? hm.GetString() : null;
            if (harnessStatus != 0)
            {
                failures.Insert(0, $"harness status {harnessStatus}{(string.IsNullOrEmpty(harnessMessage) ? "" : $" — {harnessMessage}")}");
            }

            if (total == 0)
            {
                // An empty page with a failed harness carries the reason a test author needs:
                // the runner's Empty classification hid the load error behind "0 subtests
                // reported", which cost a whole diagnosis cycle on the dom/ranges empties.
                return new RunResult(Cat.Empty, harnessStatus != 0
                    ? $"0 subtests reported; harness status {harnessStatus}{(string.IsNullOrEmpty(harnessMessage) ? "" : $" — {harnessMessage}")}"
                    : "0 subtests reported", 0, 0);
            }

            var detail = failures.Count == 0
                ? $"{total} subtests"
                : $"{failures.Count}/{total} subtests failed: {string.Join("; ", failures.Take(5))}";
            return new RunResult(failures.Count == 0 ? Cat.Pass : Cat.Fail, detail, total, failures.Count, subtests, harnessStatus);
        }
        catch (Exception ex)
        {
            return new RunResult(Cat.Crash, $"unparseable report: {ex.Message}", 0, 0);
        }
    }

    /// <summary>A page needs the testdriver input bridge when the WPT catalog flags testdriver
    /// usage — or, when it does not (harness-local pages outside the catalog, or tests whose
    /// usage is indirect through a same-tree helper script), when the page's own source tree
    /// references test_driver.</summary>
    private static bool NeedsInputBridge(WptCase? test, string path) =>
        test is { TestDriver: true, Kind: "testharness" } || SourceUsesTestDriver(path);

    private static bool SourceUsesTestDriver(string path)
    {
        var file = ResolveSource(path, UsesUpstream(path));
        if (file is null) return false;
        string text;
        try { text = File.ReadAllText(file); }
        catch (IOException) { return false; }
        if (text.Contains("test_driver", StringComparison.Ordinal)) return true;
        // Indirect usage through a same-tree helper script (editing/include/…): one level.
        var vendorRoot = Path.GetFullPath(Path.Combine(ConformancePaths.Vendor, "wpt")) + Path.DirectorySeparatorChar;
        var dir = Path.GetDirectoryName(file)!;
        foreach (Match m in Regex.Matches(text, "src=[\"']([^\"']+\\.js)[\"']"))
        {
            var rel = m.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar);
            var helper = rel.StartsWith(Path.DirectorySeparatorChar)
                ? Path.GetFullPath(vendorRoot + rel.TrimStart(Path.DirectorySeparatorChar))
                : Path.GetFullPath(Path.Combine(dir, rel));
            if (!helper.StartsWith(vendorRoot, StringComparison.OrdinalIgnoreCase)) continue;
            try { if (File.ReadAllText(helper).Contains("test_driver", StringComparison.Ordinal)) return true; }
            catch (IOException) { }
        }
        return false;
    }

    private static bool UsesUpstream(string path) => !path.StartsWith("lite/", StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LITE_WPT_BASE_URL"));

    private static string? ResolveSource(string path, bool upstream)
    {
        if (!upstream) return ConformanceServer.ResolveFile(path);
        var root = Path.GetFullPath(Path.Combine(ConformancePaths.Vendor, "wpt")) + Path.DirectorySeparatorChar;
        var source = CatalogCase(path)?.Source ?? path;
        var file = Path.GetFullPath(Path.Combine(root, source.Replace('/', Path.DirectorySeparatorChar)));
        return file.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(file) ? file : null;
    }

    internal static IEnumerable<string> Expand(string path) => Expand(path, UsesUpstream(path));

    internal static IEnumerable<string> Expand(string path, bool upstream)
    {
        if (upstream && File.Exists(WptCatalog.ManifestPath))
        {
            var cases = Catalog().Where(c => c.Source == path || c.Path == path).ToArray();
            if (cases.Length > 0) return cases.Select(c => c.Path).Distinct(StringComparer.Ordinal);
        }
        if (path.Contains('?') || path.Contains('#')) return [path];
        var file = ResolveSource(path, upstream);
        if (file is null) return [path];
        var metadata = WptMetadata.Parse(File.ReadAllText(file));
        if (path.EndsWith(".any.js", StringComparison.Ordinal) && !metadata.Window) return [];
        return metadata.Variants.Count == 0 ? [path] : metadata.Variants.Select(v => path + v);
    }

    private static TestEvidence ToEvidence(string path, RunResult result) => new("wpt", path,
        result.Cat.ToString().ToLowerInvariant(), result.Detail, result.Subtests ?? [], result.HarnessStatus,
        !path.StartsWith("lite/", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LITE_WPT_BASE_URL"))
            ? "upstream-wpt" : "local", ConformanceServer.TestUrl(WptMetadata.UrlPath(path)),
        WptCatalog.Context(path), CatalogCase(path)?.Kind ?? "testharness", result.Artifacts)
    { DurationMs = result.DurationMs };

    /// <summary>Per-run wall-time tail: the ten slowest tests, so budget changes and engine
    /// slowdowns surface without opening the evidence JSON.</summary>
    internal static void PrintSlowest(IReadOnlyList<TestEvidence> outcomes)
    {
        foreach (var test in outcomes.Where(t => t.DurationMs is > 0).OrderByDescending(t => t.DurationMs).Take(10))
            Console.WriteLine($"  slowest: {test.DurationMs} ms  {test.Path}");
    }

    private static (DateTime Modified, long Length, IReadOnlyList<WptCase> Tests, Dictionary<string, WptCase> Index)? _catalog;
    private static readonly object CatalogLock = new();

    private static (IReadOnlyList<WptCase> Tests, Dictionary<string, WptCase> Index) CatalogPair()
    {
        var file = new FileInfo(WptCatalog.ManifestPath);
        if (!file.Exists) return ([], new Dictionary<string, WptCase>(0, StringComparer.Ordinal));
        // The lock exists for the parallel route: the check-then-build races two builders, and
        // a value-tuple assignment is not atomic, so a torn read would crash a worker thread.
        lock (CatalogLock)
        {
        if (_catalog is not { } cached || cached.Modified != file.LastWriteTimeUtc || cached.Length != file.Length)
        {
            var tests = WptCatalog.Read(file.FullName);
            // Path-keyed index for the per-test lookups: the catalog is ordered by path then
            // kind, so first-wins reproduces the linear FirstOrDefault selection exactly.
            var index = new Dictionary<string, WptCase>(tests.Count, StringComparer.Ordinal);
            foreach (var candidate in tests)
                if (!index.ContainsKey(candidate.Path)) index[candidate.Path] = candidate;
            _catalog = (file.LastWriteTimeUtc, file.Length, tests, index);
        }
        return (_catalog.Value.Tests, _catalog.Value.Index);
        }
    }

    private static IReadOnlyList<WptCase> Catalog() => CatalogPair().Tests;
    internal static WptCase? CatalogCase(string path) => path.StartsWith("lite/", StringComparison.Ordinal) ? null :
        CatalogPair().Index.TryGetValue(path, out var test) ? test : OfficialCatalogCase(path);

    private static WptCase? OfficialCatalogCase(string path) =>
        path.StartsWith(OfficialCatalog.UrlPrefix, StringComparison.Ordinal) &&
        OfficialCatalog.Case(path) is { } official ? OfficialCatalog.ToWptCase(official) : null;

    private static string DefaultReport(string kind, ShardSpec shard) => Path.Combine(ConformancePaths.EnsureArtifacts(),
        $"wpt-{kind}{(shard.Count > 1 ? $"-{shard.Index}-of-{shard.Count}" : "")}.json");

    private static void Record(SuiteResult result, ManifestEntry entry, bool passed, string detail)
    {
        if (passed && !entry.ExpectedFail)
        {
            result.Passed++;
            Console.WriteLine($"  PASS  {entry.Path} ({detail})");
        }
        else if (!passed && entry.ExpectedFail)
        {
            result.ExpectedFailures++;
            Console.WriteLine($"  XFAIL {entry.Path} ({entry.Reason ?? "expected"})");
        }
        else if (passed && entry.ExpectedFail)
        {
            result.UnexpectedPasses++;
            result.Problems.Add($"{entry.Path} passes but is annotated expected-fail — update the manifest");
            Console.WriteLine($"  XPASS {entry.Path}");
        }
        else
        {
            result.Failed++;
            result.Problems.Add($"{entry.Path}: {detail}");
            Console.WriteLine($"  FAIL  {entry.Path}: {detail}");
        }
    }

    internal sealed record Request(string Path, string Url);
    private static readonly JsonSerializerOptions Wire = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Persistent worker process over a stdin/stdout line protocol — the WPT
    /// counterpart of Test262's WorkerClient. One <see cref="RunResult"/> JSON line per
    /// request; recycled after a bounded number of tests so per-page engine allocations
    /// cannot accumulate, and killed (entire tree) on hang. A null result means the worker
    /// died or hung: the caller owes the test a fresh-process re-run.</summary>
    private sealed class WorkerClient : IDisposable
    {
        private const int RecycleAfterTests = 200;
        /// <summary>Private bytes above which the worker is recycled BETWEEN cases: engines
        /// are disposed per case now, but native growth that outpaces GC (finalizers only run
        /// when managed pressure collects them) must not compound across six parallel shards
        /// on a 31 GB machine. The recycle happens on a case boundary, so no case is lost.</summary>
        private const long RecycleAbovePrivateBytes = 2L << 30;
        private Process? _process;
        private Task<string>? _stderr;
        private int _count;
        private bool _deadlineExpired;
        private long _peakBytes;
        private string _peakPath = "";

        /// <summary>True when the most recent Run returned null because the PARENT deadline
        /// expired (the worker was alive but had not replied within the budget) — as opposed
        /// to a worker crash or exit, where the fresh-process fallback carries attribution.</summary>
        internal bool LastDeadlineExpired => _deadlineExpired;

        internal RunResult? Run(string path, string url, int timeoutMs)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(timeoutMs);
            _deadlineExpired = false;
            try
            {
                if (_process is { HasExited: false })
                {
                    _process.Refresh();
                    if (_process.PrivateMemorySize64 > RecycleAbovePrivateBytes)
                    {
                        Console.Error.WriteLine($"[worker] recycled at {_process.PrivateMemorySize64 / (1 << 20)} MB before {path}");
                        Stop();
                    }
                }
                if (_process is null || _process.HasExited || _count >= RecycleAfterTests) Start();
                _count++;
                _process!.StandardInput.WriteLine(JsonSerializer.Serialize(new Request(path, url), Wire));
                _process.StandardInput.Flush();
                while (true)
                {
                    var line = _process.StandardOutput.ReadLineAsync();
                    var remaining = deadline - DateTime.UtcNow;
                    if (remaining <= TimeSpan.Zero || !line.Wait((int)Math.Max(1, remaining.TotalMilliseconds)))
                    { _deadlineExpired = true; Stop(); return null; }
                    if (line.Result is null)
                    {
                        _process.WaitForExit(1000);
                        var detail = _stderr?.IsCompleted == true ? _stderr.Result : "Worker exited without an outcome";
                        Console.Error.WriteLine(detail.Length > 4000 ? detail[..4000] : detail);
                        Stop(); return null;
                    }
                    // Stray Console noise on the reply pipe (diagnostics from worker startup
                    // paths) is skipped rather than recycled: only a JSON object is a reply.
                    if (!line.Result.TrimStart().StartsWith('{'))
                    {
                        Console.Error.WriteLine($"wpt-worker: skipped non-reply output: {line.Result}");
                        continue;
                    }
                    RecordPeak(path);
                    return JsonSerializer.Deserialize<RunResult>(line.Result, Wire);
                }
            }
            catch (Exception ex) { Console.Error.WriteLine($"wpt-worker: {ex.Message}"); Stop(); return null; }
        }

        /// <summary>The peak decides how many workers a CI runner's memory holds.</summary>
        private void RecordPeak(string path)
        {
            _process!.Refresh();
            if (_process.PeakPagedMemorySize64 <= _peakBytes) return;
            _peakBytes = _process.PeakPagedMemorySize64;
            _peakPath = path;
        }

        private void Start()
        {
            Stop();
            var start = WorkerStart("--wpt-worker-server", ConformanceServer.BaseUrl);
            start.RedirectStandardInput = true;
            _process = Process.Start(start) ?? throw new IOException("Cannot start WPT worker");
            _stderr = _process.StandardError.ReadToEndAsync(); _count = 0;
        }

        private void Stop()
        {
            if (_process is null) return;
            if (!_process.HasExited) { _process.Kill(entireProcessTree: true); _process.WaitForExit(5000); }
            _process.Dispose(); _process = null;
        }

        public void Dispose()
        {
            if (_peakBytes > 0) Console.WriteLine($"[worker] peak {_peakBytes / (1 << 20)} MB, reached on {_peakPath}");
            Stop();
        }
    }
}
