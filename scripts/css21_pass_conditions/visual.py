"""Lane R3: borders, backgrounds, outline, colours, visual effects (overflow and scrolling), ui."""
import re

from .core import COLOR, COLOR_NAMES, rule


LINE_STYLE = re.compile(
    rf'^(?:the\s+line\s+below\s+is\s+(dashed|dotted)'
    rf'|there\s+is\s+an?\s+(?:short\s+)?(?:(horizontal|vertical)\s+)?(?:{COLOR}\s+)?(dashed|dotted)\s+(?:{COLOR}\s+)?line(?:\s+below)?)$')
SOLID_LINE = re.compile(
    rf'^(?:the\s+line(?:\s+below)?\s+is\s+(?:solid\s+)?(?:bright\s+)?{COLOR}(?:\s+or\s+shades\s+of\s+{COLOR})?'
    rf'|there\s+is\s+a\s+(?:thin\s+|short\s+)?line(?:\s+below)?'
    rf'|there\s+is\s+a\s+(?:thin\s+|short\s+|solid\s+)?(?:horizontal\s+|vertical\s+)?(?:bright\s+)?{COLOR}\s+line(?:\s+below)?)$')
BORDER_RING = re.compile(
    rf'^(?:the\s+box\s+below\s+has\s+a\s+(dashed|dotted)\s+border'
    rf'|there\s+is\s+a\s+box\s+below\s+with\s+a\s+(dashed|dotted)(?:\s+{COLOR})?\s+border'
    rf'|there\s+is\s+a\s+(dashed|dotted)\s+lined\s+box(?:\s+below)?)$')
OUTLINE_TEXT = re.compile(
    r"^there\s+is\s+a\s+(dashed|dotted)\s+outline\s+that\s+goes\s+around\s+the\s+following\s+[\"']sample\s+text[\"']"
    r'(?:\s+and\s+the\s+[\""]filler\s+text[\""]\s+below)?$')
UNIFORM_RING = re.compile(r'^there\s+is\s+a\s+box\s+below\s+with\s+four\s+sides\s+that\s+are\s+the\s+same\s+width')
DOUBLE_LINE = re.compile(r'^there\s+is\s+a\s+double\s+line\s+below$')
OUTLINE_OVERLAP = re.compile(
    r'^there\s+is\s+a\s+(dashed|dotted)\s+outline\s+that\s+goes\s+around\s+the\s+following\s+["\']sample\s+text["\']'
    r'\s+and\s+the\s+["\']filler\s+text["\']\s+below\s+is\s+overlapped\s+by\s+the\s+outline$')
BORDER_EDGES_DIFFERENT = re.compile(
    r'^there\s+is\s+an\s+outline\s+of\s+a\s+box\s+with\s+each\s+edge\s+looking\s+different\s+from\s+the\s+other\s+edges$')
BORDER_RING_BOX = re.compile(
    rf'^there\s+(?:is\s+a\s+box\s+with\s+a\s+(dashed|dotted|double)(?:\s+{COLOR})?\s+border\s+below'
    rf'|are\s+two\s+boxes\s+with\s+(dashed|dotted|double)(?:\s+{COLOR})?\s+borders\s+below'
    rf'|is\s+a\s+single\s+(dashed|dotted|double)\s+lined\s+box\s+below)$')
LINE_MARKER = re.compile(
    rf'^(?:there\s+is\s+(?:an?\s+)?(?:(dashed|dotted)\s+)?(?:short\s+|thin\s+)?(?:horizontal\s+|vertical\s+)?{COLOR}?\s*line(?:\s+below)?'
    rf'|the\s+line\s+below\s+is(?:\s+(dashed|dotted))?(?:\s+{COLOR})?)'
    r'\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+(?:the\s+left-hand\s+side\s+of\s+the\s+line|its\s+left-hand\s+side)'
    r'(?:\s+\(note\s+the\s+marker\s+bullet\s+does\s+not\s+need\s+to\s+be\s+aligned\s+vertically\s+to\s+any\s+specific\s+position(?:\.?)\))?$')
IMAGE_TILED = re.compile(
    r'^there\s+is\s+a\s+line\s+of\s+cat\s+images(?:,\s+and\s+the\s+image\s+on\s+the\s+right\s+is\s+not\s+cut\s+off)?$'
    r'|^the\s+box\s+below\s+has\s+a\s+cat\s+image\s+repeated\s+across\s+the\s+screen,\s+but\s+not\s+down\s+the\s+screen'
    r'(?:\s+\(there\s+is\s+not\s+a\s+cat\s+on\s+top\s+of\s+a\s+cat\))?$'
    r'|^the\s+box\s+below\s+has\s+a\s+cat\s+image\s+tiled\s+throughout\s+it,\s+and\s+the\s+cat\s+image\s+is\s+not\s+cut\s+off\s+at\s+the\s+bottom'
    r'(?:\s+\(it\s+can\s+appear\s+cut\s+off\s+at\s+the\s+top\))?$'
    r'|^there\s+is\s+a\s+box\s+filled\s+with\s+cat\s+images\s+and\s+the\s+one\s+in\s+the\s+right\s+top\s+corner\s+is\s+not\s+cut\s+off$')
NO_RING = re.compile(
    r'^there\s+are\s+no\s+borders\s+around\s+the\s+text\s+below$'
    r'|^the\s+["\']filler\s+text["\']\s+below\s+has\s+no\s+box\s+around\s+it$'
    r'|^the\s+["\']filler\s+text["\']\s+has\s+no\s+box\s+around\s+it$'
    r'|^there\s+are\s+no\s+lines\s+or\s+boxes\s+around\s+the\s+["\']filler\s+text["\']\s+below$')

