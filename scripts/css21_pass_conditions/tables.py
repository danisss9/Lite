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
