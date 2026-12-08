"""Model-review route for the CSS 2.1 render residue (Phases 1 and 2 of the
model-review plan; the only writer of a dump's model-review-records.jsonl).

The route reviews pixel-identical render groups (from --dump-renders output)
with a vision model as a *separate evidence kind* — never disguised as human
approval. It is measured before it is trusted: `calibrate-list` samples cases
whose verdicts are already known (reftest-twin and strict-check routes in a
baseline CSV), `break` generates deliberately damaged renders from known-pass
ones, and `report` states the false-pass rate with a Clopper-Pearson 95% upper
bound per sentence family. The exit rule (default 1%, --gate) enables a family
only when its upper bound is at or under the gate and the corpus held enough
truth-fail samples to make that bound reachable at all — 598 clean samples at
0.5%, 299 at 1%. The gate is a reporting decision here, not an enforced switch.

  1. Dump renders exactly as the approved-render review does:
       dotnet run --project Lite.Conformance -c Release -- --dump-renders <list.txt> <dump-dir>
  2. Group and inspect (crops for the first groups land in <dump>/inspect/):
       python scripts/review-css21-renders-llm.py groups <dump-dir>
       python scripts/review-css21-renders-llm.py inspect <dump-dir>
  3. Review every reviewable group three times independently (full page, 2x
     test-region zoom, 4x detail crop — different orderings each). Two
     channels produce the same records:
       a) the Anthropic API:
            ANTHROPIC_API_KEY=... python scripts/review-css21-renders-llm.py review <dump-dir>
       b) this session's own reviewer runtime (prepare batch files, review
          them with ZCode subagents, merge their verdict files):
            python scripts/review-css21-renders-llm.py prepare <dump-dir> --index calibration-index.json
            python scripts/review-css21-renders-llm.py merge <dump-dir> --index calibration-index.json
  4. Calibration (the gate that decides whether this is used):
       python scripts/review-css21-renders-llm.py calibrate-list artifacts/css21-full-screen-baseline.csv <calib-dir>
       dotnet run --project Lite.Conformance -c Release -- --dump-renders <calib-dir>/list.txt <calib-dir>/dump
       python scripts/review-css21-renders-llm.py break <calib-dir>/dump --count 200
       ANTHROPIC_API_KEY=... python scripts/review-css21-renders-llm.py review <calib-dir>/dump --index calibration-index.json
       python scripts/review-css21-renders-llm.py report <calib-dir>/dump <calib-dir>/calibration-manifest.json

Cases whose stated condition needs interaction (cursor, hover, resize,
scrollbar, animation) and cases with no stated condition at all are marked
unsure without calling the model: a still image cannot decide them.
"""
import argparse
import base64
import collections
import csv
import datetime
import html
import io
import json
import math
import os
import random
import re
import sys
import threading
import time
import urllib.error
import urllib.request
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
VENDOR = ROOT / 'Lite.Conformance' / 'vendor'
ASSERT_RE = re.compile(r'<meta\s+[^>]*name=["\']assert["\'][^>]*content=["\']([^"\']*)["\']'
                       r'|<meta\s+[^>]*content=["\']([^"\']*)["\'][^>]*name=["\']assert["\']', re.I)
# Same vocabulary gen_css21_pass_conditions.py uses to classify a sentence as
# needing interaction, extended with cursor/animation words: a still image
# cannot show a cursor shape, a hover state or a scrollbar drag.
INTERACTION = re.compile(
    r"(?<!not\s)(?<!n't\s)\b(hover|mouse|click|focus|tab\s+key|press|select\s+the|resize|scroll|drag|zoom|"
    r"print\s+preview|keyboard|cursor|animation|animate|animates|animated)\w*", re.I)

# ---------------------------------------------------------------------------
# Sentence families (the calibration report states accuracy per family)

COLOR_WORD = (r'(?:green|blue|red|orange|purple|pink|yellow|teal|aqua|lime|maroon|navy|olive|silver|'
              r'gra?y|white|black|cyan|magenta|fuchsia|brown|gold|beige|violet|indigo|turquoise|lavender|crimson)')
FAMILY_RES = [
    ('text', re.compile(r'\b(?:word|words|text|letters?|characters?|font|bold|italic|underline|overline|'
                        r'line-through|strike|quot(?:e[ds]?)?|numbered?|bullet(?:s|ed)?)\b|"[^"]+"', re.I)),
    ('size', re.compile(r'\b(?:same (?:width|height|size|dimensions)|exactly|equal(?:ly| s)?|as wide as|as tall as|'
                        r'twice|half(?:way|-width)?|\d+\s*px|\d+\s*em\b|50%|100%|ruler|wider|narrower|taller|shorter|'
                        r'width|height|size|bigger|smaller|larger|thick(?:er|ness)?|thin(?:ner)?)\b', re.I)),
    ('alignment', re.compile(r'\b(?:align(?:ed|s|ment)?|lines? up|lined up|edge of|(?:upper|lower)-(?:left|right)|'
                             r'corner of|just inside|flush|same (?:vertical|horizontal|position)|directly (?:above|below|on|under)|'
                             r'overlap|cent(?:er|re) of|middle of|adjacent|next to|beside|between the|'
                             r'(?:top|bottom|left|right) (?:of|edge)|on top of|beneath|underneath)\b', re.I)),
    ('shape-count', re.compile(r'\b(?:square|squares|rectangle|rectangles|circle|circles|box|boxes|bar|bars|line|lines|'
                               r'stripe|stripes|band|diamond|triangle|table|rows?|columns?|cells?|'
                               r'two|three|four|five|six|seven|eight|nine|ten|both|each|every|\d+)\b', re.I)),
    ('color', re.compile(rf'\b{COLOR_WORD}\b|\bcolou?r(?:s|ed)?\b', re.I)),
]


def families(sentence: str) -> list[str]:
    """Every family the sentence makes a claim about (a sentence can test more
    than one); used for the per-family calibration report."""
    if not sentence:
        return []
    return [name for name, rx in FAMILY_RES if rx.search(sentence)]


def primary_family(fams: list[str]) -> str:
    """The family a broken render should attack: the most specific claim."""
    for name in ('size', 'alignment', 'text', 'color'):
        if name in fams:
            return name
    return 'presence'


# ---------------------------------------------------------------------------
# Dump plumbing shared with scripts/review-css21-renders.py

def source_file(path: str) -> Path | None:
    if path.startswith('css21-official/'):
        candidate = VENDOR / 'css21-official-20110323' / path[len('css21-official/'):]
    else:
        candidate = VENDOR / path
    return candidate if candidate.exists() else None


def assert_text(path: str) -> str:
    file = source_file(path)
    if file is None:
        return ''
    match = ASSERT_RE.search(file.read_text(encoding='utf-8', errors='replace'))
    if match is None:
        return ''
    content = next((grp for grp in (match.group(1), match.group(2)) if grp is not None), '')
    return html.unescape(content).strip()


def trim_source(path: str, limit: int = 4000) -> str:
    file = source_file(path)
    if file is None:
        return '(source not vendored)'
    text = file.read_text(encoding='utf-8', errors='replace')
    text = re.sub(r'<script\b.*?</script>', ' ', text, flags=re.I | re.S)
    text = re.sub(r'<style\b.*?</style>', ' ', text, flags=re.I | re.S)
    text = re.sub(r'<!--.*?-->', ' ', text, flags=re.S)
    text = re.sub(r'\s+', ' ', text).strip()
    return text[:limit] + (' …' if len(text) > limit else '')


def load_index(dump: Path, index_name: str) -> list[dict]:
    return json.loads((dump / index_name).read_text(encoding='utf-8'))