# --- Batch 3 (2 November, probe batch three). The scroll-protocol families: the stated
# interaction — scrolling an overflow box or the page — is performed mechanically by the
# harness's two-render protocol (initial render, scroll, render again), so these conditions
# are machine-checked even where the suite flags them "interact". The cat corpus tiles the
# Microsoft cat image (black line art on white) over or behind a colored box; the judges
# read that two-tone ink inside the scroll box's crop.
SCROLL_TEMPLATES = [
    (re.compile(r'^there is a green box below, and when the box is scrolled down, there is a line of cat images at the bottom of the box$'),
     {'kind': 'scroll-cats-bottom', 'scroll': {'to': 'bottom'}}),
    (re.compile(r'^there is a picture of a cat repeated over a green box the box below\. the cat image also needs to move with the scrolling mechanism when scrolled to the right$'),
     {'kind': 'scroll-cats-moved', 'scroll': {'to': 'right'}}),
    (re.compile(r'^the box below is filled with cat images that move when the box is scrolled\. also, after scrolling to the bottom of the box, there is a cat image that is not cut off, and it is centered at the bottom of the box(?: \(there can be additional cat images\))?$'),
     {'kind': 'scroll-cats-moved', 'variant': 'center', 'scroll': {'to': 'bottom-center'}}),
    (re.compile(r'^(?:in the box below, there is a picture of a cat repeated across the bottom of the box|there is a picture of a cat repeated across the bottom of the box below) that moves with the scrollbar when the box is scrolled to the right$'),
     {'kind': 'scroll-cats-bottom-moved', 'scroll': {'to': 'bottom', 'then': 'right'}}),
    (re.compile(r'^(?:scrolling on the box below does not cause the cat image to move|when the box below is scrolled, the cat images do not move)$'),
     {'kind': 'scroll-cats-still', 'scroll': {'to': 'bottom-right'}}),
    (re.compile(r'^there is a box below with cat images across the top\. also, the cat images move when the box is scrolled$'),
     {'kind': 'scroll-cats-top-moved', 'scroll': {'to': 'bottom-right'}}),
    # "…when the box is scrolled DOWN … the cat in the left bottom corner is not cut off": the
    # stated scroll is vertical only. Scrolling right as well removes the left tile column, so
    # no complete cat can sit at the scrollport's left edge (background-046/049/067/072/079/084).
    (re.compile(r'^the box below is filled with cat images, and when the box is scrolled down, the cat images move\. also, the cat in the left bottom corner is not cut off$'),
     {'kind': 'scroll-cats-moved', 'variant': 'left', 'scroll': {'to': 'bottom'}}),
    (re.compile(r'^the box below has a cat image tiled throughout, and when scrolling the box the cat images scroll$'),
     {'kind': 'scroll-cats-moved', 'scroll': {'to': 'bottom-right'}}),
    (re.compile(r'^the box below has a cat image tiled throughout it, and scrolling the box moves the cats as well$'),
     {'kind': 'scroll-cats-moved', 'scroll': {'to': 'bottom-right'}}),
    (re.compile(r'^when the box below is scrolled, the cat images move$'),
     {'kind': 'scroll-cats-moved', 'scroll': {'to': 'bottom-right'}}),
    # Page-level scroll (the viewport scrollbars dragged to their end).
    (re.compile(r'^this page can be scrolled to the words ["\']bottom of page["\']$'),
     {'kind': 'scroll-page-text', 'needle': 'Bottom of page', 'scroll': {'to': 'page-bottom'}}),
    (re.compile(r'^the box (?:below )?can be scrolled to the words ["\']filler text["\']$'),
     {'kind': 'scroll-box-text', 'needle': 'Filler Text', 'scroll': {'to': 'bottom-right'}}),
    (re.compile(r'^after scrolling down(?: and to the right)?, all four edges of (?:a blue square|the blue box) are visible$'),
     {'kind': 'scroll-page-edges-visible', 'color': 'blue', 'scroll': {'to': 'page-bottom-right'}}),
    (re.compile(r'^scroll this document\. a line of blue should remain stuck at the top of the viewport the whole time'
                r'(?:, and there should be no red below, just a block of green)?$'),
     {'kind': 'scroll-page-stuck-top', 'color': 'blue', 'scroll': {'to': 'page-bottom'}}),
    (re.compile(r'^there should be a single purple square at the bottom right of the viewport\. the square should always be '
                r'completely visible, regardless of where you scroll the viewport\. it should not be covered by the scrollbars, if any\.?$'),
     {'kind': 'scroll-page-always-visible', 'color': 'purple', 'scroll': {'to': 'page-bottom'}}),
    # position-004: a shrink-wrapped fixed box below a line that scrolls away under it.
    (re.compile(r'^there is no red(?: visible on the page)?, (?:the blue box shrinks to the size of the contents and is|'
                r'if the blue stripe is just as wide and just as tall as its text and if the blue stripe is) completely '
                r'shifted below the orange line\. also when scrolling,? the blue (?:box|stripe) (?:stays|must stay) at its '
                r'same position on the screen, all other content can scroll$'),
     {'kind': 'scroll-page-fixed-below', 'color': 'blue', 'colorB': 'orange', 'scroll': {'to': 'page-bottom'}}),
    # c5502-mrgn-r-002: a negative right margin pushes the swatch past the viewport's edge.
    (re.compile(r'^you can scroll to the right and see a green square$'),
     {'kind': 'scroll-page-square-visible', 'color': 'green', 'scroll': {'to': 'page-right'}}),
    # abspos-zero-width-001: a zero-width abspos box 2000px tall makes the page scroll.
    (re.compile(r'^there is a blue line above this text and a green box visible when the page is scrolled to its '
                r'full extent vertically$'),
     {'kind': 'scroll-page-line-and-box', 'color': 'blue', 'colorB': 'green', 'scroll': {'to': 'page-bottom'}}),
    # A fixed box keeps its viewport position while the page scrolls under it.
    (re.compile(r'^the (?:box below|blue stripe) does not move when the page is scrolled$'),
     {'kind': 'scroll-page-box-still', 'scroll': {'to': 'page-bottom'}}),
    (re.compile(r'^there should be no red below \(scroll all the way down if necessary\)$'),
     {'kind': 'scroll-page-no-red', 'scroll': {'to': 'page-bottom'}}),
]

