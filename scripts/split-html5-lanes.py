#!/usr/bin/env python3
"""Split the reviewed HTML 5.0 queue into the three lane work lists.

Reads the newest full `--suite html5` report (an ExecutionEvidence JSON), the reviewed
applicability manifest and the banked baseline pass list, and writes under
`Lite.Conformance/artifacts/lanes/html5/` (its own directory: the CSS lanes own
`artifacts/lanes/`):

  <lane>.terms     one start-anchored prefix per line, read with --filter "@<file>"
                   ('^prefix' anchors to the start of the path: a bare directory name is not
                   safe as a substring, because "dom/" also matches "html/editing/dnd/dom/...")
  <lane>.txt       the lane's non-passing paths, one per line, in run order
  <lane>.tsv       the same cases with outcome and the runner's detail
  <lane>-pass.txt  the lane's passing paths: its own no-regression list (--baseline)
  <lane>-blockers.md  the profile requirements the lane must close, from implementationAreas
  canary.txt       a fixed stratified sample of passing paths across all three lanes
  summary.md       counts per lane and outcome, the partition self-check, and the
                   unrouted / needs-a-decision list

Lane membership comes from the routing table below (docs/html5-three-lane-plan.md §3, §5).
The table is a partition: a path belongs to exactly one lane, longest prefix wins. A path that
matches no route is NOT guessed -- it is reported as unrouted and the script exits non-zero,
because an unrouted case is a decision nobody has made yet.

This is a routing aid for the work queue, not a conformance claim.
"""

from __future__ import annotations

import argparse
import collections
import csv
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ARTIFACTS = ROOT / "Lite.Conformance" / "artifacts"
LANES_DIR = ARTIFACTS / "lanes" / "html5"
APPLICABILITY = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
BASELINE = ROOT / "Lite.Conformance" / "Wpt" / "html5-baseline-passes.txt"
PROFILE = ROOT / "Lite.Conformance" / "Profile" / "lite-html5-css21-es2020-profile.json"

LANES = {
    "A": "spine: parser, DOM authority, scripting, document metadata (K1/K2 residuals)",
    "B": "environment: browsing contexts, navigation, forms, editing/selection, dependency suites",
    "C": "paint and media: layout/paint, embedded content and media, encoding decoders, obsolete",
}

# Routing table -- docs/html5-three-lane-plan.md §3. Longest prefix wins.
ROUTES: dict[str, tuple[str, ...]] = {
    "A": (
        "dom/",                                  # the DOM dependency suite (K2)
        "html/dom/",
        "html/semantics/scripting-1",
        "html/scripting/",                       # the-script-element fixtures outside scripting-1
        "html/syntax/",                          # parsing, speculative-parsing, charset
        "html/the-xhtml-syntax/",
        "html/webappapis/",                      # scripting, dynamic-markup-insertion, timers
        "html/infrastructure/",                  # urls, origins, common microsyntaxes
        "html/semantics/document-metadata",
        "html/semantics/links",
        "html/links/",                           # stylesheet/icon link processing
        "html/meta/",                            # refresh, encoding declarations
        "html/semantics/selectors",
        "html/semantics/text-level-semantics",
        "html/semantics/interfaces",              # IDL surface review
        "html/semantics/rellist-feature-detection",
        "lite/",                                 # the harness's own fixtures
    ),
    "B": (
        "html/browsers/",                        # browsing-the-web, history, windows, sandboxing
        "html/semantics/forms",
        "html/semantics/the-button-element/",
        "html/semantics/disabled-elements/",
        "html/select/",
        "html/interaction/",                     # focus, hit testing
        "editing/",
        "html/editing/",
        "selection/",
        "fetch/",
        "cors/",
        "url/",
        "cookies/",
        "FileAPI/",
        "uievents/",
        "mimesniff/",
    ),
    "C": (
        "html/rendering/",                       # non-replaced, replaced, widgets, details
        "html/semantics/embedded-content",
        "html/embedded-content/",
        "html/canvas/",
        "html/semantics/edits/",
        "html/semantics/menu/",                  # menuitem processing (REC 2014 obsolete menu)
        "html/semantics/tabular-data",
        "html/semantics/grouping-content",
        "html/semantics/interactive-elements",
        "html/obsolete/",
        "encoding/",
    ),
}

NON_PASS = ("fail", "crash", "timeout", "empty", "unsupported")
HARNESS_BLOCKED = ("crash", "timeout", "empty", "unsupported")

