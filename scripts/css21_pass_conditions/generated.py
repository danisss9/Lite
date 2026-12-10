"""Lane R5: generated content, counters, quotes, lists and markers, first-letter, selectors
(including the dynamic-pseudo-class interaction protocol), cascade and syntax."""
import re

from .core import COLOR, rule


TEXT_COLOR = re.compile(rf"^the\s+[\"']filler\s+text[\"'](?:\s+below)?\s+is\s+{COLOR}$")
MARKER_BULLET = re.compile(
    rf'^there\s+is\s+(?:a\s+filled\s+{COLOR}\s+square|a\s+(?:box|square)(?:\s+below)?)\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+(?:box|square)$'
    rf'|^there\s+is\s+a\s+(?:box|square)\s+below\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+(?:box|square)$')
ROUND_DOT = re.compile(r'^there\s+is\s+a\s+single\s+round\s+dot\s+below$')
THIS_LINE_COLOR = re.compile(
    rf'^this\s+(?:line|link|text|sentence|paragraph)\s+should\s+be\s+{COLOR}(?:\.?\s*\([^)]*\))?$'
    rf'|^this\s+(?:sentence|text)\s+should\s+(?:also\s+)?be\s+{COLOR}$')
FIRST_LINE_MARKER = re.compile(
    rf'^the\s+(?:text\s+below|first\s+line\s+of\s+text)\s+has\s+a\s+(?:{COLOR}\s+)?(?:square\s+)?bullet'
    rf'(?:\s+and\s+the\s+second\s+line\s+of\s+text\s+flows\s+below\s+that(?:\s+{COLOR})?\s+(?:square\s+)?bullet)?$')
MARKER_ITS = re.compile(
    rf'^there\s+is\s+(?:a\s+filled\s+{COLOR}\s+square|a\s+(?:box|square))(?:\s+below)?'
    r'\s+and\s+(?:there\s+is\s+a|a)\s+marker\s+bullet\s+on\s+its\s+left-hand\s+side$')
BULLET_BESIDE = re.compile(
    rf'^a\s+bullet\s+\(filled-in\s+circle\)\s+must\s+(?:appear\s+)?to\s+the\s+(left|right)\s+of\s+a\s+(?:{COLOR}\s+)?square'
    rf'(?:,\s+and\s+the\s+bullet\s+probably\s+should\s+not\s+appear\s+above\s+the\s+black\s+line)?$'
    rf'|^there\s+must\s+be\s+a\s+bullet\s+\(filled-in\s+circle\)\s+above\s+a\s+{COLOR}\s+bar$'
    rf'|^there\s+must\s+be\s+a\s+{COLOR}\s+rectangle\s+below,\s+preceded\s+by\s+a\s+{COLOR}\s+bullet$')
BAR_STACK = re.compile(
    rf'^there\s+must\s+be\s+a\s+{COLOR}\s+bar\s+stacked\s+on\s+top\s+of\s+a\s+{COLOR}\s+bar$')
TEXT_MARKER = re.compile(
    rf'^there\s+is\s+a\s+number\s+[\'"]([\d-]+)[\'"]\s+below\s+and\s+there\s+is\s+a\s+ma[kr]er\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+number$')
NUMBERS_ARE = re.compile(
    r"^there\s+is\s+a\s+number\s+[\'\"](-?\d+)[\'\"]\s+below$"
    r"|^the\s+numbers?\s+[\'\"](-?\d+(?:\s+-?\d+)*)[\'\"](?:,\s*[\'\"](-?\d+)[\'\"])?(?:\s*(?:,\s*)?and\s*[\'\"](-?\d+)[\'\"])?"
    r"\s+(?:is|are|appear)\s+(?:vertically\s+)?below(?:\s+in\s+the\s+same\s+order)?$")
NUMBERS_ORDERED = re.compile(r'^the\s+numbers\s+below\s+are\s+ordered,\s+from\s+top\s+to\s+bottom,\s*(.+)$')
NUMBER_QUOTES = re.compile(r'[\'"](-?\d+)[\'"]')
FIRST_LETTER = re.compile(
    rf'^the\s+first\s+letter\s+of\s+this\s+paragraph(?:,\s+and\s+only\s+that\s+one,)?\s+should\s+be\s+{COLOR}'
    r'(?:\s+\.\s+if\s+this\s+precise\s+combination.*)?$')