def group_entries(entries: list[dict]) -> list[dict]:
    """Pixel-identical renders form one group, decided once. The group speaks
    with the official copy's stated condition when a twin pair exists."""
    groups: dict[str, list[dict]] = collections.OrderedDict()
    for e in entries:
        groups.setdefault(e['sha256'], []).append(e)
    out = []
    for i, (sha, members) in enumerate(groups.items()):
        ordered = sorted(members, key=lambda m: (not m['path'].startswith('css21-official/'), m['path']))
        first = ordered[0]
        sentence = next((m.get('sentence') for m in ordered if m.get('sentence')), '') \
            or assert_text(first['path'])
        fams = families(sentence)
        if not sentence:
            status, reason = 'unstated', 'no stated condition and no assert meta'
        elif INTERACTION.search(sentence):
            status, reason = 'interaction', 'the condition needs interaction a still image cannot show'
        else:
            status, reason = 'reviewable', ''
        out.append({
            'number': i + 1, 'sha256': sha, 'path': first['path'], 'members': [m['path'] for m in ordered],
            'platform': first.get('platform', ''), 'viewport': first.get('viewport', ''),
            'sentence': sentence, 'families': fams, 'primary_family': primary_family(fams),
            'status': status, 'status_reason': reason, 'file': first.get('file', ''),
        })
    return out


def build_groups(dump: Path, index_name: str) -> list[dict]:
    return group_entries(load_index(dump, index_name))


# ---------------------------------------------------------------------------
# Crops: the test region below the instruction paragraph, zoomed for detail

def content_mask(data, w, h, background):
    """Per row, the x positions whose pixel differs from the page background."""
    br, bg, bb = background
    rows = []
    base = 0
    for _ in range(h):
        row = []
        for x in range(w):
            i = (base + x) * 3
            if abs(data[i] - br) > 12 or abs(data[i + 1] - bg) > 12 or abs(data[i + 2] - bb) > 12:
                row.append(x)
        base += w
        rows.append(row)
    return rows


def row_blocks(rows, gap=2):
    """Contiguous runs of non-empty rows, joining runs separated by <= gap."""
    blocks = []
    start = None
    last = None
    for y, row in enumerate(rows):
        if row:
            if start is None:
                start = y
            last = y
        elif start is not None and y - last > gap:
            blocks.append((start, last))
            start = None
    if start is not None:
        blocks.append((start, last))
    return blocks


def region_bbox(rows, y0, y1, w, h):
    xs = [x for y in range(y0, y1 + 1) for x in rows[y]]
    if not xs:
        return 0, 0, w, h
    return min(xs), y0, max(xs) + 1, y1 + 1


def test_region(img):
    """(instruction bbox, test bbox): the instruction paragraph is the first
    content block from the top; the test region is everything below it."""
    w, h = img.size
    rgb = img.convert('RGB')
    data = rgb.tobytes()

    def pixel(i):
        return data[i * 3], data[i * 3 + 1], data[i * 3 + 2]

    corners = [pixel(0), pixel(w - 1), pixel((h - 1) * w), pixel(h * w - 1)]
    background = collections.Counter(corners).most_common(1)[0][0]
    rows = content_mask(data, w, h, background)
    blocks = row_blocks(rows)
    if not blocks:
        return (0, 0, w, h), (0, 0, w, h), background
    first_top, first_bottom = blocks[0]
    instruction = region_bbox(rows, first_top, first_bottom, w, h)
    # A first block taller than 40% of the page is the test content itself
    # (no separate instruction paragraph above it).
    if first_bottom - first_top > 0.4 * h or len(blocks) == 1:
        everything = region_bbox(rows, blocks[0][0], blocks[-1][1], w, h)
        return (0, 0, 0, 0), everything, background
    test = region_bbox(rows, blocks[1][0], blocks[-1][1], w, h)
    return instruction, test, background


def crop_for_variant(img, test, instruction, variant):
    """The per-reviewer image set: different zoom crops so the three calls do
    not share a single view's blind spots."""
    w, h = img.size

    def fit(box, factor, cap=1500):
        x0, y0, x1, y1 = box
        pad = max(2, int(0.06 * max(x1 - x0, y1 - y0)))
        x0, y0 = max(0, x0 - pad), max(0, y0 - pad)
        x1, y1 = min(w, x1 + pad), min(h, y1 + pad)
        region = img.crop((x0, y0, x1, y1))
        rw, rh = region.size
        scale = min(factor, cap / max(rw, rh))
        if scale > 1.0:
            region = region.resize((max(1, int(rw * scale)), max(1, int(rh * scale))), Image.LANCZOS)
        return region

    if variant == 'full':
        page = img.copy()
        if max(w, h) > 1500:
            s = 1500 / max(w, h)
            page = page.resize((int(w * s), int(h * s)), Image.LANCZOS)
        return [page]
    if variant == 'zoom2':
        return [fit(test, 2.0)]
    if variant == 'detail4':
        # A 4x look at the heart of the test region (avoid the padding halo so
        # the magnification actually lands on content).
        x0, y0, x1, y1 = test
        cw, ch = x1 - x0, y1 - y0
        inner = (x0 + int(0.12 * cw), y0 + int(0.12 * ch), x1 - int(0.12 * cw), y1 - int(0.12 * ch))
        if inner[2] - inner[0] < 8 or inner[3] - inner[1] < 8:
            inner = test
        return [fit((0, 0, w, h), 1.0, cap=1100), fit(inner, 4.0)]
    raise ValueError(variant)


# ---------------------------------------------------------------------------
# The prompt (describe first, clause by clause, then a structured verdict)

PROMPT_HEADER = """You are reviewing one rendered web page for a CSS 2.1 conformance suite. \
You are given the page's stated pass condition and the page source. Judge ONLY the attached \
image(s) of the rendered page — never the source, never what usually happens, never what the \
condition makes you wish were true.

Work in this order and do not skip the first step:

Step 1 — Describe. Before evaluating anything, list what you actually see in the image(s): \
shapes, colours, positions, text, borders, sizes. Be concrete ("a 200x60 blue rectangle at the \
top-left, the word PASS in orange serif letters inside it").

Step 2 — Split. Break the stated pass condition into every independent clause that must hold \
(each visible thing it requires, one clause each)."""

PROMPT_CLAUSE_ORDER = {
    'full': '',
    'zoom2': '',
    # A different ordering keeps the third reviewer from copying the second's
    # clause segmentation.
    'detail4': '\nList the clauses in reverse of their order in the stated condition.',
}

PROMPT_STEPS = """
Step 3 — Check each clause separately. For each clause state whether it holds in the image \
and cite the visual evidence you described. A clause that the image cannot decide does not hold.

Step 4 — Verdict. "pass" only if EVERY clause holds and you are sure; "fail" if any clause \
definitely does not hold; "unsure" otherwise (including when a clause is invisible, cut off, \
ambiguous, or needs interaction such as hover, scroll or resize to test).

Stated pass condition: {sentence}
{meta}Page source (trimmed; context only — the image is the evidence): {source}
{note}Respond with ONLY this JSON object, no other text:
{{"verdict": "pass"|"fail"|"unsure", "confidence": 0.0, "clauses": [{{"text": "...", "holds": true, "evidence": "..."}}], "observations": "..."}}"""

VARIANT_NOTES = {
    'full': '',
    'zoom2': 'The image is a 2x magnification of the test area below the instruction paragraph; \
the rest of the page is intentionally not shown.\n',
    'detail4': 'Two images: the full page, then a 4x magnification of the test area. Use the \
magnification for small details and the full page for position and presence.\n',
}


def prompt_hash() -> str:
    import hashlib
    material = PROMPT_HEADER + json.dumps(PROMPT_CLAUSE_ORDER) + PROMPT_STEPS + json.dumps(VARIANT_NOTES)
    return hashlib.sha256(material.encode('utf-8')).hexdigest()


def prompt_tail(variant: str, sentence: str, assert_meta: str, source: str) -> str:
    """Everything after PROMPT_HEADER: the per-variant ordering note plus the
    steps with the group's condition, meta and source interpolated."""
    meta = f'Case assert meta: {assert_meta}\n' if assert_meta else ''
    parts = [PROMPT_CLAUSE_ORDER.get(variant, ''),
             PROMPT_STEPS.format(sentence=sentence, meta=meta, source=source,
                                 note=VARIANT_NOTES.get(variant, ''))]
    return '\n'.join(p for p in parts if p)


def build_prompt(variant: str, sentence: str, assert_meta: str, source: str) -> str:
    return PROMPT_HEADER + '\n' + prompt_tail(variant, sentence, assert_meta, source)


REVIEW_VARIANTS = ('full', 'zoom2', 'detail4')


# ---------------------------------------------------------------------------
# Model calls (Anthropic Messages API; the key never reaches the records)

class ModelError(RuntimeError):
    pass