# Per-side border templates (border-color-*, border-style-*, border-style-shorthand-*): each
# pattern is whole-sentence and captures the side specs in stated order. A spec is a color, a
# style, or a style followed by a color ("dashed blue"); "single/double line" map to solid/double.
BORDER_SIDES_PATTERNS = [
    (re.compile(rf'^a\s+box(?:\s+below)?\s+with\s+top\s+and\s+bottom\s+borders\s+that\s+are\s+({COLOR})'
                rf'\s+and\s+left\s+and\s+right\s+borders\s+that\s+are\s+({COLOR})$'),
     [('top', 1, None), ('bottom', 1, None), ('left', 3, None), ('right', 3, None)]),
    (re.compile(rf'^a\s+box(?:\s+below)?\s+with\s+top\s+border\s+that\s+is\s+({COLOR})'
                rf',\s+left\s+and\s+right\s+borders\s+that\s+are\s+({COLOR})\s+and\s+a\s+bottom\s+border\s+that\s+is\s+({COLOR})$'),
     [('top', 1, None), ('left', 3, None), ('right', 3, None), ('bottom', 5, None)]),
    (re.compile(rf'^a\s+box(?:\s+below)?\s+with\s+top\s+border\s+that\s+is\s+({COLOR})'
                rf',\s+right\s+border\s+that\s+is\s+({COLOR}),\s+a\s+bottom\s+border\s+that\s+is\s+({COLOR})'
                rf'\s+and\s+a\s+left\s+border\s+that\s+is\s+({COLOR})$'),
     [('top', 1, None), ('right', 3, None), ('bottom', 5, None), ('left', 7, None)]),
    (re.compile(rf'^a\s+box\s+below\s+with\s+top\s+and\s+bottom\s+({COLOR})\s+borders\s+and\s+left\s+and\s+right\s+({COLOR})\s+borders$'),
     [('top', 1, None), ('bottom', 1, None), ('left', 3, None), ('right', 3, None)]),
    (re.compile(rf'^a\s+box\s+below\s+with\s+a\s+({COLOR})\s+top\s+border,\s+({COLOR})\s+left\s+and\s+right\s+borders'
                rf'\s+and\s+an?\s+({COLOR})\s+bottom\s+border$'),
     [('top', 1, None), ('left', 3, None), ('right', 3, None), ('bottom', 5, None)]),
    (re.compile(rf'^a\s+box\s+below\s+with\s+a\s+({COLOR})\s+top\s+border,\s+a\s+({COLOR})\s+right\s+border,'
                rf'\s+an?\s+({COLOR})\s+bottom\s+border\s+and\s+a\s+({COLOR})\s+left\s+border$'),
     [('top', 1, None), ('right', 3, None), ('bottom', 5, None), ('left', 7, None)]),
    (re.compile(rf'^the\s+top\s+and\s+bottom\s+borders\s+are\s+({COLOR})\s+and\s+the\s+left\s+and\s+right\s+borders\s+are\s+({COLOR})$'),
     [('top', 1, None), ('bottom', 1, None), ('left', 3, None), ('right', 3, None)]),
    (re.compile(rf'^the\s+top\s+border\s+is\s+({COLOR}),\s+the\s+bottom\s+border\s+is\s+({COLOR})'
                rf'\s+and\s+the\s+left\s+and\s+right\s+borders\s+are\s+({COLOR})$'),
     [('top', 1, None), ('bottom', 3, None), ('left', 5, None), ('right', 5, None)]),
    (re.compile(rf'^the\s+top\s+border\s+is\s+({COLOR}),\s+the\s+right\s+border\s+is\s+({COLOR}),\s+the\s+bottom\s+border\s+is\s+({COLOR})'
                rf',\s+and\s+the\s+left\s+border\s+is\s+({COLOR})$'),
     [('top', 1, None), ('right', 3, None), ('bottom', 5, None), ('left', 7, None)]),
    (re.compile(rf'^a\s+box\s+below\s+with\s+(dashed|dotted)\s+top\s+and\s+bottom\s+borders\s+and\s+(dashed|dotted)\s+left\s+and\s+right\s+borders$'),
     [('top', None, 1), ('bottom', None, 1), ('left', None, 2), ('right', None, 2)]),
    (re.compile(rf'^a\s+box\s+below\s+with\s+a\s+(dashed|dotted)\s+top\s+border,\s+left\s+and\s+right\s+borders\s+that\s+are\s+(dashed|dotted)'
                rf'\s+and\s+a\s+(double|single)\s+line\s+for\s+the\s+bottom\s+border$'),
     [('top', None, 1), ('left', None, 2), ('right', None, 2), ('bottom', None, 3)]),
    (re.compile(rf'^a\s+box\s+below\s+with\s+a\s+(dashed|dotted)\s+top\s+border,\s+a\s+(dashed|dotted)\s+right\s+border,'
                rf'\s+a\s+(double|single)\s+line\s+bottom\s+border\s+and\s+a\s+(double|single)\s+line\s+left\s+border$'),
     [('top', None, 1), ('right', None, 2), ('bottom', None, 3), ('left', None, 4)]),
    (re.compile(rf'^the\s+border\s+is\s+the\s+same\s+(dashed|dotted)\s+style\s+on\s+all\s+edges$'),
     [('top', None, 1), ('bottom', None, 1), ('left', None, 1), ('right', None, 1)]),
    (re.compile(rf'^the\s+top\s+and\s+bottom\s+borders\s+are\s+(dashed|dotted)\s+and\s+the\s+left\s+and\s+right\s+are\s+a\s+double\s+line$'),
     [('top', None, 1), ('bottom', None, 1), ('left', None, 'double'), ('right', None, 'double')]),
    (re.compile(rf'^the\s+top\s+border\s+is\s+(dashed|dotted),\s+the\s+left\s+and\s+right\s+borders\s+are\s+a\s+double\s+line,'
                rf'\s+and\s+the\s+bottom\s+border\s+is\s+(dashed|dotted)$'),
     [('top', None, 1), ('left', None, 'double'), ('right', None, 'double'), ('bottom', None, 2)]),
    (re.compile(rf'^the\s+top\s+border\s+is\s+(dashed|dotted),\s+the\s+right\s+border\s+is\s+a\s+double\s+line,'
                rf'\s+the\s+bottom\s+border\s+is\s+(dashed|dotted)\s+and\s+the\s+left\s+border\s+is\s+solid$'),
     [('top', None, 1), ('right', None, 'double'), ('bottom', None, 2), ('left', None, 'solid')]),
]