TEXT_ALL_COLOR = re.compile(
    rf'^the\s+following\s+lines\s+should\s+all\s+be\s+{COLOR}\s+\(assuming[^)]*\)?$'
    rf'|^all\s+the\s+characters\s+below\s+are\s+{COLOR}$')


def numbers_check(clause: str) -> dict | None:
    """Counter/list numbers whose presence is readable from the layout tree's text
    (content-generated text is layout text; list markers painted by the drawer are not,
    and those cases report unsupported, never a pass)."""
    if m := NUMBERS_ARE.match(clause):
        quoted = m.group(1) or m.group(2) or ''
        needles = quoted.split() if ' ' in quoted else [g for g in (m.group(1), m.group(2), m.group(3), m.group(4)) if g]
        if not needles:
            return None
        return {'kind': 'numbers-present', 'needles': needles,
                'ordered': 'vertically' in clause or 'same order' in clause}
    if m := NUMBERS_ORDERED.match(clause):
        needles = NUMBER_QUOTES.findall(m.group(1))
        if len(needles) < 2:
            return None
        return {'kind': 'numbers-present', 'needles': needles, 'ordered': True}
    return None


INTERACTION_STATES = (('is hovered over', 'hover'), ('is activated', 'active'), ('has focus', 'focus'))


DYNAMIC_SUBJECTS = {'link in the next paragraph': 'link', 'link below': 'link', 'next paragraph': 'next'}
DYNAMIC_STATES = {'on :hover': 'hover', "when it's activated": 'active', 'when it has focus': 'focus'}


def link_interaction_check(text: str) -> dict | None:
    """The interaction sentences whose subject is not a "Filler Text" element: the link whose
    own text is the instruction (c21-*-ln-000, c21-pseu-*-000), "the link/next paragraph
    should have a <colour> background and <colour> text on :hover", the focus messages of
    focus-pseudo-class-00x, and "it should go bold" (each subject hovered in turn)."""
    link = {'anchor': 'link'}
    if m := re.fullmatch(r'while you are (hovering over|activating) this link, it should go green'
                         r'(?:\. check that once you have stopped activating it, it goes (blue) again)?', text):
        spec = {'action': 'hover' if m.group(1) == 'hovering over' else 'active', 'subject': 'link'}
        if m.group(2):
            spec['rest'] = m.group(2)
        return {'kind': 'text-color', 'color': 'green', **link, 'interaction': spec}
    if text == 'if you focus this link, it should go green':
        return {'kind': 'text-color', 'color': 'green', **link, 'interaction': {'action': 'focus', 'subject': 'link'}}
    if text == 'whatever you do to this link, it should stay green. (hover, focus, activate, follow)':
        # Following an href="" link reloads the same document: the at-rest render.
        return {'kind': 'text-color', 'color': 'green', **link,
                'interaction': {'action': 'every', 'subject': 'link', 'rest': 'same'}}
    if text == ('this sentence should be green. check that it remains green after you click it. '
                'note: the link should turn red while clicked'):
        return {'kind': 'text-color', 'color': 'green', 'anchor': 'a-element',
                'interaction': {'action': 'active', 'subject': 'a-element', 'rest': 'after'}}
    if m := re.fullmatch(r'the (link in the next paragraph|link below|next paragraph) should have a (\w+) '
                         r'(background color|text color) and a (\w+) (text color|background color|font weight) '
                         r"(on :hover|when it's activated|when it has focus)", text):
        subject = DYNAMIC_SUBJECTS[m.group(1)]
        spec = {'action': DYNAMIC_STATES[m.group(6)], 'subject': subject}
        colours = {m.group(3): m.group(2), m.group(5): m.group(4)}
        if m.group(5) == 'font weight':
            if m.group(4) != 'bold' or m.group(3) != 'text color':
                return None
            return {'kind': 'text-color', 'color': m.group(2), 'anchor': subject, 'interaction': {**spec, 'bolder': True}}
        return {'kind': 'text-on-background', 'color': colours['text color'], 'boxColor': colours['background color'],
                'anchor': subject, 'interaction': spec}
    if re.fullmatch(r'enter in the text field below .* a message in green should then have appeared on its '
                    r'right-hand side indicating that such text field has received focus\. .*', text):
        return {'kind': 'text-color', 'color': 'green', 'needle': 'focus received by text field',
                'interaction': {'action': 'focus', 'subject': 'focusable'}}
    if re.fullmatch(r'with the pointing device .* activate the radio button below\. the words "text sample" on its '
                    r'right-hand side should then have become highlighted in yellow\. .*', text):
        return {'kind': 'text-on-background', 'boxColor': 'yellow', 'needle': 'text sample',
                'interaction': {'action': 'focus', 'subject': 'focusable'}}
    bold = None
    if text == 'when you hover over this text it should go bold: test test |' or \
            text == 'when you hover over these lines they should go bold:':
        bold = 'test test'
    elif text == 'test passes if each "text sample" becomes bold when hovering over it':
        bold = 'text sample'
    if bold:
        return {'kind': 'bolder', 'needle': bold, 'interaction': {'action': 'hover', 'subject': bold, 'each': True}}
    return None


