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
    if re.match(r'^there\s+must\s+be\s+no\s+red\s+\(and\s+no\s+underlines\)\s+on\s+this\s+page$', clause):
        return {'kind': 'text-decoration', 'under': False, 'anchor': 'page'}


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
    if re.match(r'^if\s+anything\s+below\s+is\s+blue,\s+it\s+should\s+be\s+the\s+א\.\s+no\s+blue\s+at\s+all\s+is\s+also\s+pass\.\s+any\s+other\s+blue\s+letter\s+is\s+fail\.?$', sentence.strip(), re.I):
        return {'kind': 'edge-letter', 'variant': 'optional-rightmost', 'color': 'blue'}
    if m := re.match(rf'^words\s+2\s+and\s+4\s+from\s+left\s+should\s+be\s+{COLOR}\s*:?$', sentence.strip(), re.I):
        return {'kind': 'edge-letter', 'variant': 'words-2-4', 'color': m.group(1).lower()}
    if re.match(r'^test\s+passes\s+if\s+["\']text\s+sample["\']\s+becomes\s+white\s+on\s+blue\s+background\s+when\s+the\s+mouse\s+cursor\s+hovers\s+over\s+it\s+or\s+hovers\s+over\s+its\s+right-hand\s+side\.?$', sentence.strip(), re.I):
        return {'kind': 'text-in-box', 'color': 'blue', 'interaction': {'action': 'hover', 'subject': 'Text sample'}}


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


