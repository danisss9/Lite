#!/usr/bin/env python3
"""S8 batch 3 era review: the GB18030-2022-revision subtests of the two schinese encoder
pages are post-target; the pages become `mixed` with a per-subtest assertion inventory.

Decision (integrator, 2026-12-22): the 2014 HTML 5.0 REC pins its encoding dependency (REC
§8.2.2 — document decoding, legacy encodings, form encoding) to the 2014-era snapshot of the
Encoding Standard, which references GB18030-2005, not the GB18030-2022 revision. The
subtests below assert index mappings that exist only in the 2022 revision, so they are
reclassified post-target with citations rather than absorbed (truth rules §4.6).

Evidence base (all verified before writing this script, recorded in
docs/html5-phase/rulings-batch-14.md §6):
- The 2014-era snapshot is whatwg/encoding commit 5e841c9349d6 (2014-09-15, the last commit
  before the 2014-10-28 REC touching the indexes); its index-gb18030.txt carries identifier
  7cc86532… dated 2014-09-15.
- The 2022 revision changed exactly 19 index pointers (10 mapping U+E78D…U+E796 →
  U+FE10…U+FE19, 1 mapping U+E7C7 → U+1E3F, 8 mapping U+E81E…U+E864 → U+9FB4…U+9FBB);
  index-gb18030-ranges.txt is byte-identical in data across the eras.
- The 207-iteration ranges loop was verified era-invariant: zero overlap between the range
  start code points and the 19 changed mappings, so no ranges-loop subtest is reclassified.
- The engine implements the 2014-09-15 snapshot (tables rebuilt from it; the current spec's
  asymmetric PUA side table and U+E7C7 ranges special case removed as dead under it) and pins
  every vector — including the 2014-target behavior of the reclassified subtests — in
  Lite.Tests/WhatwgEncoderTests.cs (S8 batch 3).

This script is the single writer for the review pass, following the
review-s8-b1-vttcue-post-target.py precedent: clause citation per entry, script-applied,
`Wpt/html5-applicability.json` never hand-edited, idempotent by marker, formatting-preserving
writer (BOM + CRLF + trailing newline preserved), structural invariants checked before write.
Subtest granularity uses the manifest's `mixed` instrument (assertionInventoryComplete +
assertions[]), following the dom/events/Event-defaultPrevented.html precedent.

Default mode is DRY RUN: it prints every entry and subtest that would change, with its
citation, and writes nothing. `--apply` performs the reclassification. The manifest is shared
custody, so the apply step runs only with the manifest owner's go-ahead.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
WPT = ROOT / "Lite.Conformance" / "vendor" / "wpt" / "encoding" / "legacy-mb-schinese"
MARKER = "S8-B3-ERA"
DATE = "2026-12-22"

CITATION = (
    "GB18030-2022 index revision postdates the 2014 REC's encoding dependency snapshot, "
    "which pins GB18030-2005 (REC §8.2.2; whatwg/encoding commit 5e841c9, 2014-09-15; the "
    "2022 revision changed exactly 19 index pointers — docs/html5-phase/rulings-batch-14.md §6)"
)

POST_TARGET_DESCS = {f"GB18030-2022 {i}" for i in range(1, 19)}
GB18030_EXTRA_POST_TARGET = {"Ranges pointer special case"}

INCLUDED_REASON = (
    "2014-target vector (Encoding Standard snapshot 2014-09-15, the REC §8.2.2 dependency "
    "pin); implemented and pinned in Lite.Tests/WhatwgEncoderTests.cs (S8 batch 3)"
)
INCLUDED_ERA_INVARIANT_REASON = (
    INCLUDED_REASON + "; era-invariant — the 2005 and 2022 indexes give the same bytes for "
    "this code point (verified in rulings-batch-14.md §6)"
)
RANGES_LOOP_REASON = (
    INCLUDED_REASON + "; ranges-loop assertion verified era-invariant (ranges tables "
    "byte-identical across eras, zero overlap between range starts and the 19 changed "
    "mappings — rulings-batch-14.md §6)"
)

POST_TARGET_REASON = (
    CITATION + ". The 2014-target behavior of this code point is implemented on the "
    "2014-09-15 index snapshot and pinned in Lite.Tests/WhatwgEncoderTests.cs (S8 batch 3); "
    "reclassified rather than absorbed (truth rules §4.6)"
)

PAGES = [
    ("encoding/legacy-mb-schinese/gbk/gbk-encoder.html", WPT / "gbk" / "gbk-encoder.html", "gbk encoder: ", set()),
    ("encoding/legacy-mb-schinese/gb18030/gb18030-encoder.html", WPT / "gb18030" / "gb18030-encoder.html",
     "gb18030 encoder: ", GB18030_EXTRA_POST_TARGET),
]


def parse_descs(path: Path) -> list[str]:
    """The encode() desc arguments in file order."""
    text = path.read_text(encoding="utf-8-sig")
    return re.findall(r'encode\(\s*"(?:[^"\\]|\\.)*"\s*,\s*"(?:[^"\\]|\\.)*"\s*,\s*"([^"]*)"\s*\);', text)


def parse_range_count(path: Path) -> int:
    """The number of [pointer, "\\uXXXX"] entries in the vendored ranges.js.

    One entry uses the ES6 five-digit form "\\u{10000}"; both forms count (the
    page iterates `for (const range of ranges)`, so the subtest count is
    ranges.length = 207)."""
    text = path.read_text(encoding="utf-8-sig")
    return len(re.findall(r'\[\s*\d+\s*,\s*"\\u(?:\{[0-9A-Fa-f]+\}|[0-9A-Fa-f]{4})"\s*\]', text))


def build_assertions(prefix: str, descs: list[str], extra_post_target: set[str],
                     range_count: int) -> list[dict]:
    assertions: list[dict] = []
    for desc in descs:
        name = prefix + desc
        if desc in POST_TARGET_DESCS or desc in extra_post_target:
            assertions.append({"name": name, "classification": "post-target", "reason": POST_TARGET_REASON})
        elif re.fullmatch(r"GB18030-2022 (19|2\d|3[0-6])", desc):
            assertions.append({"name": name, "classification": "included",
                               "reason": INCLUDED_ERA_INVARIANT_REASON})
        else:
            assertions.append({"name": name, "classification": "included", "reason": INCLUDED_REASON})
    for i in range(range_count):
        assertions.append({"name": f"{prefix}range {i}", "classification": "included",
                           "reason": RANGES_LOOP_REASON})
    return assertions


def write_manifest(data: dict) -> None:
    """Rewrite the manifest in the byte shape the repo already carries (BOM + CRLF kept)."""
    original = APP_PATH.read_bytes()
    had_bom = original.startswith(b"\xef\xbb\xbf")
    crlf = b"\r\n" in original
    trailing_newline = original.endswith(b"\n")
    body = json.dumps(data, indent=2, ensure_ascii=False)
    if trailing_newline:
        body += "\n"
    if crlf:
        body = body.replace("\n", "\r\n")
    payload = body.encode("utf-8")
    if had_bom:
        payload = b"\xef\xbb\xbf" + payload
    APP_PATH.write_bytes(payload)


def main() -> int:
    apply = "--apply" in sys.argv
    if not APP_PATH.exists():
        print(f"Missing manifest {APP_PATH}")
        return 2
    data = json.loads(APP_PATH.read_text(encoding="utf-8-sig"))
    by_path = {entry["path"]: entry for entry in data["tests"]}

    planned: list[tuple[str, dict]] = []  # (path, new entry fields)
    for manifest_path, wpt_file, prefix, extra_post_target in PAGES:
        entry = by_path.get(manifest_path)
        if entry is None:
            print(f"ERROR: manifest does not hold {manifest_path}")
            return 2
        if MARKER in entry.get("reason", ""):
            print(f"  skip (already {MARKER}): {manifest_path}")
            continue
        if entry.get("classification") not in ("included", "mixed"):
            print(f"  skip (already {entry.get('classification')}): {manifest_path}")
            continue
        descs = parse_descs(wpt_file)
        range_count = parse_range_count(wpt_file.parent / "resources" / "ranges.js") if "gb18030" in manifest_path else 0
        assertions = build_assertions(prefix, descs, extra_post_target, range_count)
        post = [a["name"] for a in assertions if a["classification"] == "post-target"]
        era_note = (
            f" Era split ({DATE} {MARKER}, integrator ruling): {len(post)} subtests are post-target — "
            f"{CITATION}. Post-target subtests: {'; '.join(post)}. All other subtests (including the "
            f"{range_count}-iteration ranges loop, verified era-invariant) remain included 2014-target "
            f"obligations; the 2014-target behaviors are implemented on the 2014-09-15 index snapshot "
            f"and pinned in Lite.Tests/WhatwgEncoderTests.cs (S8 batch 3)."
        )
        planned.append((manifest_path, {
            "classification": "mixed",
            "reason": entry.get("reason", "") + era_note,
            "assertionInventoryComplete": True,
            "assertions": assertions,
        }))
        print(f"  {manifest_path}: {len(assertions)} subtests inventoried, {len(post)} post-target")
        for name in post:
            print(f"      post-target: {name}")

    if not planned:
        print("Nothing to do.")
        return 0

    mode = "APPLY" if apply else "DRY RUN — pass --apply with the manifest owner's go-ahead"
    print(f"S8-B3 era review {DATE}: {len(planned)} entries to mark mixed ({mode})")
    if not apply:
        print("Dry run: manifest untouched.")
        return 0

    for path, fields in planned:
        by_path[path].update(fields)

    # Structural invariants (mirrors scripts/propose-html5-applicability.py's validate(), extended
    # for the mixed assertion inventory).
    errors: list[str] = []
    seen: set[str] = set()
    counts: dict[str, int] = {}
    allowed = ("included", "mixed", "unreviewed", "post-target", "regression-only", "profile-excluded")
    for entry in data["tests"]:
        path = entry.get("path", "")
        if path in seen:
            errors.append(f"duplicate path {path}")
        seen.add(path)
        classification = entry.get("classification")
        if classification not in allowed:
            errors.append(f"bad classification on {path}")
        if not entry.get("reason", "").strip():
            errors.append(f"empty reason on {path}")
        has_assertions = "assertions" in entry or "assertionInventoryComplete" in entry
        if classification != "mixed" and has_assertions:
            errors.append(f"assertion fields on non-mixed {path}")
        if classification == "mixed":
            assertions = entry.get("assertions")
            if not isinstance(assertions, list) or not assertions:
                errors.append(f"mixed entry without assertions on {path}")
            else:
                for a in assertions:
                    if a.get("classification") not in ("included", "post-target"):
                        errors.append(f"bad assertion classification on {path}: {a.get('name')}")
                    if not a.get("name") or not a.get("reason", "").strip():
                        errors.append(f"incomplete assertion on {path}: {a.get('name')}")
        counts[classification] = counts.get(classification, 0) + 1
    if errors:
        for error in errors:
            print(f"SCHEMA ERROR: {error}")
        return 2

    write_manifest(data)
    print(f"Applied: {len(planned)} entries marked mixed with subtest inventories. "
          f"Manifest now holds {len(data['tests'])} entries: {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
