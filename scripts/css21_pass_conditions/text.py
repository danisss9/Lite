"""Lane R2: text, fonts, the line box, alignment and spacing, bidi glyph order, first-line."""
import re

from .core import COLOR, rule


TEXT_DECORATION = re.compile(
    r"^the\s+(?:words\s+)?[\"']filler\s+text[\"'](?:\s+below)?\s+(does\s+not\s+have|has|have)\s+a\s+line\s+(under|over)\s+it$"
    r"|^the\s+[\"']filler\s+text[\"'](?:\s+below)?\s+has\s+a\s+line\s+over\s+it,\s+a\s+line\s+under\s+it\s+and\s+a\s+line\s+through\s+it"
    r"(?:\.\s+user\s+agents\s+may\s+also\s+blink\s+the\s+text\s+on\s+and\s+off\s+the\s+screen\.?)?$")
ALIGN_RIGHT = re.compile(r"^the\s+[\"']filler\s+text[\"'](?:\s+below)?\s+is\s+aligned\s+to\s+the\s+right\s+side\s+of\s+the\s+box$")
TWO_SIZE = re.compile(r'^there\s+is\s+a\s+(?:small\s+and\s+large|large\s+and\s+small)\s+box\s+on\s+the\s+page$')
LETTER_X = re.compile(r'^there\s+is\s+a\s+letter\s+["\']x["\']\s+below$')
BOX_ABOVE_X = re.compile(r'^there\s+is\s+a\s+box\s+above\s+the\s+letter\s+["\']x["\']\s+below$')
NO_THROUGH = re.compile(r'^there\s+must\s+not\s+be\s+a\s+line\s+through\s+the\s+text\s+below$')
SLANTED = re.compile(r'^there\s+is\s+a\s+box\s+below\s+that\s+appears\s+to\s+be\s+slanted\s+to\s+one\s+side$')
TEXT_VISIBLE = re.compile(
    rf'^the\s+{COLOR}\s+text\s+is\s+visible'
    rf'(?:\.\s+it\s+can\s+be\s+partially\s+obscured\s+by\s+the\s+{COLOR}\s+text)?$')
WORDS_PRESENT = re.compile(
    r'^there\s+are\s+the\s+words\s+["\'](.+?)["\']\s+below$'
    r'|^the\s+words\s+["\'](.+?)["\']\s+appear\s+below$'
    r'|^the\s+(?:word|number)\s+["\']?(.+?)["\']?\s+appears\s+(?:in\s+the\s+box\s+)?below'
    r'(?:\s+\(followed\s+by\s+a\s+bullet\s+on\s+the\s+right\))?$'
    r'|^the\s+characters\s+["\'](.+?)["\']\s+appear(?:,\s+in\s+the\s+same\s+order)?,?\s+in\s+the\s+box\s+below$')
WORDS_AND_BOX = re.compile(
    rf'^the\s+words\s+["\'](.+?)["\']\s+appear\s+below\s+and\s+there\s+is\s+a\s+{COLOR}\s+box\s+below$')
TEXT_CENTERED = re.compile(
    r'^this\s+text\s+should\s+be\s+cente ?re ?d\s+horizontally\s+on\s+the\s+page$'
    r'|^["\']filler\s+text["\']\s+below\s+is\s+horizontally\s+cente ?re ?d\s+within\s+the\s+box$'
    rf'|^the\s+words\s+["\']filler\s+text["\']\s+below\s+are\s+aligned\s+in\s+the\s+center,\s+inside\s+the\s+{COLOR}\s+box$')
LINES_IDENTICAL = re.compile(
    r'^(?:the\s+(?:lines|two\s+lines|three\s+lines|next\s+(?:2|two|three)\s+lines)\s+below'
    r'|these\s+lines|the\s+next\s+(?:2|two|three)\s+lines|the\s+following)'
    r'.*\bshould\s+be\s+(?:the\s+same|identical)\s*[:]?$'
    r'|^the\s+two\s+(?:lines|sentences|characters|rectangles|pictograms)\s+(?:of\s+["\']filler\s+text["\']\s+)?below\s+(?:should\s+|are\s+)?(?:look\s+)?(?:be\s+)?identical$'
    r'|^the\s+following\s+two\s+(?:pictograms|rectangles|lines)\s+should\s+(?:look\s+)?(?:be\s+)?identical$'
    r'|^the\s+two\s+lines\s+of\s+["\']filler\s+text["\']\s+below\s+look\s+the\s+same$'
    r'|^you\s+should\s+see\s+two\s+identical\s+colored\s+bands\s+below[:]?$')
