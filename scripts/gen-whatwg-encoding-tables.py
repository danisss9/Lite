"""Generate compact gzipped int32-LE WHATWG Encoding Standard index tables for Lite/Encoding/Tables/.

Reads the pinned vendored WPT index files:
  - big5_index.js      -> Lite/Encoding/Tables/big5.bin.gz
  - euckr_index.js     -> Lite/Encoding/Tables/euckr.bin.gz
  - jis0208_index.js   -> Lite/Encoding/Tables/jis0208.bin.gz
  - jis0212_index.js   -> Lite/Encoding/Tables/jis0212.bin.gz
and the committed spec index copies (encoding.spec.whatwg.org, identifiers in the file
headers; the WPT corpus does not vendor the schinese indexes):
  - src/index-gb18030.txt         -> Lite/Encoding/Tables/gb18030.bin.gz
  - src/index-gb18030-ranges.txt  -> Lite/Encoding/Tables/gb18030ranges.bin.gz

Each .bin.gz decompresses to a flat little-endian int32 array where index i holds the
Unicode code point for pointer i, or 0 when unmapped (null in the WHATWG index).
The ranges table decompresses to flat (pointer, code point) int32 pairs in file order.
"""

from __future__ import annotations

import gzip
import json
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WPT = ROOT / "Lite.Conformance" / "vendor" / "wpt" / "encoding"
OUT_DIR = ROOT / "Lite" / "Encoding" / "Tables"

SOURCES: dict[str, Path] = {
    "big5": WPT / "legacy-mb-tchinese" / "big5" / "big5_index.js",
    "euckr": WPT / "legacy-mb-korean" / "euc-kr" / "euckr_index.js",
    "jis0208": WPT / "legacy-mb-japanese" / "euc-jp" / "jis0208_index.js",
    "jis0212": WPT / "legacy-mb-japanese" / "euc-jp" / "jis0212_index.js",
}


def parse_js_array(path: Path) -> list[int]:
    text = path.read_text(encoding="utf-8-sig")
    start = text.index("[")
    end = text.rindex("]") + 1
    arr = json.loads(text[start:end])
    return [0 if v is None else int(v) for v in arr]


def parse_spec_index(path: Path) -> list[int]:
    """Parse an encoding.spec.whatwg.org index .txt ('pointer\\t0xCP' lines, '#' comments)
    into a dense pointer -> code point list (0 for unmapped/null)."""
    values: dict[int, int] = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        parts = line.split("\t")
        pointer = int(parts[0])
        cp = parts[1].strip() if len(parts) > 1 else ""
        values[pointer] = 0 if cp in ("", "null") else int(cp, 16)
    if not values:
        raise SystemExit(f"no entries parsed from {path}")
    top = max(values)
    return [values.get(p, 0) for p in range(top + 1)]


def parse_spec_ranges(path: Path) -> list[int]:
    """Parse index-gb18030-ranges.txt into flat (pointer, code point) int32 pairs."""
    pairs: list[int] = []
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        parts = line.split("\t")
        pairs.append(int(parts[0]))
        pairs.append(int(parts[1], 16))
    if not pairs:
        raise SystemExit(f"no ranges parsed from {path}")
    return pairs


def emit(name: str, values: list[int]) -> None:
    raw = struct.pack(f"<{len(values)}i", *values)
    out_path = OUT_DIR / f"{name}.bin.gz"
    with gzip.GzipFile(out_path, mode="wb", mtime=0) as gz:
        gz.write(raw)
    sz = out_path.stat().st_size
    mapped = sum(1 for v in values if v != 0)
    print(f"  {name:16s}: {len(values):6d} entries ({mapped:6d} mapped) -> {sz:6d} bytes ({out_path.name})")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    # Sanity-check that all three copies of jis0208_index.js in WPT agree.
    jis_euc = parse_js_array(SOURCES["jis0208"])
    jis_sjis = parse_js_array(WPT / "legacy-mb-japanese" / "shift_jis" / "jis0208_index.js")
    jis_iso = parse_js_array(WPT / "legacy-mb-japanese" / "iso-2022-jp" / "jis0208_index.js")
    if not (jis_euc == jis_sjis == jis_iso):
        raise SystemExit("Mismatch between vendored jis0208_index.js copies!")

    total_gz = 0
    for name, src in SOURCES.items():
        values = parse_js_array(src)
        raw = struct.pack(f"<{len(values)}i", *values)
        out_path = OUT_DIR / f"{name}.bin.gz"
        with gzip.GzipFile(out_path, mode="wb", mtime=0) as gz:
            gz.write(raw)
        sz = out_path.stat().st_size
        total_gz += sz
        mapped = sum(1 for v in values if v != 0)
        print(f"  {name:8s}: {len(values):6d} entries ({mapped:6d} mapped) -> {sz:6d} bytes ({out_path.name})")

    # S8 batch 3: the schinese indexes (committed spec copies; WPT does not vendor them).
    src_dir = OUT_DIR / "src"
    emit("gb18030", parse_spec_index(src_dir / "index-gb18030.txt"))
    emit("gb18030ranges", parse_spec_ranges(src_dir / "index-gb18030-ranges.txt"))
    print(f"Total compressed size: {total_gz} bytes")


if __name__ == "__main__":
    main()
