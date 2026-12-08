"""Lane R4: block flow, margins and padding, width and height, floats, clear, positioning,
z-index, the viewport, scrollbars and the resize protocol."""
import re

from .core import COLOR, rule


SPACE_BETWEEN = re.compile(rf'^there\s+is\s+{COLOR}\s+space\s+between\s+the\s+boxes\s+below$')
STACK_THREE = re.compile(r'^the\s+pattern\s+below\s+should\s+be\s+a\s+stack\s+of\s+three\s+(?:perfect\s+)?rectangles$')
TEXT_ON_ONE_LINE = re.compile(
    r'^all\s+the\s+["\']filler\s+text["\']\s+below\s+is\s+on\s+the\s+same\s+line$'
    r'|^the\s+["\']filler\s+text["\']\s+below\s+is\s+all\s+on\s+the\s+same\s+line$')
LINES_SPACED = re.compile(
    rf'^there\s+is\s+space\s+between\s+the\s+{COLOR}\s+and\s+{COLOR}\s+lines(?:\s+below)?'
    r'(?:\s+and\s+there\s+is\s+a\s+marker\s+bullet\s+on\s+the\s+left-hand\s+side\s+of\s+the\s+lines)?$')
BARS_MATCH = re.compile(
    r'^the\s+colou?red\s+bars\s+on\s+the\s+left\s+should\s+match\s+the\s+colou?red\s+boxes\s+in\s+the\s+(?:black\s+)?box$')
VIEWPORT_BOTTOM = re.compile(
    rf'^this\s+{COLOR}\s+box\s+should\s+be\s+at\s+the\s+bottom\s+of\s+the\s+viewport(?:\s*/\s*first\s+page)?$')
CORNERS = re.compile(
    rf'^there\s+is\s+a\s+{COLOR}\s+square\s+at\s+each\s+corner\s+of\s+the\s+{COLOR}\s+(?:square|box)$')
STACK_EVEN = re.compile(
    rf'^there\s+are\s+three\s+evenly-spaced\s+(?:{COLOR}\s+)?boxes\s+stacked\s+on\s+the\s+page$')
THREE_BARS = re.compile(
    rf'^there\s+should\s+be\s+two\s+{COLOR}\s+bars\s+below\s+\(with\s+a\s+{COLOR}\s+one\s+in\s+between\)$')
TEXT_BAND_ABOVE = re.compile(
    rf'^this\s+paragraph\s+should\s+have\s+(one|two|three)\s+{COLOR}\s+lines\s+directly\s+(above|below|on\s+its\s+left|on\s+its\s+right)(?:\s+it)?[.]?$')
TEXT_BAND_WORD = re.compile(
    rf'^there\s+should\s+be\s+a\s+solid\s+{COLOR}\s+line\s+directly\s+(over|under|to\s+the\s+left\s+of|to\s+the\s+right\s+of)'
    r'\s+every\s+occur[a-z]+ce\s+of\s+the\s+word\s+["\']\s*(.+?)\s*["\'][.]?$')
STACK_ORDER = re.compile(
    rf'^the\s+boxes\s+are\s+partially\s+stacked\s+on\s+top\s+of\s+each\s+other,\s+and\s+they\s+are\s+stacked\s+in\s+the\s+following\s+order\s+from\s+bottom\s+to\s+top:\s+{COLOR},\s+{COLOR},\s+{COLOR}$')