@rule('clause', 1340)
def r2_text_decoration_extended(clause: str) -> dict | None:
    # text-decoration-066: "only has a line under it"
    if re.match(r'^the\s+(?:words\s+)?["\']filler\s+text["\']\s+below\s+only\s+has\s+a\s+line\s+under\s+it$', clause):
        return {'kind': 'text-decoration', 'over': False, 'under': True, 'through': False}
    # text-decoration-070: "there must be a green line through the text below"
    if m := re.match(rf'^there\s+must\s+be\s+a\s+{COLOR}\s+line\s+through\s+the\s+text\s+below$', clause):
        return {'kind': 'text-decoration', 'through': True, 'color': m.group(1), 'anchor': 'next'}
    # text-decoration-color-001: "the line underneath the 'Filler Text' below is blue"
    if m := re.match(rf'^the\s+line\s+underneath\s+the\s+["\']filler\s+text["\']\s+below\s+is\s+{COLOR}$', clause):
        return {'kind': 'text-decoration', 'under': True, 'color': m.group(1)}
    # text-decoration-color-002: "the color of the line below the 'Filler Text' is orange and the color of the 'Filler Text' is blue"
    if m := re.match(rf'^the\s+color\s+of\s+the\s+line\s+below\s+the\s+["\']filler\s+text["\']\s+is\s+{COLOR}\s+and\s+the\s+color\s+of\s+the\s+["\']filler\s+text["\']\s+is\s+{COLOR}$', clause):
        return {'kind': 'text-decoration', 'under': True, 'color': m.group(1), 'colorB': m.group(2)}
    # text-decoration-applies-to-003: underline + marker bullet on the left
    if re.match(r'^the\s+["\']filler\s+text["\']\s+below\s+has\s+a\s+line\s+under\s+it\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+text$', clause):
        return {'kind': 'text-decoration', 'under': True, 'marker': True}
    # text-decoration-propagation-001/002: all filler text underlined
    if re.match(r'^all\s+the\s+["\']filler\s+text["\']\s+below\s+has\s+a\s+line\s+under\s+it$', clause) or \
       re.match(r'^the\s+["\']filler\s+text["\']\s+below\s+is\s+underlined\s+regardless\s+of\s+styles\s+alternating\s+within\s+it$', clause):
        return {'kind': 'text-decoration', 'under': True, 'scope': 'all'}
    # text-decoration-thickness-001 & bidi-text-decoration-underline-001: contiguous unbroken underline
    if re.match(r'^there\s+is\s+a\s+contiguous\s+line\s+of\s+the\s+same\s+thickness\s+beneath\s+all\s+the\s+["\']filler\s+text["\']\s+below$', clause):
        return {'kind': 'text-decoration', 'under': True, 'scope': 'all', 'variant': 'contiguous'}
    if re.match(r'^there\s+should\s+be\s+an\s+unbroken\s+underline\s+under\s+the\s+entire\s+line$', clause):
        return {'kind': 'text-decoration', 'under': True, 'scope': 'all', 'anchor': 'next', 'variant': 'unbroken'}
    # text-decoration-parent-child-001
    if m := re.match(rf'^the\s+{COLOR}\s+text\s+below\s+does\s+not\s+have\s+an\s+underline,\s+and\s+the\s+{COLOR}\s+text\s+below\s+has\s+an\s+underline$', clause):
        return {'kind': 'text-decoration', 'variant': 'parent-child', 'colorA': m.group(1), 'colorB': m.group(2)}
    # text-decoration-va-sub-super-001..004
    if m := re.match(rf'^["\']([a-z]+)["\']\s+has\s+an?\s+{COLOR}\s+line\s+(above|under)\s+it;\s+["\']\1["\']\s+must\s+not\s+be\s+crossed\s+out\s+by\s+such\s+\2\s+line$', clause):
        return {'kind': 'text-decoration', 'needle': m.group(1), 'color': m.group(2),
                'over' if m.group(3) == 'above' else 'under': True, 'through': False}
    if m := re.match(rf'^["\']([a-z]+)["\']\s+has\s+an?\s+{COLOR}\s+line\s+across\s+it;\s+the\s+\2\s+line\s+must\s+not\s+be\s+(above|under)\s+["\']\1["\']$', clause):
        return {'kind': 'text-decoration', 'needle': m.group(1), 'color': m.group(2),
                'through': True, 'over' if m.group(3) == 'above' else 'under': False}
    # text-decoration-081: orange underline in the space between two blue squares
    if m := re.match(rf'^there\s+must\s+be\s+an?\s+{COLOR}\s+underline\s+in\s+the\s+space\s+between\s+the\s+two\s+{COLOR}\s+squares$', clause):
        return {'kind': 'text-decoration', 'variant': 'between-squares', 'color': m.group(1), 'colorB': m.group(2)}
    # text-decoration-084: only the word TEST, not image, should be underlined
    if m := re.match(r'^only\s+the\s+word\s+([a-z]+)\s*,\s*not\s+image,\s+should\s+be\s+underlined$', clause):
        return {'kind': 'text-decoration', 'variant': 'text-not-image', 'needle': m.group(1)}
    # text-decoration-089: single orange line underneath LINE A and LINE B that disappears within dotted blue box
    if m := re.match(rf'^there\s+should\s+be\s+a\s+single\s+{COLOR}\s+line\s+below,\s+underneath\s+the\s+words\s+line\s+a\s+and\s+line\s+b\s+that\s+disappears\s+within\s+the\s+dotted\s+{COLOR}\s+box\.', clause):
        return {'kind': 'text-decoration', 'variant': 'skip-box', 'color': m.group(1), 'colorB': m.group(2)}


