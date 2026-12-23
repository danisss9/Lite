#!/usr/bin/env python3
"""Classify the stated pass condition of every self-describing CSS 2.1 case.

The selftest route's no-red scan proves only that no failure red (#ff0000)
painted. That is the WHOLE pass condition for a minority of cases ("Test passes
if there is no red."); most self-describing cases also state geometry, colour or
text conditions ("the blue box is in the upper-left corner of the black box")
the scan cannot see. This generator records, per case, the sentence and a
condition class, plus the WPT reftest twin (same file stem under css/CSS2) that
the runner's twin oracle uses when one exists:

- no-red:    the condition is solely the absence of red; the scan is sufficient.
- same-color: an embedded #test/#reference swatch pair ("same color as").
- compound-no-red: absence of red plus further visual conditions.
- visual:    visual conditions only (shape, position, size, text).
- manual:    needs interaction (WPT manual kind, the "interact" flag, or the
             sentence asks the reader to hover/click/focus/resize/scroll).
- unstated:  no pass sentence found; needs an individual review.

A "check" is attached where the whole visual sentence matches a template that
Css21/VisualChecks.cs evaluates against the render; unmatched sentences stay
unchecked. Batch 3 (probe batch three, 3 November) added three check families:

- scroll-*: the stated condition involves the scrolled state of an overflow box
  or the page. The harness performs the stated scroll mechanically (a two-render
  protocol: initial render, scroll, render again) and the judge reads the pair —
  the background-attachment cat corpus (scroll-cats-*), scroll-to-text, and the
  page-level scroll families. These attach even where the suite flags "interact":
  the harness performs the interaction, so no human is needed.
- painted-*: the stated condition names glyphs a bitmap cannot read. The engine's
  paint log records the text, size, typeface and weight/slant of every run the
  painter draws (Lite/Rendering/PaintLog.cs, collected only around harness
  renders), and the judges read it — list-marker letters, the bidi char-order
  family (the expected visual order comes from the reviewed ledger), the c527
  font sentences' size/pitch/style, and quote-only pages.
- the static tranche: ~30 further sentence templates with strict machine
  readings (middle cell, gradient ramp, striped fill, text pairs, font faces,
  inset blocks, ...).

Every remaining case takes its reviewed verdict route through the ledger
(Css21/css21-pass-condition-reviews.json, built by
scripts/gen_css21_bidi_expectations.py and scripts/gen_css21_manual_reviews.py):
a corrected check, a reclassification (the optional-blink decoration family), a
computed bidi glyph-order expectation, or a reviewed manual-pending route — the
suite authored those cases for a person to read the render against the stated
sentence, and the runner reports them MANUAL-PENDING (awaiting recorded manual
evidence), never unsupported and never a pass.

Cases covered: official html4 selftests (no reftest.list entry) and WPT
css/CSS2 visual/manual cases. Entries are generated proposals with
"reviewed": false; a reviewed entry (reviewed true) is never overwritten, so
manual corrections survive regeneration.

Run from the repo root after scripts/build-wpt-manifest.ps1:
    python -I scripts/gen_css21_pass_conditions.py
Layout (batch 7 judge-file split): this file is the driver. The sentence templates live in
scripts/css21_pass_conditions/ - core.py (lane J: shared vocabulary, rule registry and
dispatcher) and one rule module per route lane: tables.py (R1), text.py (R2), visual.py (R3),
flow.py (R4) and generated.py (R5).
"""
import json
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from css21_pass_conditions import SCROLLBOX_KINDS, classify, pass_sentence, visual_check  # noqa: E402
from css21_pass_conditions.core import stated_paragraphs  # noqa: E402


GENERATED = '2026-11-02'
official_root = Path('Lite.Conformance/vendor/css21-official-20110323')
official_catalog = Path('Lite.Conformance/artifacts/css21-official-catalog.json')
wpt_root = Path('Lite.Conformance/vendor/wpt')
wpt_manifest = Path('Lite.Conformance/artifacts/wpt-manifest.json')
output = Path('Lite.Conformance/Css21/css21-pass-conditions.json')
reviews_file = Path('Lite.Conformance/Css21/css21-pass-condition-reviews.json')
OFFICIAL_PREFIX = 'css21-official/'
flags_re = re.compile(r'<meta\s+name=["\']flags["\']\s+content=["\']([^"\']*)["\']', re.I)


def walk(tree: dict, prefix: str, kind: str, into: list) -> None:
    for name, node in tree.items():
        path = prefix + name
        if isinstance(node, dict):
            walk(node, path + '/', kind, into)
        elif path.startswith('css/CSS2/'):
            into.append((kind, path))


def read(path: Path) -> str:
    try:
        return path.read_text(encoding='utf-8', errors='replace')
    except OSError:
        return ''