SCROLLBOX_TEMPLATES = [
    # block-formatting-contexts-013/014: a float and a scroll box beside it, compared whole.
    (re.compile(rf'^the\s+{COLOR}\s+and\s+{COLOR}\s+boxes\s+\(including\s+any\s+scrolling\s+mechanism\)(?:\s+below)?'
                r'\s+are\s+the\s+same\s+size$'),
     lambda m: {'kind': 'scrollbox-same-size', 'colorA': m.group(1), 'colorB': m.group(2)}),
    # overflow-scrollbar-001: the bars sit between the border and the padding.
    (re.compile(rf'^the\s+scrollbars\s+are\s+contained\s+inside\s+the\s+{COLOR}\s+box\s+and\s+each\s+scrollbar\s+has\s+white'
                rf'\s+space\s+between\s+it\s+and\s+the\s+{COLOR}\s+box\s+within$'),
     lambda m: {'kind': 'scrollbar-gap', 'colorA': m.group(1), 'colorB': m.group(2)}),
    # stack-overflow-001: two stacks that must paint alike, labels aside.
    (re.compile(r'^there\s+should\s+be\s+two\s+white-on-green\s+squares\s+below,\s+labelled\s+a\s+and\s+b,\s+with\s+black'
                r'\s+borders\.\s+scrollbars\s+may\s+be\s+visible\s+if\s+they\s+are\s+visible\s+identically\s+in\s+both\s+cases$'),
     lambda m: {'kind': 'twin-squares'}),
    # overflow-visible-viewport-001: the page scrolls and the script wrote 'visible'.
    (re.compile(r"^the\s+page\s+has\s+an\s+active\s+scrolling\s+mechanism\s+available\s+to\s+scroll\s+the\s+page\s+and\s+the"
                r"\s+word\s+'(\w+)'\s+is\s+inside\s+the\s+box\s+below$"),
     lambda m: {'kind': 'page-scroll-text', 'needle': m.group(1)}),
    # c43-rpl-bbx-000/001: a 50%-wide block image with auto margins (or flush right).
    (re.compile(r'^(?:there is|below this paragraph there should be) a big (blue) square half the width of the window'
                r'(?:,? and|,) (centered|aligned flush with the right hand side)(?: \(⇨\))?$'),
     lambda m: {'kind': 'viewport-half-square', 'color': m.group(1), 'variant': 'center' if m.group(2) == 'centered' else 'right'}),
    # c5505-mrgn-002: content past the viewport's right edge gives the page a horizontal bar.
    (re.compile(r'^this\s+page\s+should\s+have\s+a\s+horizontal\s+scroll\s+bar$'),
     lambda m: {'kind': 'page-horizontal-bar'}),
]
SCROLLBOX_KINDS = ('scrollbox-same-size', 'scrollbar-gap', 'twin-squares', 'page-scroll-text', 'page-horizontal-bar',
                   'viewport-half-square')


@rule('raw', 20)
def scrollbox_check(clause: str) -> dict | None:
    """Scroll-box statements read from the render at rest: the stated scrolling mechanism is
    the engine's own chrome, so no interaction is performed (VisualChecks reads the bars,
    gutters and boxes directly)."""
    for pattern, build in SCROLLBOX_TEMPLATES:
        if m := pattern.match(clause):
            return build(m)
    return None


# Window widths for the resize protocol: wide (more columns), the default, about "an inch or
# two bigger than one box", and narrower than a box (its text wraps).
RESIZE_WIDTHS = [1200, 800, 450, 200]


