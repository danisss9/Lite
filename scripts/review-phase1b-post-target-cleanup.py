"""Phase 1B (2026-12-10): reclassify post-2014 ES module script and Service Worker leaks surfaced by empty/timeout triage."""

from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
BASELINE_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-baseline-passes.txt"

RULES: list[tuple[str, str]] = [
    (
        "html/semantics/scripting-1/the-script-element/css-module/",
        "Post-target (2026-12-10 Phase 1B triage): CSS module scripts (import assertions/attributes, 2021+) are absent from W3C HTML 5.0 (REC-html5-20141028 SS4.11.1).",
    ),
    (
        "html/semantics/scripting-1/the-script-element/json-module/",
        "Post-target (2026-12-10 Phase 1B triage): JSON module scripts (import assertions/attributes, 2021+) are absent from W3C HTML 5.0 (REC-html5-20141028 SS4.11.1).",
    ),
    (
        "html/semantics/scripting-1/the-script-element/text-module/",
        "Post-target (2026-12-10 Phase 1B triage): Text module scripts are absent from W3C HTML 5.0 (REC-html5-20141028 SS4.11.1).",
    ),
    (
        "html/semantics/scripting-1/the-script-element/module/",
        "Post-target (2026-12-10 Phase 1B triage): <script type='module'> and ES module scripts were added after W3C HTML 5.0 (REC-html5-20141028 SS4.11.1; explicitly out of scope per docs/html5-conformance.md).",
    ),
    (
        "fetch/api/policies/referrer-no-referrer-service-worker.https.html",
        "Post-target (2026-12-10 Phase 1B triage): Service Workers are absent from W3C HTML 5.0 (REC-html5-20141028) and outside the published worker-excluded profile.",
    ),
    (
        "fetch/api/policies/referrer-origin-service-worker.https.html",
        "Post-target (2026-12-10 Phase 1B triage): Service Workers are absent from W3C HTML 5.0 (REC-html5-20141028) and outside the published worker-excluded profile.",
    ),
    (
        "fetch/api/policies/referrer-origin-when-cross-origin-service-worker.https.html",
        "Post-target (2026-12-10 Phase 1B triage): Service Workers are absent from W3C HTML 5.0 (REC-html5-20141028) and outside the published worker-excluded profile.",
    ),
    (
        "fetch/api/policies/referrer-unsafe-url-service-worker.https.html",
        "Post-target (2026-12-10 Phase 1B triage): Service Workers are absent from W3C HTML 5.0 (REC-html5-20141028) and outside the published worker-excluded profile.",
    ),
]


def main() -> None:
    data = json.loads(APP_PATH.read_text(encoding="utf-8-sig"))
    counts: dict[str, int] = {}
    total = 0
    for entry in data["tests"]:
        if entry.get("classification") not in ("included", "mixed"):
            continue
        path = entry["path"]
        for prefix, reason in RULES:
            if path.startswith(prefix):
                entry["classification"] = "post-target"
                entry["reason"] = reason
                counts[prefix] = counts.get(prefix, 0) + 1
                total += 1
                break

    APP_PATH.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    bp_lines = BASELINE_PATH.read_text(encoding="utf-8-sig").splitlines()
    kept = []
    removed_bp = 0
    for line in bp_lines:
        stripped = line.strip()
        if stripped and not stripped.startswith("#") and any(stripped.startswith(p) for p, _ in RULES):
            removed_bp += 1
            continue
        kept.append(line)
    BASELINE_PATH.write_text("\n".join(kept) + "\n", encoding="utf-8")

    print(f"Reclassified {total} entries to post-target:")
    for pref, cnt in sorted(counts.items()):
        print(f"  {pref}: {cnt}")
    print(f"Pruned {removed_bp} paths from html5-baseline-passes.txt (now {sum(1 for l in kept if l.strip() and not l.strip().startswith('#'))}).")


if __name__ == "__main__":
    main()