# Profile implementationAreas -> lane. Requirement families that span lanes are joint work:
# the flip needs a co-sign, so they are listed under every lane that touches them.
AREA_LANES = {
    "Lite/Parser.cs": "A",
    "Lite/Scripting": "A",
    "Lite/AngleSharp/native/src": "A",
    "Lite/Network": "B",
    "Lite/BrowserWindow.cs": "B",
    "Lite/Interaction": "B",
    "Lite/Models": "B",
    "Lite/Layout": "C",
    "Lite/Drawer.cs": "C",
    "Lite/Rendering": "C",
    "Lite/Media": "C",
    "Lite/Editing": "C",
    "Lite/Encoding": "C",
}


# Paths every canary run must include, whatever the sample draws: each one is a family whose
# entire surface a single file, so a miss is silent. Add to this only with a regression that
# proves why.
PINNED_CANARY: tuple[str, ...] = (
    "dom/nodes/Document-characterSet-normalization-1.html",
    "dom/nodes/Document-characterSet-normalization-2.html",
)

def source_of(path: str, known: set[str]) -> str | None:
    """The reviewed source path behind a run path, or None when it cannot be resolved.

    A report lists expanded cases: `.any.js` variants (`foo.any.js.window.html`) and chunked
    subtests (`foo.html?1-1000`). The applicability entry is the source, so the queue has to map
    back to it before it can ask whether that entry is still `included`.
    """
    stem = path.split("?")[0].split("#")[0]
    if stem in known:
        return stem
    for suffix, source in ((".window.html", ".html"), (".worker.html", ".html"),
                           (".window.js", ".any.js"), (".worker.js", ".any.js"),
                           (".dedicatedworker.js", ".any.js"), (".sharedworker.js", ".any.js"),
                           (".serviceworker.js", ".any.js")):
        if stem.endswith(suffix) and stem[: -len(suffix)] + source in known:
            return stem[: -len(suffix)] + source
    return None


def included_sources(path: Path) -> dict[str, str]:
    manifest = json.loads(path.read_text(encoding="utf-8-sig"))
    return {t["path"]: t.get("classification", "unreviewed") for t in manifest["tests"]}


def route(path: str) -> str | None:
    best: tuple[int, str] | None = None
    for lane, prefixes in ROUTES.items():
        for prefix in prefixes:
            if path.startswith(prefix) and (best is None or len(prefix) > best[0]):
                best = (len(prefix), lane)
    return best[1] if best else None


def newest_report() -> Path:
    candidates = [p for p in ARTIFACTS.glob("html5-results*.json") if p.is_file()]
    if not candidates:
        raise SystemExit(f"No html5 report under {ARTIFACTS}; run --suite html5 --report first.")
    return max(candidates, key=lambda p: p.stat().st_mtime)


def lane_for_area(area: str) -> str | None:
    area = area.replace("\\", "/")
    best: tuple[int, str] | None = None
    for prefix, lane in AREA_LANES.items():
        if area.startswith(prefix) and (best is None or len(prefix) > best[0]):
            best = (len(prefix), lane)
    return best[1] if best else None


def profile_ledger(profile_path: Path) -> dict[str, list[dict]]:
    profile = json.loads(profile_path.read_text(encoding="utf-8-sig"))
    out: dict[str, list[dict]] = {lane: [] for lane in LANES}
    out["joint"] = []
    for requirement in profile["requirements"]:
        if requirement.get("specification") != "html5":
            continue
        if requirement.get("applicability") != "included":
            continue
        lanes = {lane_for_area(a) for a in requirement.get("implementationAreas", [])} - {None}
        row = {
            "id": requirement["id"],
            "status": requirement.get("status", "untested"),
            "maps_tests": bool(requirement.get("tests")),
            "areas": ", ".join(requirement.get("implementationAreas", [])),
        }
        if not lanes:
            out["joint"].append(row)
        elif len(lanes) == 1:
            out[next(iter(lanes))].append(row)
        else:
            out["joint"].append(row)
    return out