@rule('sentence', 10)
def interaction_check(sentence: str) -> dict | None:
    """CSS 2.1 5.11.3: a stated condition that holds in a dynamic state ("turns green when it
    is hovered over"). The harness drives the real input pipeline of a headless window —
    pointer move, button press (released off the subject), Tab to focus — and judges the
    stated check in that state; the at-rest render must not already satisfy it ("changes
    to", "turns"), or must show the stated rest colour ("initially black ... returns to
    black"). Only whole sentences naming the "Filler Text" subject and one state match."""
    text = ' '.join(sentence.lower().split()).rstrip('.')
    if check := link_interaction_check(text):
        return check
    subject = {'needle': 'filler text'}
    if m := re.fullmatch(r'test passes if the "filler text" below (?:changes to|turns) green (?:when|while) '
                         r'(?:the text|it|the element containing the text) (is hovered over|is activated|has focus)', text):
        action = dict(INTERACTION_STATES)[m.group(1)]
        return {'kind': 'text-color', 'color': 'green', **subject, 'interaction': {'action': action, 'subject': 'filler text'}}
    if m := re.fullmatch(r'test passes if (hovering over|activating) the "filler text" below changes the text color to green', text):
        action = 'hover' if m.group(1) == 'hovering over' else 'active'
        return {'kind': 'text-color', 'color': 'green', **subject, 'interaction': {'action': action, 'subject': 'filler text'}}
    if re.fullmatch(r'test passes if the "filler text" below is initially black, when it is activated it turns green, '
                    r'and it returns to black when it is deactivated', text):
        return {'kind': 'text-color', 'color': 'green', **subject,
                'interaction': {'action': 'active', 'subject': 'filler text', 'rest': 'black'}}
    if re.fullmatch(r'test passes if the "filler text" below is green when it is hovered over and activated', text):
        return {'kind': 'text-color', 'color': 'green', **subject, 'interaction': {'action': 'hover-active', 'subject': 'filler text'}}
    if m := re.fullmatch(r'test passes if there is a box around the "filler text" below when the text '
                         r'(is hovered over|is activated|has focus)', text):
        action = dict(INTERACTION_STATES)[m.group(1)]
        return {'kind': 'no-ring', 'variant': 'present', **subject, 'interaction': {'action': action, 'subject': 'filler text'}}
    return None


@rule('clause', 120)
def text_color(clause: str) -> dict | None:
    if m := TEXT_COLOR.match(clause):
        return {'kind': 'text-color', 'color': m.group(1)}


@rule('clause', 270)
def marker_bullet(clause: str) -> dict | None:
    if m := MARKER_BULLET.match(clause):
        return {'kind': 'marker-bullet', 'color': m.group(1)}