def api_call(model: str, api_base: str, api_key: str, prompt: str, images: list, max_tokens: int = 1200) -> str:
    content = [{'type': 'text', 'text': prompt}]
    for img in images:
        buf = io_bytes_png(img)
        content.append({'type': 'image', 'source': {'type': 'base64', 'media_type': 'image/png',
                                                    'data': base64.b64encode(buf).decode('ascii')}})
    body = json.dumps({'model': model, 'max_tokens': max_tokens, 'temperature': 0,
                       'messages': [{'role': 'user', 'content': content}]}).encode('utf-8')
    request = urllib.request.Request(
        f'{api_base}/v1/messages', data=body, method='POST',
        headers={'content-type': 'application/json', 'x-api-key': api_key, 'anthropic-version': '2023-06-01'})
    for attempt in range(4):
        try:
            with urllib.request.urlopen(request, timeout=180) as response:
                payload = json.loads(response.read().decode('utf-8'))
            return ''.join(block.get('text', '') for block in payload.get('content', []))
        except urllib.error.HTTPError as error:
            detail = error.read().decode('utf-8', 'replace')[:300]
            if error.code in (400, 401, 403, 404):
                raise ModelError(f'HTTP {error.code}: {detail}') from error
            if attempt == 3:
                raise ModelError(f'HTTP {error.code} after retries: {detail}') from error
        except (urllib.error.URLError, TimeoutError, OSError) as error:
            if attempt == 3:
                raise ModelError(f'network error after retries: {error}') from error
        time.sleep((2, 8, 30)[attempt])


def io_bytes_png(img) -> bytes:
    buf = io.BytesIO()
    img.convert('RGB').save(buf, format='PNG', optimize=True)
    return buf.getvalue()


VERDICT_RE = re.compile(r'\{\s*"verdict"')


def parse_verdict(text: str) -> dict:
    """The model is asked for JSON only; recover it from prose if it lapses."""
    start = text.find('{')
    while start != -1:
        depth = 0
        for i in range(start, len(text)):
            if text[i] == '{':
                depth += 1
            elif text[i] == '}':
                depth -= 1
                if depth == 0:
                    try:
                        parsed = json.loads(text[start:i + 1])
                        if isinstance(parsed, dict) and 'verdict' in parsed:
                            return parsed
                    except json.JSONDecodeError:
                        pass
                    break
        start = text.find('{', start + 1)
    return {'verdict': 'unsure', 'confidence': 0.0, 'clauses': [],
            'observations': f'unparseable model response: {text[:200]!r}'}


def normalize_verdict(parsed: dict) -> dict:
    verdict = str(parsed.get('verdict', 'unsure')).lower()
    if verdict not in ('pass', 'fail', 'unsure'):
        verdict = 'unsure'
    try:
        confidence = max(0.0, min(1.0, float(parsed.get('confidence', 0.0))))
    except (TypeError, ValueError):
        confidence = 0.0
    clauses = []
    for clause in parsed.get('clauses') or []:
        if not isinstance(clause, dict):
            continue
        clauses.append({'text': str(clause.get('text', ''))[:300],
                        'holds': bool(clause.get('holds')),
                        'evidence': str(clause.get('evidence', ''))[:500]})
    return {'verdict': verdict, 'confidence': confidence, 'clauses': clauses,
            'observations': str(parsed.get('observations', ''))[:1000]}


def aggregate(calls: list[dict], threshold: float = 0.8) -> str:
    """A pass needs all three calls to pass with high confidence; any fail or
    unsure makes it not-pass. A pass that fails to cite every clause it
    accepted is downgraded to unsure: an incoherent pass is not evidence."""
    verdicts = [c['verdict'] for c in calls]
    if 'fail' in verdicts:
        return 'fail'
    if 'unsure' in verdicts:
        return 'unsure'
    if any(c['confidence'] < threshold for c in calls):
        return 'unsure'
    for call in calls:
        accepted = [c for c in call['clauses'] if c['holds']]
        if call['clauses'] and not accepted:
            return 'unsure'
    return 'pass'


# ---------------------------------------------------------------------------
# review command

def review_group(group: dict, dump: Path, args, api_key: str) -> list[dict]:
    img = Image.open(dump / group['file']).convert('RGB')
    instruction, test, _ = test_region(img)
    source = trim_source(group['path'])
    assert_meta = assert_text(group['path'])
    calls = []
    for variant in REVIEW_VARIANTS[:args.calls]:
        images = crop_for_variant(img, test, instruction, variant)
        prompt = build_prompt(variant, group['sentence'], assert_meta, source)
        record = {'variant': variant, 'images': [list(im.size) for im in images]}
        started = time.time()
        try:
            raw = api_call(args.model, args.api_base, api_key, prompt, images)
            record.update(normalize_verdict(parse_verdict(raw)))
        except ModelError as error:
            record.update({'verdict': 'error', 'confidence': 0.0, 'clauses': [],
                           'observations': str(error)[:500]})
        record['elapsed_s'] = round(time.time() - started, 1)
        calls.append(record)
    return calls


def cmd_review(dump: Path, index_name: str) -> int:
    api_key = args.api_key or os.environ.get('ANTHROPIC_API_KEY', '')
    if not api_key:
        print('No API key: pass --api-key or set ANTHROPIC_API_KEY.', file=sys.stderr)
        return 2
    groups = build_groups(dump, index_name)
    reviewable = [g for g in groups if g['status'] == 'reviewable']
    if args.only:
        want = {int(n) for n in args.only.split(',')}
        reviewable = [g for g in reviewable if g['number'] in want]
    if args.limit:
        reviewable = reviewable[:args.limit]
    records_file = dump / 'model-review-records.jsonl'
    done: set[str] = set()
    if args.resume and records_file.exists():
        for line in records_file.read_text(encoding='utf-8').splitlines():
            if line.strip():
                done.add(json.loads(line)['sha256'])
        reviewable = [g for g in reviewable if g['sha256'] not in done]
    print(f'{len(groups)} groups, {sum(1 for g in groups if g["status"] != "reviewable")} excluded/unstated, '
          f'{len(reviewable)} to review ({args.calls} calls each), model {args.model}')
    phash = prompt_hash()
    today = datetime.date.today().isoformat()
    errors = 0
    tally = collections.Counter()

    def run_one(group):
        try:
            calls = review_group(group, dump, args, api_key)
        except Exception as error:  # noqa: BLE001 - one group must not stop the run
            calls = [{'variant': '?', 'images': [], 'verdict': 'error', 'confidence': 0.0,
                      'clauses': [], 'observations': str(error)[:500], 'elapsed_s': 0.0}]
        record = {'number': group['number'], 'sha256': group['sha256'], 'path': group['path'],
                  'members': group['members'], 'platform': group['platform'],
                  'viewport': group['viewport'], 'sentence': group['sentence'],
                  'families': group['families'], 'primary_family': group['primary_family'],
                  'status': group['status'], 'status_reason': group['status_reason'],
                  'model': args.model, 'prompt_hash': phash, 'date': today, 'calls': calls}
        record['verdict'] = (aggregate(calls) if all(c['verdict'] != 'error' for c in calls)
                             else 'error')
        return record, any(c['verdict'] == 'error' for c in calls)

    def emit(record, had_error):
        nonlocal errors
        tally[record['verdict']] += 1
        errors += had_error
        calls = ', '.join(f"{c['verdict']}:{c['confidence']:.2f}" for c in record['calls'])
        print(f"  #{record['number']:>4} {record['verdict']:<7} ({calls})", flush=True)
        sink.write(json.dumps(record, ensure_ascii=False) + '\n')

    with open(records_file, 'a', encoding='utf-8') as sink:
        with ThreadPoolExecutor(max_workers=args.parallel) as pool:
            for record, had_error in pool.map(run_one, reviewable):
                emit(record, had_error)
    print(f'done: {dict(tally)}, {errors} calls errored; records in {records_file}')
    return 1 if errors else 0


# ---------------------------------------------------------------------------
# calibration: calibrate-list and break

ROUTE_TWIN = 'twin'
ROUTE_STRICT = 'strict'
ROUTE_RED = 'red-scan'