def lane_terms(routed: dict[str, list[dict]]) -> tuple[dict[str, list[str]], list[str]]:
    """Anchor every route prefix so the emitted filter is an exact partition.

    `--filter` accepts '^prefix' (start-anchored) and '@file' (one term per line) since Wave 0,
    because a bare directory name is not a safe substring: "dom/" also matches
    "html/editing/dnd/dom/..." and "cors/" matches a media track's own cors directory. Anchoring
    keeps a lane's filter correct for cases that appear in a later run, which a filter refined
    against one run's file list would silently miss.
    """
    mine = {lane: {c["path"] for c in cases} for lane, cases in routed.items()}
    problems: list[str] = []
    terms: dict[str, list[str]] = {}
    for lane, prefixes in ROUTES.items():
        kept = [p for p in prefixes if any(path.startswith(p) for path in mine[lane])]
        unused = [p for p in prefixes if p not in kept]
        if unused:
            problems.append(f"{lane}: route {', '.join(unused)} selected no case in this run "
                            f"(kept for later runs, verify it still matches the REC area)")
        terms[lane] = sorted("^" + p for p in kept)
    # Exactness: anchored terms must select the lane's cases and no other lane's.
    for lane, cases in routed.items():
        selected = {p for p in mine[lane] if any(p.startswith(t[1:]) for t in terms[lane])}
        for path in sorted(mine[lane] - selected)[:5]:
            problems.append(f"{lane}: no term selects {path}")
        for other, other_cases in routed.items():
            if other == lane:
                continue
            for case in other_cases:
                if any(case["path"].startswith(t[1:]) for t in terms[lane]):
                    problems.append(f"{other} case {case['path']} would also be selected by lane {lane}")
                    break
    return terms, problems