FIRST_LINE_COLOR = re.compile(
    rf'^the\s+first\s+line\s+of\s+the\s+text\s+below\s+is\s+{COLOR},\s+but\s+the\s+other\s+lines\s+are\s+not$')
JUSTIFY = re.compile(
    r'^the\s+text\s+in\s+the\s+box\s+below\s+should\s+be\s+justified[:]\s+the\s+text\s+should\s+line\s+up\s+with\s+the\s+box\s+edges'
    r'\s+on\s+both\s+the\s+left\s+and\s+right\s+sides$'
    r'|^the\s+text\s+below\s+should\s+be\s+justified\s+to\s+fit\s+in\s+the\s+box(?:\s+\(straight\s+edges\s+on\s+all\s+sides\))?$'
    rf'|^the\s+words\s+["\']filler\s+text["\']\s+are\s+justified\s+and\s+spaced\s+out\s+on\s+the\s+first\s+two\s+lines\s+of\s+text\s+inside\s+the\s+{COLOR}\s+box\.'
    r'\s+the\s+final\s+line\s+of\s+text\s+does\s+not\s+have\s+to\s+be\s+justified\s+but\s+can\s+be\s+based\s+on\s+user\s+agent\s+implementation$')
EDGE_LETTER = re.compile(
    rf'^the\s+(rightmost|leftmost)\s+letter\s+\S+\s+in\s+the\s+line\s+below\s+should\s+be\s+{COLOR}$'
    rf'|^the\s+(\S+)\s+below\s+should\s+be\s+{COLOR}$')
TEXT_DECORATION_EXTENT = re.compile(
    r'^the\s+["\']filler\s+text["\']\s+below\s+has\s+a\s+line\s+(above|below|through|under)\s+it'
    r'(?:\s+which\s+starts\s+at\s+the\s+beginning\s+of\s+the\s+text\s+and\s+continues\s+until\s+the\s+end'
    r'(?:\.\s+(?:the\s+line\s+also|it)\s+cannot\s+extend\s+beyond\s+the\s+text)?)?'
    r'(?:,\s+spaces\s+as\s+well\s+as\s+characters)?$')
TEXT_DECORATION_PAIR = re.compile(
    r'^the\s+(?:words\s+)?["\']filler\s+text["\']\s+below\s+(?:has|have)\s+a\s+line\s+(over|under|through)\s+it\s+and\s+a\s+line\s+(over|under|through)\s+it'
    r'(?:,\s+and\s+user\s+agents\s+may\s+also\s+blink\s+the\s+text\s+on\s+and\s+off\s+the\s+screen\.?)?$')
TEXT_MARKER_MATCH = re.compile(
    rf'^the\s+(?:2\s+)?lines\s+of\s+["\']filler\s+text["\'](?:\s+below)?\s+match\s+styles\s+and\s+the\s+bottom\s+["\']filler\s+text["\']\s+has\s+a\s+marker\s+bullet\s+on\s+(?:the|its)\s+left-hand\s+side$')

# Paint-log checks: the stated condition names glyphs a bitmap cannot read. The harness
# records the text the painter draws (the paint log) and the judges read that: list-marker
# letters ("lowercase letter 'a.'"), the bidi visual order (the expected sequence comes from
# the reviewed expectation ledger, read off the case's reference image), and the c527 font
# sentences' size/pitch/style. Field mapping for painted-font: Count=size(px), Edge=baseline
# pitch(px), Mode=bold/italic, Shape=concrete family name.
PAINTED_TEXT = re.compile(
    r'^there\s+is\s+a\s+lowercase\s+letter\s+[\'"]a\.[\'"]\s+below$'
    r'|^there\s+is\s+an\s+uppercase\s+letter\s+[\'"]a\.[\'"]\s+below$'
    r'|^there\s+is\s+a\s+number\s+["\']1\.[\'"]\s+below$'
    r'|^the\s+letters\s+["\']([A-Za-z]+)["\']\s+appear,\s+in\s+the\s+same\s+order,\s+in\s+the\s+box\s+below$'
    r'|^there\s+is\s+a\s+bullet\s+\((.)\)\s+below$'
    r'|^there\s+is\s+a\s+bullet\s+\((.)\)\s+in\s+the\s+box\s+below$')