@rule('clause', 300)
def round_dot(clause: str) -> dict | None:
    if ROUND_DOT.match(clause):
        return {'kind': 'round-dot'}


@rule('clause', 330)
def this_line_color(clause: str) -> dict | None:
    if m := THIS_LINE_COLOR.match(clause):
        return {'kind': 'text-color', 'color': m.group(1), 'anchor': 'instruction'}


@rule('clause', 430)
def first_line_marker(clause: str) -> dict | None:
    if m := FIRST_LINE_MARKER.match(clause):
        # Only the longer sentence states the second line's flow; the plain "has a square
        # bullet" family is satisfied by a single line whose bullet starts it.
        check = {'kind': 'first-line-marker', 'color': m.group(1)}
        if 'second line of text flows below' in clause:
            check['mode'] = 'flow-below'
        return {k: v for k, v in check.items() if v}


@rule('clause', 440)
def marker_its(clause: str) -> dict | None:
    if MARKER_ITS.match(clause):
        return {k: v for k, v in {'kind': 'marker-bullet', 'color': MARKER_ITS.match(clause).group(1)}.items() if v}


@rule('clause', 460)
def bullet_beside(clause: str) -> dict | None:
    if m := BULLET_BESIDE.match(clause):
        if m.group(1):  # bullet to the left/right of a square
            return {'kind': 'bullet-beside', 'side': m.group(1)}
        if m.group(3):  # bullet above a bar
            return {'kind': 'bullet-beside', 'side': 'above', 'color': m.group(3)}
        return {'kind': 'marker-bullet', 'color': m.group(4), 'bulletColor': m.group(5)}


@rule('clause', 470)
def bar_stack(clause: str) -> dict | None:
    if m := BAR_STACK.match(clause):
        return {'kind': 'bar-stack', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 480)
def text_marker(clause: str) -> dict | None:
    if m := TEXT_MARKER.match(clause):
        return {'kind': 'text-marker', 'needle': m.group(1)}


@rule('clause', 490)
def rule_numbers_check(clause: str) -> dict | None:
    if check := numbers_check(clause):
        return check


@rule('clause', 720)
def first_letter(clause: str) -> dict | None:
    if m := FIRST_LETTER.match(clause):
        return {'kind': 'first-letter-color', 'color': m.group(1)}


@rule('clause', 860)
def text_all_color(clause: str) -> dict | None:
    if m := TEXT_ALL_COLOR.match(clause):
        return {'kind': 'text-color', 'color': m.group(1), 'scope': 'following'}


@rule('clause', 950)
def painted_only(clause: str) -> dict | None:
    if re.match(r'^there\s+are\s+only\s+quotes\s+below$', clause):
        return {'kind': 'painted-only'}


@rule('clause', 960)
def painted_only_2(clause: str) -> dict | None:
    if m := re.match(r'^only\s+the\s+words?\s+["\'](.+?)["\']\s+app(?:ear|ears)(?:\s+in\s+the\s+box\s+below)?$', clause):
        return {'kind': 'painted-only', 'needles': m.group(1).split()}


@rule('clause', 1010)
def text_color_pairs(clause: str) -> dict | None:
    # --- text-anchor tranche: named text elements each carry their own stated colour. ---
    if m := re.match(rf'^below,\s+the\s+left\s+["\'](.+?)["\']\s+is\s+{COLOR}\s+and\s+the\s+right\s+["\'](.+?)["\']\s+is\s+{COLOR}$', clause):
        return {'kind': 'text-color-pairs', 'needles': [m.group(1), m.group(3)], 'colors': [m.group(2), m.group(4)]}


@rule('clause', 1020)
def text_color_pairs_2(clause: str) -> dict | None:
    if m := re.match(rf'^below\s+the\s+upper\s+["\'](.+?)["\']\s+is\s+{COLOR}\s+and\s+the\s+lower\s+["\'](.+?)["\']\s+is\s+{COLOR}$', clause):
        return {'kind': 'text-color-pairs', 'needles': [m.group(1), m.group(3)], 'colors': [m.group(2), m.group(4)], 'ordered': True}