@rule('sentence', 30)
def resize_check(sentence: str) -> dict | None:
    """'Resize the window …; the condition should always hold': the harness loads the page at
    each of RESIZE_WIDTHS (Lite.Conformance WptVisualPage.RunResizeProtocol) and the stated
    check must hold at every width. Only whole sentences of the known families match."""
    text = ' '.join(sentence.lower().split()).rstrip('.')
    resize = {'resize': RESIZE_WIDTHS}
    if text == ('all blue boxes must always be the same size . make your window an inch or two bigger than than '
                'the width of one box to check. try resizing the window so that the boxes wrap in two or more '
                'columns. try resizing the window to be narrower than the boxes so that the text inside them wraps '
                'into two or more lines'):
        return {'kind': 'same-dimension', 'dimension': 'size', 'colorA': 'blue', **resize}
    if re.fullmatch(r'make your window an inch or two bigger than than the width of one inline-block[.:] all '
                    r'inline-blocks should be the same size\. try resizing the window so that inline-blocks wrap in '
                    r'one or two columns', text):
        return {'kind': 'same-dimension', 'dimension': 'size', **resize}
    if re.fullmatch(r'make your window slightly wider than the width of one blue box[.:] all boxes should be the same '
                    r'size\. try increasing the window width so that boxes wrap in two or more columns: the boxes '
                    r'should remain the same size\..*', text):
        return {'kind': 'same-dimension', 'dimension': 'size', 'colorA': 'blue', **resize}
    if m := re.fullmatch(r'change your window size\. however the lines wrap, the blue rectanglues should always have '
                         r'their (tops|middles) on the same alignment as other blue rectangles on the line', text):
        return {'kind': 'line-align', 'color': 'blue', 'variant': 'top' if m.group(1) == 'tops' else 'middle', **resize}
    # inlines-004/005/006: the inline items keep one column grid however the lines wrap.
    if re.fullmatch(r'resize your window slowly from a wide size to a narrow size\. (?:each "x+" should be wrapped by a '
                    r'blue border\. )?the (?:xs|boxed xs|x+-filled boxes) below should always be perfectly aligned in a grid',
                    text):
        return {'kind': 'grid-aligned', **resize}
    # background-root-012/013: a no-repeat 50% 50% tile stays centred on its positioning box.
    if text == ('in the middle of the bright blue rectangle, there should be a purple tile. resizing the window '
                'should make its position relative to this outer box stay the same'):
        return {'kind': 'tile-centered', 'color': 'purple', 'colorB': 'blue', **resize}
    if text == ('in the middle of this green box with the bright green border, there should be a purple tile. '
                'resizing the window should make its position relative to this inner box stay the same'):
        return {'kind': 'tile-centered', 'color': 'purple', 'colorB': 'lime', **resize}
    # floating/inline/inline-block-replaced-height-008: five percentage-sized images stay alike.
    if re.fullmatch(r'there should be 5 filled green squares with the same width and the same height ?\. the 5 filled '
                    r'green squares should be identical to each other\. this should still remain true even after a '
                    r'window resize', text):
        return {'kind': 'same-dimension', 'dimension': 'size', 'colorA': 'green', 'count': 5, **resize}
    # abspos-inline-003..006: the resize protocol's red scan at each width is the condition.
    if text == 'there should be no red after resizing viewport':
        return {'kind': 'resize-no-red', **resize}
    # inlines-003: bordered word spans stay whole rectangles however the line wraps.
    if re.fullmatch(r'slowly resize the window, causing the text below to wrap into multiple lines at different points '
                    r'in the text\. at all points in time, each word should be enclosed in (?:a|an hollow) (blue) rectangle '
                    r'and there should be no stray pieces of blue rectangle anywhere else on the page', text):
        return {'kind': 'word-boxes', 'color': 'blue', **resize}
    # first-line-selector-014/015: '::first-line { text-transform: uppercase }' at each width.
    if re.fullmatch(r'test passes if the first line \(and only the first line\) of the (?:latin paragraph|first list-item '
                    r'\(a latin paragraph starting with "lorem ipsum\.\.\."\)) below has all characters of each word in '
                    r'uppercase\. this may still be true after changing the window size', text):
        return {'kind': 'first-line-case', **resize}
    # outline-020: every outlined span keeps its whole outline around it at each width.
    if m := re.fullmatch(r'a thick (orange) border should be drawn around each of the (\d+) small (blue) rectangles\. each '
                         r'of the blue rectangles must not protrude out of each of their respective orange borders\. this '
                         r'should be still true even after changing the window size', text):
        return {'kind': 'outline-around', 'colorA': m.group(1), 'count': int(m.group(2)), 'colorB': m.group(3), **resize}
    return None


SCROLLBAR_SENTENCES = [
    # (pattern over the normalized sentence, variant)
    (r'test passes if there is a (?:filled )?(green|blue) (?:square|rectangle) with inactive scrollbars and no red(?: square)? ?',
     'inactive'),
    (r'test passes if there is a (green|blue) (?:square|rectangle) with scrollbars', 'present'),
    (r'test passes if there is a wide (green) rectangle across the page; such green rectangle should have inactive '
     r'scrollbars\. there should be no wide red rectangle', 'inactive'),
    (r'test passes if there is a wide (green) rectangle across the page; such green rectangle should have an active '
     r'horizontal scrollbar\. there should be no wide red rectangle', 'active-horizontal'),
    (r'test passes if there is a (green) square and no red ?\. such green square should have active horizontal and '
     r'vertical scrollbars', 'active-both'),
    (r'there should be a (green) bar below, with scrollbars around it', 'present'),
    (r'test passes if there is a wide (green) bar with scrollbars around it', 'present'),
    # "An active scrolling mechanism … that can horizontally scroll": an active horizontal bar
    # (no colour is stated; the empty group keeps the shape).
    (r'test passes if there is an active scrolling mechanism in the box below that can horizontally scroll the '
     r'"filler text"()', 'active-horizontal'),
]