PAINTED_ORDER = re.compile(r'^test\s+passes\s+if\s+characters\s+are\s+in\s+the\s+same\s+order\.?$')
PAINTED_FONT = re.compile(
    r'^this\s+(?:text|test)\s+should\s+be\s+(\d+)px,?\s+([a-z-]+)\s*(?:,\s*)?(.*?)(?:\.\s+there\s+should\s+be\s+(\d+)px\s+between\s+baselines.*)?$'
    r'|^this\s+text\s+should\s+be\s+small\s+and\s+cursive,?\s+with\s+double\s+line\s+spacing')
BULLET_GLYPH_SHAPES = {'•': 'round-dot', '◦': 'hollow-circle', '■': 'tiny-square', '▪': 'tiny-square'}
SQUARE_BULLET_GLYPHS = {'■', '▪'}


@rule('clause', 20)
def painted_check(clause: str) -> dict | None:
    """Batch 3: glyph-order evidence — the paint-log judges. List markers are painted, not
    layout text; the bidi family's expected visual order comes from the reviewed expectation
    ledger (check only attaches to reviewed entries, see apply_reviews)."""
    if m := PAINTED_ORDER.match(clause):
        return {'kind': 'painted-order'}  # needle (the reviewed expected sequence) is supplied by the ledger
    if m := PAINTED_FONT.match(clause):
        size = m.group(1)
        family = m.group(2)
        style_blob = m.group(3) or ''
        pitch = m.group(4)
        check = {'kind': 'painted-font'}
        if size:
            check['count'] = int(size)
        if family and family not in ('small', 'cursive'):
            check['shape'] = family
        for word, mode in (('small-caps', 'small-caps'), ('italicized', 'italic'), ('italic', 'italic'),
                           ('very bold', 'bold'), ('bold', 'bold'), ('light', 'normal')):
            if word in style_blob:
                check['mode'] = mode
                break
        if pitch:
            check['edge'] = pitch
        return check
    if m := PAINTED_TEXT.match(clause):
        if m.group(1):  # "the letters 'ABC' appear, in the same order, in the box below"
            return {'kind': 'painted-text', 'needle': m.group(1)}
        if m.group(2) or m.group(3):  # "there is a bullet (GLYPH) below/in the box below" —
            # content glyphs paint as text; list-marker bullets paint as shapes and map to
            # their ink judges. A counter()'s square bullet is a painted glyph
            # (content-008), the list marker of list-style-type-003 is painted ink.
            glyph = m.group(2) or m.group(3)
            if glyph in BULLET_GLYPH_SHAPES:
                if glyph in SQUARE_BULLET_GLYPHS and 'in the box below' in clause:
                    return {'kind': 'painted-bullet', 'variant': 'square'}
                return {'kind': BULLET_GLYPH_SHAPES[glyph]}
            return {'kind': 'painted-text', 'needle': glyph}
        needle = 'a.' if 'lowercase' in clause or 'uppercase' in clause else '1.'
        return {'kind': 'painted-text', 'needle': needle}
    return None


@rule('clause', 130)
def text_decoration(clause: str) -> dict | None:
    if m := TEXT_DECORATION.match(clause):
        if m.group(1):  # "has [not] a line under/over it"
            return {'kind': 'text-decoration', m.group(2): m.group(1) != 'does not have'}
        return {'kind': 'text-decoration', 'over': True, 'under': True, 'through': True}


@rule('clause', 140)
def text_decoration_2(clause: str) -> dict | None:
    if re.match(r'^the\s+words\s+["\']filler\s+text["\']\s+below\s+does\s+not,?\s+blink,\s+has\s+no\s+line\s+over\s+it,'
                r'\s+has\s+no\s+line\s+under\s+it\s+and\s+has\s+no\s+line\s+through\s+it$', clause):
        # text-decoration-065: §16.3.1 lets a UA "simply not blink the text", and Lite never
        # blinks — what remains to read is that none of the three lines is painted.
        return {'kind': 'text-decoration', 'over': False, 'under': False, 'through': False}