def border_sides_check(clause: str) -> dict | None:
    # The suite prefixes several phrasings with "there is/are" or "to pass, there is" —
    # the side specs themselves are what the patterns read.
    clause = re.sub(r'^(?:to\s+pass,\s*)?there\s+(?:is|are)\s+', '', clause)
    for pattern, mapping in BORDER_SIDES_PATTERNS:
        if m := pattern.match(clause):
            sides = {}
            for side, color_group, style_group in mapping:
                color = m.group(color_group) if isinstance(color_group, int) else color_group
                style = m.group(style_group) if isinstance(style_group, int) else style_group
                # The sentence's "a single line for the bottom border" is the solid style
                # word; the side scan spells it 'solid' (border-style-004's left side).
                if style == 'single':
                    style = 'solid'
                spec = {'color': color, 'shape': style}
                sides[side] = {k: v for k, v in spec.items() if v}
            return {'kind': 'border-sides', 'sides': sides}
    return None


@rule('raw', 10)
@rule('clause', 10)
def scroll_check(clause: str) -> dict | None:
    """Batch 3: the scroll-protocol families. The stated interaction — scrolling an overflow
    box or the page — is performed mechanically by the harness's two-render protocol, so the
    check attaches even where the suite flags the case "interact"."""
    for pattern, check in SCROLL_TEMPLATES:
        if pattern.match(clause):
            return dict(check)
    return None


CURSOR_DIRECTION = re.compile(r'indicates\s+(north|south)?(east|west)?w?ard\s+movement')  # the suite spells 'southwestard'
CURSOR_KEYWORDS = (('pointer cursor', 'pointer'), ('default cursor', 'default'), ('arrow cursor', 'default'),
                   ('crosshair cursor', 'crosshair'), ('move cursor', 'move'), ('text cursor', 'text'),
                   ('wait cursor', 'wait'), ('help cursor', 'help'), ('progress cursor', 'progress'))


@rule('sentence', 20)
def cursor_check(sentence: str) -> dict | None:
    """CSS 2.1 18.1: the cursor shown over the test subject. The harness performs the stated
    pointing mechanically (the engine's own cursor lookup at the subject's center), so the
    whole sentence must name both the subject and the expected cursor; anything else (a
    second stated condition, an unnamed subject) stays unchecked."""
    text = ' '.join(sentence.lower().split())
    if re.search(r'hover over this page\. you should see another \(possibly scaled-down\) copy of the (\w+) you see below, '
                 r'moving as you move the mouse', text):
        # The page's own cursor is a url() image: the pointer anywhere on the page shows it.
        return {'kind': 'cursor', 'shape': 'image', 'target': 'page'}
    # cursor-applies-to-010: the list-item box states both its cursor and its marker.
    if text == ('test passes if the cursor changes to a pointer cursor when it is over the blue box and there is a '
                'marker bullet on the left-hand side of the blue box.'):
        return {'kind': 'cursor-marker', 'shape': 'pointer', 'target': 'box', 'color': 'blue'}
    if 'cursor' not in text or 'marker bullet' in text:
        return None
    if m := re.search(r'the cursor is the same when it is over "([^"]+)" and when it is over "([^"]+)"', text):
        return {'kind': 'cursor', 'shape': 'same', 'target': 'text', 'needles': [m.group(1), m.group(2)]}
    if re.search(r'over the text sample|hovered over the text sample', text):
        target = {'target': 'text', 'needle': 'text sample'}
    elif re.search(r'over the following text', text):
        target = {'target': 'text', 'needle': 'filler text'}
    elif re.search(r'(?:inside|over) the blue (?:box|area)', text):
        target = {'target': 'box', 'color': 'blue'}
    elif re.search(r'over the box\b', text):
        target = {'target': 'box'}
    else:
        return None
    if re.search(r'matches this image|look like this', text):
        expected = 'image'
    elif m := CURSOR_DIRECTION.search(text):
        if not (m.group(1) or m.group(2)):
            return None
        expected = (m.group(1) or '')[:1] + (m.group(2) or '')[:1] + '-resize'
    else:
        named = [keyword for phrase, keyword in CURSOR_KEYWORDS if phrase in text]
        if len(set(named)) != 1:
            return None
        expected = named[0]
    return {'kind': 'cursor', 'shape': expected, **target}


@rule('clause', 60)
def line_style(clause: str) -> dict | None:
    if m := LINE_STYLE.match(clause):
        style = m.group(1) or m.group(4)
        color = m.group(3) or m.group(5)
        return {k: v for k, v in {'kind': 'line-style', 'shape': style, 'color': color,
                                  'dimension': m.group(2)}.items() if v}


@rule('clause', 90)
def solid_line(clause: str) -> dict | None:
    if m := SOLID_LINE.match(clause):
        # "a short green line" names a line whose thickness is a border width, not a square:
        # the judge relaxes its length/thickness ratio for the stated short variant.
        short = ' short ' in f' {clause} '
        return {k: v for k, v in {'kind': 'solid-line', 'color': m.group(1) or m.group(3),
                                  'variant': 'short' if short else None}.items() if v}


@rule('clause', 100)
def border_ring(clause: str) -> dict | None:
    if m := BORDER_RING.match(clause):
        style = m.group(1) or m.group(2) or m.group(3)
        color = m.group(4) if m.group(2) else None
        return {k: v for k, v in {'kind': 'border-ring', 'shape': style, 'color': color}.items() if v}


@rule('clause', 240)
def outline_text(clause: str) -> dict | None:
    if m := OUTLINE_TEXT.match(clause):
        return {'kind': 'outline-text', 'shape': m.group(1)}


@rule('clause', 250)
def uniform_ring(clause: str) -> dict | None:
    if UNIFORM_RING.match(clause):
        return {'kind': 'border-ring', 'shape': 'uniform'}


@rule('clause', 310)
def double_line(clause: str) -> dict | None:
    if DOUBLE_LINE.match(clause):
        return {'kind': 'double-line'}


