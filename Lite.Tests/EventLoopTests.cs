using System.Diagnostics;
using Lite;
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
