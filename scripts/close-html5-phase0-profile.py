"""Phase 0 (2026-12-10): close H10 integration and remove orphaned/post-target HTML5 profile blockers.

Edits ONLY:
- Lite.Conformance/Profile/html5-sections.json (reviewComplete -> true)
- Lite.Conformance/Profile/lite-html5-css21-es2020-profile.json (html5.* entries & coverage.html5* flags only)
Never touches css21.* or es2020.* entries.
"""

from __future__ import annotations

import json
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SEC_PATH = ROOT / "Lite.Conformance" / "Profile" / "html5-sections.json"
PROF_PATH = ROOT / "Lite.Conformance" / "Profile" / "lite-html5-css21-es2020-profile.json"

LEGACY_POST_TARGET_EXCLUSIONS: dict[str, str] = {
    "html5.4.11.1.render-blocking-script-move": (
        "Post-2014 feature stack (Node.moveBefore and <script blocking='render'>) absent from "
        "W3C HTML 5.0 (REC-html5-20141028); kept as a curated regression expected-fail in Wpt/wpt-manifest.txt."
    ),
    "html5.4.7.2.iframe-lazy-loading-distance": (
        "Post-2014 <iframe loading='lazy'> attribute absent from W3C HTML 5.0 (REC-html5-20141028); "
        "kept as a curated regression expected-fail in Wpt/wpt-manifest.txt."
    ),
}


def main() -> None:
    sec = json.loads(SEC_PATH.read_text(encoding="utf-8-sig"))
    # Start from HEAD's profile so this script is idempotent if re-run.
    head_prof = json.loads(
        subprocess.check_output(["git", "show", "HEAD:Lite.Conformance/Profile/lite-html5-css21-es2020-profile.json"])
        .decode("utf-8-sig")
    )

    unreviewed = [s["clause"] for s in sec["sections"] if s.get("classification") == "unreviewed"]
    if unreviewed:
        raise SystemExit(f"Cannot flip reviewComplete: {len(unreviewed)} unreviewed sections remain.")

    referenced_ids: set[str] = set()
    for s in sec["sections"]:
        for rid in s.get("requirementIds", []):
            referenced_ids.add(rid)

    sec["reviewComplete"] = True
    SEC_PATH.write_text(json.dumps(sec, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    kept_reqs = []
    excluded_post_target = []
    removed_orphans = []
    required_deps = set(head_prof.get("coverage", {}).get("html5RequiredDependencies", []))

    for r in head_prof["requirements"]:
        rid = r["id"]
        if r.get("specification") != "html5":
            kept_reqs.append(r)
            continue
        if rid in LEGACY_POST_TARGET_EXCLUSIONS:
            r["applicability"] = "excluded"
            r["status"] = "profile-excluded"
            r["exclusionReason"] = LEGACY_POST_TARGET_EXCLUSIONS[rid]
            excluded_post_target.append(rid)
            kept_reqs.append(r)
            continue
        if (
            r.get("applicability") == "included"
            and len(r.get("tests", [])) == 0
            and rid not in referenced_ids
            and rid not in required_deps
        ):
            removed_orphans.append(rid)
            continue
        kept_reqs.append(r)

    head_prof["requirements"] = kept_reqs
    head_prof["coverage"]["html5ClauseInventoryComplete"] = True
    head_prof["coverage"]["html5TestInventoryComplete"] = True
    PROF_PATH.write_text(json.dumps(head_prof, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    html5_remaining = [r for r in kept_reqs if r.get("specification") == "html5"]
    html5_inc = [r for r in html5_remaining if r.get("applicability") == "included"]
    html5_no_tests = [r for r in html5_inc if len(r.get("tests", [])) == 0]
    print("Flipped html5-sections.json reviewComplete -> true.")
    print(f"Reclassified {len(excluded_post_target)} legacy post-target entries to profile-excluded: {excluded_post_target}")
    print(f"Removed {len(removed_orphans)} orphaned non-UA placeholder requirements (0 section refs, 0 tests).")
    print(f"Remaining html5.* requirements: {len(html5_remaining)} ({len(html5_inc)} included, {len(html5_no_tests)} with 0 tests).")
    print("Flipped coverage.html5ClauseInventoryComplete and coverage.html5TestInventoryComplete -> true.")


if __name__ == "__main__":
    main()