@rule('sentence', 40)
def scrollbar_check(sentence: str) -> dict | None:
    """CSS 2.1 11.1.1 'scroll': the scrolling mechanism is displayed whether or not anything
    is clipped. The stated box (its colour) shows both scrollbars: inactive (a track without
    a thumb) when nothing overflows, active (a thumb) on an axis that scrolls. Only whole
    sentences of the known shapes match (VisualChecks 'scrollbars')."""
    text = ' '.join(sentence.lower().split()).rstrip('.')
    for pattern, variant in SCROLLBAR_SENTENCES:
        if m := re.fullmatch(pattern, text):
            check = {'kind': 'scrollbars', 'variant': variant, 'color': m.group(1)}
            return {k: v for k, v in check.items() if v}
    return None


@rule('clause', 210)
def space_between(clause: str) -> dict | None:
    if m := SPACE_BETWEEN.match(clause):
        return {'kind': 'space-between', 'color': m.group(1)}


@rule('clause', 220)
def stack_three(clause: str) -> dict | None:
    if STACK_THREE.match(clause):
        return {'kind': 'stack-three'}


@rule('clause', 390)
def text_on_one_line(clause: str) -> dict | None:
    if TEXT_ON_ONE_LINE.match(clause):
        return {'kind': 'one-line'}


@rule('clause', 570)
def lines_spaced(clause: str) -> dict | None:
    if m := LINES_SPACED.match(clause):
        return {'kind': 'lines-spaced', 'colorA': m.group(1), 'colorB': m.group(2),
                'marker': 'marker bullet' in clause}


@rule('clause', 600)
def bars_match(clause: str) -> dict | None:
    if BARS_MATCH.match(clause):
        return {'kind': 'bars-match'}


@rule('clause', 620)
def viewport_bottom(clause: str) -> dict | None:
    if m := VIEWPORT_BOTTOM.match(clause):
        return {'kind': 'viewport-bottom', 'color': m.group(1)}


@rule('clause', 660)
def corners(clause: str) -> dict | None:
    if m := CORNERS.match(clause):
        return {'kind': 'corners', 'color': m.group(1), 'boxColor': m.group(2)}


@rule('clause', 700)
def stack_even(clause: str) -> dict | None:
    if STACK_EVEN.match(clause):
        return {'kind': 'stack-three', 'even': True}


@rule('clause', 710)
def three_bars(clause: str) -> dict | None:
    if m := THREE_BARS.match(clause):
        return {'kind': 'three-bars', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 750)
def text_band_above(clause: str) -> dict | None:
    if m := TEXT_BAND_ABOVE.match(clause):
        return {'kind': 'text-band', 'count': {'one': 1, 'two': 2, 'three': 3}[m.group(1)],
                'color': m.group(2), 'side': {'above': 'above', 'below': 'below',
                                              'on its left': 'left', 'on its right': 'right'}[m.group(3)],
                'anchor': 'instruction'}


@rule('clause', 760)
def text_band_word(clause: str) -> dict | None:
    if m := TEXT_BAND_WORD.match(clause):
        return {'kind': 'text-band', 'count': None, 'color': m.group(1),
                'side': {'over': 'above', 'under': 'below', 'to the left of': 'left',
                         'to the right of': 'right'}[m.group(2)],
                'needle': m.group(3)}


@rule('clause', 810)
def stack_order(clause: str) -> dict | None:
    if m := STACK_ORDER.match(clause):
        return {'kind': 'stack-order', 'colors': [m.group(1), m.group(2), m.group(3)]}


@rule('clause', 1240)
def same_width_corner(clause: str) -> dict | None:
    if m := re.match(rf'^the\s+blue\s+and\s+{COLOR}\s+boxes\s+below\s+are\s+the\s+same\s+width,\s+and\s+the\s+blue\s+box\s+is\s+in\s+the\s+upper-left\s+corner\s+of\s+the\s+black\s+box$', clause):
        return {'kind': 'same-width-corner', 'colorB': m.group(1)}


@rule('clause', 1260)
def no_scrollbar(clause: str) -> dict | None:
    if re.match(r'^the\s+horizontal\s+and\s+vertical\s+scrolling\s+mechanism\s+is\s+not\s+available\s+on\s+the\s+page$', clause):
        return {'kind': 'no-scrollbar'}


@rule('clause', 1270)
def scrollbar_visible(clause: str) -> dict | None:
    if re.match(rf'^there\s+is\s+a\s+(?:{COLOR}\s+)?(?:square|rectangle)\s+and\s+no\s+red\s*\.?\s*such\s+(?:square|rectangle)\s+should\s+have\s+active\s+horizontal\s+and\s+vertical\s+scrollbars$', clause):
        return {'kind': 'scrollbar-visible'}
