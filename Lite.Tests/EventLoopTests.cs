using System.Diagnostics;
using Lite;
using Lite.Conformance.Harness;
using Lite.Models;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>Item 2 — event loop, storage, fetch, modules, cookies.</summary>
public static class EventLoopTests
{
    private static JsEngine NewEngine()
    {
        var sample = Parser.ParseFragment("<span></span>")[0];
        var root = new LayoutNode(null, "HTML", "", sample.Style);
        root.AddChild(new LayoutNode(null, "BODY", "", sample.Style));
        return JsEngine.Create(root);
    }

    private static bool WaitFor(Func<bool> cond, int timeoutMs = 3000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (cond()) return true;
            Thread.Sleep(5);
        }
        return cond();
    }

    private static object? Global(JsEngine e, string name) => e.RawEngine.GetValue(name).ToObject();

    [Test]
    public static void Macrotask_DrainRunsQueuedTask()
    {
        var e = NewEngine();
        e.EnqueueMacrotask(() => e.Execute("globalThis.__ran = 1;"));
        True(e.HasPendingTasks, "task should be pending before drain");
        True(e.DrainTasks(), "drain should report work done");
        Equal(1, Convert.ToInt32(Global(e, "__ran")));
    }

    [Test]
    public static void SetTimeout_EnqueuesAndRunsOnDrain()
    {
        var e = NewEngine();
        e.Execute("globalThis.__t = 0; setTimeout(function(){ globalThis.__t = 5; }, 1);");
        // Timer fires on a pool thread and enqueues; UI thread drains.
        True(WaitFor(() => e.HasPendingTasks), "setTimeout should enqueue a task");
        e.DrainTasks();
        Equal(5, Convert.ToInt32(Global(e, "__t")));
    }

    [Test]
    public static void SetTimeout_StringHandler_CompilesAndRunsInGlobalScope()
    {
        // HTML §8.6 timers: the handler is a Function or a string; a string is compiled once
        // at scheduling time as a script in the global scope. The engine accepted only a
        // function, so setTimeout('run()', 0) threw 'not a function' and the counters pages
        // (counter-increment-000 family) never mutated (lane G).
        var e = NewEngine();
        e.Execute("globalThis.__s = 0; function bump() { globalThis.__s += 2; } setTimeout('bump()', 1);");
        True(WaitFor(() => e.HasPendingTasks), "setTimeout should enqueue a task");
        e.DrainTasks();
        Equal(2, Convert.ToInt32(Global(e, "__s")));
    }

    [Test]
    public static void PromiseContinuation_RunsAfterTimerCallback()
    {
        var e = NewEngine();
        e.Execute(@"
            globalThis.__steps = '';
            setTimeout(function () {
                globalThis.__steps += 'timer';
                Promise.resolve().then(function () { globalThis.__steps += '-microtask'; });
            }, 1);
        ");
        True(WaitFor(() => e.HasPendingTasks), "timer should enqueue");
        e.DrainTasks();
        // The microtask scheduled inside the timer callback must run during the same drain.
        Equal("timer-microtask", Global(e, "__steps")?.ToString());
    }

    [Test]
    public static void TimerExpiringBehindQueuedTask_RunsAfterThatTask()
    {
        // HTML §8.6: a timer's task is queued when it expires. The pump queued for the 0 ms
        // timer used to run every timer due by the time it RAN, so the 100 ms timer that expired
        // while the pump waited jumped ahead of a task queued before it expired (the slow-runner
        // lite/html5/details-toggle.html failure: the 20 ms check beat the toggle task).
        var e = NewEngine();
        e.Execute(@"
            globalThis.__order = '';
            setTimeout(function () { globalThis.__order += 'a'; }, 0);
            setTimeout(function () { globalThis.__order += 'b'; }, 100);
        ");
        True(WaitFor(() => e.HasPendingTasks), "the 0 ms timer should enqueue its pump");
        Thread.Sleep(150);
        e.EnqueueMacrotask(() => e.Execute("globalThis.__order += 'x';"));
        True(WaitFor(() =>
        {
            e.DrainTasks();
            return Global(e, "__order")?.ToString()?.Length == 3;
        }), $"all three tasks should run ({Global(e, "__order")})");
        Equal("axb", Global(e, "__order")?.ToString());
    }

    [Test]
    public static void NextOneShotTimerMs_ReadsThePendingTimeoutOnly()
    {
        // The conformance harness's snapshot settle reads how soon a page's timeout is due;
        // the probe changes no timer and ignores intervals.
        var e = NewEngine();
        True(e.NextOneShotTimerMs is null, "no timer pending");
        e.Execute("globalThis.__iv = setInterval(function () {}, 5);");
        True(e.NextOneShotTimerMs is null, "an interval is not a one-shot timeout");
        e.Execute("clearInterval(globalThis.__iv); globalThis.__ran = 0; setTimeout(function () { globalThis.__ran = 1; }, 5);");
        True(e.NextOneShotTimerMs is { } due && due <= 5, $"a 5 ms timeout is due within 5 ms ({e.NextOneShotTimerMs})");
        True(WaitFor(() => e.HasPendingTasks), "timer should enqueue");
        e.DrainTasks();
        Equal(1, Convert.ToInt32(Global(e, "__ran")));
        True(e.NextOneShotTimerMs is null, "the timeout ran and left nothing pending");
    }

    [Test]
    public static void PendingActivity_NamesWhatCanStillRunScript()
    {
        var e = NewEngine();
        void Settles(string after) => True(WaitFor(() => { e.DrainTasks(); return e.PendingActivity() is null; }),
            $"nothing should be left after {after} ({e.PendingActivity()})");

        Settles("creation");
        e.EnqueueMacrotask(() => { });
        Equal("task", e.PendingActivity());
        Settles("the task");
        e.Execute("globalThis.__id = setTimeout(function () {}, 60000);");
        Equal("timer", e.PendingActivity());
        True(e.PendingActivity(e.SoleTimeout?.Id) is null, "the excepted timer does not count");
        e.Execute("setInterval(function () {}, 60000);");
        Equal("timer", e.PendingActivity(Convert.ToInt32(Global(e, "__id"))));
        True(e.SoleTimeout is null, "two timers are pending");
        e.Execute("for (var i = 0; i < 9; i++) clearTimeout(i);");
        Settles("the timers were cleared");
        e.Execute("requestAnimationFrame(function () {});");
        Equal("animation-frame", e.PendingActivity());
        e.FlushRAFTree(16);
        Settles("the frame");
    }

    [Test]
    public static void PendingActivity_CoversBackgroundWorkUntilItsTaskIsQueued()
    {
        var e = NewEngine();
        var gate = new TaskCompletionSource();
        e.RunInBackground(async () =>
        {
            await gate.Task;
            e.EnqueueMacrotask(() => e.Execute("globalThis.__landed = 1;"));
        });
        Equal("background", e.PendingActivity());
        gate.SetResult();
        // A reader may see the work or its task, but never neither.
        True(WaitFor(() =>
        {
            var activity = e.PendingActivity();
            True(activity is "background" or "task", $"work in flight read as {activity ?? "nothing"}");
            return activity == "task";
        }), "the finished work should queue its task");
        e.DrainTasks();
        Equal(1, Convert.ToInt32(Global(e, "__landed")));
        True(WaitFor(() => e.PendingActivity() is null), "the work is over");

        e.RunInBackground(() => throw new InvalidOperationException("expected"));
        True(WaitFor(() => e.PendingActivity() is null), "failed work must not stay pending");
        e.Execute("fetch('data:text/plain,x').then(function () { globalThis.__fetched = 1; });");
        True(e.PendingActivity() is "background" or "task", $"a fetch is pending ({e.PendingActivity()})");
    }

    private const string HarnessTimeout =
        "var this_obj = { timeout: function () { globalThis.__end = 'timeout'; } }; setTimeout(function () { this_obj.timeout(); }, 10000);";

    [Test]
    public static void StalledPage_GetsItsHarnessTimeoutEarly()
    {
        var e = NewEngine();
        e.Execute(HarnessTimeout);
        var clock = Stopwatch.StartNew();
        True(HeadlessPage.PumpUntilStalled(e, () => Global(e, "__end") is not null, 20_000, StallMode.Stop), "the timeout should fire");
        Equal("timeout", Global(e, "__end")?.ToString());
        True(clock.ElapsedMilliseconds is >= 900 and < 8_000, $"fired after {clock.ElapsedMilliseconds} ms");
        // With nothing left at all there is no report to wait for.
        clock.Restart();
        True(!HeadlessPage.PumpUntilStalled(e, () => false, 20_000, StallMode.Stop), "no report");
        True(clock.ElapsedMilliseconds < 8_000, $"gave up after {clock.ElapsedMilliseconds} ms");
    }

    [Test]
    public static void SlowPage_IsNotStalled()
    {
        // A response slower than the stall grace still decides the page's result.
        var e = NewEngine();
        e.Execute(HarnessTimeout);
        e.RunInBackground(async () =>
        {
            await Task.Delay(2_500);
            e.EnqueueMacrotask(() => e.Execute("globalThis.__end = 'response';"));
        });
        True(HeadlessPage.PumpUntilStalled(e, () => Global(e, "__end") is not null, 20_000, StallMode.Stop), "the response should arrive");
        Equal("response", Global(e, "__end")?.ToString());

        // A page's own long timer is not the harness's: it is never fired early.
        var own = NewEngine();
        own.Execute("setTimeout(function () { globalThis.__end = 'own'; }, 10000);");
        True(!HeadlessPage.PumpUntilStalled(own, () => Global(own, "__end") is not null, 2_000, StallMode.Stop), "not due yet");
    }

    [Test]
    public static void StallAudit_WaitsAndReportsLateActivity()
    {
        var e = NewEngine();
        e.Execute(HarnessTimeout);
        var lines = new List<string>();
        // Queued behind the probe's back, as an uncounted source of work would be.
        using var hidden = new Timer(_ => e.EnqueueMacrotask(() => e.Execute("globalThis.__end = 'late';")), null, 2_000, Timeout.Infinite);
        True(HeadlessPage.PumpUntilStalled(e, () => Global(e, "__end") is not null, 20_000, StallMode.Audit, lines.Add), "the page should finish");
        Equal("late", Global(e, "__end")?.ToString());
        True(lines.Count == 1 && lines[0].StartsWith("BROKEN", StringComparison.Ordinal), string.Join('|', lines));
    }

    [Test]
    public static void LocalStorage_SetAndGet()
    {
        var e = NewEngine();
        e.Execute("localStorage.setItem('k', 'v'); globalThis.__v = localStorage.getItem('k');");
        Equal("v", Global(e, "__v")?.ToString());
    }

    [Test]
    public static void SessionStorage_LengthAndRemove()
    {
        var e = NewEngine();
        e.Execute(@"
            sessionStorage.setItem('a', '1');
            sessionStorage.setItem('b', '2');
            globalThis.__len = sessionStorage.length;
            sessionStorage.removeItem('a');
            globalThis.__len2 = sessionStorage.length;
        ");
        Equal(2, Convert.ToInt32(Global(e, "__len")));
        Equal(1, Convert.ToInt32(Global(e, "__len2")));
    }

    [Test]
    public static void Fetch_DataUri_ResolvesJson()
    {
        var e = NewEngine();
        e.Execute(@"
            globalThis.__body = null;
            fetch('data:application/json,{""n"":42}')
                .then(function (r) { return r.json(); })
                .then(function (j) { globalThis.__body = j.n; });
        ");
        // Background fetch enqueues the resolve callback; drain delivers it and runs the chain.
        True(WaitFor(() => e.HasPendingTasks), "fetch should enqueue a resolve callback");
        e.DrainTasks();
        Equal(42, Convert.ToInt32(Global(e, "__body")));
    }

    [Test]
    public static void Cookie_RoundTrips()
    {
        var e = NewEngine();
        e.Execute("document.cookie = 'session=abc; path=/'; globalThis.__c = document.cookie;");
        Contains("session=abc", Global(e, "__c")?.ToString());
    }

    [Test]
    public static void Module_AddAndImportRuns()
    {
        var e = NewEngine();
        // Inline modules are registered under an absolute specifier (matching what the loader
        // resolves to), so Add + Import find the same module without a network fetch.
        e.AddModule("http://test/mod.js", "globalThis.__modValue = 7; export const x = 7;");
        e.ImportModule("http://test/mod.js");
        Equal(7, Convert.ToInt32(Global(e, "__modValue")));
    }
}
