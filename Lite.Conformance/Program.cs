using Lite.Conformance.Acid;
using Lite.Conformance.Css21;
using Lite.Conformance.Harness;
using Lite.Conformance.Profile;
using Lite.Conformance.Test262;
using Lite.Conformance.Wpt;
using Lite.Network;

namespace Lite.Conformance;

internal static class Program
{
    public static int Main(string[] args)
    {
        Css21FullRunner.MapWptHosts();
        if (args.Length is 1 or 2 && args[0] == "--test262-worker") return Test262Runner.Worker(args.Length == 2 ? args[1] : null);
        if (args.Length == 4 && args[0] == "--wpt-worker")
            return WptRunner.Worker(args[1], args[2], args[3]);
        if (args.Length == 2 && args[0] == "--wpt-worker-server")
            return WptRunner.WorkerServer(args[1]);
        if (args.Length == 2 && args[0] == "--css21-tree-dump")
        {
            // Diagnostic: writes the canonical official-suite tree stream that the pinned
            // treeSha256 hashes, so scripts\fetch-tests.ps1 can be diffed against it byte
            // for byte when the two hash computations disagree.
            File.WriteAllBytes(args[1], OfficialCatalog.CanonicalTree());
            Console.WriteLine(OfficialCatalog.ComputeTreeSha256());
            return 0;
        }
        string? suite = null;
        string? filter = null;
        string? survey = null;
        string? surveyList = null;
        int surveyLimit = 0;
        bool updateBaselines = false;
        string? reportPath = null;
        string? baselinePath = null;
        var shard = ShardSpec.All;
        int parallel = 1;
        bool baselineOnly = false;
        string? listQueuePath = null;
        bool requireReady = false;
        bool requireHtmlReady = false;
        bool requireCssReady = false;
        bool requireEs2020Ready = false;
        string? cssMedia = null;
        string? cssCatalog = null;
        string test262Set = "full";
        var evidencePaths = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--test262-set" when i + 1 < args.Length:
                    test262Set = args[++i];
                    if (test262Set is not ("full" or "smoke" or "staging")) { Console.Error.WriteLine("--test262-set must be full, smoke or staging"); return 2; }
                    break;
                case "--suite" when i + 1 < args.Length:
                    suite = args[++i];
                    break;
                case "--filter" when i + 1 < args.Length:
                    filter = args[++i];
                    break;
                case "--survey" when i + 1 < args.Length:
                    survey = args[++i];
                    break;
                case "--survey-list" when i + 1 < args.Length:
                    surveyList = args[++i];
                    break;
                case "--dump-renders" when i + 2 < args.Length:
                    return Css21.ApprovedRenders.DumpForReview(args[i + 1], args[i + 2]);
                case "--compare" when i + 2 < args.Length:
                    return WptRefTestRunner.CompareDocuments(args[i + 1], args[i + 2]);
                case "--geom" when i + 2 < args.Length:
                    return RefTestRunner.ProbeGeometry(args[i + 1], args[i + 2]);
                case "--geom-post" when i + 3 < args.Length:
                    return RefTestRunner.ProbeGeometry(new NavigationRequest(args[i + 1], "POST", args[i + 2],
                        "application/x-www-form-urlencoded"), args[i + 3]);
                case "--render" when i + 1 < args.Length:
                    var renderName = i + 2 < args.Length ? args[i + 2] : null;
                    var renderWidth = i + 3 < args.Length && int.TryParse(args[i + 3], out var rw) ? rw : RefTestRunner.Width;
                    var renderHeight = i + 4 < args.Length && int.TryParse(args[i + 4], out var rh) ? rh : RefTestRunner.Height;
                    if (renderWidth <= 0 || renderHeight <= 0) { Console.Error.WriteLine("Render dimensions must be positive."); return 2; }
                    return RefTestRunner.RenderToFile(args[i + 1], renderName, renderWidth, renderHeight);
                case "--render-post" when i + 2 < args.Length:
                    var postName = i + 3 < args.Length ? args[i + 3] : "post-render";
                    var postWidth = i + 4 < args.Length && int.TryParse(args[i + 4], out var pw) ? pw : RefTestRunner.Width;
                    var postHeight = i + 5 < args.Length && int.TryParse(args[i + 5], out var ph) ? ph : RefTestRunner.Height;
                    if (postWidth <= 0 || postHeight <= 0) { Console.Error.WriteLine("Render dimensions must be positive."); return 2; }
                    return RefTestRunner.RenderToFile(new NavigationRequest(args[i + 1], "POST", args[i + 2],
                        "application/x-www-form-urlencoded"), postName, postWidth, postHeight);
                case "--survey-limit" when i + 1 < args.Length:
                    int.TryParse(args[++i], out surveyLimit);
                    break;
                case "--update-baselines":
                    updateBaselines = true;
                    break;
                case "--report" when i + 1 < args.Length:
                    reportPath = args[++i];
                    break;
                case "--baseline" when i + 1 < args.Length:
                    baselinePath = args[++i];
                    break;
                case "--baseline-only":
                    baselineOnly = true;
                    break;
                case "--list-queue" when i + 1 < args.Length:
                    listQueuePath = args[++i];
                    break;
                case "--shard" when i + 1 < args.Length:
                    if (!ShardSpec.TryParse(args[++i], out shard))
                    {
                        Console.WriteLine("--shard must be INDEX/COUNT with 0 <= INDEX < COUNT.");
                        return 2;
                    }
                    break;
                case "--parallel" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], out parallel) || parallel is < 1 or > 16)
                    {
                        Console.WriteLine("--parallel must be an integer between 1 and 16.");
                        return 2;
                    }
                    break;
                case "--require-ready":
                    requireReady = true;
                    break;
                case "--require-es2020-ready":
                    requireEs2020Ready = true;
                    break;
                case "--require-css-ready":
                    requireCssReady = true;
                    break;
                case "--media" when i + 1 < args.Length:
                    cssMedia = args[++i];
                    if (cssMedia is not ("screen" or "print")) { Console.Error.WriteLine("--media must be screen or print."); return 2; }
                    break;
                case "--catalog" when i + 1 < args.Length:
                    cssCatalog = args[++i];
                    if (cssCatalog is not ("all" or "wpt" or "official")) { Console.Error.WriteLine("--catalog must be all, wpt, or official."); return 2; }
                    break;
                case "--require-html-ready":
                    requireHtmlReady = true;
                    break;
                case "--evidence" when i + 1 < args.Length:
                    evidencePaths.Add(args[++i]);
                    break;
                case "--wpt-base-url" when i + 1 < args.Length:
                    var baseUrl = args[++i];
                    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var origin) || origin.Scheme is not ("http" or "https"))
                    { Console.WriteLine("--wpt-base-url requires an HTTP(S) URL."); return 2; }
                    Environment.SetEnvironmentVariable("LITE_WPT_BASE_URL", baseUrl);
                    break;
                case "--help" or "-h":
                    PrintUsage();
                    return 0;
                default:
                    Console.WriteLine($"Unknown argument: {args[i]}");
                    PrintUsage();
                    return 2;
            }
        }

        if (suite is null)
        {
            PrintUsage();
            return 2;
        }

        if ((requireReady || requireHtmlReady || requireCssReady || requireEs2020Ready) && !suite.Equals("profile", StringComparison.OrdinalIgnoreCase))
        { Console.WriteLine("Readiness and --evidence options require --suite profile."); return 2; }
        if (evidencePaths.Count > 0 && suite.ToLowerInvariant() is not ("profile" or "es2020-inventory"))
        { Console.Error.WriteLine("--evidence requires profile or es2020-inventory"); return 2; }
        if (cssMedia is not null && !suite.Equals("css21-full", StringComparison.OrdinalIgnoreCase))
        { Console.Error.WriteLine("--media requires --suite css21-full."); return 2; }
        if (cssCatalog is not null && !suite.Equals("css21-full", StringComparison.OrdinalIgnoreCase))
        { Console.Error.WriteLine("--catalog requires --suite css21-full."); return 2; }
        if (reportPath is not null && suite.ToLowerInvariant() is not ("profile" or "wpt" or "html5" or "html5-inventory" or "html5-attribution" or "html5-parse" or "html5-tokenizer" or "css21" or "css21-full" or "css21-inventory" or "test262" or "es2020-inventory" or "es2020-host"))
        { Console.WriteLine("--report is supported by profile, wpt, html5, html5-inventory, css21, and test262."); return 2; }
        if (baselinePath is not null && !suite.Equals("html5", StringComparison.OrdinalIgnoreCase))
        { Console.Error.WriteLine("--baseline requires --suite html5."); return 2; }
        if ((baselineOnly || listQueuePath is not null) && !suite.Equals("html5", StringComparison.OrdinalIgnoreCase))
        { Console.Error.WriteLine("--baseline-only and --list-queue require --suite html5."); return 2; }
        if (baselineOnly && baselinePath is null)
        { Console.Error.WriteLine("--baseline-only requires --baseline."); return 2; }
        if (survey is not null && suite.Equals("css21", StringComparison.OrdinalIgnoreCase) && reportPath is not null)
        { Console.WriteLine("CSS surveys do not produce readiness evidence; use the curated CSS gate with --report."); return 2; }
        if (survey is not null && surveyList is not null)
        { Console.WriteLine("--survey and --survey-list are mutually exclusive."); return 2; }

        try
        {
            return suite.ToLowerInvariant() switch
            {
                "wpt" when survey is not null => WptRunner.Survey(survey, surveyLimit, reportPath, shard),
                "wpt" when surveyList is not null => WptRunner.SurveyList(surveyList, surveyLimit, reportPath, shard),
                "wpt" => WptRunner.Run(filter, shard, reportPath),
                "html5" => WptRunner.RunHtml(filter, shard, reportPath, baselinePath, parallel, baselineOnly, listQueuePath),
                "html5-inventory" => HtmlInventoryRunner.Run(reportPath),
                "html5-attribution" => ParseAttribution.Run(reportPath),
                "html5-parse" => ParseAttribution.RunGate(reportPath),
                "html5-tokenizer" => TokenizerCorpus.RunGate(reportPath),
                "css21" when survey is not null => RefTestRunner.Survey(survey, surveyLimit),
                "css21" => RefTestRunner.Run(filter, shard, reportPath),
                "css21-inventory" => Css21Inventory.Run(reportPath),
                "css21-full" => Css21FullRunner.Run(cssMedia ?? "screen", filter, shard, reportPath, cssCatalog),
                "test262" => Test262Runner.Run(filter, shard, reportPath, test262Set),
                "es2020-inventory" => Test262Catalog.Run(reportPath, evidencePaths),
                "es2020-host" => Es2020HostRunner.Run(filter, shard, reportPath),
                "acid" => AcidRunner.Run(filter, updateBaselines, shard),
                "profile" => ProfileRunner.Run(reportPath, requireReady, requireHtmlReady, evidencePaths, requireCssReady, requireEs2020Ready),
                "all" => RunAll(filter, shard),
                _ => Unknown(suite),
            };
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"Conformance input error: {ex.Message}");
            return 2;
        }
        finally
        {
            // Take the persistent WPT worker down before the shared server it talks to stops.
            WptRunner.StopWorker();
            ConformanceServer.Stop();
        }
    }

    private static int RunAll(string? filter, ShardSpec shard)
    {
        var exit = 0;
        exit |= Test262Runner.Run(filter, shard);
        exit |= WptRunner.Run(filter, shard);
        exit |= RefTestRunner.Run(filter, shard);
        exit |= AcidRunner.Run(filter, updateBaselines: false, shard);
        return exit;
    }

    private static int Unknown(string suite)
    {
        Console.WriteLine($"Unknown suite: {suite}");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            Lite conformance harness

            Usage:
              dotnet run --project Lite.Conformance -- --suite <wpt|html5|html5-inventory|html5-attribution|html5-parse|html5-tokenizer|css21|test262|acid|profile|all> [options]

            Options:
              --test262-set full|smoke|staging  Select the full corpus (default), the explicit smoke set,
                                     or a review diagnostic that executes unreviewed staging tests
              --require-es2020-ready   (profile) Require complete ES2020 language and host evidence
              --suite es2020-inventory Export test/section inventories and an exhaustive remaining-work report
              --suite es2020-host      Run Lite browser JavaScript integration tests
              --filter <terms>       Only run tests matching the terms: a plain term is a substring,
                                     '^prefix' anchors to the start of the path, '@file' reads one
                                     term per line ('#' comments), and '|' separates terms. The
                                     html5 lanes use --filter "@artifacts/lanes/html5/A.terms".
                                     (css21-full: @<file> runs exactly the paths listed one per line;
                                     html5: '|' separates alternative substrings)
              --parallel N           Run the html5 reviewed queue over N persistent workers (1 = serial default;
                                     outcomes are identical, evidence is written path-ordered)
              --update-baselines     (acid) Approve the current render as the new baseline
              --compare <a> <b>      Render two served documents as a reftest pair and report the pixel diff
              --geom <url> <sel>     Print the geometry of elements matching a selector
              --geom-post <url> <body> <sel>  Probe geometry in a form POST response
              --render <url> [name] [width] [height]  Render a local or absolute URL to PNG
              --render-post <url> <body> [name] [width] [height]  Render a form POST response
              --report <path>        Write suite evidence, inventory or profile JSON (except acid/all)
              --baseline <path>      (html5) Gate on reviewed baseline-passing paths instead of
                                     requiring every reviewed path to pass; path is project-
                                     relative (e.g. Wpt/html5-baseline-passes.txt) or absolute
              --baseline-only        (html5) Run only the paths --baseline lists, and fail when one of
                                     them has left the reviewed queue
              --list-queue <path>    (html5) Write the expanded queue, one path per line, and exit;
                                     the shard aggregator checks the merged reports against it
              --shard <index/count>  Run one stable zero-based shard (for example 2/8)
              --require-ready        (profile) Fail unless every release-readiness check passes
              --require-css-ready    (profile) Require CSS 2.1 screen completion (css21ProfileReady)
              --media <screen|print> (css21-full) Select medium; defaults to screen
              --catalog <all|wpt|official> (css21-full) Select candidate catalogs; defaults to all
              --survey <dir>         (wpt) Survey every vendored test under the directory
              --survey-list <file>   (wpt) Survey exactly the catalog paths listed one per line
              --survey-limit <n>     Cap either survey at the first n tests
              --require-html-ready   (profile) Require completion of the HTML 5.0 profile
              --evidence <path>      (profile) Consume executed evidence; may be repeated
              --wpt-base-url <url>   Use an upstream wpt serve instance for vendored WPT tests

            Test files are vendored by scripts\fetch-tests.ps1 (pinned commits).
            CSS inventory: --suite css21-inventory; complete candidate run: --suite css21-full.
            Exit code 0 = green (no unexpected failures, no unexpected passes).
            """);
    }
}
