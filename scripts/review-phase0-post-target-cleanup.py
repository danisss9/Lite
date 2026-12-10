"""Phase 0 (2026-12-10): reclassify post-2014 leakage entries in Wpt/html5-applicability.json.

Every rule cites the 2014 HTML 5.0 Recommendation (REC-html5-20141028) or its pinned
2014 dependency snapshot, matching the M1/M3 applicability protocol. Also prunes any
reclassified paths from Wpt/html5-baseline-passes.txt so the no-regression gate stays
aligned with the included set.
"""

from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-applicability.json"
BASELINE_PATH = ROOT / "Lite.Conformance" / "Wpt" / "html5-baseline-passes.txt"

RULES: list[tuple[str, str]] = [
    (
        "dom/observable/",
        "Post-target (2026-12-10 Phase 0 audit): WICG Observable API (tentative, 2024+) is absent from the pinned 2014 DOM4 draft (WD-dom-20140710) and REC-html5-20141028.",
    ),
    (
        "fetch/local-network-access/",
        "Post-target (2026-12-10 Phase 0 audit): WICG Local Network Access / Private Network Access (tentative, 2021+) is absent from REC-html5-20141028 SS2.6.",
    ),
    (
        "fetch/metadata/",
        "Post-target (2026-12-10 Phase 0 audit): Fetch Metadata Request Headers (Sec-Fetch-*, 2019+) are absent from REC-html5-20141028 SS2.6.",
    ),
    (
        "fetch/cross-origin-resource-policy/",
        "Post-target (2026-12-10 Phase 0 audit): Cross-Origin-Resource-Policy (CORP, 2018+) is absent from REC-html5-20141028 SS2.6.",
    ),
    (
        "cookies/samesite",
        "Post-target (2026-12-10 Phase 0 audit): SameSite cookie attribute (RFC 6265bis, 2016+) is absent from RFC 6265 referenced by REC-html5-20141028 SS3.1.2.",
    ),
    (
        "cookies/partitioned-cookies/",
        "Post-target (2026-12-10 Phase 0 audit): CHIPS Partitioned cookies (2022+) are absent from RFC 6265 referenced by REC-html5-20141028 SS3.1.2.",
    ),
    (
        "cookies/origin-bound-cookies/",
        "Post-target (2026-12-10 Phase 0 audit): Port/scheme origin-bound cookies (2023+) are absent from RFC 6265 referenced by REC-html5-20141028 SS3.1.2.",
    ),
    (
        "cookies/third-party-cookies/",
        "Post-target (2026-12-10 Phase 0 audit): Third-party cookie blocking heuristics (tentative, 2023+) are absent from RFC 6265 referenced by REC-html5-20141028 SS3.1.2.",
    ),
    (
        "cors/client-hint-",
        "Post-target (2026-12-10 Phase 0 audit): HTTP Client Hints (RFC 8942, 2021+) are absent from REC-html5-20141028 SS2.6.",
    ),
    (
        "html/rendering/the-details-element/",
        "Post-target (2026-12-10 Phase 0 audit): <details>/<summary> were removed from W3C HTML 5.0 (REC-html5-20141028); details rendering is outside the pinned 2014 target.",
    ),
]


def main() -> None:
    raw = APP_PATH.read_text(encoding="utf-8-sig")
    data = json.loads(raw)
    reclassified: set[str] = set()
    counts: dict[str, int] = {}

    for entry in data["tests"]:
        if entry.get("classification") not in ("included", "mixed"):
            continue
        path = entry["path"]
        for prefix, reason in RULES:
            if path.startswith(prefix):
                entry["classification"] = "post-target"
                entry["reason"] = reason
                reclassified.add(path)
                counts[prefix] = counts.get(prefix, 0) + 1
                break

    APP_PATH.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    # Keep html5-baseline-passes.txt aligned with the included set.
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

    print(f"Reclassified {len(reclassified)} entries to post-target:")
    for pref, cnt in sorted(counts.items()):
        print(f"  {pref:42s}: {cnt}")
    print(f"Pruned {removed_bp} reclassified paths from html5-baseline-passes.txt (now {sum(1 for l in kept if l.strip() and not l.strip().startswith('#'))}).")


if __name__ == "__main__":
    main()