def write_triage(output: Path, routed: dict[str, list[dict]]) -> str:
    """Group the non-fail, non-pass outcomes into the plan's five verdict classes.

    This is a first pass: it decides the *class* from the runner's own detail text, so a lane
    still rules on each family before acting. The point is that 845 paths stop being one number
    and start being four workstreams -- manual evidence (K4), harness support, a real engine bug,
    or a test that contradicts the REC.
    """
    def classify(case: dict) -> str:
        detail = case.get("detail") or ""
        outcome = case["outcome"]
        if outcome == "crash":
            return "engine-crash (P1)"
        if outcome == "unsupported":
            if "print-reftest" in detail:
                return "profile-excluded (print is outside the screen scope)"
            if "manual/" in detail:
                return "manual (K4 capture)"
            return "harness (unsupported reason unnamed)"
        if outcome == "timeout":
            if "test-wait" in detail:
                return "harness (test-wait never cleared: a callback the page awaits never fired)"
            return "timeout (budget vs real hang: rule before raising)"
        if outcome == "empty":
            if "harness status 2" in detail:
                return "harness (page reported nothing: no test() ran)"
            return "engine (page threw before its first subtest)"
        return "other"

    lines = ["# Triage of the non-fail outcomes", "",
             "First pass from the runner's detail text, routed by lane. Every family still needs a",
             "lane verdict (`engine` / `harness` / `manual` / `defective`) written into the batch's",
             "ruling sheet -- this file only stops the 845 paths from being one undifferentiated",
             "number.", ""]
    totals: dict[str, int] = {}
    for lane, cases in routed.items():
        blocked = [c for c in cases if c["outcome"] in HARNESS_BLOCKED]
        groups: dict[str, list[dict]] = {}
        for case in blocked:
            groups.setdefault(classify(case), []).append(case)
        lines.append(f"## Lane {lane} -- {len(blocked)} non-fail cases\n")
        if not blocked:
            lines.append("None.\n")
            continue
        lines.append("| Class | Cases | Largest clusters |")
        lines.append("| --- | ---: | --- |")
        for kind, members in sorted(groups.items(), key=lambda kv: -len(kv[1])):
            totals[kind] = totals.get(kind, 0) + len(members)
            cluster = collections.Counter("/".join(c["path"].split("/")[:3]) for c in members)
            largest = ", ".join(f"{name} {count}" for name, count in cluster.most_common(3))
            lines.append(f"| {kind} | {len(members)} | {largest} |")
        lines.append("")
        for kind in ("engine-crash (P1)",):
            for case in groups.get(kind, []):
                lines.append(f"- CRASH `{case['path']}` -- {(case.get('detail') or '')[:160]}")
        if groups.get("engine-crash (P1)"):
            lines.append("")

    lines.append("## Totals\n")
    lines.append("| Class | Cases |")
    lines.append("| --- | ---: |")
    for kind, count in sorted(totals.items(), key=lambda kv: -kv[1]):
        lines.append(f"| {kind} | {count} |")
    lines.append("")
    (output / "triage.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return f"\n## Triage\n\n{sum(totals.values())} non-fail cases grouped into {len(totals)} classes -> `triage.md`\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--report", type=Path, help="ExecutionEvidence JSON (default: newest html5-results*.json)")
    parser.add_argument("--applicability", type=Path, default=APPLICABILITY)
    parser.add_argument("--baseline", type=Path, default=BASELINE)
    parser.add_argument("--profile", type=Path, default=PROFILE)
    parser.add_argument("--output", type=Path, default=LANES_DIR)
    parser.add_argument("--canary", type=int, default=200, help="canary sample size (default 200)")
    parser.add_argument("--allow-unrouted", action="store_true", help="write the lists even if cases are unrouted")
    args = parser.parse_args()

    report_path = args.report or newest_report()
    report = json.loads(report_path.read_text(encoding="utf-8-sig"))
    tests = report["tests"]
    identity = report.get("identity", {})
    completed = report.get("completed")

    reviews = included_sources(args.applicability)
    known = set(reviews)
    routed: dict[str, list[dict]] = {lane: [] for lane in LANES}
    unrouted: list[dict] = []
    retired: list[dict] = []
    unresolved: list[str] = []
    for case in tests:
        source = source_of(case["path"], known)
        if source is None:
            unresolved.append(case["path"])
        elif reviews[source] not in ("included", "mixed"):
            # The reviewed manifest has moved since the report was produced: a reclassified entry
            # is not work. Keeping it in the queue is how a lane spends a batch on cases nobody
            # requires any more.
            retired.append({**case, "source": source, "classification": reviews[source]})
            continue
        lane = route(case["path"])
        if lane is None:
            unrouted.append(case)
        else:
            routed[lane].append(case)

    # The emitted filter terms are start-anchored ('^prefix') and read from a file: `--filter`
    # is a substring match, so a bare directory name is not a safe term -- `dom/` also matches
    # `html/editing/dnd/dom/...` and `cors/` matches a media track's own cors directory.
    terms, collisions = lane_terms(routed)

    args.output.mkdir(parents=True, exist_ok=True)
    summary: list[str] = []
    summary.append("# HTML5 lane split\n")
    summary.append(f"Report: `{report_path.relative_to(ROOT).as_posix()}` (completed: {completed}; "
                   f"identity: `{identity.get('sourceRevision', 'unknown')[:12]}` "
                   f"nativeBuild `{identity.get('nativeBuildSha256', 'unknown')[:12]}`)\n")
    summary.append(f"Cases: {len(tests)}; routed {len(tests) - len(unrouted) - len(retired)}; "
                   f"retired by the reviewed manifest {len(retired)}; unrouted {len(unrouted)}\n")
    if retired:
        counts = collections.Counter(c["classification"] for c in retired)
        summary.append("Retired since the report was produced (not work): "
                       + ", ".join(f"{k} {v}" for k, v in counts.most_common()) + " -> `retired.txt`\n")
        (args.output / "retired.txt").write_text(
            "".join(f"{c['classification']}\t{c['path']}\t{c['source']}\n" for c in retired), encoding="utf-8")
    if unresolved:
        summary.append(f"Unresolved to a reviewed source ({len(unresolved)}): they stay in the queue; "
                       "check the expansion rule if a lane disputes one.\n")
    summary.append("| Lane | Mission | Cases | Non-pass | Harness-blocked | Pass (banked regression list) |")
    summary.append("| --- | --- | ---: | ---: | ---: | ---: |")

    for lane, cases in routed.items():
        non_pass = [c for c in cases if c["outcome"] != "pass"]
        passes = [c for c in cases if c["outcome"] == "pass"]
        blocked = [c for c in cases if c["outcome"] in HARNESS_BLOCKED]
        summary.append(f"| {lane} | {LANES[lane]} | {len(cases)} | {len(non_pass)} | {len(blocked)} | {len(passes)} |")

        (args.output / f"{lane}.terms").write_text("".join(t + "\n" for t in terms[lane]), encoding="utf-8")
        (args.output / f"{lane}.txt").write_text(
            "".join(c["path"] + "\n" for c in non_pass), encoding="utf-8")
        (args.output / f"{lane}-pass.txt").write_text(
            "".join(c["path"] + "\n" for c in passes), encoding="utf-8")
        with (args.output / f"{lane}.tsv").open("w", encoding="utf-8", newline="") as handle:
            writer = csv.writer(handle, delimiter="\t")
            writer.writerow(["path", "outcome", "detail"])
            for case in non_pass:
                writer.writerow([case["path"], case["outcome"], (case.get("detail") or "")[:400]])

    # Canary: a stratified sample of passing cases -- every lane contributes, deterministic order.
    # PINNED_CANARY is always added. A sampled gate cannot cover a family whose whole surface is
    # one file: the encoding label table changed `x-user-defined` and the only case that notices
    # is Document-characterSet-normalization-2.html, which a 1-in-5 sample missed entirely.
    canary: list[str] = []
    per_lane = max(1, args.canary // len(LANES))
    for lane, cases in routed.items():
        passes = sorted(c["path"] for c in cases if c["outcome"] == "pass")
        if not passes:
            continue
        step = max(1, len(passes) // per_lane)
        canary.extend(passes[::step][:per_lane])
    canary.extend(PINNED_CANARY)
    (args.output / "canary.txt").write_text("".join(p + "\n" for p in sorted(set(canary))), encoding="utf-8")
    summary.append(f"\nCanary: {len(canary)} banked passing paths across {len(LANES)} lanes -> `canary.txt`\n")

    triage_file = write_triage(args.output, routed)
    summary.append(triage_file)

    ledger = profile_ledger(args.profile)
    summary.append("\n## Requirements by lane\n")
    summary.append("`implementationAreas` decides the lane; a family naming more than one lane is joint work "
                   "and its status flip needs a co-sign from each lane it names.\n")
    summary.append("| Lane | Applicable requirements | implemented | untested | without mapped tests |")
    summary.append("| --- | ---: | ---: | ---: | ---: |")
    for lane in list(LANES) + ["joint"]:
        rows = ledger[lane]
        implemented = sum(1 for r in rows if r["status"] == "implemented")
        untested = sum(1 for r in rows if r["status"] == "untested")
        unmapped = sum(1 for r in rows if not r["maps_tests"])
        summary.append(f"| {lane} | {len(rows)} | {implemented} | {untested} | {unmapped} |")

    lane_areas = {lane: {p for p, l in AREA_LANES.items() if l == lane} for lane in LANES}
    for lane in LANES:
        rows = sorted(ledger[lane], key=lambda r: r["id"])
        mine = [r for r in sorted(ledger["joint"], key=lambda r: r["id"])
                if any(a.strip().replace("\\", "/").startswith(tuple(lane_areas[lane]))
                       for a in r["areas"].split(","))]
        body = [f"# Lane {lane} -- {LANES[lane]}\n",
                f"Queue: `artifacts/lanes/html5/{lane}.txt`  |  filter: `artifacts/lanes/html5/{lane}.terms`  |  "
                f"regression list: `artifacts/lanes/html5/{lane}-pass.txt`\n",
                "Requirements this lane owns outright (its files only):\n",
                "| Requirement | Status | Mapped test | Implementation areas |",
                "| --- | --- | --- | --- |"]
        body += [f"| {r['id']} | {r['status']} | {'yes' if r['maps_tests'] else 'NO'} | {r['areas']} |" for r in rows]
        body.append("")
        body.append(f"Joint families this lane shares ({len(mine)}) -- co-sign before flipping its share:\n")
        body += [f"- {r['id']} ({r['status']}, {'mapped' if r['maps_tests'] else 'NO test'})" for r in mine]
        body.append("")
        (args.output / f"{lane}-blockers.md").write_text("\n".join(body), encoding="utf-8")

    summary.append("\n## Joint families (co-signed flips)\n")
    summary.append("| Requirement | Status | Mapped test | Areas |")
    summary.append("| --- | --- | --- | --- |")
    for r in sorted(ledger["joint"], key=lambda r: r["id"]):
        summary.append(f"| {r['id']} | {r['status']} | {'yes' if r['maps_tests'] else 'NO'} | {r['areas']} |")
    summary.append("")

    if unrouted:
        summary.append(f"\n## Unrouted ({len(unrouted)}) -- a routing decision nobody has made\n")
        for case in unrouted[:80]:
            summary.append(f"- `{case['path']}` ({case['outcome']})")
        if len(unrouted) > 80:
            summary.append(f"- ... {len(unrouted) - 80} more")
    if collisions:
        summary.append(f"\n## Filter terms that are not safe ({len(collisions)})\n")
        summary.append("Real routing findings: an emitted term would select another lane's case, or a case "
                       "no term selects. Split the directory or add the route before using `--filter`.\n")
        summary += [f"- {c}" for c in collisions[:40]]

    (args.output / "summary.md").write_text("\n".join(summary) + "\n", encoding="utf-8")

    print(f"wrote {args.output.relative_to(ROOT).as_posix()}/ from {report_path.name}")
    for lane, cases in routed.items():
        print(f"  {lane}: {len(cases):5d} cases, {sum(1 for c in cases if c['outcome'] != 'pass'):5d} non-pass, "
              f"{sum(1 for c in cases if c['outcome'] in HARNESS_BLOCKED):4d} harness-blocked")
    print(f"  unrouted: {len(unrouted)}")
    if collisions:
        print(f"  FILTER COLLISIONS: {len(collisions)} (see summary.md)")
    if unrouted and not args.allow_unrouted:
        print("  refusing: add the route, or pass --allow-unrouted", file=sys.stderr)
        return 1
    if collisions:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