@rule('clause', 1030)
def text_color_2(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+["\']filler\s+text["\']\s+below\s+is\s+{COLOR}\.\s+do\s+not\s+navigate\s+the\s+link(?:\.\s+note:.*)?$', clause):
        # ":link must match" — the sentence's colour clause is the stated condition; the
        # navigation warning is a precondition of the manual variant, not the condition.
        return {'kind': 'text-color', 'color': m.group(1)}


@rule('clause', 1040)
def first_letter_color(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+letter\s+["\']([a-z])["\']\s+below\s+is\s+{COLOR}$', clause):
        return {'kind': 'first-letter-color', 'color': m.group(2)}


@rule('clause', 1050)
def first_letter_color_2(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+letter\s+["\']([a-z])["\']\s+in\s+the\s+["\']filler\s+text["\']\s+below\s+is\s+{COLOR}$', clause):
        return {'kind': 'first-letter-color', 'color': m.group(2)}


@rule('clause', 1210)
def text_in_corner(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+["\']filler\s+text["\']\s+appears\s+in\s+the\s+top\s+left\s+corner\s+of\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'text-in-corner', 'color': m.group(1)}


@rule('clause', 1220)
def box_beside_text(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+is\s+a\s+{COLOR}\s+box\s+on\s+the\s+left\s+side\s+of\s+the\s+words\s+["\']filler\s+text["\']$', clause):
        return {'kind': 'box-beside-text', 'color': m.group(1)}


@rule('clause', 1230)
def hanging_indent(clause: str) -> dict | None:
    if re.match(rf'^the\s+second\s+line\s+of\s+text\s+in\s+the\s+{COLOR}\s+box\s+is\s+shifted\s+to\s+the\s+left\s+and\s+is\s+underneath\s+the\s+bullet$', clause):
        return {'kind': 'hanging-indent'}


# --- Batch 7 route lane R5: the route queue's generated-content, list, selector and cascade
# --- sentences. Each template reads one whole stated sentence (lowercased, whitespace
# --- collapsed, trailing full stop dropped) and marks its check 'routeQueue', so it supersedes
# --- the reviewed manual-pending fallback (see gen_css21_pass_conditions.route_queue_check).

def _r5(check: dict) -> dict:
    return {**check, 'routeQueue': True}


# Paint-log readings: the stated glyphs are exactly the painted ones (list markers and generated
# content are painted text; a bitmap cannot read which letter a marker is).
R5_PAINTED_EXACT = {
    'test passes if there is are the numbers "01." below': ['01.'],
    "test passes if there is a lowercase letter 'i.' below": ['i.'],
    "test passes if there is an uppercase letter 'i.' below": ['I.'],
    'test passes if there is a greek letter "α." below': ['α.'],
    'test passes if there is an armenian character "ա." or "ա." below': ['ա.', 'Ա.'],
    'test passes if there is a georgian character "ა." below': ['ა.'],
    'test passes if the letters "aa." are below': ['AA.'],
    'test passes if there are three instances of the word \'pass\' below. if there are any additional '
    'characters below this test fails': ['PASS PASS PASS'],
    'test passes if only the words "filler text" or the word "generated" appear below. if both "filler text" '
    'and "generated" are present the test fails': ['Filler Text', 'GENERATED'],
    'test passes if there are squares "■" and "■.■" in the box below': ['■ ■.■'],
    'test passes if below there are 6 groups of: filled in box, period, filled in box': ['■.■ ■.■ ■.■ ■.■ ■.■ ■.■'],
}
# The case words of these sentences are part of the condition ("an uppercase letter 'I.'"), and
# the sentence is lowercased before the lookup, so the table states the needle's authored case.


def r5_route_check(text: str) -> dict | None:
    """The R5 route-queue sentences, read whole (see the table above for the paint-log ones)."""
    if (needles := R5_PAINTED_EXACT.get(text)) is not None:
        check = {'kind': 'painted-exact', 'needles': needles}
        if 'in the box below' in text:
            check['shape'] = 'box'
        return _r5(check)
    if text == 'test passes if box below is empty':
        return _r5({'kind': 'painted-exact', 'needles': [''], 'shape': 'box'})
    if text == 'test passes if there is a sentence above which says "the test has passed."':
        return _r5({'kind': 'painted-exact', 'needles': ['The test has passed.'], 'variant': 'above'})
    if text == 'the numbers [1, 2, 3, 4] below must be in ascending order':
        return _r5({'kind': 'painted-exact', 'needles': ['1234'], 'variant': 'digits'})
    if text in ('test passes if the text in the two columns is the same',
                'test passes if the numbering in the two columns is the same'):
        return _r5({'kind': 'marker-text-match'})
    if text == 'the two columns of numbers should be identical':
        return _r5({'kind': 'painted-columns', 'count': 2})
    if text == 'test passes if there is a number on the left side of the words "filler text"':
        return _r5({'kind': 'marker-left', 'variant': 'number'})
    if text == 'test passes if there is no character or bullet to the left of the text "filler text"':
        return _r5({'kind': 'marker-left', 'variant': 'none'})
    if text == "test passes if the letter 'i' in the list below is either left or right aligned":
        return _r5({'kind': 'marker-aligned', 'needles': ['I.', 'II.', 'III.']})
    if text == 'test passes if the characters in the blue box exactly match the characters in the orange box':
        return _r5({'kind': 'boxes-text-match', 'colorA': 'blue', 'colorB': 'orange'})
    if text == 'test passes if there is the word "pass" below and there is a marker bullet on the left-hand side of the word':
        return _r5({'kind': 'text-marker', 'needle': 'pass'})
    if text == "test passes if there is a 'disc' list item marker below":
        return _r5({'kind': 'round-dot'})
    if text == 'test passes if the text has a blue background and the marker has an orange background':
        return _r5({'kind': 'marker-background', 'boxColor': 'blue', 'colorB': 'orange'})
    if m := re.fullmatch(r'test passes if the "filler text" below is (\w+) and if there is a (\w+) marker bullet on '
                         r'(?:the left-hand side of the text|its left-hand side)', text):
        if m.group(1) == m.group(2):
            return _r5({'kind': 'text-color-marker', 'color': m.group(1)})
    if m := re.fullmatch(rf'this (?:should be|line should be all) {COLOR}', text):
        # The instruction line is itself the subject (§4.1.3 identifiers, §4.3.6 colours):
        # every repeat of the line is read. 'near': §4.3.6 leaves a percentage channel's rounding
        # to the UA (color-000's rgb(0%, 49.99%, 0%) is green at 127 or 128).
        return _r5({'kind': 'text-color', 'color': m.group(1), 'anchor': 'instruction', 'variant': 'near'})
    if text == 'test passes if the quote and the letter "f" of the "filler text" below is green':
        return _r5({'kind': 'first-letter-color', 'color': 'green'})
    if text == 'test passes if there is a hollow green box below':
        return _r5({'kind': 'hollow-shape', 'color': 'green'})
    if m := re.fullmatch(r'test passes if there is a filled (box|square) below', text):
        return _r5({'kind': 'filled-shape', 'shape': m.group(1)})
    if text == 'test passes if the box below is not slanted to one side':
        return _r5({'kind': 'one-shape', 'shape': 'box'})
    if text == 'test passes if there is a green bar across the page and no red':
        return _r5({'kind': 'page-bar', 'color': 'green'})
    if relations := R5_FIGURES.get(text):
        return _r5({'kind': 'figure-layout', 'needles': relations})
    return None


# "To pass, there must be a blue bullet (filled-in circle) to the left outside edge of a grey
# box …": each sentence names its figures (bullets, letters, the box, bars, squares) and their
# relations; 'figure-layout' finds exactly one of each named figure and checks every relation.
# Grammar: '<figure> <relation> <figure>', a figure being '<colour> bullet|letter|box|bar|square',
# 'bullet' (any colour), '<colour>|<colour> bullet' (either), or 'page'; 'no-red' forbids failure red.
R5_FIGURES = {
    'to pass, there must be a bullet (filled-in circle) visible which should appear alongside the green bar to the '
    'left, and there must not not be any red in this page':
        ['bullet left-of green bar', 'no-red'],
    'to pass, there must be a bullet (filled-in circle) to the right of a square':
        ['bullet right-of blue square'],
    'to pass, there must be a bullet (filled-in circle) to the left of the page, and a square to the right of the page':
        ['bullet at-left page', 'blue square at-right page'],
    'to pass, there must be a blue bullet (filled-in circle) to the left outside edge of a grey box. also, there must '
    'be a yellow bullet to the left inside edge of the grey box, with a yellow letter to the right of the yellow '
    'bullet, and there must be a blue letter below the yellow bullet, within the grey box':
        ['blue bullet outside-left grey box', 'yellow bullet inside-left grey box', 'yellow letter right-of yellow bullet',
         'blue letter below yellow bullet', 'blue letter inside grey box'],
    'to pass, there must be a blue bullet (filled-in circle) to the inside left edge of a grey box, below which must '
    'be a yellow letter, with a yellow bullet to the left (positioned outside of the grey box) of the yellow letter. '
    'below the yellow letter, there must be a blue letter':
        ['blue bullet inside-left grey box', 'yellow letter below blue bullet', 'yellow bullet left-of yellow letter',
         'yellow bullet outside-left grey box', 'blue letter below yellow letter'],
    'to pass, there must be a blue bullet (filled-in circle) to the inside left edge of a grey box, below which must '
    'be a yellow bullet and a yellow letter to the right of that yellow bullet. below the yellow bullet, there must '
    'be a blue letter':
        ['blue bullet inside-left grey box', 'yellow bullet below blue bullet', 'yellow letter right-of yellow bullet',
         'blue letter below yellow bullet'],
    'to pass, there must be either a blue or yellow bullet (filled-in circle) to the outside left edge of a grey box, '
    'with a yellow letter to the right of that bullet. there must also be a blue letter below the yellow letter':
        ['blue|yellow bullet outside-left grey box', 'yellow letter right-of blue|yellow bullet',
         'blue letter below yellow letter'],
    'to pass, there must be blue bullet (filled-in circle) to the outside left edge of a grey box. inside the grey '
    'box, there must be a yellow bullet to the left of a yellow letter. there must also be a blue letter to the '
    'right of the yellow letter':
        ['blue bullet outside-left grey box', 'yellow bullet inside grey box', 'yellow bullet left-of yellow letter',
         'yellow letter inside grey box', 'blue letter right-of yellow letter'],
    'to pass, there must a yellow bullet (filled-in circle) to the left outside edge of a grey box. inside the grey '
    'box, there must be a yellow letter to the left of a blue bullet, and a blue letter to the right of the blue '
    'bullet':
        ['yellow bullet outside-left grey box', 'yellow letter inside grey box', 'yellow letter left-of blue bullet',
         'blue bullet inside grey box', 'blue letter right-of blue bullet'],
    'to pass, there must a yellow bullet (filled-in circle) to the inside left edge of a grey box, and a yellow '
    'letter to the right of the yellow bullet. there must also be a blue bullet to the right of the yellow letter, '
    'and a blue letter to the right of the blue bullet':
        ['yellow bullet inside-left grey box', 'yellow letter right-of yellow bullet', 'blue bullet right-of yellow letter',
         'blue letter right-of blue bullet'],
    'to pass, there must be either a blue or yellow bullet (filled-in circle) to the outside left edge of a grey box. '
    'also, there must be a yellow letter to the inside left edge of the grey box, and a blue letter to the right of '
    'a yellow letter':
        ['blue|yellow bullet outside-left grey box', 'yellow letter inside-left grey box',
         'blue letter right-of yellow letter'],
    'there must be a navy rectangle below, with a white bullet inside':
        ['white bullet inside navy box'],
}


@rule('sentence', 5)
def r5_route_sentence(sentence: str) -> dict | None:
    return r5_route_check(' '.join(sentence.lower().split()).rstrip('.').rstrip())