def route_queue_check(sentence: str | None) -> dict | None:
    """Batch 7 route lanes: a template written for the route queue marks its check
    'routeQueue', and only such a check supersedes a reviewed manual-pending fallback (the
    ledger's "no strict machine reading in the current judge set" entries). Older templates
    that happen to match a fallback sentence (the blink and indented-resize readings the
    ledger keeps manual on purpose) never do. The marker never reaches the JSON."""
    check = visual_check(sentence)
    if check is not None and check.pop('routeQueue', False):
        return check
    return None


EMBEDDED_PAIR = re.compile(r'\bid=["\'](?:test|div1)["\']', re.I)
EMBEDDED_REFERENCE = re.compile(r'\bid=["\']reference["\']', re.I)


def machine_route(proposal: dict, text: str) -> str | None:
    """Batch 8: what in a fresh proposal decides the case by machine, if anything. A reviewed
    manual-pending fallback ("no strict machine reading in the current judge set", or "page
    prose only" where the vendored page now states a sentence) yields to it:
    - a check a family template reads (batch 7's rule);
    - the no-red scan, when the page's ONE stated paragraph says only "no red" (a second
      stated paragraph could add a condition the scan cannot see: c5520-brdr-b-000);
    - the embedded #test/#reference colour match, when the condition is "same color" and the
      page carries the pair the oracle compares (RunSelfTest), again with one stated paragraph.
    """
    if 'check' in proposal:
        return f"a strict machine reading ('{proposal['check']['kind']}')"
    single = len(stated_paragraphs(text)) == 1
    if proposal['condition'] == 'no-red' and single:
        return 'the no-red scan, which is the whole stated condition'
    if proposal['condition'] == 'same-color' and single and EMBEDDED_PAIR.search(text) and EMBEDDED_REFERENCE.search(text):
        return "the embedded #test/#reference colour match the stated condition names"
    return None


