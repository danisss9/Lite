import re
from pathlib import Path

src = Path('Lite/Encoding/Tables/src')

# 2014-09-15 index snapshot (committed)
idx = {}
for line in (src / 'index-gb18030.txt').read_text(encoding='utf-8-sig').splitlines():
    m = re.match(r'^\s*(\d+)\s+0x([0-9A-Fa-f]+)', line)
    if m:
        idx[int(m.group(1))] = int(m.group(2), 16)
print('index entries:', len(idx))

# 2014-09-15 ranges snapshot (committed)
ranges = []
for line in (src / 'index-gb18030-ranges.txt').read_text(encoding='utf-8-sig').splitlines():
    m = re.match(r'^\s*(\d+)\s+0x([0-9A-Fa-f]+)', line)
    if m:
        ranges.append((int(m.group(1)), int(m.group(2), 16)))
print('ranges entries:', len(ranges))

def first_pointer(cp):
    for p in sorted(idx):
        if idx[p] == cp:
            return p
    return None

def ranges_pointer(cp):
    # 2014 algorithm: last range whose code point <= cp; pointer = range ptr + (cp - range cp)
    best = None
    for ptr, rcpp in ranges:
        if rcpp <= cp:
            best = (ptr, rcpp)
        else:
            break
    if best is None:
        return None
    return best[0] + (cp - best[1])

def two_bytes(ptr):
    lead = ptr // 190 + 0x81
    trail = ptr % 190
    off = 0x40 if trail < 0x3F else 0x41
    return bytes([lead, trail + off])

def four_bytes(p):
    b1 = p // 12600 + 0x81
    b2 = (p % 12600) // 1260 + 0x30
    b3 = (p % 1260) // 10 + 0x81
    b4 = p % 10 + 0x30
    return bytes([b1, b2, b3, b4])

def encode_gb18030_2014(cp):
    # 2014 algorithm (no isGBK, no side table, no E5E5/E7C7 special cases)
    if cp < 0x80:
        return bytes([cp])
    p = first_pointer(cp)
    if p is not None:
        return two_bytes(p)
    rp = ranges_pointer(cp)
    if rp is None:
        return None  # error
    return four_bytes(rp)

for cp in (0x1E3F, 0xE7C7, 0xFE10, 0x9FB4):
    r = encode_gb18030_2014(cp)
    print(f'U+{cp:04X} ({cp}): 2014 gb18030 ->', r.hex().upper() if r else 'ERROR(NCR)',
          '| in index:', first_pointer(cp), '| ranges ptr:', ranges_pointer(cp))

# sanity: reproduce known 2014-target values
assert encode_gb18030_2014(0xE7C7).hex().upper() == 'A8BC'
assert encode_gb18030_2014(0x20AC).hex().upper() == 'A2E3'
assert encode_gb18030_2014(0x1F4A9).hex().upper() == '9439DA33'
print('sanity assertions pass')

# structural-question data: literal-2014 behavior of the current GBK-NCR vectors
# (2014 had no isGBK flag, so these would not error — they would take the ranges path)
for cp, label in ((0x00A5, 'WebKit 1'), (0x22EF, 'WebKit 2'), (0x301C, 'WebKit 3'),
                  (0x10FFFF, 'U+10FFFF'), (0xE5E5, 'PUA #3'), (0x20AC, 'Euro')):
    r = encode_gb18030_2014(cp)
    print(f'literal-2014 U+{cp:04X} ({label}):',
          r.hex().upper() if r else 'ERROR')
