"""Lane R1: tables, border conflict, collapsing and separated borders, cell checks."""
import re

from .core import COLOR, rule


BAR_GAP = re.compile(r'^the\s+middle\s+(?:bar|block|line|box)\s+is\s+as\s+wide\s+as\s+the\s+space\s+between\s+the\s+'
                     r'(?:first\s+and\s+last\s+)?(?:bars|blocks|lines|boxes)$')
BORDER_SAMPLE = re.compile(
    r'^the\s+center\s+box\s+in\s+the\s+table\s+below\s+has\s+(?:a\s+border\s+similar\s+to\s+this:?|no\s+border)$')
LINE_PAIR = re.compile(
    rf'^(?:below\s+there\s+is\s+a\s+(vertical|horizontal)\s+solid\s+{COLOR}\s+line,\s+and\s+to\s+its\s+right\s+side,\s+a\s+(dotted|dashed)\s+{COLOR}\s+line'
    rf'|below\s+there\s+is\s+a\s+(vertical|horizontal)\s+solid\s+{COLOR}\s+line\s+above\s+a\s+(dotted|dashed)\s+{COLOR}\s+line'
    rf'|there\s+are\s+two\s+(dashed|dotted)(?:\s+{COLOR})?\s+lines\s+below)$')
TEXT_BASELINE = re.compile(
    r'^the\s+bottoms?\s+of\s+(?:the\s+)?(?:two\s+sets\s+of\s+)?["\']filler\s+text["\']\s+below\s+(?:is|are)\s+aligned$')
TEXT_BASELINE_TOP = re.compile(
    r'^the\s+["\']filler\s+text["\']\s+below\s+is\s+vertically\s+aligned\s+to\s+the\s+top\s+of\s+their\s+boxes$')
BAR_GRID = re.compile(
    r'^there\s+is\s+a\s+solid\s+bar\s+on\s+top\s+of\s+a\s+(one|two|three|four|five)-by-\1\s+grid\s+of\s+boxes\s+below$')
CELL_BORDER = re.compile(
    rf'^there\s+is\s+a\s+(?:{COLOR}\s+)?border\s+(around|across\s+the\s+top\s+of)\s+the\s+middle\s+(cell|row|column)'
    r'\s+in\s+the\s+three-by-three\s+table\s+below$')
TEXT_BELOW_BOX = re.compile(
    r'^the\s+["\']filler\s+text["\']\s+appears\s+(below|above)\s+the\s+box$')


@rule('clause', 70)
def bar_gap(clause: str) -> dict | None:
    if BAR_GAP.match(clause):
        return {'kind': 'bar-gap'}


@rule('clause', 110)
def border_sample(clause: str) -> dict | None:
    if m := BORDER_SAMPLE.match(clause):
        return {'kind': 'border-sample', 'variant': 'none' if 'no border' in clause else 'similar'}


@rule('clause', 260)
def line_pair(clause: str) -> dict | None:
    if m := LINE_PAIR.match(clause):
        if m.group(1):
            return {'kind': 'line-pair', 'firstShape': 'solid', 'firstColor': m.group(2),
                    'secondShape': m.group(3), 'secondColor': m.group(4), 'arrangement': 'right-of' if m.group(1) == 'vertical' else 'below'}
        if m.group(5):
            return {'kind': 'line-pair', 'firstShape': 'solid', 'firstColor': m.group(6),
                    'secondShape': m.group(7), 'secondColor': m.group(8), 'arrangement': 'below'}
        return {'kind': 'line-pair', 'firstShape': m.group(9), 'secondShape': m.group(9),
                'secondColor': m.group(10), 'arrangement': 'either'}


@rule('clause', 380)
def text_baseline(clause: str) -> dict | None:
    if m := TEXT_BASELINE.match(clause) or TEXT_BASELINE_TOP.match(clause):
        return {'kind': 'text-baseline', 'edge': 'top' if 'vertically aligned to the top' in clause else 'bottom'}


@rule('clause', 610)
def bar_grid(clause: str) -> dict | None:
    if m := BAR_GRID.match(clause):
        n = {'one': 1, 'two': 2, 'three': 3, 'four': 4, 'five': 5}[m.group(1)]
        return {'kind': 'bar-grid', 'rows': n, 'cols': n}


@rule('clause', 630)
def cell_border(clause: str) -> dict | None:
    if m := CELL_BORDER.match(clause):
        return {'kind': 'cell-border', 'color': m.group(1),
                'edge': 'top' if 'across the top' in m.group(2) else 'all',
                'target': m.group(3)}


@rule('clause', 840)
def text_below_box(clause: str) -> dict | None:
    if m := TEXT_BELOW_BOX.match(clause):
        return {'kind': 'text-below-box', 'side': m.group(1)}


