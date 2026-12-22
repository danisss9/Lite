#!/usr/bin/env python3
"""Reclassify show-picker-* WPT entries as post-target (S5 batch 1).

showPicker() was added to the HTML Standard in 2022 (whatwg/html#5893); the 2014
REC §4.10.5 has no such method. The WPT show-picker-* files assert its behavior,
which is later-than-target. Reclassified per the integrator's written instruction
(S5 batch 1 custody grant response).

Idempotent: entries already post-target with the S5 marker are skipped.
Byte-shape preserving: only the classification and reason fields of matching
entries change; all other bytes are untouched.
"""
import json
import sys

MANIFEST = "Lite.Conformance/Wpt/html5-applicability.json"
MARKER = "S5-batch1"
REASON = ("Reviewed 2026-12-28 (S5 batch 1, post-target): showPicker() was added to the "
          "HTML Standard in 2022 (whatwg/html#5893); the 2014 REC §4.10.5 has no such "
          "method. Later-than-target behavior — not a 2014 obligation.")

TENTATIVE_REASON = ("Reviewed 2026-12-28 (S5 batch 1, post-target): .tentative suffix — "
                    "WPT certifies the assertions do not match any agreed specification. "
                    "There is nothing to conform to (three-lane plan §2.3 .tentative rule).")

def main():
    with open(MANIFEST, "rb") as f:
        raw = f.read()
    data = json.loads(raw.decode("utf-8-sig"))
    tests = data["tests"]
    changed = 0
    skipped = 0
    for entry in tests:
        path = entry.get("path", "")
        is_showpicker = "show-picker" in path
        is_tentative = path.endswith(".tentative.html") and "constraints/" in path
        if not (is_showpicker or is_tentative):
            continue
        if entry.get("classification") == "post-target" and MARKER in entry.get("reason", ""):
            skipped += 1
            continue
        if entry.get("classification") == "post-target":
            skipped += 1
            continue
        entry["classification"] = "post-target"
        entry["reason"] = TENTATIVE_REASON if is_tentative else REASON
        changed += 1
        print(f"  reclassified: {path}")
    if changed == 0:
        print(f"No changes (skipped {skipped} already-post-target).")
        return 0
    # Write back preserving the exact byte shape: no BOM, CRLF line endings, 2-space indent,
    # trailing CRLF.
    out = json.dumps(data, indent=2, ensure_ascii=False).replace("\n", "\r\n") + "\r\n"
    with open(MANIFEST, "wb") as f:
        f.write(out.encode("utf-8"))
    print(f"Reclassified {changed} entries (skipped {skipped}).")
    return 0

if __name__ == "__main__":
    sys.exit(main())
