"""Phase 1B triage: group 'empty' and 'timeout' outcomes from the post-K1/H1/H2 rebank shards."""

from __future__ import annotations

import collections
import glob
import json
import re
from pathlib import Path

SHARDS = sorted(glob.glob(r"C:\Repos\Lite-html5-rebank\Lite.Conformance\artifacts\html5-results-*.json"))


def normalize_detail(detail: str) -> str:
    d = (detail or "").strip()
    d = re.sub(r"\d+\s*ms", "<ms>", d)
    d = re.sub(r"http://127\.0\.0\.1:\d+/", "http://host/", d)
    return d[:160]


def main() -> None:
    empty_by_detail: dict[str, list[str]] = collections.defaultdict(list)
    timeout_by_cluster: dict[str, list[str]] = collections.defaultdict(list)
    empty_by_cluster: dict[str, list[str]] = collections.defaultdict(list)

    seen: dict[str, dict] = {}
    for fp in SHARDS:
        data = json.loads(Path(fp).read_text(encoding="utf-8-sig"))
        for r in data.get("tests", data.get("results", [])):
            p = r.get("path") or r.get("name")
            if p:
                seen[p] = r

    for p, r in seen.items():
        st = r.get("status") or r.get("outcome")
        detail = normalize_detail(r.get("detail") or r.get("message") or "")
        parts = p.split("/")
        cl = "/".join(parts[:2]) if len(parts) >= 2 else parts[0]
        if st == "empty":
            empty_by_detail[detail].append(p)
            empty_by_cluster[cl].append(p)
        elif st == "timeout":
            timeout_by_cluster[cl].append(p)

    print(f"Total unique paths scanned: {len(seen)}")
    print(f"\n=== EMPTY ({sum(len(v) for v in empty_by_cluster.values())}) by detail (top 25) ===")
    for detail, paths in sorted(empty_by_detail.items(), key=lambda kv: -len(kv[1]))[:25]:
        print(f"  {len(paths):4d}  {detail!r}")
        for sample in paths[:3]:
            print(f"        - {sample}")

    print(f"\n=== EMPTY by cluster ===")
    for cl, paths in sorted(empty_by_cluster.items(), key=lambda kv: -len(kv[1]))[:15]:
        print(f"  {len(paths):4d}  {cl}  (e.g. {paths[0]})")

    print(f"\n=== TIMEOUT ({sum(len(v) for v in timeout_by_cluster.values())}) by cluster ===")
    for cl, paths in sorted(timeout_by_cluster.items(), key=lambda kv: -len(kv[1]))[:15]:
        print(f"  {len(paths):4d}  {cl}  (e.g. {paths[0]})")


if __name__ == "__main__":
    main()