@rule('clause', 400)
def outline_overlap(clause: str) -> dict | None:
    if m := OUTLINE_OVERLAP.match(clause):
        # The overlap variant outlines only the 'Sample Text'; the filler text below is
        # named as the thing the outline overlaps, not as a second outlined element.
        return {'kind': 'outline-text', 'shape': m.group(1), 'variant': 'overlap'}


@rule('clause', 410)
def border_edges_different(clause: str) -> dict | None:
    if BORDER_EDGES_DIFFERENT.match(clause):
        return {'kind': 'border-sides', 'mode': 'distinct'}


@rule('clause', 420)
def border_ring_box(clause: str) -> dict | None:
    if m := BORDER_RING_BOX.match(clause):
        styles = [g for g in m.groups() if g]
        style = next(s for s in styles if s in ('dashed', 'dotted', 'double'))
        color = next((g for g in m.groups() if g in COLOR_NAMES), None)
        count = 2 if clause.startswith('there are two') else 1
        return {'kind': 'border-ring', 'shape': style, 'color': color, 'count': count}


@rule('clause', 450)
def line_marker(clause: str) -> dict | None:
    if m := LINE_MARKER.match(clause):
        return {k: v for k, v in {'kind': 'line-marker', 'shape': m.group(1) or m.group(3),
                                  'color': m.group(2) or m.group(4)}.items() if v}


@rule('clause', 590)
def image_tiled(clause: str) -> dict | None:
    if m := IMAGE_TILED.match(clause):
        variant = ('row-right' if 'not cut off' in clause and 'line of' in clause
                   else 'grid-topright' if 'right top corner' in clause
                   else 'grid-bottom' if 'tiled throughout' in clause
                   else 'row-only')
        return {'kind': 'image-tiled', 'variant': variant}


@rule('clause', 800)
def rule_border_sides_check(clause: str) -> dict | None:
    if check := border_sides_check(clause):
        return check


@rule('clause', 830)
def no_ring(clause: str) -> dict | None:
    if NO_RING.match(clause):
        return {'kind': 'no-ring', 'needle': None if 'the text below' in clause else 'filler text'}