@rule('clause', 150)
def align_right(clause: str) -> dict | None:
    if ALIGN_RIGHT.match(clause):
        return {'kind': 'align-right'}


@rule('clause', 230)
def two_size(clause: str) -> dict | None:
    if TWO_SIZE.match(clause):
        return {'kind': 'two-size'}


@rule('clause', 280)
def letter_x(clause: str) -> dict | None:
    if LETTER_X.match(clause):
        return {'kind': 'letter-x'}


@rule('clause', 290)
def box_above_x(clause: str) -> dict | None:
    if BOX_ABOVE_X.match(clause):
        return {'kind': 'letter-x', 'variant': 'box-above'}


@rule('clause', 320)
def no_through(clause: str) -> dict | None:
    if NO_THROUGH.match(clause):
        # "…a line through the text below": the subject is the first text element below the
        # instruction line (the family has no "Filler Text" element, and its text may sit in
        # a float or an inline-block, so a wrapper's box would not cover the glyphs).
        return {'kind': 'text-decoration', 'through': False, 'anchor': 'next'}


@rule('clause', 360)
def slanted(clause: str) -> dict | None:
    if SLANTED.match(clause):
        return {'kind': 'slanted-box'}


@rule('clause', 370)
def text_visible(clause: str) -> dict | None:
    # --- Batch 2: the stated conditions of the next ~2,000 formerly-unsupported cases. ---
    if m := TEXT_VISIBLE.match(clause):
        # Two absolutely positioned copies of the filler text overlap; the stated colour must
        # still show through around/under the obscuring copy. A "visible" reading, not the
        # dominant-ink reading text-color makes.
        return {'kind': 'text-visible', 'color': m.group(1),
                **({'colorB': m.group(2)} if m.group(2) else {})}


@rule('clause', 500)
def words_present(clause: str) -> dict | None:
    if m := WORDS_PRESENT.match(clause):
        return {'kind': 'text-ink', 'needle': next(g for g in m.groups() if g),
                **({'bullet': 'right'} if 'followed by a bullet' in clause else {})}


@rule('clause', 510)
def words_and_box(clause: str) -> dict | None:
    if m := WORDS_AND_BOX.match(clause):
        return {'kind': 'words-and-box', 'needle': m.group(1), 'color': m.group(2)}


@rule('clause', 520)
def text_centered(clause: str) -> dict | None:
    if TEXT_CENTERED.match(clause):
        return {'kind': 'align-center', 'anchor': 'instruction' if clause.startswith('this text') else None}


@rule('clause', 580)
def lines_identical(clause: str) -> dict | None:
    if m := LINES_IDENTICAL.match(clause):
        if re.match(r'^the\s+following\s+two\s+columns\s+of\s+numbers\s+should\s+be\s+identical$', clause):
            # Two side-by-side columns of rendered numbers: the render's glyph rasterization
            # shifts each column by a subpixel, so the paint log's TEXT sequences compare, not
            # the pixels (list-style-type-017: the markers against the literal numbers).
            return {'kind': 'painted-columns', 'count': 2}
        count = 3 if 'three' in clause else 2
        return {'kind': 'lines-same', 'count': count}


@rule('clause', 730)
def first_line_color(clause: str) -> dict | None:
    if m := FIRST_LINE_COLOR.match(clause):
        return {'kind': 'first-line-color', 'color': m.group(1)}


@rule('clause', 740)
def justify(clause: str) -> dict | None:
    if JUSTIFY.match(clause):
        return {'kind': 'justify'}


@rule('clause', 770)
def edge_letter(clause: str) -> dict | None:
    if m := EDGE_LETTER.match(clause):
        return {k: v for k, v in {'kind': 'edge-letter', 'side': m.group(1),
                                  'needle': m.group(3), 'color': m.group(2) or m.group(4)}.items() if v}


@rule('clause', 780)
def text_decoration_extent(clause: str) -> dict | None:
    if m := TEXT_DECORATION_EXTENT.match(clause):
        # "Which starts at the beginning of the text and continues until the end … cannot
        # extend beyond the text" is machine-readable (the band spans exactly the glyphs).
        # The "spaces as well as characters" variants name no extent their content shows —
        # the test divs hold only "Filler Text" — so only line presence is checked there.
        span = 'text' if 'cannot extend beyond the text' in clause else None
        check = {'kind': 'text-decoration',
                 {'above': 'over', 'below': 'under', 'under': 'under', 'through': 'through'}[m.group(1)]: True}
        if span:
            check['span'] = span
        return check