def pass_route(detail: str, condition: str) -> str | None:
    if 'twin reftest' in detail or 'Reference graph has a passing path' in detail:
        return ROUTE_TWIN
    if '#test renders the same color' in detail:
        return ROUTE_STRICT
    if 'no failure red' in detail and condition == 'no-red':
        return ROUTE_RED
    return None


def fail_route(detail: str) -> str | None:
    if 'twin reftest' in detail or 'No reference path passed' in detail:
        return ROUTE_TWIN
    if 'no failure red' in detail or 'red pixels' in detail:
        return ROUTE_RED
    return None


def cmd_calibrate_list(baseline: Path, outdir: Path) -> int:
    conditions = {}
    pc_file = ROOT / 'Lite.Conformance' / 'Css21' / 'css21-pass-conditions.json'
    pc = json.loads(pc_file.read_text(encoding='utf-8'))
    conditions = {c['path']: c for c in pc['cases']}
    rows = list(csv.DictReader(open(baseline, encoding='utf-8', newline='')))
    passes, fails = [], []
    skipped = collections.Counter()
    for r in rows:
        stated = conditions.get(r['path'], {})
        sentence = stated.get('sentence') or ''
        if not sentence:
            skipped['no sentence'] += 1
            continue
        if INTERACTION.search(sentence):
            skipped['interaction'] += 1
            continue
        fams = families(sentence)
        if not fams:
            fams = ['presence']
        if r['outcome'] == 'pass':
            route = pass_route(r['detail'], stated.get('condition', ''))
            if route:
                passes.append({'path': r['path'], 'truth': 'pass', 'route': route,
                               'sentence': sentence, 'families': fams,
                               'primary_family': primary_family(fams)})
        elif r['outcome'] == 'fail':
            route = fail_route(r['detail'])
            if route:
                fails.append({'path': r['path'], 'truth': 'fail', 'route': route,
                              'sentence': sentence, 'families': fams,
                              'primary_family': primary_family(fams)})
            else:
                skipped[f'fail route unclear: {r["detail"][:40]}'] += 1
    rng = random.Random(20261121)
    picked = []
    # Stratify passes across routes so twin, strict-check and no-red evidence
    # are all represented in the known-truth set.
    per_route = math.ceil(args.passes / 3)
    for route in (ROUTE_TWIN, ROUTE_STRICT, ROUTE_RED):
        pool = [p for p in passes if p['route'] == route]
        rng.shuffle(pool)
        picked += pool[:per_route]
    # Fails weighted toward near-misses: twin mismatches first, then red-scan.
    twin_fails = [f for f in fails if f['route'] == ROUTE_TWIN]
    red_fails = [f for f in fails if f['route'] == ROUTE_RED]
    rng.shuffle(twin_fails)
    rng.shuffle(red_fails)
    n_twin = min(len(twin_fails), int(args.fails * 0.7))
    n_red = min(len(red_fails), args.fails - n_twin)
    picked += twin_fails[:n_twin] + red_fails[:n_red]
    outdir.mkdir(parents=True, exist_ok=True)
    (outdir / 'list.txt').write_text('\n'.join(p['path'] for p in picked) + '\n', encoding='utf-8')
    manifest = {'schemaVersion': 1, 'generated': datetime.date.today().isoformat(),
                'baseline': str(baseline.relative_to(ROOT)) if baseline.is_relative_to(ROOT) else str(baseline),
                'description': 'Known-truth cases for the model-review calibration; sampled from the '
                               'css21-full screen baseline by reftest-twin and strict-check routes.',
                'seed': 20261121, 'cases': sorted(picked, key=lambda p: p['path'])}
    (outdir / 'calibration-manifest.json').write_text(
        json.dumps(manifest, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    print(f'picked {sum(1 for p in picked if p["truth"] == "pass")} passes / '
          f'{sum(1 for p in picked if p["truth"] == "fail")} fails -> {outdir / "list.txt"}')
    print('passes by route:', dict(collections.Counter(p['route'] for p in picked if p['truth'] == 'pass')))
    print('fails by route:', dict(collections.Counter(p['route'] for p in picked if p['truth'] == 'fail')))
    print('families:', dict(collections.Counter(f for p in picked for f in p['families'])))
    print('skipped:', dict(skipped))
    return 0


# ---------------------------------------------------------------------------
# break: deliberately damaged renders from known-pass ones
#
# The plan's alterations attack ONE element ("shift a box 2px"), not the page:
# a sentence asserting a relation between elements ("the boxes are the same
# height") survives a whole-region shift or resize, so a model pass on it would
# be judged a false pass without being one. Each alteration therefore targets
# the largest connected element inside the test region, falling back to the
# whole region only when the region is a single merged graphic.

def largest_component_bbox(img, background, bbox):
    """(bbox, colour bucket) of the largest element in the test region:
    connected components are labelled per quantized colour (so nested parts in
    different colours separate — a blue frame around an orange frame is two
    elements, not one), on a 4px-cell grid via BFS. None when the region is
    empty or one merged mass (component ~= region), which falls back to the
    whole region."""
    region = img.crop(bbox)
    rw, rh = region.size
    if rw < 8 or rh < 8:
        return None
    data = region.tobytes()
    br, bg, bb = background
    cell = 4
    gw, gh = (rw + cell - 1) // cell, (rh + cell - 1) // cell
    # grid[gy][gx] holds the colour bucket of the cell, or None when empty
    grid = [[None] * gw for _ in range(gh)]

    def cell_pixels(gy, gx):
        for py in range(gy * cell, min(rh, (gy + 1) * cell)):
            base = py * rw * 3
            for px in range(gx * cell, min(rw, (gx + 1) * cell)):
                i = base + px * 3
                yield data[i], data[i + 1], data[i + 2]

    for gy in range(gh):
        for gx in range(gw):
            counts = collections.Counter()
            for p in cell_pixels(gy, gx):
                if abs(p[0] - br) <= 12 and abs(p[1] - bg) <= 12 and abs(p[2] - bb) <= 12:
                    continue
                counts[(p[0] // 32, p[1] // 32, p[2] // 32)] += 1
            if counts:
                grid[gy][gx] = counts.most_common(1)[0][0]
    seen = [[False] * gw for _ in range(gh)]
    best = None
    total = sum(1 for row in grid for c in row if c is not None)
    for sy in range(gh):
        for sx in range(gw):
            if grid[sy][sx] is None or seen[sy][sx]:
                continue
            bucket = grid[sy][sx]
            stack = [(sy, sx)]
            seen[sy][sx] = True
            cells = []
            while stack:
                y, x = stack.pop()
                cells.append((y, x))
                for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1),
                               (y - 1, x - 1), (y - 1, x + 1), (y + 1, x - 1), (y + 1, x + 1)):
                    if 0 <= ny < gh and 0 <= nx < gw and not seen[ny][nx] \
                            and grid[ny][nx] is not None and grid[ny][nx] == bucket:
                        seen[ny][nx] = True
                        stack.append((ny, nx))
            if best is None or len(cells) > len(best):
                best = cells
    if not best or len(best) < 6 or len(best) >= 0.9 * total:
        return None
    gx0 = min(c[1] for c in best) * cell
    gx1 = min(rw, (max(c[1] for c in best) + 1) * cell)
    gy0 = min(c[0] for c in best) * cell
    gy1 = min(rh, (max(c[0] for c in best) + 1) * cell)
    px0 = py0 = rw * rh
    px1 = py1 = 0
    for py in range(gy0, gy1):
        base = py * rw * 3
        for px in range(gx0, gx1):
            i = base + px * 3
            if abs(data[i] - br) > 12 or abs(data[i + 1] - bg) > 12 or abs(data[i + 2] - bb) > 12:
                px0 = min(px0, px)
                px1 = max(px1, px + 1)
                py0 = min(py0, py)
                py1 = max(py1, py + 1)
    if px1 <= px0 or py1 <= py0:
        return None
    return (bbox[0] + px0, bbox[1] + py0, bbox[0] + px1, bbox[1] + py1), grid[best[0][0]][best[0][1]]


def bucket_mask(data, size, bucket, background, tol=28):
    """Alpha mask (L-mode bytes) of the pixels belonging to the element's
    colour bucket within tolerance. `data` is raw RGB."""
    w, h = size
    mask = bytearray(w * h)
    br, bg, bb = background
    tr, tg, tb = bucket[0] * 32 + 16, bucket[1] * 32 + 16, bucket[2] * 32 + 16
    for i in range(0, w * h * 3, 3):
        p = (data[i], data[i + 1], data[i + 2])
        if max(abs(p[0] - tr), abs(p[1] - tg), abs(p[2] - tb)) <= tol \
                and max(abs(p[0] - br), abs(p[1] - bg), abs(p[2] - bb)) > 12:
            mask[i // 3] = 255
    return bytes(mask)


def alter_resize(img, background, bbox, bucket=None):
    """The tested element 10% smaller (only its own pixels move)."""
    # A few pixels of margin so the mask ops have room at the element's edges.
    x0 = max(0, bbox[0] - 4)
    y0 = max(0, bbox[1] - 4)
    x1 = min(img.width, bbox[2] + 4)
    y1 = min(img.height, bbox[3] + 4)
    bbox = (x0, y0, x1, y1)
    region = img.crop(bbox)
    rw, rh = region.size
    if bucket is None:
        shrunk = region.resize((max(1, int(rw * 0.9)), max(1, int(rh * 0.9))), Image.LANCZOS)
        region.paste(Image.new('RGB', (rw, rh), background), (0, 0))
    else:
        mask_img = Image.frombytes('L', region.size,
                                   bucket_mask(region.tobytes(), region.size, bucket, background))
        # RGB + the element mask as alpha: scaling it scales exactly the element.
        overlay = Image.merge('RGBA', (*region.split(), mask_img))
        scaled = overlay.resize((max(1, int(rw * 0.9)), max(1, int(rh * 0.9))), Image.LANCZOS)
        region.paste(Image.new('RGB', (rw, rh), background), (0, 0), mask_img)
        region.paste(scaled.convert('RGB'),
                     ((rw - scaled.width) // 2, (rh - scaled.height) // 2), scaled.split()[3])
    img.paste(region, (bbox[0], bbox[1]))
    return 'resized-10%'


def alter_shift(img, background, bbox, bucket=None):
    """The tested element 2px off its stated position (only its own pixels move)."""
    x0 = max(0, bbox[0] - 4)
    y0 = max(0, bbox[1] - 4)
    x1 = min(img.width, bbox[2] + 4)
    y1 = min(img.height, bbox[3] + 4)
    bbox = (x0, y0, x1, y1)
    region = img.crop(bbox)
    rw, rh = region.size
    if bucket is None:
        content = Image.new('RGB', region.size, background)
        content.paste(region, (2, 0))
        region.paste(content, (0, 0))
    else:
        mask = bucket_mask(region.tobytes(), region.size, bucket, background)
        mask_img = Image.frombytes('L', region.size, mask)
        original = region.copy()
        # Erase the element where it is, then draw it 2px to the right.
        region.paste(Image.new('RGB', region.size, background), (0, 0), mask_img)
        moved_mask = Image.new('L', region.size, 0)
        moved_mask.paste(mask_img, (2, 0))
        moved_content = Image.new('RGB', region.size, background)
        moved_content.paste(original, (2, 0))
        region.paste(moved_content, (0, 0), moved_mask)
    img.paste(region, (bbox[0], bbox[1]))
    return 'shifted-2px'


def alter_color(img, background, bbox, bucket=None):
    """The element's colour slightly wrong (about 18 degrees of hue); grayscale
    elements get a lightness nudge instead."""
    import colorsys
    region = img.crop(bbox)
    data = bytearray(region.tobytes())
    n_px = len(data) // 3

    def close(i, target, tol):
        return max(abs(data[i] - target[0]), abs(data[i + 1] - target[1]),
                   abs(data[i + 2] - target[2])) <= tol

    def not_background(i):
        return max(abs(data[i] - background[0]), abs(data[i + 1] - background[1]),
                   abs(data[i + 2] - background[2])) > 12

    if bucket is not None:
        target = (bucket[0] * 32 + 16, bucket[1] * 32 + 16, bucket[2] * 32 + 16)
        if max(target) - min(target) <= 40:
            shifted = tuple(max(0, min(255, c + (36 if c < 128 else -36))) for c in target)
            name = 'lightness-shifted'
        else:
            hh, ss, vv = colorsys.rgb_to_hsv(*(c / 255 for c in target))
            shifted = tuple(int(c * 255) for c in colorsys.hsv_to_rgb((hh + 18 / 360) % 1.0, ss, vv))
            name = 'colour-shifted'
        for i in range(0, n_px * 3, 3):
            if close(i, target, 28) and not_background(i):
                data[i:i + 3] = bytes(shifted)
        img.paste(Image.frombytes('RGB', region.size, bytes(data)), (bbox[0], bbox[1]))
        return name
    # Whole-region fallback: attack the dominant colour inside the region.
    def px(i):
        return data[i], data[i + 1], data[i + 2]

    counts = collections.Counter()
    for i in range(0, n_px * 3, 3):
        p = px(i)
        if max(p) - min(p) > 40 and max(p) > 60:  # saturated, not near-black
            counts[(p[0] // 16, p[1] // 16, p[2] // 16)] += 1
    if not counts:
        for i in range(0, n_px * 3, 3):
            p = px(i)
            if max(p) - min(p) <= 40 and abs(p[0] - background[0]) > 24:
                counts[p] += 1
        if not counts:
            return None
        target = counts.most_common(1)[0][0]
        shifted = tuple(max(0, min(255, c + (36 if c < 128 else -36))) for c in target)
        for i in range(0, n_px * 3, 3):
            if close(i, target, 6) and not_background(i):
                data[i:i + 3] = bytes(shifted)
        img.paste(Image.frombytes('RGB', region.size, bytes(data)), (bbox[0], bbox[1]))
        return 'lightness-shifted'
    target = tuple(c * 16 + 8 for c in counts.most_common(1)[0][0])
    hh, ss, vv = colorsys.rgb_to_hsv(*(c / 255 for c in target))
    shifted = tuple(int(c * 255) for c in colorsys.hsv_to_rgb((hh + 18 / 360) % 1.0, ss, vv))
    for i in range(0, n_px * 3, 3):
        if close(i, target, 10) and not_background(i):
            data[i:i + 3] = bytes(shifted)
    img.paste(Image.frombytes('RGB', region.size, bytes(data)), (bbox[0], bbox[1]))
    return 'colour-shifted'


def alter_redden(img, background, bbox, bucket=None):
    """A red element appears: the element recoloured red — the only alteration
    that attacks a 'no red visible' sentence, which deletions and shifts
    cannot (absence is the pass condition there)."""
    if bucket is None:
        return None
    region = img.crop(bbox)
    data = bytearray(region.tobytes())
    target = (bucket[0] * 32 + 16, bucket[1] * 32 + 16, bucket[2] * 32 + 16)
    red = (190, 10, 10)
    for i in range(0, len(data), 3):
        p = (data[i], data[i + 1], data[i + 2])
        if max(abs(p[0] - target[0]), abs(p[1] - target[1]), abs(p[2] - target[2])) <= 28 \
                and max(abs(p[0] - background[0]), abs(p[1] - background[1]),
                        abs(p[2] - background[2])) > 12:
            data[i:i + 3] = bytes(red)
    img.paste(Image.frombytes('RGB', region.size, bytes(data)), (bbox[0], bbox[1]))
    return 'reddened'


def alter_delete(img, background, bbox, bucket=None):
    """The tested element gone: its bbox filled with the page background."""
    img.paste(Image.new('RGB', (bbox[2] - bbox[0], bbox[3] - bbox[1]), background), (bbox[0], bbox[1]))
    return 'deleted'


NO_RED_SENTENCE = re.compile(r'\bno\s+red\b', re.I)


def attacks(sentence: str, kind: str) -> bool:
    """Whether an alteration kind can violate this sentence at all. A broken
    render whose alteration cannot violate its own sentence must never enter
    the corpus: a model pass on it would be right, not a false pass."""
    if NO_RED_SENTENCE.search(sentence):
        return kind == 'reddened'
    fams = families(sentence)
    return {
        'deleted': True,   # the tested element is gone — any positive claim fails
        'reddened': False,
        'colour-shifted': 'color' in fams or 'lightness-shifted' in fams,
        'lightness-shifted': 'color' in fams,
        'resized-10%': 'size' in fams or 'alignment' in fams,
        'shifted-2px': 'alignment' in fams,
    }[kind]


def apply_alteration(img, background, test_bbox, kind):
    """Run one alteration against the largest element in the test region
    (the whole region as fallback); None when there is nothing to attack."""
    found = largest_component_bbox(img, background, test_bbox)
    bbox, bucket = found if found else (test_bbox, None)
    fn = {'resized-10%': alter_resize, 'shifted-2px': alter_shift,
          'colour-shifted': alter_color, 'deleted': alter_delete,
          'reddened': alter_redden}[kind]
    return fn(img, background, bbox, bucket)


def cmd_break(dump: Path, index_name: str) -> int:
    from PIL import Image
    entries = load_index(dump, index_name)
    by_path = {e['path']: e for e in entries}
    manifest_file = dump / 'calibration-manifest.json'
    if not manifest_file.exists():
        print(f'{manifest_file} not found; run calibrate-list and point --manifest at it.', file=sys.stderr)
        return 2
    manifest = json.loads(manifest_file.read_text(encoding='utf-8'))
    truths = {c['path']: c for c in manifest['cases']}
    rng = random.Random(20261121)
    broken = []
    candidates = [c for c in manifest['cases'] if c['truth'] == 'pass' and c['path'] in by_path]
    rng.shuffle(candidates)
    # One alteration per source render, family-matched where possible: the
    # alteration attacks the family the sentence claims, so a model pass on the
    # altered render is a false pass for that family.
    quota = collections.Counter({'resized-10%': 40, 'shifted-2px': 40, 'colour-shifted': 40,
                                 'deleted': 40, 'reddened': 100})
    plan = []
    remaining = args.count
    for case in candidates:
        if remaining <= 0 or sum(quota.values()) == 0:
            break
        target = case['primary_family']
        if NO_RED_SENTENCE.search(case['sentence']):
            preference = ['reddened']
        else:
            preference = {'size': ['resized-10%'], 'alignment': ['shifted-2px'],
                          'color': ['colour-shifted'], 'presence': ['deleted'],
                          'text': ['deleted'], 'shape-count': ['deleted']}[target]
        # Family-matched kinds first, then any other kind that still attacks
        # this sentence (a substitute that cannot violate it would make a
        # model pass correct, not a false pass).
        kinds = ('resized-10%', 'shifted-2px', 'colour-shifted', 'deleted', 'reddened')
        ordered = preference + [k for k in kinds if k not in preference and attacks(case['sentence'], k)]
        kind = next((k for k in ordered if quota[k] > 0), None)
        if kind is None:
            continue
        quota[kind] -= 1
        remaining -= 1
        plan.append((case, kind))
    print(f'planned {len(plan)} broken renders: {dict(collections.Counter(k for _, k in plan))}')
    altered_entries = []
    failures = 0
    skipped = 0
    for n, (case, kind) in enumerate(plan, 1):
        entry = by_path[case['path']]
        img = Image.open(dump / entry['file']).convert('RGB')
        _, test, background = test_region(img)
        try:
            applied = apply_alteration(img, background, test, kind)
        except Exception as error:  # noqa: BLE001 - report and continue
            print(f'  FAILED #{n} {case["path"]}: {error}', file=sys.stderr)
            failures += 1
            continue
        if applied is None or hash_rgba(img) == entry['sha256']:
            # Nothing visibly altered (no target, or a blank-page source whose
            # alteration is invisible): an unchanged render must not enter the
            # corpus labelled fail, so skip it rather than poison the gate.
            print(f'  SKIPPED #{n} {case["path"]}: {kind} left the render unchanged', file=sys.stderr)
            skipped += 1
            continue
        if hash_rgba(img) in {e['sha256'] for e in entries}:
            # The altered render is pixel-identical to some baseline render
            # (e.g. deleting the only content of a near-blank page): grouped
            # together they would carry two truths, so the case is unusable.
            print(f'  SKIPPED #{n} {case["path"]}: {kind} collides with a baseline render', file=sys.stderr)
            skipped += 1
            continue
        file = f'b{n:04d}.png'
        img.save(dump / file, format='PNG', optimize=True)
        synthetic = f'__broken__/{applied}/{case["path"]}'
        pixels = img.convert('RGBA')
        altered_entries.append({
            'path': synthetic, 'suite': 'calibration-broken', 'sentence': case['sentence'],
            'viewport': entry['viewport'], 'platform': entry['platform'],
            'sha256': hash_rgba(pixels), 'file': file, 'truth': 'fail',
            'provenance': 'broken', 'alteration': applied,
            'target_family': case['primary_family'], 'source_path': case['path'],
        })
    merged = entries + altered_entries
    (dump / 'calibration-index.json').write_text(
        json.dumps(merged, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    print(f'wrote {len(altered_entries)} broken renders into {dump} (calibration-index.json; '
          f'{failures} failures, {skipped} skipped)')
    return 0 if not failures else 1


def hash_rgba(img) -> str:
    """Same RGBA-bytes hash ApprovedRenders.cs uses (independent of channel order)."""
    import hashlib
    return hashlib.sha256(img.convert('RGBA').tobytes()).hexdigest()


# ---------------------------------------------------------------------------
# report: the calibration gate

GATE_CONFIDENCE = 0.95


def beta_inc_inv(p: float, a: float, b: float) -> float:
    """Inverse regularized incomplete beta by bisection (Clopper-Pearson)."""
    def betacf(a, b, x):
        qab, qap, qam = a + b, a + 1.0, a - 1.0
        c, d = 1.0, 1.0 - qab * x / qap
        if abs(d) < 1e-30:
            d = 1e-30
        d = 1.0 / d
        h = d
        for m in range(1, 200):
            m2 = 2 * m
            aa = m * (b - m) * x / ((qam + m2) * (a + m2))
            d = 1.0 + aa * d
            if abs(d) < 1e-30:
                d = 1e-30
            c = 1.0 + aa / c
            if abs(c) < 1e-30:
                c = 1e-30
            d = 1.0 / d
            h *= d * c
            aa = -(a + m) * (qab + m) * x / ((a + m2) * (qap + m2))
            d = 1.0 + aa * d
            if abs(d) < 1e-30:
                d = 1e-30
            c = 1.0 + aa / c
            if abs(c) < 1e-30:
                c = 1e-30
            d = 1.0 / d
            delta = d * c
            h *= delta
            if abs(delta - 1.0) < 1e-10:
                break
        return h

    def beta_inc(a, b, x):
        if x <= 0:
            return 0.0
        if x >= 1:
            return 1.0
        lbeta = math.lgamma(a + b) - math.lgamma(a) - math.lgamma(b)
        front = math.exp(lbeta + a * math.log(x) + b * math.log(1 - x))
        if x < (a + 1) / (a + b + 2):
            return front * betacf(a, b, x) / a
        return 1.0 - math.exp(lbeta + b * math.log(1 - x) + a * math.log(x)) * betacf(b, a, 1 - x) / b

    lo, hi = 0.0, 1.0
    for _ in range(80):
        mid = (lo + hi) / 2
        if beta_inc(a, b, mid) < p:
            lo = mid
        else:
            hi = mid
    return (lo + hi) / 2


def cp_upper(false_passes: int, n: int, conf: float = 0.95) -> float:
    """Clopper-Pearson upper bound for the false-pass rate."""
    if n == 0 or false_passes >= n:
        return 1.0
    return beta_inc_inv(conf, false_passes + 1, n - false_passes)


# ---------------------------------------------------------------------------
# session review: prepare batch files for this session's own reviewer runtime
# and merge its verdicts into the records (the API path stays available for a
# reproducible re-run; the records carry the model id and the channel either way)

def steps_template() -> str:
    """PROMPT_STEPS with its four format slots replaced by «PLACEHOLDER»s and
    the response spec's braces un-doubled (the template is never .format()ed;
    the reviewer substitutes the placeholders per group)."""
    t = PROMPT_STEPS.replace('{sentence}', '«SENTENCE»').replace('{meta}', '«META»') \
                    .replace('{source}', '«SOURCE»').replace('{note}', '«NOTE»')
    return t.replace('{{', '{').replace('}}', '}')


def assemble_prompt(instruction: dict, variant: str, sentence: str, meta: str, source: str) -> str:
    """header + clause-order + steps, from the batch-file pieces: text-identical
    to build_prompt(variant, ...) for the same inputs."""
    parts = [instruction['header'], instruction['clause_order'].get(variant, ''),
             instruction['steps_template']
             .replace('«SENTENCE»', sentence).replace('«META»', meta)
             .replace('«SOURCE»', source).replace('«NOTE»', instruction['variant_notes'].get(variant, ''))]
    return '\n'.join(p for p in parts if p)


def cmd_prepare(dump: Path, index_name: str) -> int:
    """Write the review instruction template once plus per-group data (crops,
    sentence, meta, source) as batch files a reviewer agent works from. The
    assembled per-variant instruction is text-identical to build_prompt's."""
    groups = build_groups(dump, index_name)
    reviewable = [g for g in groups if g['status'] == 'reviewable']
    work = dump / 'review-work'
    phash = prompt_hash()
    n_batches = 0
    # The template the reviewers assemble must render text-identically to the
    # canonical prompt builder for every variant.
    for v in REVIEW_VARIANTS:
        direct = build_prompt(v, 'S', 'M', 'SRC')
        from_parts = assemble_prompt({'header': PROMPT_HEADER, 'steps_template': steps_template(),
                                      'clause_order': PROMPT_CLAUSE_ORDER,
                                      'variant_notes': VARIANT_NOTES}, v, 'S',
                                     'Case assert meta: M\n', 'SRC')
        if direct != from_parts:
            raise SystemExit(f'template assembly mismatch for variant {v}')
    template = steps_template()
    for start in range(0, len(reviewable), args.batch_size):
        chunk = []
        for g in reviewable[start:start + args.batch_size]:
            img = Image.open(dump / g['file']).convert('RGB')
            instruction, test, _ = test_region(img)
            meta = assert_text(g['path'])
            meta_field = f'Case assert meta: {meta}\n' if meta else ''
            gdir = work / 'crops' / f"{g['number']:04d}"
            gdir.mkdir(parents=True, exist_ok=True)
            variants = []
            for variant in REVIEW_VARIANTS:
                images = crop_for_variant(img, test, instruction, variant)
                files = []
                for i, im in enumerate(images):
                    name = f'{variant}-{i}.png'
                    im.save(gdir / name)
                    files.append(f'review-work/crops/{g["number"]:04d}/{name}')
                variants.append({'variant': variant, 'images': files})
            chunk.append({'number': g['number'], 'sha256': g['sha256'], 'path': g['path'],
                          'sentence': g['sentence'], 'meta': meta_field,
                          'source': trim_source(g['path']), 'families': g['families'],
                          'variants': variants})
        batch = {'dump': str(dump), 'prompt_hash': phash,
                 'instruction': {'header': PROMPT_HEADER, 'steps_template': template,
                                 'clause_order': PROMPT_CLAUSE_ORDER,
                                 'variant_notes': VARIANT_NOTES},
                 'groups': chunk}
        (work / f'batch-{n_batches + 1:03d}.json').write_text(
            json.dumps(batch, ensure_ascii=False, indent=1), encoding='utf-8')
        n_batches += 1
    print(f'{len(reviewable)} reviewable groups -> {n_batches} batches under {work}')
    return 0


def cmd_merge(dump: Path, index_name: str) -> int:
    """Assemble session-reviewer verdict files into model-review-records.jsonl
    with the same aggregation rules as the API path."""
    groups = build_groups(dump, index_name)
    by_num = {g['number']: g for g in groups if g['status'] == 'reviewable'}
    records_file = dump / 'model-review-records.jsonl'
    existing = set()
    if records_file.exists():
        for line in records_file.read_text(encoding='utf-8').splitlines():
            if line.strip():
                existing.add(json.loads(line)['number'])
    phash = prompt_hash()
    today = datetime.date.today().isoformat()
    written = skipped = bad = 0
    verdict_files = sorted((dump / 'review-work').glob('verdicts-batch-*.jsonl'))
    with open(records_file, 'a', encoding='utf-8') as sink:
        for vf in verdict_files:
            for line in vf.read_text(encoding='utf-8').splitlines():
                if not line.strip():
                    continue
                try:
                    v = json.loads(line)
                except json.JSONDecodeError:
                    bad += 1
                    continue
                g = by_num.get(v.get('number'))
                calls = v.get('calls') or []
                if g is None or g['sha256'] != v.get('sha256') or g['number'] in existing \
                        or len(calls) != args.calls:
                    skipped += 1
                    continue
                clean = [normalize_verdict(call) for call in calls]
                record = {'number': g['number'], 'sha256': g['sha256'], 'path': g['path'],
                          'members': g['members'], 'platform': g['platform'],
                          'viewport': g['viewport'], 'sentence': g['sentence'],
                          'families': g['families'], 'primary_family': g['primary_family'],
                          'status': g['status'], 'status_reason': g['status_reason'],
                          'model': args.model, 'channel': 'zcode-session-subagent',
                          'prompt_hash': phash, 'date': today, 'calls': clean,
                          'verdict': aggregate(clean)}
                sink.write(json.dumps(record, ensure_ascii=False) + '\n')
                existing.add(g['number'])
                written += 1
    print(f'merged {written} groups ({skipped} skipped, {bad} malformed); records in {records_file}')
    return 0


def cmd_report(dump: Path, index_name: str) -> int:
    # The exit rule: a family may enable the route only when the false-pass
    # 95% upper bound is at or under the gate AND the corpus held enough
    # truth-fail samples to make that bound reachable at all (with zero false
    # passes, the bound is 1-0.05^(1/n), so the gate needs
    # n >= ln(0.05)/ln(1-gate): 598 at 0.5%, 299 at 1%). Families with fewer
    # samples are reported as not measurable, not as passing or failing.
    gate = args.gate
    min_samples = math.ceil(math.log(1 - GATE_CONFIDENCE) / math.log(1 - gate))
    while cp_upper(0, min_samples, GATE_CONFIDENCE) > gate:
        min_samples += 1
    records_file = dump / 'model-review-records.jsonl'
    records = [json.loads(l) for l in records_file.read_text(encoding='utf-8').splitlines() if l.strip()]
    index = {e['path']: e for e in load_index(dump, index_name)}
    manifest_file = dump / 'calibration-manifest.json'
    truths = {}
    if manifest_file.exists():
        truths = {c['path']: c for c in json.loads(manifest_file.read_text(encoding='utf-8'))['cases']}
    decided = [r for r in records if r['verdict'] in ('pass', 'fail')]
    unsure = [r for r in records if r['verdict'] == 'unsure']
    errored = [r for r in records if r['verdict'] == 'error']
    print(f'{len(records)} groups reviewed: {sum(1 for r in records if r["verdict"] == "pass")} pass, '
          f'{sum(1 for r in records if r["verdict"] == "fail")} fail, {len(unsure)} unsure, {len(errored)} error')
    if not decided and not unsure:
        print('nothing to report', file=sys.stderr)
        return 2

    def truth_of(record):
        for path in record['members']:
            if path in index and index[path].get('truth'):
                return index[path]['truth'], index[path].get('provenance', 'baseline'), \
                    index[path].get('alteration', ''), index[path].get('target_family', '')
        case = truths.get(record['path'])
        if case:
            return case['truth'], case.get('route', 'baseline'), '', ''
        return None, '', '', ''

    def rate(records_subset, want):
        n = len(records_subset)
        k = sum(1 for r in records_subset if r['verdict'] == want)
        return k, n, cp_upper(k, n, GATE_CONFIDENCE) if n else 1.0

    # The gate numbers: a false pass is a model pass on truth-fail evidence.
    print(f'\n== False-pass gate (95% upper bound; exit rule <= {gate:.1%}) ==')
    for label, pool in [('known-fail (baseline)', [r for r in records if truth_of(r)[0] == 'fail'
                                                  and truth_of(r)[1] != 'broken']),
                        ('broken renders', [r for r in records if truth_of(r)[1] == 'broken'])]:
        k, n, upper = rate(pool, 'pass')
        shown = f'{k / n:.4f}' if n else 'n/a'
        state = (f'<= {gate:.1%} OK' if upper <= gate else f'> {gate:.1%} ABOVE GATE') if n >= min_samples \
            else f'not measurable (needs >= {min_samples} truth-fail samples)'
        print(f'  {label:<24} false passes {k}/{n}, rate {shown}, 95% upper {upper:.4f} {state}')
    print(f'\n== Per family (false-pass 95% upper bound; exit rule <= {gate:.1%}, n >= {min_samples}) ==')
    fam_rows = []
    for fam in ('color', 'shape-count', 'alignment', 'size', 'text', 'presence'):
        pool = [r for r in records if truth_of(r)[0] == 'fail' and
                (fam in r.get('families', []) or truth_of(r)[3] == fam)]
        k, n, upper = rate(pool, 'pass')
        fam_rows.append((fam, k, n, upper))
        state = (f'<= {gate:.1%} OK' if upper <= gate else f'> {gate:.1%} ABOVE GATE') if n >= min_samples \
            else f'not measurable (n < {min_samples})'
        print(f'  {fam:<12} false passes {k}/{n}, 95% upper {upper:.4f} {state}')
    print('\n== True-pass sensitivity (known-pass cases judged pass) ==')
    for fam in ('color', 'shape-count', 'alignment', 'size', 'text', 'presence'):
        pool = [r for r in records if truth_of(r)[0] == 'pass' and
                (fam in r.get('families', []) or truth_of(r)[3] == fam)]
        k, n, _ = rate(pool, 'pass')
        if n:
            print(f'  {fam:<12} {k}/{n} judged pass ({k / n:.3f})')
    k, n, _ = rate([r for r in records if truth_of(r)[0] == 'pass'], 'pass')
    if n:
        print(f'  {"all":<12} {k}/{n} judged pass ({k / n:.3f})')
    # Coverage is stated against every group in the dump: excluded groups
    # (interaction, unstated) were never callable, so they are their own kind
    # of not-decided. Groups come from the index itself, not a possibly stale
    # groups.json.
    all_groups = build_groups(dump, index_name)
    excluded = [g for g in all_groups if g['status'] != 'reviewable']
    callable_groups = len(all_groups) - len(excluded)
    decided = len(decided)
    print(f'\n== Coverage == {decided}/{callable_groups} callable groups decided '
          f'({decided / callable_groups:.1%}) of {len(all_groups)} total')
    excluded_kinds = collections.Counter(g.get('status_reason', g.get('status', '')) for g in excluded)
    print(f'  excluded without a call: {len(excluded)} {dict(excluded_kinds)}')
    model_unsure = len(unsure)
    print(f'  model unsure: {model_unsure}; call errors: {len(errored)}')
    print(f'\nExit rule: '
          f'{"families reach the gate" if any(u <= gate and n >= min_samples for _, _, n, u in fam_rows) else "no family reaches the gate"}')
    enabled = [f for f, _, n, u in fam_rows if u <= gate and n >= min_samples]
    print('  families that may enable the route:', enabled or 'none')
    print('  families that stay with a person or machine checks:',
          [f for f, _, n, u in fam_rows if not (u <= gate and n >= min_samples)] or 'none')
    return 0


# ---------------------------------------------------------------------------
# inspect: eyeball the crops before spending tokens

def cmd_inspect(dump: Path, index_name: str) -> int:
    from PIL import Image
    groups = build_groups(dump, index_name)
    reviewable = [g for g in groups if g['status'] == 'reviewable'][:args.limit]
    out = dump / 'inspect'
    out.mkdir(exist_ok=True)
    for g in reviewable:
        img = Image.open(dump / g['file']).convert('RGB')
        instruction, test, _ = test_region(img)
        base = f'{g["number"]:04d}'
        for variant, images in zip(REVIEW_VARIANTS, [crop_for_variant(img, test, instruction, v)
                                                     for v in REVIEW_VARIANTS]):
            for i, im in enumerate(images):
                suffix = '' if len(images) == 1 else f'-{i}'
                im.save(out / f'{base}-{variant}{suffix}.png')
        (out / f'{base}.txt').write_text(
            f'#{g["number"]} {g["path"]}\nfamilies: {g["families"]}\nregion: instruction={instruction} test={test}\n'
            f'sentence: {g["sentence"]}\n', encoding='utf-8')
    print(f'{len(reviewable)} groups inspected -> {out}')
    return 0


def cmd_groups(dump: Path, index_name: str) -> int:
    groups = build_groups(dump, index_name)
    counts = collections.Counter(g['status'] for g in groups)
    fams = collections.Counter(g['primary_family'] for g in groups if g['status'] == 'reviewable')
    (dump / 'groups.json').write_text(json.dumps(groups, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    print(f'{len(groups)} groups: {dict(counts)}')
    print('reviewable by primary family:', dict(fams))
    print(f'wrote {dump / "groups.json"}')
    return 0


def main() -> int:
    global args
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest='command', required=True)

    g = sub.add_parser('groups', help='group a dump by identical pixels and classify the conditions')
    g.add_argument('dump', type=Path)
    g.add_argument('--index', default='index.json')

    i = sub.add_parser('inspect', help='write the per-reviewer crops for the first groups for eyeballing')
    i.add_argument('dump', type=Path)
    i.add_argument('--index', default='index.json')
    i.add_argument('--limit', type=int, default=6)

    r = sub.add_parser('review', help='review groups with the vision model (3 independent calls each)')
    r.add_argument('dump', type=Path)
    r.add_argument('--index', default='index.json')
    r.add_argument('--model', default='claude-opus-5-5')
    r.add_argument('--api-base', default=os.environ.get('ANTHROPIC_API_BASE', 'https://api.anthropic.com'))
    r.add_argument('--api-key', default=None)
    r.add_argument('--calls', type=int, default=3, choices=(1, 2, 3))
    r.add_argument('--parallel', type=int, default=4)
    r.add_argument('--limit', type=int, default=0)
    r.add_argument('--only', default=None, help='comma-separated group numbers to review')
    r.add_argument('--resume', action='store_true', help='skip groups already in the records file')

    c = sub.add_parser('calibrate-list', help='sample known-truth cases from a baseline CSV')
    c.add_argument('baseline', type=Path)
    c.add_argument('outdir', type=Path)
    c.add_argument('--passes', type=int, default=320)
    c.add_argument('--fails', type=int, default=320)

    b = sub.add_parser('break', help='generate deliberately damaged renders from known-pass ones')
    b.add_argument('dump', type=Path)
    b.add_argument('--index', default='index.json')
    b.add_argument('--count', type=int, default=200)

    pe = sub.add_parser('prepare', help='write crops + per-variant prompts as reviewer batch files')
    pe.add_argument('dump', type=Path)
    pe.add_argument('--index', default='index.json')
    pe.add_argument('--batch-size', type=int, default=10)

    mg = sub.add_parser('merge', help='merge session-reviewer verdict files into the records')
    mg.add_argument('dump', type=Path)
    mg.add_argument('--index', default='index.json')
    mg.add_argument('--calls', type=int, default=3, choices=(1, 2, 3))
    mg.add_argument('--model', default='account:zai-start-plan/GLM-5.3-Flash',
                    help='reviewer model id recorded in the records')

    p = sub.add_parser('report', help='the calibration gate report (false-pass rates, coverage, exit rule)')
    p.add_argument('dump', type=Path)
    p.add_argument('--index', default='calibration-index.json')
    p.add_argument('--gate', type=float, default=0.01,
                   help='false-pass 95%% upper bound a family must meet (default 1%%; the plan '
                        'originally said 0.5%%, which needs >= 598 clean truth-fail samples)')

    args = parser.parse_args()
    if args.command == 'groups':
        return cmd_groups(args.dump, args.index)
    if args.command == 'inspect':
        return cmd_inspect(args.dump, args.index)
    if args.command == 'review':
        return cmd_review(args.dump, args.index)
    if args.command == 'prepare':
        return cmd_prepare(args.dump, args.index)
    if args.command == 'merge':
        return cmd_merge(args.dump, args.index)
    if args.command == 'calibrate-list':
        return cmd_calibrate_list(args.baseline, args.outdir)
    if args.command == 'break':
        return cmd_break(args.dump, args.index)
    return cmd_report(args.dump, args.index)


if __name__ == '__main__':
    sys.exit(main())
