#!/usr/bin/env python3
"""Split a css21-full screen baseline into the Phase 6 lane work lists.

Reads ExecutionEvidence shard reports (css21-full-screen-*-of-N.json) or the aggregated
baseline CSV and writes, under Lite.Conformance/artifacts/lanes/:

  <lane>.txt      the lane's non-passing engine cases (fail/crash/timeout/empty), one path
                  per line -- directly usable as `--filter @<file>` for `--suite css21-full`
  <lane>.tsv      the same cases with suite, cluster, outcome and the runner's detail
  judges.txt/.tsv the unsupported and manual-pending cases (lane 6.M's route queue)
  <lane>-route.txt the lane's own unsupported and manual-pending cases: a lane change must
                  not turn any of them into a fail (batch 3 missed margin-collapse-164 going red)
  <lane>-pass.txt the lane's own passing cases, its pre-merge regression list
  canary.txt      a fixed, stratified sample of passing cases every lane re-runs for 0 losses
  summary.md      counts per lane and outcome

Cases are routed in three steps. Judge-misread cases (JUDGE_NAMES: the render is right and
the check misreads it, per the 6.M hand-ins) go to lane J. Everything else is matched by
test-name stem first (both suites share stems through the WPT twins), then by WPT css/CSS2
directory, onto the batch-1/2 routing areas (A..L), and MERGED folds those areas into the
batch-3 lanes. This is a routing aid for the work queue, not a conformance claim.
"""

from __future__ import annotations

import argparse
import csv
import glob
import hashlib
import json
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ARTIFACTS = ROOT / "Lite.Conformance" / "artifacts"

# Batch-3 lanes (22 November): lanes whose files collided in batches 1-2 are merged.
LANES = {
    "T": "text: inline, line box and fonts",
    "F": "flow: block, margins, floats and clear",
    "P": "positioning and viewport",
    "Tb": "tables",
    "G": "generated content and lists",
    "Bd": "bidi",
    "V": "visual: borders, outline and backgrounds",
    "S": "selectors, cascade and syntax",
    "J": "judges and evidence (no engine)",
}

# The batch-1/2 routing areas (the keys STEM_RULES and WPT_DIRS use) -> batch-3 lane.
MERGED = {
    "A": "T", "J": "T",          # inline + fonts
    "B": "F", "C": "F",          # floats + block flow
    "D": "P",
    "E": "Tb",
    "F": "G",                    # generated content
    "G": "Bd",                   # bidi
    "H": "V", "I": "V",          # backgrounds + borders
    "K": "S",
    "L": "J",                    # unmatched / inline-svg: an open scope call, held by J
}

# Failing cases whose render matches the sentence while the judge misreads it (6.M "Handed
# in"). Matched against the file name without its extension; they go to lane J, never to an
# engine lane.
JUDGE_NAMES = re.compile(r"^(?:"
    r"table-visual-layout-00[78]|border-spacing-003|border-spacing-applies-to-014|"
    r"text-align-bidi-00[234]|direction-unicode-bidi-02[678]|"
    r"list-style-type-001|list-style-type-017|list-style(?:-type)?-applies-to-00[56]|"
    r"list-style-position-02[02]|content-008|content-142|quotes-applies-to-00[56]|content-counters-003|"
    r"first-letter-punctuation-184|text-align-applies-to-0(?:07|12|13|15)|table-height-algorithm-03[12]|"
    r"border-(?:top|right|bottom|left)-style-00[78]|border-style-rendering-00[12]|"
    r"border-style-00[3478]|border-style-shorthand-00[234]|"
    r"border-01[678]|border-(?:left|right)-01[67]|border-(?:top|bottom)-017|"
    r"border-(?:top|right|bottom|left)-width-(?:092|047)|border-(?:top|bottom)-width-014|"
    r"border-(?:top|bottom|left|right)(?:-color|-style|-width)?-applies-to-010|"
    r"outline-style-applies-to-008|clipping-017|c5525-fltmult-000|c5518-brdr-t-001|c5520-brdr-b-001|"
    # batch 4 hand-ins: V's background audit, S's and Tb's judge readings, V's computed-value ruling
    r"background-0(?:13|23|28|46|49|67|72|79|84)|background-root-10[123]|"
    r"pseudo-007|character-representation-001|at-charset-034|"
    r"collapsing-table-borders-0(?:08|10)|column-horizontal-alignment-00[35]|"
    r"border-width-01[12]|outline-width-096"
    r")$")