@rule('clause', 790)
def text_decoration_pair(clause: str) -> dict | None:
    if m := TEXT_DECORATION_PAIR.match(clause):
        first, second = m.group(1), m.group(2)
        return {'kind': 'text-decoration',
                **{name: True for name in ({'over': 'over', 'under': 'under', 'through': 'through'}[first],
                                           {'over': 'over', 'under': 'under', 'through': 'through'}[second])}}


@rule('clause', 850)
def text_marker_match(clause: str) -> dict | None:
    if TEXT_MARKER_MATCH.match(clause):
        return {'kind': 'text-marker-match'}


@rule('clause', 970)
def align_right_2(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+(?:words\s+)?["\']filler\s+text["\'](?:\s+words)?\s+below(?:\s+words)?\s+are\s+aligned\s+to\s+the\s+(left|right)(?:,\s*inside\s+the\s+{COLOR}\s+box)?$', clause):
        return {'kind': 'align-right', 'side': m.group(1)}


@rule('clause', 980)
def align_right_3(clause: str) -> dict | None:
    if re.match(rf'^the\s+["\']filler\s+text["\']\s+below\s+is\s+aligned\s+to\s+the\s+left\s+side\s+of\s+the\s+box$', clause):
        return {'kind': 'align-right', 'side': 'left'}


@rule('clause', 990)
def cats_on_bar(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+a\s+cat\s+sitting\s+on\s+a\s+green\s+bar\s+below(?:\s+and\s+no\s+red)?$', clause):
        return {'kind': 'cats-on-bar', 'color': 'green'}


@rule('clause', 1070)
def slanted_box(clause: str) -> dict | None:
    # --- tranche 4: the recurring four-to-six-count sentence families. ---
    if re.match(r'^the\s+box\s+below\s+slants\s+to\s+one\s+side$', clause):
        return {'kind': 'slanted-box'}


@rule('clause', 1080)
def slant_pair(clause: str) -> dict | None:
    if re.match(r'^there\s+are\s+two\s+boxes\s+on\s+the\s+page\s+and\s+they\s+are\s+the\s+same\s+height\.\s*one\s+box\s+needs\s+to\s+be\s+slanted\s+to\s+one\s+side$', clause):
        return {'kind': 'slant-pair'}


@rule('clause', 1090)
def lines_same(clause: str) -> dict | None:
    if re.match(rf'^the\s+lines\s+of\s+["\']filler\s+text["\']\s+below\s+match$', clause):
        return {'kind': 'lines-same', 'count': 2}


@rule('clause', 1120)
def text_decoration_3(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+must\s+be\s+no\s+red\s+\(and\s+no\s+underlines\)\s+on\s+this\s+page$', clause):
        return {'kind': 'text-decoration', 'under': False}


@rule('clause', 1190)
def line_below(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+should\s+be\s+a\s+(?:bright\s+)?{COLOR}\s+line\s+below\s+the\s+{COLOR}\s+square(?:\s+below)?$', clause):
        return {'kind': 'line-below', 'colorA': m.group(2), 'colorB': m.group(1)}


@rule('clause', 1200)
def text_in_box(clause: str) -> dict | None:
    if m := re.match(rf'^test\s+passes\s+if\s+this\s+text\s+is\s+within\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'text-in-box', 'color': m.group(1)}


@rule('clause', 1300)
def painted_font(clause: str) -> dict | None:
    # --- tranche 5: font-face sentences through the paint log, and the inset family. ---
    if re.match(r'^the\s+sentence\s+below\s+is\s+(?:bold|italic)$', clause):
        return {'kind': 'painted-font', 'mode': clause.rsplit(' ', 1)[-1]}


@rule('clause', 1310)
def painted_font_2(clause: str) -> dict | None:
    if re.match(r'^this\s+(?:sentence|text|paragraph)\s+should\s+be\s+(?:in\s+)?(?:bold|italic|italics|normal)$', clause):
        mode = clause.rsplit(' ', 1)[-1]
        return {'kind': 'painted-font', 'mode': 'italic' if mode == 'italics' else mode}


# --- Batch 7 (lane R2): existing-judge templates for text, font, linebox and bidi families. ---

@rule('sentence', 150)
def bidi_these_lines_identical(sentence: str) -> dict | None:
    if re.match(r'^these\s+lines\s+should\s+be\s+identical\s*:?$', sentence.strip(), re.I):
        return {'kind': 'lines-same', 'count': 2}


@rule('clause', 1330)
def r2_same_dimension(clause: str) -> dict | None:
    if re.match(r'^the\s+3\s+black\s+squares\s+(?:below\s+should\s+)?have\s+the\s+same\s+width\s+and\s+the\s+same\s+height$', clause):
        return {'kind': 'same-dimension', 'dimension': 'size', 'count': 3}
    if re.match(r'^the\s+2\s+small\s+black\s+squares\s+have\s+the\s+same\s+height$', clause):
        return {'kind': 'same-dimension', 'dimension': 'height', 'count': 2}
    if re.match(r'^the\s+4\s+blue\s+rectangles\s+have\s+the\s+same\s+size$', clause):
        return {'kind': 'same-dimension', 'dimension': 'size', 'count': 4}
    if re.match(rf'^the\s+{COLOR}\s+and\s+{COLOR}\s+rectangle\s+have\s+the\s+same\s+height$', clause):
        return {'kind': 'same-dimension', 'dimension': 'height', 'count': 2}
    if m := re.match(rf'^the\s+{COLOR}\s+box\s+and\s+the\s+{COLOR}\s+box\s+are\s+the\s+same\s+size$', clause):
        return {'kind': 'same-dimension', 'dimension': 'size', 'count': 2, 'colorA': m.group(1), 'colorB': m.group(2)}
    if re.match(r'^there\s+are\s+(?:2|two)\s+parallel\s+(?:black\s+)?bars\s+of\s+equal\s+width(?:\s+on\s+the\s+page)?$', clause):
        return {'kind': 'same-dimension', 'dimension': 'width', 'count': 2}


@rule('clause', 1335)
def r2_one_shape_and_lines(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+is\s+a\s+(?:large|small\s+filled)\s+{COLOR}\s+rectangle$', clause):
        return {'kind': 'one-shape', 'shape': 'rectangle', 'color': m.group(1)}
    if m := re.match(rf'^there\s+is\s+a\s+{COLOR}\s+stripe$', clause):
        return {'kind': 'one-shape', 'shape': 'bar', 'color': m.group(1)}
    if m := re.match(rf'^there\s+should\s+be\s+a\s+single\s+{COLOR}\s+rectangle\s+with\s+perfectly\s+straight\s+sides\s+below$', clause):
        return {'kind': 'one-shape', 'shape': 'rectangle', 'color': m.group(1)}
    if re.match(r'^there\s+is\s+a\s+box\s+below\s+and\s+the\s+top\s+edge\s+is\s+not\s+jagged$', clause):
        return {'kind': 'one-shape', 'shape': 'box'}
    if re.match(r'^there\s+is\s+a\s+box\s+below\s+that\s+appears\s+upright,\s+and\s+not\s+slanted\s+to\s+one\s+side$', clause):
        return {'kind': 'one-shape', 'shape': 'box'}
    if m := re.match(rf'^there\s+is\s+a\s+short\s+and\s+narrow\s+vertical\s+line\s+of\s+{COLOR}$', clause):
        return {'kind': 'solid-line', 'color': m.group(1), 'dimension': 'vertical'}
    if m := re.match(rf'^there\s+is\s+one\s+and\s+only\s+one\s+short\s+straight\s+horizontal\s+{COLOR}\s+line$', clause):
        return {'kind': 'solid-line', 'color': m.group(1), 'dimension': 'horizontal'}
    if m := re.match(rf'^there\s+is\s+a\s+small\s+{COLOR}\s+square\s+and\s+a\s+marker\s+bullet\s+on\s+its\s+left-hand\s+side$', clause):
        return {'kind': 'marker-bullet', 'shape': 'square', 'color': m.group(1)}
    if re.match(r'^there\s+should\s+be\s+no\s+red\s+below,\s+merely\s+two\s+big\s+identical\s+green\s+blocks$', clause):
        return {'kind': 'look-same'}
