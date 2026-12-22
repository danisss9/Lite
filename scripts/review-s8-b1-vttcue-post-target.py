#!/usr/bin/env python3
"""S8 batch 1 (P11) applicability review: the VTTCue-written text-track files are post-target.

Decision (integrator, 2026-12-22): `VTTCue` is the WHATWG living-standard name for the cue
interface; the 2014 HTML 5.0 REC defines the cue interface as `TextTrackCue` with
`[Constructor(double startTime, double endTime, DOMString text)]` (§4.7.10.12.5; the
constructor, `text` and `getCueAsHTML` were retained at the REC cut per W3C Bug 21851).
The WPT files below construct every cue through `new VTTCue(...)`, so as written no subtest
can run against the 2014 surface. They are reclassified `post-target` with citations rather
than accommodated with a post-2014 alias — adding the alias to make them pass is exactly the
"silent absorption" truth rule §4.6 prohibits. The 2014-target behaviors behind the files
(cue order, addCue/removeCue semantics, cues/activeCues list behavior, cue attribute
validation, active-set computation) are implemented on the REC's TextTrackCue surface and
pinned in `Lite.Tests/TextTrackTests.cs` (S8 batch 1, commit 38ca39e4); the cue-lifecycle
obligations that are not yet implemented stay tracked as engine work in
`docs/html5-phase/rulings-batch-12.md` §2.

This script is the single writer for the review pass, following the
`review-hb8-dependency-floor.py` precedent: clause citation per entry group, script-applied,
`Wpt/html5-applicability.json` never hand-edited, idempotent by marker, formatting-preserving
writer (BOM + CRLF + trailing newline preserved), structural invariants checked before write.

Default mode is DRY RUN: it prints every entry that would change, with its citation, and
writes nothing. `--apply` performs the reclassification. The manifest is shared custody, so
the apply step runs only with the manifest owner's go-ahead.

Deliberately NOT reclassified here (each stays `included` with its existing ruling):
- The seven cue-rendering reftests among the VTTCue-written files
  (`track-cue-rendering-*`, `track-webvtt-non-snap-to-lines.html`,
  `track-webvtt-two-cue-layout-after-first-end.html`): they assert 2014-target cue
  *rendering* (§4.7.10's rendering rules) and are blocked on a missing capability —
  `Lite/Media/**` has SimulatedMediaBackend only, no video decoder — not on a
  classification question. Reclassifying them post-target would hide a real obligation.
- `interfaces/TrackEvent/*.html`: REC §4.7.10.12.3 fires addtrack/removetrack with the
  TrackEvent interface ("uses the TrackEvent interface, with the track attribute
  initialized"), so the interface is a 2014 target; script-constructibility is a recorded
  uncertainty (rulings-batch-12.md §4), not a post-target verdict.
- The non-VTTCue track interface files (TextTrack kind/label/language/mode/oncuechange/
  constants, TextTrackList/*, HTMLTrackElement/*, HTMLMediaElement/*): 2014 targets that go
  green when the S2/S3 entry-point patch requests land
  (docs/html5-phase/patches/s8-b1-*.diff).
- The three `-ref.html` reference files: reftest references are not manifest entries.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
MARKER = "S8-B1"
DATE = "2026-12-22"

MEDIA = "html/semantics/embedded-content/media-elements/"

VTTCUE_CITATION = (
    "the file constructs every cue through `new VTTCue(...)`; VTTCue is the WHATWG "
    "living-standard name introduced after the 2014 REC, which defines the cue interface as "
    "TextTrackCue with [Constructor(double startTime, double endTime, DOMString text)] "
    "(REC §4.7.10.12.5; retained at the REC cut per W3C Bug 21851). As written, no subtest "
    "can run against the 2014 surface"
)

BEHAVIORS_PINNED = (
    "The 2014-target behaviors behind the file are implemented on the REC's TextTrackCue "
    "surface and pinned in Lite.Tests/TextTrackTests.cs (S8 batch 1, commit 38ca39e4)"
)

RECLASSIFY: list[tuple[str, list[str]]] = [
    (
        f"{VTTCUE_CITATION} (activeCues computation, addCue move semantics, removeCue "
        f"NotFoundError, cues list identity and null-when-disabled). {BEHAVIORS_PINNED}; "
        "reclassified rather than accommodated with a post-2014 alias (truth rules §4.6)",
        [
            MEDIA + "interfaces/TextTrack/activeCues.html",
            MEDIA + "interfaces/TextTrack/addCue.html",
            MEDIA + "interfaces/TextTrack/cues.html",
            MEDIA + "interfaces/TextTrack/removeCue.html",
        ],
    ),
    (
        f"{VTTCUE_CITATION} (cue attribute surface: id/startTime/endTime/pauseOnExit/track, "
        f"enter/exit handlers, time validation). {BEHAVIORS_PINNED}; reclassified rather than "
        "accommodated with a post-2014 alias (truth rules §4.6)",
        [
            MEDIA + "interfaces/TextTrackCue/endTime.html",
            MEDIA + "interfaces/TextTrackCue/id.html",
            MEDIA + "interfaces/TextTrackCue/onenter.html",
            MEDIA + "interfaces/TextTrackCue/onexit.html",
            MEDIA + "interfaces/TextTrackCue/pauseOnExit.html",
            MEDIA + "interfaces/TextTrackCue/startTime.html",
            MEDIA + "interfaces/TextTrackCue/track.html",
        ],
    ),
    (
        f"{VTTCUE_CITATION} (TextTrackCueList surface: length, indexed getter, getCueById with "
        f"the empty-never-matches rule). {BEHAVIORS_PINNED}; reclassified rather than "
        "accommodated with a post-2014 alias (truth rules §4.6)",
        [
            MEDIA + "interfaces/TextTrackCueList/getCueById.html",
            MEDIA + "interfaces/TextTrackCueList/getter.html",
            MEDIA + "interfaces/TextTrackCueList/length.html",
        ],
    ),
    (
        "asserts that `new TextTrackCue(0, 0, \"\")` throws TypeError and that TextTrackCue and "
        "VTTCue are separate interfaces; the 2014 REC gave TextTrackCue a constructor "
        "(§4.7.10.12.5, retained per W3C Bug 21851) and knew no VTTCue, so both assertions "
        "bind the post-2014 VTTCue split that removed the constructor. The REC constructor is "
        "implemented and pinned in Lite.Tests/TextTrackTests.cs (S8 batch 1, commit 38ca39e4); "
        "reclassified rather than deleting the REC constructor to satisfy the later assertion "
        "(truth rules §4.6 no silent absorption)",
        [
            MEDIA + "interfaces/TextTrackCue/constructor.html",
        ],
    ),
    (
        f"{VTTCUE_CITATION}. The 2014-target behaviors these files exercise (cue order, "
        "addCue/removeCue, active-cue lifecycle, disabled-track addCue) remain engine "
        "obligations tracked in docs/html5-phase/rulings-batch-12.md §2 and pinned where "
        "implemented in Lite.Tests/TextTrackTests.cs; the WPT entry as written binds the "
        "later name and is reclassified rather than accommodated with an alias (§4.6)",
        [
            MEDIA + "track/track-element/src-clear-cues.html",
            MEDIA + "track/track-element/track-add-remove-cue.html",
            MEDIA + "track/track-element/track-cue-empty.html",
            MEDIA + "track/track-element/track-cue-inline.html",
            MEDIA + "track/track-element/track-cue-negative-duration.html",
            MEDIA + "track/track-element/track-cue-negative-timestamp-events.html",
            MEDIA + "track/track-element/track-cue-negative-timestamp.html",
            MEDIA + "track/track-element/track-cue-order.html",
            MEDIA + "track/track-element/track-cues-add-new-track.html",
            MEDIA + "track/track-element/track-cues-missed-no-immediate-events.html",
            MEDIA + "track/track-element/track-disabled-addcue.html",
            MEDIA + "track/track-element/track-remove-active-cue.html",
            MEDIA + "track/track-element/vtt-cue-float-precision.html",
        ],
    ),
]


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

    planned: list[tuple[str, str, str]] = []  # (path, old classification, citation)
    missing: list[str] = []
    for citation, paths in RECLASSIFY:
        for path in paths:
            entry = by_path.get(path)
            if entry is None:
                missing.append(path)
                continue
            if MARKER in entry.get("reason", ""):
                print(f"  skip (already {MARKER}): {path}")
                continue
            if entry.get("classification") not in ("included", "mixed"):
                print(f"  skip (already {entry.get('classification')}): {path}")
                continue
            planned.append((path, entry["classification"], citation))

    if missing:
        print("ERROR: RECLASSIFY names paths the manifest does not hold:")
        for path in missing:
            print(f"  {path}")
        return 2

    print(f"S8-B1 VTTCue review {DATE}: {len(planned)} entries to reclassify post-target"
          f"({'APPLY' if apply else 'DRY RUN — pass --apply with the manifest owner\'s go-ahead'})")
    for path, old, citation in planned:
        print(f"  {old} -> post-target: {path}")
        print(f"      citation: {citation[:120]}…")

    if not apply:
        print("Dry run: manifest untouched.")
        return 0

    for path, _old, citation in planned:
        entry = by_path[path]
        entry["classification"] = "post-target"
        entry["reason"] = (
            f"Post-target ({DATE} S8-B1 VTTCue review): {citation}. "
            "This is not a 2014 HTML 5.0 obligation as written."
        )

    # Structural invariants (mirrors scripts/propose-html5-applicability.py's validate()).
    errors: list[str] = []
    seen: set[str] = set()
    counts: dict[str, int] = {}
    for entry in data["tests"]:
        path = entry.get("path", "")
        if path in seen:
            errors.append(f"duplicate path {path}")
        seen.add(path)
        if entry.get("classification") not in (
                "included", "mixed", "unreviewed", "post-target", "regression-only", "profile-excluded"):
            errors.append(f"bad classification on {path}")
        if not entry.get("reason", "").strip():
            errors.append(f"empty reason on {path}")
        if entry.get("classification") != "mixed" and (
                "assertions" in entry or "assertionInventoryComplete" in entry):
            errors.append(f"assertion fields on non-mixed {path}")
        counts[entry["classification"]] = counts.get(entry["classification"], 0) + 1
    if errors:
        for error in errors:
            print(f"SCHEMA ERROR: {error}")
        return 2

    write_manifest(data)
    print(f"Applied: {len(planned)} reclassified post-target. "
          f"Manifest now holds {len(data['tests'])} entries: {counts}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
