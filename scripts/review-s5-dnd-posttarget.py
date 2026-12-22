#!/usr/bin/env python3
"""Reclassify post-target dnd tests in html5-applicability.json.

Rulings: docs/html5-phase/rulings-batch-s5-6.md §1.3
"""
import json
import sys

PATH = "Lite.Conformance/Wpt/html5-applicability.json"

POST_TARGET = {
    "html/editing/dnd/datastore/datatransfer-constructor-001.html":
        "post-target: new DataTransfer() constructor added 2017+ (whatwg/html PR #1086) — not in 2014 REC",
    "html/editing/dnd/datastore/datatransfer-types.html":
        "post-target: new DataTransfer() constructor (2017+) + FrozenArray types (post-2014 WebIDL)",
    "html/editing/dnd/datastore/datatransferitemlist-remove.html":
        "post-target: new DataTransfer() constructor (2017+, whatwg/html#2925)",
    "html/editing/dnd/crashtests/DataTransfer-getData-RefCell-already-borrowed.html":
        "post-target: new DataTransfer() constructor (2017+)",
    "html/editing/dnd/synthetic/001.html":
        "post-target: new DragEvent() constructor — not in 2014 REC",
    "html/editing/dnd/the-dropzone-attribute/dropzone_attribute.html":
        "post-target: dropzone attribute removed from spec before 2014 REC",
    "html/editing/dnd/events/dragenter-dragleave-related-target.html":
        "post-target: relatedTarget on drag events added post-2014",
    "html/editing/dnd/events/pointer-suppression.html":
        "post-target: Pointer Events spec (W3C REC 2019+) — not in 2014 REC",
    "html/editing/dnd/js-file-fallback-text-only.html":
        "post-target: requires DataTransfer/File constructors (post-2014)",
    "html/editing/dnd/js-file-image-drag.html":
        "post-target: requires DataTransfer/File constructors (post-2014)",
}

# Also reclassify all dropzone manual tests
import os
dnd_dir = "Lite.Conformance/vendor/wpt/html/editing/dnd/the-dropzone-attribute"
if os.path.exists(dnd_dir):
    for fname in os.listdir(dnd_dir):
        if fname.endswith(".html"):
            path = f"html/editing/dnd/the-dropzone-attribute/{fname}"
            POST_TARGET[path] = "post-target: dropzone attribute removed from spec before 2014 REC"

def main():
    with open(PATH, encoding="utf-8") as f:
        data = json.load(f)

    changed = 0
    for entry in data["tests"]:
        path = entry.get("path", "")
        if path in POST_TARGET:
            old = entry.get("classification", "?")
            if old != "post-target":
                entry["classification"] = "post-target"
                entry["reason"] = "Reclassified 2026-12-22 (S5 batch 6): " + POST_TARGET[path]
                print(f"  {path}: {old} -> post-target")
                changed += 1

    if changed == 0:
        print("No entries changed — already reclassified?")
        return 0

    with open(PATH, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=2, ensure_ascii=False)
        f.write("\n")

    print(f"\n{changed} entries reclassified.")
    return 0

if __name__ == "__main__":
    sys.exit(main())