@rule('clause', 890)
def striped_fill(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+box\s+below\s+has\s+{COLOR}\s+(horizontal|vertical)\s+lines\s+running\s+through\s+it\s+\(no\s+(?:vertical|horizontal)\s+lines\)$', clause):
        return {'kind': 'striped-fill', 'color': m.group(1), 'dimension': m.group(2)}


@rule('clause', 920)
def page_background(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+background\s+of\s+this\s+(?:entire\s+)?page\s+is\s+{COLOR}$', clause):
        return {'kind': 'page-background', 'color': m.group(1)}


@rule('clause', 1150)
def solid_line_2(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+are\s+(\d+)\s+{COLOR}\s+lines\s*(?:and\s+no\s+red\s*)?$', clause):
        return {'kind': 'solid-line', 'color': m.group(2), 'count': int(m.group(1))}


@rule('clause', 1160)
def double_line_2(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+a\s+double\s+line\s*$', clause):
        return {'kind': 'double-line'}


@rule('clause', 1170)
def solid_line_3(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+a\s+short\s+vertical\s+line\s*$', clause):
        return {'kind': 'solid-line'}


@rule('clause', 1180)
def border_ring_2(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+is\s+a\s+box\s+with\s+(dashed|dotted|double)\s+borders\s*$', clause):
        return {'kind': 'border-ring', 'shape': m.group(1)}


@rule('clause', 1280)
def scroll_no_red(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+no\s+red\s+visible\s+on\s+the\s+page\s+even\s+when\s+scrolling\s+the\s+box\s+below$', clause):
        return {'kind': 'scroll-no-red', 'scroll': {'to': 'bottom-right'}}


@rule('clause', 1290)
def scroll_box_edges_visible(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+box\s+below\s+can\s+be\s+scrolled\s+to\s+the\s+{COLOR}\s+square\s+in\s+the\s+bottom-right\s+corner$', clause):
        return {'kind': 'scroll-box-edges-visible', 'color': m.group(1), 'scroll': {'to': 'bottom-right'}}


# --- Batch 7 route queue (lane R3, 10 December). Every template below marks its check
# --- 'routeQueue', so it also supersedes a reviewed manual-pending fallback entry (see
# --- route_queue_check in gen_css21_pass_conditions.py). Orders 1600+ run after every older
# --- template, so they only read sentences nothing else matched.

def routed(check: dict) -> dict:
    return {**{k: v for k, v in check.items() if v is not None}, 'routeQueue': True}


MARKER_TAIL = (r'(?:,\s+|\s+with\s+|\s+and\s+(?:if\s+)?(?:there\s+is\s+)?)a\s+marker\s+bullet'
               r'(?:\s+slightly)?\s+(?:(above|below)\s+and\s+)?on\s+(?:its|the)\s+left-hand\s+side'
               r'(?:\s+(above|below)\s+the\s+square|\s+of\s+the\s+(?:box|boxes|blue\s+box|black\s+square|square))?')


@rule('clause', 1600)
def line_marker_r3(clause: str) -> dict | None:
    """border-*-applies-to-010: "a short horizontal green line and a marker bullet on its
    left-hand side" (the existing line-marker judge, now with the stated orientation)."""
    if m := re.match(rf'^there\s+is\s+a\s+(?:short\s+)?(?:(horizontal|vertical)\s+)?(?:{COLOR}\s+)?(?:(dashed|dotted)\s+)?line'
                     r'\s+and\s+(?:a\s+)?marker\s+bullet\s+on\s+its\s+left-hand\s+side$', clause):
        return routed({'kind': 'line-marker', 'dimension': m.group(1), 'color': m.group(2), 'shape': m.group(3)})


def subject_reading(subject: str) -> dict | None:
    """The stated box the 'subject-box' judge reads (CSS 2.1 §8.5 borders, §18.4 outlines,
    §14.2 backgrounds): its shape, fill, colour and ring style."""
    subject = re.sub(r'^(?:an?|one\s+and\s+only\s+1|1\s+and\s+only\s+1)\s+', '', subject)
    if m := re.match(rf'^(?:(?:small|short)\s+)?(?:(filled|hollow|empty|solid)\s+)?(?:{COLOR}\s+)?(?:(filled)\s+)?(box|square|rectangle)(?:\s+rectangle)?(?:\s+below)?$', subject):
        mode = m.group(1) or m.group(3)
        mode = {'empty': 'hollow', 'solid': 'filled'}.get(mode, mode)
        return {'variant': 'box', 'color': m.group(2), 'mode': mode, 'span': 'square' if m.group(4) == 'square' else None}
    if m := re.match(rf'^(?:large\s+)?square\s+with\s+four\s+{COLOR}\s+sides\s+that\s+have\s+the\s+same\s+thickness$', subject):
        return {'variant': 'ring', 'shape': 'uniform', 'color': m.group(1), 'span': 'square'}
    if m := re.match(r'^(dashed|dotted)\s+lined\s+box(?:\s+below)?$', subject):
        return {'variant': 'ring', 'shape': m.group(1)}
    return None


@rule('clause', 1610)
def subject_marker(clause: str) -> dict | None:
    """*-applies-to-010: a list-item box and its marker bullet on the left-hand side (§12.5)."""
    m = re.match(rf'^there\s+is\s+(.+?){MARKER_TAIL}$', clause)
    if m:
        reading = subject_reading(m.group(1))
        side = m.group(2) or m.group(3) or 'left'
    elif m := re.match(rf'^the\s+box\s+below\s+(?:is\s+{COLOR}|has\s+a\s+(dashed|dotted)\s+border){MARKER_TAIL}$', clause):
        reading = ({'variant': 'box', 'color': m.group(1)} if m.group(1) else {'variant': 'ring', 'shape': m.group(2)})
        side = m.group(3) or m.group(4) or 'left'
    elif m := re.match(r'^there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+(?:the\s+)?'
                       rf'(?:box\s+below\s+and\s+all\s+four\s+sides\s+are\s+the\s+same\s+width'
                       rf'|large\s+square\s+with\s+four\s+{COLOR}\s+sides\s+that\s+have\s+the\s+same\s+thickness)$', clause):
        reading = {'variant': 'ring', 'shape': 'uniform', 'color': m.group(1), 'span': 'square' if m.group(1) else None}
        side = 'left'
    else:
        return None
    if reading is None:
        return None
    return routed({'kind': 'subject-box', 'marker': True, 'side': side, **reading})


@rule('clause', 1620)
def subject_plain(clause: str) -> dict | None:
    """A single stated box with no marker: "a hollow green square", "a black filled
    rectangle", "an empty green square below", "a green box below that does not span the
    entire width of the page", "a filled orange square or a filled black square"."""
    if m := re.match(rf'^there\s+is\s+a\s+filled\s+{COLOR}\s+square\s+or\s+a\s+filled\s+{COLOR}\s+square$', clause):
        return routed({'kind': 'subject-box', 'variant': 'box', 'mode': 'filled', 'span': 'square',
                       'colors': [m.group(1), m.group(2)]})
    if m := re.match(rf'^there\s+is\s+a\s+{COLOR}\s+box\s+below\s+that\s+does\s+not\s+span\s+the\s+entire\s+width\s+of\s+the\s+page$', clause):
        return routed({'kind': 'subject-box', 'variant': 'box', 'color': m.group(1), 'edge': 'narrow'})
    # border-color-applies-to-008 states "a hollow green square" for an inline "Filler Text"
    # box with a border: every conforming render paints a 76x24 rectangle, so the stated
    # square is not a reading of the render (an exclusion proposal in R3-visual.md).
    if clause == 'there is a hollow green square':
        return None
    if m := re.match(r'^there\s+(?:is|must\s+be)\s+(an?\s+.+)$', clause):
        subject = m.group(1)
        # Only the shapes the sentence qualifies (hollow, filled, empty, solid) — a bare "a
        # green box" is the existing one-shape reading's.
        if not re.search(r'\b(?:hollow|filled|empty|solid)\b', subject):
            return None
        if (reading := subject_reading(subject)) is not None:
            return routed({'kind': 'subject-box', **reading})
    return None


@rule('clause', 1625)
def must_be_box(clause: str) -> dict | None:
    # clip-inherit-001: "There must be a green box below and no red."
    if m := re.match(rf'^there\s+must\s+be\s+a\s+{COLOR}\s+box\s+below$', clause):
        return routed({'kind': 'one-shape', 'shape': 'box', 'color': m.group(1)})


@rule('clause', 1630)
def boxes_count_r3(clause: str) -> dict | None:
    # border-left/right-width-036: "two solid green boxes below".
    if m := re.match(rf'^there\s+are\s+two\s+solid\s+{COLOR}\s+boxes\s+below$', clause):
        return routed({'kind': 'box-count', 'count': 2, 'color': m.group(1)})


LINE_WORDS = r'(?:(?:short|wide|thin|thick|solid|and|horizontal|vertical)\s+)*'


@rule('clause', 1640)
def lines_r3(clause: str) -> dict | None:
    """border-*-width-014/047/092..094, border-top-016/017: solid or dashed lines with the
    stated count, orientation, colour and thin/thick/wide qualifiers."""
    m = re.match(rf'^there\s+(?:is\s+(?:a\s+)?|are\s+(two)\s+)({LINE_WORDS})(?:{COLOR}\s+)?(?:(dashed|dotted)\s+)?(?:{COLOR}\s+)?lines?(?:\s+below)?$', clause)
    if not m:
        return None
    words = m.group(2).split()
    count = 2 if m.group(1) else None
    if count is None and clause.rstrip().endswith('lines'):
        return None
    orientation = next((w for w in words if w in ('horizontal', 'vertical')), None)
    thickness = 'thin' if 'thin' in words else 'thick' if 'thick' in words else None
    color = m.group(3) or m.group(5)
    if m.group(4):
        if words:
            return None
        return routed({'kind': 'line-style', 'shape': m.group(4), 'color': color, 'count': count})
    return routed({'kind': 'solid-line', 'color': color, 'count': count, 'dimension': orientation,
                   'mode': thickness, 'variant': 'short' if 'short' in words else None,
                   'span': 'wide' if 'wide' in words else None})


@rule('clause', 1650)
def lines_thicker(clause: str) -> dict | None:
    # border-width-comparison-001: thin < medium < thick (§8.5.1).
    if re.match(r'^the\s+three\s+lines\s+get\s+(?:wider|thicker)\s+from\s+top\s+to\s+bottom$', clause):
        return routed({'kind': 'lines-thicker', 'count': 3})


@rule('clause', 1660)
def edge_aligned(clause: str) -> dict | None:
    # double-border-width-001: the double border's two bands span the reference box exactly.
    if m := re.match(rf'^the\s+top\s+edge\s+of\s+the\s+top-most\s+{COLOR}\s+box\s+is\s+aligned\s+with\s+the\s+top\s+of\s+the\s+{COLOR}\s+box'
                     rf'\s+and\s+the\s+bottom\s+edge\s+of\s+the\s+bottom-most\s+{COLOR}\s+box\s+is\s+aligned\s+with\s+the\s+bottom\s+edge\s+of\s+the\s+{COLOR}\s+box$', clause):
        if m.group(1) == m.group(3) and m.group(2) == m.group(4):
            return routed({'kind': 'edge-aligned', 'colorA': m.group(1), 'colorB': m.group(2)})


@rule('clause', 1670)
def border_styles_r3(clause: str) -> dict | None:
    """border-style-001..008, -applies-to-013/014, outline-style-002/003/005/010."""
    # The subject-box ring reading is the border-ring judge plus the viewport-edge guard (an
    # outline painted past the page's left edge is unreadable, not a misshapen side).
    if m := re.match(r'^there\s+is\s+a\s+box\s+with\s+(dashed|dotted|double)\s+borders\s+below$', clause):
        return routed({'kind': 'subject-box', 'variant': 'ring', 'shape': m.group(1)})
    if m := re.match(r'^there\s+is\s+a\s+single\s+(dashed|dotted)\s+lined\s+box$', clause):
        return routed({'kind': 'subject-box', 'variant': 'ring', 'shape': m.group(1)})
    if m := re.match(r'^there\s+is\s+(?:an?\s+)?(dashed|dotted)\s+box\s+below$', clause):
        return routed({'kind': 'subject-box', 'variant': 'ring', 'shape': m.group(1)})
    # outline-style-005: a double outline paints as two concentric boxes.
    if re.match(r'^there\s+is\s+are\s+two\s+boxes\s+below$', clause):
        return routed({'kind': 'subject-box', 'variant': 'nested', 'count': 2})
    # "a box with dashed top and bottom borders …": the per-side reading without "below".
    if clause.startswith('there is a box with '):
        if check := border_sides_check('there is a box below with ' + clause[len('there is a box with '):]):
            return routed(check)
    return None


@rule('clause', 1680)
def bevel(clause: str) -> dict | None:
    """§8.5.3 three-dimensional border styles, read by their stated look: inset "looks as
    though it were embedded in the canvas", outset "coming out of the canvas", groove "carved
    into the canvas", ridge the opposite of groove. (§17.6.2: in the collapsing model inset
    is ridge and outset is groove — border-style-inset-002 / -outset-002.)"""
    if re.match(r'^there\s+is\s+a\s+box\s+with\s+(groove|ridge)\s+borders$', clause):
        return routed({'kind': 'bevel', 'variant': re.match(r'^there\s+is\s+a\s+box\s+with\s+(\w+)', clause).group(1)})
    if re.match(r'^the\s+box\s+below\s+looks\s+like\s+it\s+is\s+embedded\s+into\s+the\s+surface\s+of\s+the\s+page$', clause):
        return routed({'kind': 'bevel', 'variant': 'inset'})
    if re.match(r'^the\s+box\s+below\s+looks\s+like\s+it\s+sticks\s+out\s+of\s+the\s+surface\s+of\s+the\s+page$', clause):
        return routed({'kind': 'bevel', 'variant': 'outset'})
    if m := re.match(r'^the\s+two\s+boxes\s+below\s+have\s+identical\s+borders\s+that\s+look\s+as\s+if\s+they\s+are\s+'
                     r'(popping\s+out\s+of|carved\s+into)\s+the\s+canvas$', clause):
        return routed({'kind': 'bevel', 'variant': 'ridge' if m.group(1).startswith('popping') else 'groove',
                       'count': 2, 'mode': 'identical'})
    return None


# --- R3 batch 2: element areas (backgrounds under borders, nested fills, the page canvas). ---

FILLER = r'(?:the\s+)?["\']filler\s+text["\']'


@rule('clause', 1700)
def element_fill(clause: str) -> dict | None:
    """§14.2: the background covers the border box. background-cover-002/003,
    background-image-cover-003, background-transparency-001."""
    if m := re.match(rf'^the\s+box\s+below\s+is\s+{COLOR}\s+with\s+a\s+{COLOR}\s+border$', clause):
        return routed({'kind': 'subject-box', 'variant': 'bordered', 'shape': 'solid',
                       'color': m.group(1), 'colorA': m.group(2)})
    if m := re.match(rf'^the\s+background\s+of\s+{FILLER}\s+and\s+the\s+space\s+between\s+the\s+dots\s+in\s+the\s+border'
                     rf'\s+are\s+{COLOR}$', clause):
        return routed({'kind': 'subject-box', 'variant': 'bordered', 'shape': 'dotted', 'color': m.group(1)})
    if m := re.match(rf'^the\s+background\s+of\s+{FILLER}(?:\s+below)?\s+is\s+{COLOR},\s+everything\s+within\s+the\s+{COLOR}'
                     r'\s+border\s+as\s+well\s+as\s+the\s+spaces\s+between\s+the\s+dots\s+of\s+the\s+border$', clause):
        return routed({'kind': 'subject-box', 'variant': 'bordered', 'shape': 'dotted',
                       'color': m.group(1), 'colorA': m.group(2)})
    if m := re.match(rf'^the\s+background\s+of\s+{FILLER}\s+below\s+is\s+{COLOR}$', clause):
        return routed({'kind': 'text-on-background', 'boxColor': m.group(1)})
    return None


@rule('clause', 1710)
def nested_fill(clause: str) -> dict | None:
    # background-cover-004: the inner element's margin shows the outer's (white) background.
    if m := re.match(rf'^there\s+is\s+an?\s+{COLOR}\s+box\s+within\s+a\s+{COLOR}\s+box\s+within\s+a\s+{COLOR}\s+box$', clause):
        return routed({'kind': 'subject-box', 'variant': 'nested-fill', 'colors': list(m.groups())})
    if m := re.match(rf'^there\s+is\s+an?\s+{COLOR}\s+bar\s+within\s+a\s+{COLOR}\s+area\s+within\s+a\s+wide\s+hollow\s+{COLOR}'
                     r'\s+rectangle$', clause):
        return routed({'kind': 'subject-box', 'variant': 'nested-fill', 'colors': list(m.groups()), 'edge': 'wide'})
    return None


@rule('clause', 1720)
def page_canvas(clause: str) -> dict | None:
    """background-body-002 (the root's repeat-x image behind the instruction text),
    background-html-body-001 / background-root-003 (§14.2: the root background covers the
    canvas; the body's paints only its own box)."""
    if m := re.match(rf'^this\s+text\s+is\s+within\s+the\s+{COLOR}\s+box$', clause):
        return routed({'kind': 'subject-box', 'variant': 'text-within', 'color': m.group(1)})
    if m := re.match(rf'^the\s+background\s+of\s+the\s+entire\s+page\s+is\s+{COLOR}\s+and\s+there\s+is\s+a\s+{COLOR}'
                     r'\s+(box\s+on\s+the\s+page|bar)$', clause):
        return routed({'kind': 'subject-box', 'variant': 'page-box', 'color': m.group(1), 'colorA': m.group(2),
                       'edge': 'wide' if m.group(3) == 'bar' else None})
    if m := re.match(rf'^the\s+whole\s+area\s+of\s+this\s+page\s+should\s+be\s+{COLOR}\s+and\s+only\s+this\s+text\s+should'
                     r'\s+be\s+in\s+a\s+bright\s+green\s+box$', clause):
        return routed({'kind': 'subject-box', 'variant': 'page-box', 'color': m.group(1), 'colorA': 'lime', 'mode': 'text'})
    return None


@rule('clause', 1730)
def outline_around_r3(clause: str) -> dict | None:
    # outline-019: the static form of outline-020's reading (no window resize).
    if m := re.match(rf'^a\s+thick\s+{COLOR}\s+border\s+should\s+be\s+drawn\s+around\s+each\s+of\s+the\s+(\d+)\s+small\s+{COLOR}'
                     r'\s+rectangles\.\s+each\s+of\s+the\s+\w+\s+rectangles\s+must\s+not\s+protrude\s+out\s+of\s+each\s+of'
                     r'\s+their\s+respective\s+\w+\s+borders$', clause):
        return routed({'kind': 'outline-around', 'colorA': m.group(1), 'count': int(m.group(2)), 'colorB': m.group(3)})
    return None


@rule('clause', 1740)
def subject_stack_and_word(clause: str) -> dict | None:
    """background-attachment-applies-to-008/010 (a fixed repeat-x image shows only where the
    box overlaps it), background-006a (the image's word over the background colour),
    background-position-applies-to-003a (one small square)."""
    if m := re.match(rf'^there\s+is\s+a\s+(?:short\s+)?{COLOR}\s+(?:box|rectangle|stripe)\s+above\s+a\s+(?:taller|tall)\s+{COLOR}'
                     rf'\s+(?:box|rectangle)(?:\s+below)?(?:{MARKER_TAIL})?$', clause):
        marker = 'marker bullet' in clause
        if marker and (m.group(3) or m.group(4)):
            return None
        return routed({'kind': 'subject-box', 'variant': 'stack', 'colors': [m.group(1), m.group(2)],
                       'marker': True if marker else None, 'side': 'left' if marker else None})
    if m := re.match(rf'^there\s+is\s+the\s+word\s+"(\w+)"\s+in\s+{COLOR}\s+inside\s+a\s+filled\s+{COLOR}\s+rectangle$', clause):
        return routed({'kind': 'subject-box', 'variant': 'word-in-box', 'color': m.group(3), 'colorA': m.group(2),
                       'count': len(m.group(1))})
    if m := re.match(rf'^there\s+is\s+one\s+and\s+only\s+1\s+small\s+filled\s+{COLOR}\s+square$', clause):
        return routed({'kind': 'subject-box', 'variant': 'box', 'mode': 'filled', 'span': 'square', 'edge': 'small',
                       'color': m.group(1)})
    return None


@rule('clause', 1750)
def outline_pair(clause: str) -> dict | None:
    """outline-016/017/018 (outline: inherit): the child's outline matches its parent's."""
    if m := re.match(rf'^there\s+is\s+a\s+{COLOR}\s+outline\s+closely\s+surrounding\s+the\s+"filler\s+text"\.\s+that\s+outline'
                     r'\s+needs\s+to\s+be\s+is\s+the\s+same\s+size,\s+style\s+and\s+colou?r\s+as\s+the\s+outline\s+surrounding\s+the'
                     r'\s+blue\s+box$', clause):
        return routed({'kind': 'outline-pair', 'color': m.group(1)})
    if m := re.match(rf'^there\s+is\s+a\s+(dotted|dashed|solid)\s+{COLOR}\s+outline\s+closely\s+surrounding\s+both\s+blue\s+boxes\.'
                     rf'\s+both\s+{COLOR}\s+outlines\s+need\s+to\s+be\s+the\s+same\s+width,\s+style\s+and\s+colou?r$', clause):
        if m.group(2) != m.group(3):
            return None
        return routed({'kind': 'outline-pair', 'shape': m.group(1), 'color': m.group(2)})
    # outline-overlap-001: outlines take no space (§18.4), so the span's outline overlaps the line above.
    if m := re.match(rf'^the\s+"filler\s+text"\s+below\s+is\s+overlapped\s+by\s+the\s+{COLOR}\s+box$', clause):
        return routed({'kind': 'outline-overlap', 'color': m.group(1)})
    return None