@rule('clause', 1345)
def r2_alignment_linebox_fonts(clause: str) -> dict | None:
    # Alignment
    if m := re.match(r'^this\s+text\s+should\s+be\s+(left|right)-aligned\s+on\s+the\s+page$', clause):
        return {'kind': 'align-center', 'anchor': 'instruction', 'side': m.group(1)}
    if re.match(r'^the\s+["\']filler\s+text["\']\s+below\s+is\s+aligned\s+to\s+the\s+right\s+side\s+of\s+the\s+box\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+box$', clause):
        return {'kind': 'align-right', 'side': 'right', 'marker': True}
    if re.match(r'^the\s+["\']fillertext["\']\s+below\s+is\s+centered\s+across\s+the\s+page$', clause):
        return {'kind': 'align-center', 'needle': 'fillertext'}
    if re.match(r'^the\s+text\s+should\s+be\s+left-aligned\s+inside\s+the\s+box\s+below\.\s+the\s+box\s+itself\s+should\s+be\s+right-aligned\s+on\s+the\s+page$', clause):
        return {'kind': 'align-right', 'side': 'left', 'variant': 'box-right'}
    # Line box & vertical-align
    if re.match(r'^the\s+width\s+of\s+spaces\s+and/or\s+characters\s+of\s+the\s+first\s+line\s+of\s+["\']filler\s+text["\']\s+is\s+larger\s+than\s+the\s+second\s+line\s+of\s+["\']filler\s+text["\']$', clause):
        return {'kind': 'first-line-wider'}
    if re.match(r'^there\s+are\s+at\s+least\s+two\s+lines\s+of\s+["\']filler\s+text["\']\s+below$', clause) or \
       re.match(r'^there\s+should\s+be\s+two\s+lines\s+below$', clause):
        return {'kind': 'first-line-wider', 'variant': 'line-count', 'count': 2}
    if m := re.match(rf'^the\s+["\']filler\s+text["\']\s+extends\s+beyond\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'text-in-box', 'color': m.group(1), 'variant': 'overflow'}
    if m := re.match(rf'^the\s+{COLOR}\s+box\s+below\s+is\s+above\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'line-below', 'variant': 'above', 'colorA': m.group(1), 'colorB': m.group(2)}
    if m := re.match(rf'^there\s+is\s+vertical\s+white\s+space\s+between\s+the\s+(bottom|top)\s+of\s+the\s+{COLOR}\s+line\s+and\s+the\s+(top|bottom)\s+of\s+the\s+{COLOR}\s+square$', clause):
        return {'kind': 'line-below', 'variant': 'gap-below' if m.group(1) == 'bottom' else 'gap-above',
                'colorB': m.group(2), 'colorA': m.group(4)}
    if m := re.match(rf'^the\s+{COLOR}\s+and\s+{COLOR}\s+boxes\s+below\s+are\s+the\s+same\s+height\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+\1\s+box$', clause):
        return {'kind': 'slant-pair', 'variant': 'same-height-marker', 'colorA': m.group(1), 'colorB': m.group(2)}
    if m := re.match(rf'^there\s+is\s+a\s+{COLOR}\s+box\s+below\.\s+it\s+is\s+recommended\s+that\s+the\s+\1\s+box\s+is\s+the\s+same\s+height\s+as\s+one\s+of\s+the\s+{COLOR}\s+boxes\s+but\s+it\s+is\s+not\s+required$', clause):
        return {'kind': 'line-below', 'variant': 'has-box', 'colorA': m.group(1)}
    if m := re.match(rf'^there\s+is\s+a\s+(?:{COLOR}\s+)?(?:box|square)\s+in\s+the\s+upper-(left|right)\s+corner\s+of\s+(?:the|an)\s+{COLOR}\s+(?:box|square)\s+and\s+(?:there\s+is\s+)?a\s+(?:{COLOR}\s+)?marker\s+bullet\s+on\s+the\s+\2-hand\s+side\s+of\s+(?:the|both)\s+(?:boxes|squares)$', clause):
        return {k: v for k, v in {'kind': 'text-in-box', 'variant': 'corner-marker',
                                  'colorA': m.group(1) or 'black', 'side': m.group(2),
                                  'color': m.group(3), 'bulletColor': m.group(4)}.items() if v}
    if re.match(r'^the\s+bottom\s+of\s+all\s+[\'"]l[\'"]s\s+are\s+aligned$', clause):
        return {'kind': 'text-in-box', 'variant': 'bottoms-aligned'}
    if m := re.match(rf'^there\s+should\s+be\s+four\s+identical\s+{COLOR}\s+boxes\s+in\s+the\s+{COLOR}\s+block\s+below,\s+all\s+the\s+same\s+size,\s+each\s+one\s+a\s+little\s+lower\s+down\s+on\s+the\s+line,\s+in\s+a\s+step\s+pattern$', clause):
        return {'kind': 'text-in-box', 'variant': 'step-boxes', 'colorA': m.group(1), 'color': m.group(2), 'count': 4}
    if m := re.match(rf'^the\s+{COLOR}\s+(?:squares\s+and\s+{COLOR}\s+rectangles|and\s+{COLOR}\s+boxes)\s+(?:have|are)\s+the\s+same\s+height$', clause):
        return {'kind': 'text-in-box', 'variant': 'inner-same-height', 'colorA': m.group(1), 'color': m.group(2) or m.group(3)}
    if m := re.match(rf'^the\s+{COLOR}\s+rectangle\s+is\s+just\s+tall\s+enough\s+to\s+contain\s+the\s+bottommost\s+small\s+filled\s+{COLOR}\s+square\s+and\s+the\s+uppermost\s+small\s+filled\s+\2\s+square$', clause):
        return {'kind': 'text-in-box', 'variant': 'tight-wrap', 'color': m.group(1), 'colorA': m.group(2)}
    if m := re.match(rf'^there\s+is\s+space\s+between\s+bottom\s+of\s+the\s+first\s+line\s+of\s+["\']fille[rt]\s+text["\']\s+and\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'text-in-box', 'variant': 'space-above-box', 'color': m.group(1)}
    # Fonts & white-space
    if re.match(r'^there\s+are\s+two\s+boxes\s+on\s+the\s+page,\s+they\s+are\s+the\s+same\s+height\s+and\s+the\s+top\s+of\s+both\s+boxes\s+line\s+up$', clause) or \
       re.match(r'^the\s+2\s+squares\s+have\s+the\s+same\s+height\s+and\s+if\s+their\s+tops\s+line\s+up$', clause):
        return {'kind': 'slant-pair', 'variant': 'same-height-tops'}
    if re.match(r'^there\s+are\s+two\s+boxes\s+on\s+the\s+page,\s+they\s+are\s+the\s+same\s+height,\s+the\s+top\s+of\s+both\s+boxes\s+line\s+up\s+and\s+one\s+box\s+slants\s+to\s+one\s+side$', clause):
        return {'kind': 'slant-pair', 'variant': 'slant-tops'}
    if re.match(r'^the\s+boxes\s+below\s+are\s+the\s+same\s+size\s+and\s+the\s+bottom\s+box\s+has\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side$', clause):
        return {'kind': 'slant-pair', 'variant': 'same-size-bottom-marker'}
    if re.match(r'^the\s+boxes\s+below\s+are\s+the\s+same\s+size\s+or\s+the\s+left\s+box\s+is\s+bigger\s+than\s+the\s+right$', clause):
        return {'kind': 'slant-pair', 'variant': 'left-ge-right'}
    if m := re.match(rf'^the\s+{COLOR}\s+box\s+is\s+the\s+same\s+width\s+or\s+wider\s+than\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'slant-pair', 'variant': 'wider-or-equal', 'colorA': m.group(1), 'colorB': m.group(2)}
    if re.match(r'^the\s+["\']filler\s+text["\']\s+below\s+is\s+slanted\s+to\s+one\s+side$', clause):
        return {'kind': 'painted-font', 'mode': 'italic'}
    if re.match(r'^either\s+there\s+is\s+a\s+slanted\s+box\s+below\s+or\s+a\s+letter\s+["\']x["\']\s+slanted\s+to\s+one\s+side$', clause):
        return {'kind': 'painted-font', 'mode': 'italic'}
    if re.match(r'^there\s+is\s+a\s+box\s+below\s+and\s+the\s+right\s+half\s+is\s+the\s+same\s+height\s+or\s+shorter\s+than\s+the\s+left\s+half$', clause):
        return {'kind': 'text-in-box', 'variant': 'right-half-le'}
    if re.match(r'^every\s+x\s+in\s+the\s+string\s+below\s+should\s+be\s+bigger\s+than\s+the\s+previous\s+x$', clause):
        return {'kind': 'text-in-box', 'variant': 'monotonic-grow'}
    if re.match(r'^the\s+darkness\s+of\s+the\s+below\s+lines\s+are\s+from\s+light\s+to\s+dark\.\s+each\s+line\s+needs\s+to\s+be\s+either\s+darker\s+than\s+or\s+as\s+dark\s+as\s+its\s+previous\s+line$', clause):
        return {'kind': 'first-line-wider', 'variant': 'weight-monotonic'}


@rule('clause', 1350)
def r2_bidi_and_first_line(clause: str) -> dict | None:
    # First-line
    if m := re.match(rf'^the\s+following\s+lines\s+should\s+all\s+be\s+{COLOR}$', clause):
        return {'kind': 'first-line-color', 'color': m.group(1), 'scope': 'all'}
    if re.match(r'^the\s+next\s+three\s+boxes\s+should\s+look\s+identical$', clause):
        return {'kind': 'lines-same', 'count': 3}
    if m := re.match(rf'^the\s+text\s+should\s+have\s+a\s+solid\s+{COLOR}\s+border$', clause):
        return {'kind': 'text-in-box', 'color': m.group(1), 'variant': 'instruction-border'}
    if m := re.match(rf'^this\s+should\s+have\s+a\s+{COLOR}\s+background$', clause):
        return {'kind': 'text-in-box', 'color': m.group(1), 'variant': 'instruction-bg'}
    if m := re.match(rf'^this\s+sentence\s+is\s+{COLOR}\s+and\s+if\s+there\s+is\s+no\s+red\s+below$', clause):
        return {'kind': 'text-in-box', 'color': m.group(1), 'variant': 'instruction-text-color'}
    if re.match(r'^there\s+is\s+a\s+box\s+below\s+and\s+the\s+word\s+["\']fail["\']\s+is\s+not\s+visible$', clause):
        return {'kind': 'text-in-box', 'variant': 'box-no-fail', 'color': 'green'}
    # Bidi
    if re.match(r'^the\s+["\']filler\s+text["\']\s+below\s+has\s+a\s+list\s+marker\s+on\s+the\s+right\s+side$', clause):
        return {'kind': 'text-ink', 'needle': 'filler text', 'bullet': 'right'}
    if re.match(r'^the\s+lines\s+below\s+should\s+be\s+identical,\s+(?:except|ignoring)\s+whitespace$', clause):
        return {'kind': 'painted-font', 'variant': 'lines-text-equal'}
    if re.match(r'^the\s+lines\s+below\s+should\s+be\s+aligned\s+as\s+specified,\s+and\s+end\s+with\s+an\s+exclamation\s+mark$', clause):
        return {'kind': 'painted-font', 'variant': 'bidi-direction-002'}
    if re.match(r'^the\s+word\s+above\s+should\s+be\s+right-aligned\s+on\s+the\s+page\s+and\s+end\s+with\s+an\s+exclamation\s+mark$', clause):
        return {'kind': 'painted-font', 'variant': 'above-right-excl'}
    if m := re.match(r'^the\s+list\s+should\s+be\s+(left|right)-aligned\s+and\s+have\s+a\s+bullet\s+to\s+the\s+right\s+of\s+each\s+item$', clause):
        return {'kind': 'align-right', 'variant': 'bidi-list', 'side': m.group(1)}
    if re.match(r'^the\s+list\s+should\s+have\s+a\s+bullet\s+to\s+the\s+right\s+of\s+each\s+item,\s+and\s+the\s+text\s+in\s+each\s+item\s+should\s+be\s+centered$', clause):
        return {'kind': 'align-right', 'variant': 'bidi-list', 'side': 'center'}
    if re.match(r'^the\s+list\s+should\s+have\s+a\s+bullet\s+to\s+the\s+right\s+of\s+each\s+item,\s+and\s+the\s+text\s+in\s+each\s+item\s+should\s+be\s+justified:\s+the\s+text\s+should\s+line\s+up\s+with\s+the\s+box\s+edges\s+on\s+both\s+the\s+left\s+and\s+right\s+sides$', clause):
        return {'kind': 'align-right', 'variant': 'bidi-list', 'side': 'justify'}
    if m := re.match(rf'^the\s+first\s+line\s+of\s+["\']filler\s+text["\'](?:\s+below)?\s+has\s+an?\s+{COLOR}\s+border\s+on\s+(?:the|its)\s+right,\s+and\s+the\s+last\s+line\s+of\s+["\']filler\s+text["\']\s+has\s+an?\s+{COLOR}\s+border\s+on\s+(?:the|its)\s+left$', clause):
        return {'kind': 'text-in-box', 'variant': 'rtl-borders', 'colorA': m.group(1), 'colorB': m.group(2)}
    if re.match(r'^you\s+should\s+see\s+three\s+solid\s+rectangles\s+below,\s+forming\s+a\s+band$', clause):
        return {'kind': 'text-in-box', 'variant': 'three-band'}
    if re.match(r'^you\s+should\s+see\s+a\s+longer\s+arabic\s+word\s+to\s+the\s+left,\s+and\s+a\s+shorter\s+one\s+to\s+the\s+right$', clause):
        return {'kind': 'edge-letter', 'variant': 'left-longer-than-right'}