# Single-case reroutes across lanes. Checked before JUDGE_NAMES, so a case a judge lane
# found to be a real engine bug leaves J here.
CASE_LANES = {
    "computed-float-position-absolute": "S",   # getComputedStyle().float: CSSOM, not float layout
    # batch 4: renders checked by eye, the judges read them right (J-judges.md)
    "border-left-width-applies-to-010": "G",   # empty list-item paints no marker (12.5.1)
    "border-spacing-083": "Tb", "border-spacing-084": "Tb", "border-spacing-095": "Tb",
    "border-spacing-applies-to-015": "Tb",
    # batch 4: V's audit of its list (V-visual.md)
    "background-position-applies-to-001a": "Tb", "background-position-applies-to-002a": "Tb",
    "outline-applies-to-016": "Tb", "outline-applies-to-017": "Tb",
    "border-001": "T", "border-003": "T",       # Ahem word-spacing reference wrap
    "border-width-010": "S",                    # negative border shorthand
    # batch 6: cases on F's list that other lanes' notes already hold (F-flow.md "Bounced back")
    **{n: "T" for n in (                        # inline padding/margins, line box, fonts
        "blocks-018", "blocks-019", "c42-ibx-ht-000", "c42-ibx-pad-000", "c5505-imrgn-000",
        "c5506-padn-t-000", "margin-collapse-020", "margin-collapse-021", "margin-right-114",
        "block-in-inline-align-last-001", "character-representation-001")},
    **{n: "P" for n in (                        # offsets, display:none fixed, root float, hit testing
        "display-none-002", "box-offsets-abs-pos-001", "box-offsets-rel-pos-001", "float-root",
        "margin-collapse-clear-001", "margin-collapse-clear-002", "margin-collapse-clear-003",
        "margin-collapse-clear-007", "margin-collapse-clear-008", "margin-collapse-clear-009",
        "block-in-inline-relpos-002", "margin-percentage-inherit-001",
        "hit-test-floats-003", "hit-test-floats-005", "block-in-inline-client-rects-001",
        "block-in-inline-hittest-002", "block-in-inline-hittest-float-002",
        "block-in-inline-hittest-margin", "block-in-inline-hittest-relpos-zindex")},
    **{n: "Tb" for n in (                       # table applicability and anonymous wrappers
        "clear-applies-to-015", "float-applies-to-005", "float-applies-to-006",
        "float-applies-to-015", "floats-wrap-bfc-006", "margin-collapse-134", "blocks-025",
        "margin-right-applies-to-015", "max-width-applies-to-007", "max-width-applies-to-014",
        "max-width-applies-to-015", "min-width-applies-to-007", "min-width-applies-to-015")},
    "padding-left-applies-to-010": "G",         # the outside marker (G-generated.md)
    **{n: "S" for n in (                        # parse-time em inherit, nested blocks, @import order
        "blocks-001", "margin-em-inherit-001", "padding-em-inherit-001", "at-charset-034")},
    **{n: "J" for n in (                        # judge readings and reference proposals (J-judges.md)
        "margin-collapse-clear-000", "margin-collapse-clear-004", "margin-collapse-clear-006",
        "margin-collapse-clear-010", "margin-collapse-145", "margin-collapse-146",
        "margin-collapse-147", "margin-collapse-148", "padding-top-applies-to-008",
        "padding-bottom-applies-to-008", "padding-top-applies-to-010",
        "margin-bottom-applies-to-012", "margin-bottom-applies-to-013",
        "margin-bottom-applies-to-014", "margin-bottom-applies-to-015",
        "table-anonymous-objects-211", "basic-css-table-001", "table-sizing-with-adjacent-floats",
        "text-align-bidi-008", "text-align-bidi-009", "text-align-bidi-010",
        "floats-wrap-bfc-with-margin-006.tentative", "floats-wrap-bfc-with-margin-007.tentative")},
}

