using System.Diagnostics;
using System.Runtime.CompilerServices;
using Lite.Models;
using Lite.Network;
using Lite.Scripting;

namespace Lite.Conformance.Harness;

/// <summary>What the runner does with a page that has nothing left to run.</summary>
internal enum StallMode { Stop, Audit, Wait }

/// <summary>Loads a page through the real Parser pipeline without creating a window,
/// then pumps the JS event loop — the same pattern Lite.Tests uses headlessly.</summary>
internal static class HeadlessPage
{
    private sealed class FrameClock { internal double Timestamp; }
    private static readonly ConditionalWeakTable<JsEngine, FrameClock> FrameClocks = new();

    private static bool PumpFrame(JsEngine engine)
    {
        var worked = engine.DrainTree();
        engine.FlushMicrotasksTree();
        var clock = FrameClocks.GetValue(engine, _ => new());
        clock.Timestamp += 16;
        return engine.FlushRAFTree(clock.Timestamp) || worked;
    }

    internal static void PumpFrames(JsEngine engine, int count)
    {
        for (var i = 0; i < count; i++) PumpFrame(engine);
    }

    public static (LayoutNode Root, JsEngine Engine) Load(string url, int width = 800, int height = 600,
        BrowserSession? session = null)
        => Load(new NavigationRequest(url), width, height, session);

    internal static (LayoutNode Root, JsEngine Engine) Load(NavigationRequest request, int width = 800, int height = 600,
        BrowserSession? session = null)
    {
        var root = Parser.TraversePage(request, width, height, session).Root;
        var engine = JsEngine.Instance ?? throw new InvalidOperationException("Parser did not create a JsEngine");
        return (root, engine);
    }

    /// <summary>Pumps macrotasks, microtasks, and rAF callbacks until <paramref name="done"/>
    /// returns true or the timeout elapses. Returns the final value of <paramref name="done"/>.</summary>
    public static bool PumpUntil(JsEngine engine, Func<bool> done, int timeoutMs = 10_000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (done()) return true;
            var worked = PumpFrame(engine);
            if (!worked) Thread.Sleep(5);
        }
        return done();
    }

    /// <summary>How long a page must have nothing left to run before it counts as stalled. The probe
    /// already sees all known pending work; this absorbs a pool thread's scheduling delay.</summary>
    private const int StallGraceMs = 1_000;

    /// <summary><see cref="PumpUntil"/> for a testharness page, without waiting for what cannot
    /// come. Once nothing is left that could run script (<see cref="JsEngine.PendingActivity"/>)
    /// except testharness's own timeout, that timeout fires now instead of 10 or 60 s later: the
    /// page reports the same unfinished subtests. With no such timeout there is no report to wait
    /// for. In <see cref="StallMode.Audit"/> the page waits as if the probe did not exist, and
    /// <paramref name="audit"/> receives whether it did anything after it was called stalled.</summary>
    public static bool PumpUntilStalled(JsEngine engine, Func<bool> done, int timeoutMs, StallMode mode,
        Action<string>? audit = null)
    {
        if (mode == StallMode.Wait) return PumpUntil(engine, done, timeoutMs);
        var clock = Stopwatch.StartNew();
        long? quietSince = null;
        int? harnessTimer = null;
        long? stalledAt = null;     // audit only
        string? lastActivity = null;
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            if (done())
            {
                audit?.Invoke(stalledAt is { } early ? $"BROKEN\t{early}\treported" : $"finished\t{clock.ElapsedMilliseconds}\t{lastActivity}");
                return true;
            }
            var worked = PumpFrame(engine);
            if (stalledAt is { } at)
            {
                // Asked after the activity: a timer due by now may be the task that was seen.
                var late = worked ? "ran" : engine.PendingActivity(harnessTimer);
                if (harnessTimer is { } pending && !engine.IsTimerWaiting(pending))
                {
                    audit?.Invoke($"stalled\t{at}\tharness-timeout");
                    return PumpUntil(engine, done, timeoutMs - (int)clock.ElapsedMilliseconds);
                }
                if (late is not null)
                {
                    audit?.Invoke($"BROKEN\t{at}\t{late} at {clock.ElapsedMilliseconds}");
                    return PumpUntil(engine, done, timeoutMs - (int)clock.ElapsedMilliseconds);
                }
                Thread.Sleep(5);
                continue;
            }
            if (worked) { quietSince = null; continue; }
            harnessTimer = HarnessTimeout(engine, harnessTimer);
            if (engine.PendingActivity(harnessTimer) is { } activity)
            {
                lastActivity = activity;
                quietSince = null;
            }
            else if (clock.ElapsedMilliseconds - (quietSince ??= clock.ElapsedMilliseconds) >= StallGraceMs)
            {
                if (mode == StallMode.Audit) stalledAt = clock.ElapsedMilliseconds;
                else if (harnessTimer is { } id) { engine.ExpireTimer(id); quietSince = null; }
                else return done();
            }
            Thread.Sleep(5);
        }
        audit?.Invoke(stalledAt is { } never ? $"stalled\t{never}\tno-report" : $"busy\t{timeoutMs}\t{lastActivity}");
        return done();
    }

    /// <summary>testharness's own page timeout, when it is the only timer left: 10 s, or 60 s for
    /// a long page. Each setup() call arms a new one, so it is recognised by its handler.</summary>
    private static int? HarnessTimeout(JsEngine engine, int? known)
    {
        if (engine.SoleTimeout is not { DelayMs: >= 10_000 } timer) return null;
        if (timer.Id == known) return known;
        return engine.TimerSource(timer.Id)?.Contains("this_obj.timeout()", StringComparison.Ordinal) == true ? timer.Id : null;
    }

    /// <summary>Pumps until the event loop goes idle (no pending macrotasks or rAF callbacks
    /// for one full turn) or the timeout elapses.</summary>
    public static void PumpUntilIdle(JsEngine engine, int timeoutMs = 5_000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            var worked = PumpFrame(engine);
            if (!worked && !engine.HasPendingTreeTasks && !engine.HasPendingTreeRAF) return;
            if (!worked) Thread.Sleep(5);
        }
    }
}
