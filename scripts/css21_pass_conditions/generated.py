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
