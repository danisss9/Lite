"""Generate compact gzipped int32-LE WHATWG Encoding Standard index tables for Lite/Encoding/Tables/.

Reads the pinned vendored WPT index files:
  - big5_index.js      -> Lite/Encoding/Tables/big5.bin.gz
  - euckr_index.js     -> Lite/Encoding/Tables/euckr.bin.gz
  - jis0208_index.js   -> Lite/Encoding/Tables/jis0208.bin.gz
  - jis0212_index.js   -> Lite/Encoding/Tables/jis0212.bin.gz

Each .bin.gz decompresses to a flat little-endian int32 array where index i holds the
Unicode code point for pointer i, or 0 when unmapped (null in the WHATWG index).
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
    print(f"Total compressed size: {total_gz} bytes")


if __name__ == "__main__":
    main()