def main() -> None:
    manifest = json.loads(wpt_manifest.read_text(encoding='utf-8'))
    wpt_cases: list = []
    for kind in ('reftest', 'visual', 'manual'):
        walk(manifest['items'].get(kind, {}), '', kind, wpt_cases)
    reftest_by_stem: dict[str, list[str]] = {}
    for kind, path in wpt_cases:
        if kind == 'reftest':
            reftest_by_stem.setdefault(Path(path).stem, []).append(path)

    existing = {}
    if output.exists():
        existing = {e['path']: e for e in json.loads(output.read_text(encoding='utf-8-sig'))['cases']}

    # The reviewed ledger (Css21/css21-pass-condition-reviews.json) carries hand-reviewed
    # verdict routes: a corrected check, a reclassification, or an explicit twin pin. The
    # generator merges a review over its own proposal and marks the entry reviewed; a
    # reviewed entry is never overwritten by regeneration.
    reviews: dict = {}
    if reviews_file.exists():
        reviews = {e['path']: e for e in json.loads(reviews_file.read_text(encoding='utf-8-sig'))['entries']}

    entries = []

    def add(suite: str, path: str, file: Path, kind: str) -> None:
        review = reviews.get(path)
        # Batch 7 route lanes: a manual-pending review that carries no check (the fallback route
        # of gen_css21_manual_reviews.py: "no strict machine reading in the current judge set")
        # yields to a machine check a family template now reads. Its proposal passes the same
        # gate as an unreviewed case's; without a check the review stands.
        # Batch 8: the same holds for a manual-pending fallback the ledger file never held (the
        # entries reviewed in place in the conditions file, many recorded "page prose only" when
        # the vendored page lacked the sentence it states now: outline-color-001), and the
        # yield also goes to the no-red scan or the embedded colour pair (machine_route).
        frozen = existing.get(path) if review is None and existing.get(path, {}).get('reviewed') else None
        fallback = review if review is not None else frozen
        # A review marked "hold" is a deliberate manual-pending route (a template matches the
        # sentence but reads only part of what the page states): nothing supersedes it.
        if fallback is not None and fallback.get('manualPending') and 'check' not in fallback and not fallback.get('hold'):
            proposal = propose(suite, path, file, kind)
            if route := machine_route(proposal, read(file)):
                # Keep the ledger's trail: the case was reviewed, and the note says what superseded it.
                proposal['reviewed'] = True
                proposal['note'] = (f"batch 7 route queue: the stated sentence has a strict machine reading "
                                    f"('{proposal['check']['kind']}'), which supersedes the reviewed manual-pending route"
                                    if 'check' in proposal and review is not None else
                                    f"route queue (batch 8): {route} supersedes the reviewed manual-pending route")
                entries.append(proposal)
                return
        if review is not None:
            entry = dict(existing.get(path) or {
                'path': path, 'suite': suite, 'condition': 'unstated', 'sentence': None, 'twin': None,
            })
            entry.update({k: v for k, v in review.items() if k in ('condition', 'sentence', 'check', 'twin', 'note',
                                                                   'manualPending', 'redScan', 'twinDefect')})
            entry['reviewed'] = True
            if review.get('manualPending') and 'check' not in review:
                if not review.get('hold') and (check := route_queue_check(entry.get('sentence'))):
                    entry['check'] = check
                    entry.pop('manualPending', None)
                    entry['note'] = (f"batch 7 route queue: the stated sentence has a strict machine reading "
                                     f"('{check['kind']}'), which supersedes the reviewed manual-pending route")
                else:
                    entry.pop('check', None)
            entries.append(entry)
            return
        if existing.get(path, {}).get('reviewed'):
            entries.append(existing[path])
            return
        entries.append(propose(suite, path, file, kind))

    def propose(suite: str, path: str, file: Path, kind: str) -> dict:
        text = read(file)
        flags = (flags_re.search(text).group(1).split() if flags_re.search(text) else [])
        sentence = pass_sentence(text)
        twins = sorted(reftest_by_stem.get(Path(path).stem, []))
        condition = classify(sentence, kind, flags)
        entry = {
            'path': path,
            'suite': suite,
            'condition': condition,
            'sentence': sentence,
            'twin': twins[0] if twins else None,
            'reviewed': False,
        }
        if condition in ('visual', 'compound-no-red') and (check := visual_check(sentence)):
            check.pop('routeQueue', None)
            entry['check'] = check
        elif condition == 'manual' and sentence and (check := visual_check(sentence)) is not None:
            # Batch 3: the scroll protocol performs the stated interaction mechanically, so a
            # scroll check decides a manual-flagged case without interaction. A userstyle-flagged
            # case's prerequisite — a named .css file enabled as the user style sheet — is
            # likewise harness-satisfiable (the UA's own user-stylesheet obligation), so its
            # stated sentence decides mechanically too. Every other template leaves the suite's
            # interaction flag standing (the ledger decides those).
            # A cursor check points at the stated subject through the engine's own cursor
            # lookup (the hit regions the native window reads), so it too performs the
            # stated interaction mechanically.
            # An interaction check drives the stated pointer/keyboard interaction through
            # the real input pipeline of a headless window (the same reason), and a resize
            # check loads the page at each stated window width.
            # A page that qualifies the resize statement in its own text ("the first block on
            # the first line … should end up wrapping onto two lines internally", the indented
            # inline-block-004/005) is not "all the same size": it keeps its manual reading.
            if 'resize' in check and 'should end up wrapping onto two lines internally' in ' '.join(text.lower().split()):
                pass
            # Whether the page shows a scrolling mechanism ('no-scrollbar') is the engine's own
            # viewport fact, read like the 'scrollbars' chrome — no interaction is needed.
            # "…does not blink, has no line over it, …": the blink half is a no-op Lite is
            # permitted (§16.3.1: UAs may simply not blink), so the lines decide.
            elif check.get('kind', '').startswith(('scroll-', 'painted-', 'cursor', 'scrollbars', 'no-scrollbar')) \
                    or 'interaction' in check or 'resize' in check or 'userstyle' in flags \
                    or check.get('kind') in SCROLLBOX_KINDS \
                    or check == {'kind': 'text-decoration', 'over': False, 'under': False, 'through': False}:
                check.pop('routeQueue', None)
                entry['check'] = check
        return entry

    catalog = json.loads(official_catalog.read_text(encoding='utf-8-sig'))
    for case in catalog['cases']:
        if case['kind'] != 'selftest':
            continue
        add('css21-official', case['path'], official_root / case['path'][len(OFFICIAL_PREFIX):], 'selftest')
    for kind, path in wpt_cases:
        # A reftest keeps its own references unless a reviewed authored one replaces them.
        if kind in ('visual', 'manual') or (reviews.get(path, {}).get('check') or {}).get('kind') == 'reference':
            add('css21-wpt', path, wpt_root / path, kind)

    entries.sort(key=lambda e: e['path'])
    output.write_text(json.dumps({
        'schemaVersion': 1,
        'generated': GENERATED,
        'description': 'Stated pass condition per self-describing CSS 2.1 case; see scripts/gen_css21_pass_conditions.py.',
        'cases': entries,
    }, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')

    summary: dict = {}
    for e in entries:
        key = (e['suite'], e['condition'], 'twin' if e['twin'] else 'no-twin')
        summary[key] = summary.get(key, 0) + 1
    for key in sorted(summary):
        print(f'{summary[key]:6}  {key[0]:15} {key[1]:16} {key[2]}')


if __name__ == '__main__':
    main()