@rule('clause', 870)
def middle_cell_color(clause: str) -> dict | None:
    # --- Batch 3 static tranche: the remaining recurring sentences of the long tail. ---
    # (Templates match the clause, i.e. the sentence with any "test passes if" prefix
    # already stripped by visual_check.)
    if m := re.match(rf'^the\s+middle\s+(column|row)\s+of\s+the\s+(?:three-by-three\s+)?table\s+below\s+is\s+{COLOR}$', clause):
        return {'kind': 'middle-cell-color', 'dimension': m.group(1), 'color': m.group(2)}


@rule('clause', 880)
def gradient_lighter(clause: str) -> dict | None:
    if m := re.match(rf'^from\s+left-to-right,\s+each\s+square\s+is\s+a\s+lighter\s+{COLOR}\s+than\s+the\s+previous\s+one$', clause):
        return {'kind': 'gradient-lighter', 'color': m.group(1)}


@rule('clause', 900)
def spans_stack(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+{COLOR}\s+box\s+below\s+spans\s+the\s+height\s+of\s+the\s+three\s+{COLOR}\s+squares$', clause):
        return {'kind': 'spans-stack', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 910)
def same_alignment(clause: str) -> dict | None:
    if re.match(r'^there\s+are\s+two\s+separate\s+boxes\s+below\s+and\s+the\s+["\']filler\s+text["\']\s+inside\s+the\s+boxes\s+has\s+the\s+same\s+alignment$', clause):
        return {'kind': 'same-alignment'}


@rule('clause', 1250)
def painted_sequence(clause: str) -> dict | None:
    if m := re.match(r'^there\s+are\s+the\s+words\s+["\']one\s+through\s+six["\']|'
                     r'^from\s+top-to-bottom,\s+the\s+boxes\s+are\s+labeled\s+(one|1)\s+through\s+(six|6)$', clause):
        return {'kind': 'painted-sequence', 'needles': ['1', '2', '3', '4', '5', '6']}


# --- Batch 7 route queue (lane R1, 9 December). Every template below marks its check
# --- 'routeQueue', so it also supersedes a reviewed manual-pending fallback entry (see
# --- route_queue_check in gen_css21_pass_conditions.py). Orders 1400+ run after every older
# --- template, so they only read sentences nothing else matched; the caption rule runs at
# --- 835, before the sibling-box reading of the same sentences (840).

FILLER = r'["\']filler\s+text["\']'


def routed(check: dict) -> dict:
    return {**check, 'routeQueue': True}


@rule('clause', 835)
def caption_position(clause: str) -> dict | None:
    # caption-side-001..003, table-caption-001: the "box" is the caption's table (§17.4).
    if m := re.match(rf'^the\s+{FILLER}\s+(?:appears|is)\s+(above|below)\s+the\s+box$', clause):
        return routed({'kind': 'caption-position', 'needle': 'filler text', 'side': m.group(1), 'variant': 'box'})
    # caption-side-initial-001 / -inherited-001.
    if m := re.match(r'^the\s+word\s+["\'](\w+)["\']\s+is\s+(above|below)\s+the\s+box$', clause):
        return routed({'kind': 'caption-position', 'needle': m.group(1), 'side': m.group(2), 'variant': 'box'})
    # caption-side-example-001.
    if m := re.match(rf'^the\s+{FILLER}\s+is\s+(above|below)\s+the\s+{COLOR}\s+box\s+and\s+does\s+not\s+extend\s+'
                     r'beyond\s+the\s+box(?:es|\'s)?\s+right\s+edge$', clause):
        return routed({'kind': 'caption-position', 'needle': 'filler text', 'side': m.group(1), 'variant': 'box',
                       'boxColor': m.group(2), 'edge': 'right'})
    # table-intro-example-004.
    if m := re.match(rf'^{COLOR}\s+text\s+\(with\s+the\s+words\s+["\']([^"\']+)["\']\)\s+appears\s+(above|below)\s+the\s+'
                     r'three-by-three\s+grid\s+below$', clause):
        return routed({'kind': 'caption-position', 'needle': m.group(2), 'side': m.group(3), 'variant': 'grid',
                       'color': m.group(1), 'rows': 3, 'cols': 3})


@rule('clause', 1400)
def cell_text_align(clause: str) -> dict | None:
    # column-horizontal-alignment-001/002/004, data-alignment-001..004,
    # table-height-algorithm-015..018 (§16.2 text-align, §17.5.3 vertical-align in cells).
    if m := re.match(rf'^(?:the\s+)?{FILLER}\s+below\s+is\s+aligned\s+to\s+the\s+(left|right)\s+within\s+the\s+box$', clause):
        return routed({'kind': 'cell-text-align', 'side': m.group(1)})
    if re.match(rf'^the\s+{FILLER}\s+below\s+is\s+horizontally\s+justified\s+within\s+the\s+box$', clause):
        return routed({'kind': 'cell-text-align', 'side': 'justify'})
    if m := re.match(rf'^the\s+{FILLER}\s+is\s+at\s+the\s+(top|bottom)\s+of\s+the\s+box\s+below$', clause):
        return routed({'kind': 'cell-text-align', 'edge': m.group(1)})
    if re.match(rf'^the\s+{FILLER}\s+is\s+horizontally\s+centered\s+within\s+the\s+box\s+below$', clause):
        return routed({'kind': 'cell-text-align', 'side': 'center'})
    if re.match(rf'^the\s+{FILLER}\s+is\s+horizontally\s+and\s+vertically\s+centered\s+in\s+each\s+of\s+the\s+boxes\s+below$', clause):
        return routed({'kind': 'cell-text-align', 'side': 'center', 'edge': 'middle'})
    if re.match(rf'^the\s+{FILLER}\s+is\s+in\s+the\s+top-left\s+corner\s+of\s+each\s+of\s+the\s+boxes\s+below$', clause):
        return routed({'kind': 'cell-text-align', 'side': 'left', 'edge': 'top'})
    if m := re.match(rf'^the\s+{FILLER}\s+(?:below\s+)?is\s+vertically\s+aligned\s+to\s+the\s+(top|middle|bottom)\s+of\s+'
                     r'(?:their\s+boxes|the\s+box)$', clause):
        return routed({'kind': 'cell-text-align', 'edge': m.group(1)})


@rule('clause', 1410)
def cell_fill(clause: str) -> dict | None:
    # table-visual-layout-005/006/009/016 (§17.5.1 table layers).
    if m := re.match(rf'^the\s+(?:two\s+middle|middle\s+two)\s+(rows|columns)\s+(?:of|in)\s+the\s+table(?:\s+below)?\s+are\s+{COLOR}$', clause):
        return routed({'kind': 'cell-fill', 'dimension': m.group(1)[:-1], 'count': 2, 'color': m.group(2)})
    if m := re.match(rf'^only\s+the\s+square\s+in\s+the\s+middle\s+of\s+the\s+column\s+below\s+is\s+{COLOR}$', clause):
        return routed({'kind': 'cell-fill', 'dimension': 'row', 'count': 1, 'color': m.group(1)})
    # table-organization-001/002 (§17.2 column groups and row groups).
    if m := re.match(rf'^the\s+table\s+below\s+has\s+two\s+{COLOR}\s+(columns|rows)\s+(?:on\s+the\s+left|on\s+top)\s+and\s+two\s+'
                     rf'{COLOR}\s+(?:columns|rows)\s+(?:on\s+the\s+right|on\s+the\s+bottom)$', clause):
        return routed({'kind': 'cell-fill', 'dimension': m.group(2)[:-1],
                       'colors': [m.group(1), m.group(1), m.group(3), m.group(3)]})
    # table-columns-example-002: the three-by-three middle-column reading.
    if m := re.match(rf'^the\s+middle\s+(column|row)\s+of\s+the\s+three-by-three\s+grid\s+is\s+{COLOR}$', clause):
        return routed({'kind': 'middle-cell-color', 'dimension': m.group(1), 'color': m.group(2)})


@rule('clause', 1420)
def stack_sequence(clause: str) -> dict | None:
    # table-header-group-002/003, table-footer-group-002/003 (§17.2: header groups render
    # first, footer groups last).
    if m := re.match(rf'^the\s+{COLOR}\s+square\s+below\s+is\s+stacked\s+(on\s+top\s+of|above|below|beneath)\s+the\s+{COLOR}\s+box$', clause):
        return routed({'kind': 'stack-sequence', 'colorA': m.group(1), 'colorB': m.group(3),
                       'relation': 'above' if m.group(2) in ('on top of', 'above') else 'below'})
    if m := re.match(rf'^the\s+{COLOR}\s+square\s+below\s+is\s+stacked\s+(above|beneath)\s+either\s+one\s+or\s+two\s+{COLOR}\s+squares\s+'
                     r'and\s+has\s+one\s+\3\s+square\s+(above|underneath)\s+it$', clause):
        if (m.group(2), m.group(4)) in (('above', 'above'), ('beneath', 'underneath')):
            return routed({'kind': 'stack-sequence', 'colorA': m.group(1), 'colorB': m.group(3),
                           'relation': 'above' if m.group(2) == 'above' else 'below', 'variant': 'one-or-two'})


@rule('clause', 1430)
def row_border(clause: str) -> dict | None:
    # collapsing-table-borders-011..014 (§17.6.2: a row's border takes part in the conflict on
    # the grid lines it lies on).
    if m := re.match(rf'^there\s+is\s+a\s+{COLOR}\s+border\s+(around|across\s+the\s+top\s+of|across\s+the\s+bottom\s+of)\s+the\s+'
                     rf'(topmost|middle|bottommost)\s+row\s+of\s+a\s+three-by-three\s+table\.\s+there\s+should\s+be\s+no\s+\1\s+anywhere\s+else$',
                     clause):
        edge = {'around': 'all', 'across the top of': 'top', 'across the bottom of': 'bottom'}[m.group(2)]
        target = {'topmost': 'first', 'middle': 'middle', 'bottommost': 'last'}[m.group(3)]
        return routed({'kind': 'row-border', 'color': m.group(1), 'edge': edge, 'target': target, 'mode': 'exclusive'})