# First match wins. Patterns run against the file-name stem (lower-cased, extension and
# trailing case number removed).
STEM_RULES: list[tuple[str, str]] = [
    ("G", r"bidi|direction|unicode-bidi|rtl"),
    ("E", r"^(table|border-collapse|border-conflict|border-spacing|caption|col-|column|colgroup|"
          r"empty-cells|fixed-table|row-|rows?$|tbody|thead|tfoot|separated-border|collapsed-border|"
          r"anonymous-table|infer|cell|c5525-fltwidth|c5526-fltclr|inline-table|collapsing-(table-)?border|"
          r"basic-css-table)"),
    ("F", r"^(content-[a-z]*count|content|before-after|after-|before-|quotes|counter|list-style|lists?$|"
          r"marker|generated|first-letter|c541|c542|c543|c544-list|c566|c567)"),
    ("A", r"^(first-line|c5502-imrgn|c5504-imrgn|c5506-ipadn|c5507-ipadn|c5508-ipadn|c5509-ipadn|"
          r"c5510-ipadn|c548|leadin|linebox|line-height|vertical-align|c544-valgn|text-|c56[1-4]|"
          r"white-space|letter-spacing|word-spacing|baseline|strut|inline-formatting|inlines?$|"
          r"inline-non-replaced|inline-box|inline-block-baseline|inline-block-valign|hyphen|"
          r"word-break|float-nowrap|c547-indent|c545-txttrans)"),
    ("H", r"^(background|c5[23][0-9]-bg|bg-)"),
    ("J", r"^(font|c527|ahem|c55-fnt|small-caps)"),
    ("K", r"^(selector|specificity|attribute-|attribute$|cascade|at-import|at-rule|at-charset|import|"
          r"syntax|escapes?|ident|uri|character-encoding|default-attribute|lang|pseudo|link-|"
          r"universal|child-|sibling|descendant|first-child|class-|id-|html-attribute|grouping|"
          r"bad-selector|comments?|case-|keywords?|parsing|invalid|inherit|important|"
          r"user-stylesheet|media|css21-errata|color|units|numbers|integers|c1[0-9]|c2[0-9]-|"
          r"c3[0-9]|sgml|xml-|eof|declaration|rule-|ruleset|block-in-ruleset|malformed|unknown-|"
          r"string|counter-style-name|core-syntax|tokenizer|matching-brackets|quoted-keywords|html-precedence|"
          r"dynamic-sibling|dom-hover|character-representation|c6[0-9]-|c7[0-9]-)"),
    ("B", r"^(floats?|floating|clear|margin-collapse-clear|block-formatting|bfc|c5525|c5526|"
          r"c414-flt|c4[0-9][0-9]-flt)"),
    ("D", r"^(abspos|absolute|fixed|position|containing-block|top-|top$|bottom|left-|left$|right-|"
          r"right$|z-index|zindex|stack|relpos|static-position|viewport|root-|overflow|scroll|"
          r"c43-rpl|visibility|dynamic-top-change)"),
    ("I", r"^(border|outline|clip|c5[0-9]{2}-brdr|c5[0-9]{2}-bor|c5[0-9]{2}-otl)"),
    ("C", r"replaced|^(margin|padding|width|height|min-|max-|blocks?$|block-|box|display|"
          r"normal-flow|auto-|content-height|c55|c5[0-9]{2}-mrgn|c5[0-9]{2}-padn|c5[0-9]{2}-wdth|"
          r"c5[0-9]{2}-hght|anonymous-box|run-in|c4[0-9])"),
]

WPT_DIRS = {
    "floats": "B", "floats-clear": "B",
    "normal-flow": "C", "margin-padding-clear": "C", "box": "C", "box-display": "C",
    "positioning": "D", "abspos": "D", "visudet": "D", "visuren": "D", "zindex": "D",
    "stacking-context": "D", "zorder": "D", "visufx": "I",
    "tables": "E",
    "generated-content": "F", "lists": "F", "generate": "F",
    "backgrounds": "H",
    "borders": "I",
    "fonts": "J",
    "selectors": "K", "cascade": "K", "cascade-import": "K", "syntax": "K", "css21-errata": "K",
    "linebox": "A", "text": "A",
    "bidi-text": "G", "i18n": "G",
}

ENGINE_OUTCOMES = {"fail", "crash", "timeout", "empty"}
ROUTE_OUTCOMES = {"unsupported", "manualpending"}


def stem(path: str) -> str:
    name = path.rsplit("/", 1)[-1].lower()
    name = re.sub(r"\.(htm|html|xht|xhtml|xml|svg)$", "", name)
    return re.sub(r"[-_ ]?\d+[a-z]?$", "", name) or name


def area_of(path: str) -> str:
    s = stem(path)
    for area, pattern in STEM_RULES:
        if re.search(pattern, s):
            return area
    parts = path.split("/")
    if len(parts) >= 4 and parts[0] == "css" and parts[1] == "CSS2":
        return WPT_DIRS.get(parts[2], "L")
    return "L"


def lane_of(path: str) -> str:
    name = re.sub(r"\.(htm|html|xht|xhtml|xml|svg)$", "", path.rsplit("/", 1)[-1].lower())
    if name in CASE_LANES:
        return CASE_LANES[name]
    if JUDGE_NAMES.match(name):
        return "J"
    return MERGED[area_of(path)]


def cluster_of(suite: str, path: str) -> str:
    if suite == "css21-wpt":
        parts = path.split("/")
        return "/".join(parts[:3]) if len(parts) >= 4 else path
    return stem(path)


def read_cases(sources: list[str]) -> list[dict]:
    cases = []
    for src in sources:
        if src.endswith(".csv"):
            with open(src, encoding="utf-8", newline="") as fh:
                for row in csv.DictReader(fh):
                    cases.append({"suite": row["suite"], "path": row["path"],
                                  "outcome": row["outcome"], "detail": row.get("detail", "")})
        else:
            report = json.loads(Path(src).read_text(encoding="utf-8"))
            if not report.get("completed"):
                sys.exit(f"{src}: shard report is not completed; refusing to split")
            for t in report["tests"]:
                cases.append({"suite": t.get("suite", ""), "path": t["path"],
                              "outcome": t.get("outcome", "?"), "detail": t.get("detail") or ""})
    return cases


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("sources", nargs="*",
                        help="shard JSON reports or a baseline CSV (default: the newest complete shard set)")
    parser.add_argument("--out", default=str(ARTIFACTS / "lanes"))
    parser.add_argument("--canary-per-lane", type=int, default=107)
    args = parser.parse_args()

    sources = args.sources or sorted(glob.glob(str(ARTIFACTS / "css21-full-screen-*-of-*.json")))
    if not sources:
        sys.exit("no shard reports or CSV given")
    cases = read_cases(sources)
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)

    engine: dict[str, list[dict]] = defaultdict(list)
    routes: list[dict] = []
    passing: dict[str, list[str]] = defaultdict(list)
    route_by_lane: dict[str, list[str]] = defaultdict(list)
    counts: dict[str, Counter] = defaultdict(Counter)
    for case in cases:
        lane = lane_of(case["path"])
        counts[lane][(case["suite"], case["outcome"])] += 1
        if case["outcome"] in ENGINE_OUTCOMES:
            engine[lane].append(case)
        elif case["outcome"] in ROUTE_OUTCOMES:
            routes.append(case)
            route_by_lane[lane].append(case["path"])
        elif case["outcome"] == "pass":
            passing[lane].append(case["path"])

    def write(name: str, rows: list[dict]) -> None:
        rows = sorted(rows, key=lambda c: (c["suite"], c["path"]))
        (out / f"{name}.txt").write_text("".join(c["path"] + "\n" for c in rows), encoding="utf-8")
        with open(out / f"{name}.tsv", "w", encoding="utf-8", newline="") as fh:
            w = csv.writer(fh, delimiter="\t")
            w.writerow(["suite", "cluster", "path", "outcome", "detail"])
            for c in rows:
                w.writerow([c["suite"], cluster_of(c["suite"], c["path"]), c["path"], c["outcome"],
                            " ".join(c["detail"].split())[:300]])

    for lane in LANES:
        write(lane, engine.get(lane, []))
        # The lane's own passing cases: the pre-merge regression check a change must hold
        # (the canary alone is a sample and missed whole families in batch 1).
        (out / f"{lane}-pass.txt").write_text(
            "".join(p + "\n" for p in sorted(passing.get(lane, []))), encoding="utf-8")
        (out / f"{lane}-route.txt").write_text(
            "".join(p + "\n" for p in sorted(route_by_lane.get(lane, []))), encoding="utf-8")
    write("judges", routes)

    # Canary: a deterministic stratified sample of passing cases (hash order, so the sample is
    # stable across runs while the pass set is), plus the official curated-sensitive families.
    canary = []
    for lane in LANES:
        ranked = sorted(passing.get(lane, []), key=lambda p: hashlib.sha1(p.encode()).hexdigest())
        canary.extend(ranked[:args.canary_per_lane])
    (out / "canary.txt").write_text("".join(p + "\n" for p in sorted(canary)), encoding="utf-8")

    lines = ["# Phase 6 lane lists", "", f"Sources: {len(sources)} report(s), {len(cases)} cases.", "",
             "| lane | scope | official fail | WPT fail | official route | WPT route |", "|---|---|---|---|---|---|"]
    for lane, scope in LANES.items():
        c = counts[lane]
        of = sum(c[("css21-official", o)] for o in ENGINE_OUTCOMES)
        wf = sum(c[("css21-wpt", o)] for o in ENGINE_OUTCOMES)
        orr = sum(c[("css21-official", o)] for o in ROUTE_OUTCOMES)
        wr = sum(c[("css21-wpt", o)] for o in ROUTE_OUTCOMES)
        lines.append(f"| {lane} | {scope} | {of} | {wf} | {orr} | {wr} |")
    lines += ["", f"Routes queue (unsupported + manual-pending, out of batch-3 scope): {len(routes)} cases. Canary: {len(canary)} passing cases."]
    (out / "summary.md").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    return 0


if __name__ == "__main__":
    sys.exit(main())
