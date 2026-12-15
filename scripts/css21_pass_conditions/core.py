"""Lane J (core): the vocabulary every family shares, the rule registry and the dispatcher.

`visual_check` reads a case's stated sentence in three phases and returns the first rule's
check: 'sentence' rules read the whole sentence (the interaction, cursor, resize and scrollbar
protocols), 'raw' rules read the clause before its trailing parenthetical is stripped (scroll
protocols that name their interaction there), and 'clause' rules read the normalized clause.
Each family module registers its templates with `@rule(phase, order)`; rules run in ascending
`order` within a phase, first match wins. The order numbers reproduce the single if-chain this
package was split from (batch 7), so a new template takes an unused number between the
neighbours it must run after and before, in its own family's module.

This module also holds the generic shape templates every family uses (one shape, same
dimension, look-same, shape relations, box counts, presence).
"""
import html
import re


paragraph_re = re.compile(r'<p\b[^>]*>(.*?)</p>', re.I | re.S)
tag_re = re.compile(r'<[^>]+>')
comment_re = re.compile(r'<!--.*?-->', re.S)
# "Test passes if …"; batch 8 adds the suite's one "Test passes there is …" (the "if" dropped:
# text-decoration-relative-001), which states its condition the same way.
passes_re = re.compile(r'\b(?:(?:test\s+)?pass(?:es)?\s+if\b|test\s+passes\s+(?=there\s))(.*)', re.I | re.S)
body_re = re.compile(r'<body\b[^>]*>(.*)', re.I | re.S)
nontext_re = re.compile(r'<(script|style|head|title|noscript)\b.*?</\1\s*>', re.I | re.S)
# "Below this line there should be no red." (inlines-007) states the scan region before the
# condition; the region is the one the scan reads anyway (everything below the instructions).
NO_RED_ONLY = re.compile(
    r'^(?:below\s+this\s+line,?\s+)?(?:there\s+(?:is|should\s+be|must\s+be)\s+)?(?:absolutely\s+)?no\s+red'
    r'(?:\s+(?:visible|below|borders(?:\s+on\s+the\s+table\s+below)?|(?:on|in)\s+(?:the|this)\s+page))*'
    r'(?:,?\s+except\s+for\s+anti-?aliasing(?:\s+issues)?)?$')
# "(do not hover over it)" states a precondition of a visual check, not an interaction.
INTERACTION = re.compile(
    r"(?<!not\s)(?<!n't\s)\b(hover|mouse|click|focus|tab\s+key|press|select\s+the|resize|scroll|drag|zoom|print\s+preview|keyboard)\w*",
    re.I)
STATED = re.compile(r'\b(?:should|must)\b', re.I)


def _plain(fragment: str) -> str:
    plain = ' '.join(html.unescape(tag_re.sub(' ', fragment)).split())
    # The suite occasionally leaves a stray directional mark after the final word
    # (e.g. the page-scroll sentences end "Bottom of page".\u200e).
    return plain.replace('\u200e', '').replace('\u200f', '').replace('\u00A0', ' ')


def stated_paragraphs(text: str) -> list[str]:
    """Every <p> paragraph that states a condition ("passes if", should, must), in order."""
    text = comment_re.sub('', text)
    return [plain for plain in map(_plain, paragraph_re.findall(text))
            if passes_re.search(plain) or STATED.search(plain)]


def pass_sentence(text: str) -> str | None:
    """The case's stated pass condition.

    1. The first <p> that says "passes if": a should/must paragraph before it can be a
       prerequisite, not the condition ("Test fonts must be installed for this test: FAIL"
       precedes "Test passes if there are exactly seven "PASS" words below" in font-052).
    2. Otherwise the first <p> that says should/must.
    3. Otherwise (batch 8) the page states its condition outside any <p>, in the test
       content itself ("<li>And should be right-aligned</li>", "<div>This text should be
       left-aligned</div>"): the WHOLE body text is the sentence. A template matches it only
       when it reads every statement the page makes, so no single item is read alone.
    """
    paragraphs = stated_paragraphs(text)
    for plain in paragraphs:
        if passes_re.search(plain):
            return plain
    if paragraphs:
        return paragraphs[0]
    if body := body_re.search(comment_re.sub('', text)):
        plain = _plain(nontext_re.sub(' ', body.group(1)))
        if plain and (passes_re.search(plain) or STATED.search(plain)):
            return plain
    return None


def classify(sentence: str | None, kind: str, flags: list[str]) -> str:
    if kind == 'manual' or 'interact' in flags:
        return 'manual'
    if sentence is None:
        return 'unstated'
    if INTERACTION.search(sentence):
        return 'manual'
    match = passes_re.search(sentence)
    clause = (match.group(1) if match else sentence).strip().lower()
    clause = ' '.join(clause.rstrip('.!').split())
    if NO_RED_ONLY.match(clause):
        return 'no-red'
    if re.search(r'\bsame colou?r\b', clause):
        return 'same-color'
    if re.search(r'\bno\s+red\b', clause):
        return 'compound-no-red'
    return 'visual'


COLOR = (r'(maroon|red|orange|yellow|olive|purple|fuchsia|white|lime|green|navy|blue|aqua|teal|black|silver|gr[ae]y)')
COLOR_NAMES = frozenset({'maroon', 'red', 'orange', 'yellow', 'olive', 'purple', 'fuchsia', 'white', 'lime',
                         'green', 'navy', 'blue', 'aqua', 'teal', 'black', 'silver', 'gray', 'grey'})
SHAPE = r'(box|square|rectangle|block|bar)'
NO_RED_CONJUNCT = re.compile(r'[,\s]+(?:and|with)\s+(?:there\s+is\s+)?no\s+red(?:\s+(?:visible|below|on\s+(?:the|this)\s+page))*$', re.I)
ONE_SHAPE = re.compile(
    rf'^there\s+(?:is|should\s+be)\s+(?:an?|only\s+one)\s+(?:{COLOR}\s+)?(?:{SHAPE})'
    r'(?:\s+(?:below(?:\s+this\s+line)?|visible|on\s+the\s+page))?$')
ONE_SHAPE_PREDICATE = re.compile(
    rf'^the\s+{SHAPE}\s+below\s+(?:is|should\s+be)\s+(?:a\s+)?{COLOR}$')
SAME_DIMENSION = re.compile(
    rf'^(?:the|both)\s+(two\s+)?(?:{COLOR}\s+(?:and\s+{COLOR}\s+)?)?(?:boxes|bars|squares)\s+below\s+are\s+the\s+same\s+'
    r'(size|width|height)$')
LOOK_SAME = re.compile(
    r'^the\s+following\s+two\s+(lines?|columns?|tables?)\s+should\s+(?:look\s+the\s+same|be\s+the\s+same|be\s+identical)[:]?$'
    r'|^the\s+two\s+(lines?|boxes|tables?|columns?)\s+(?:of\s+text\s+below\s+)?(?:below\s+)?look\s+(?:the\s+same|identical)$'
    r'|^the\s+two\s+(lines?|boxes|tables?|columns?)\s+below\s+(?:should\s+)?(?:look\s+the\s+same|are\s+identical|should\s+be\s+identical)[:.]?$'
    r'|^the\s+two\s+tables\s+should\s+be\s+identical[:]?$')
CENTERED_RIGHT = re.compile(
    rf'^the\s+{COLOR}\s+square\s+below\s+is\s+vertically\s+cente ?red\s+and\s+on\s+the\s+right\s+inner\s+edge\s+of\s+the\s+{COLOR}\s+(?:box|square)$')
SIZE_RELATION = re.compile(rf'^the\s+{COLOR}\s+box\s+is\s+(larger|smaller)\s+than\s+the\s+{COLOR}\s+box$')
BENEATH = re.compile(
    rf'^the\s+{COLOR}\s+box\s+is\s+directly\s+beneath\s+the\s+{COLOR}\s+box'
    rf'(?:\s+and\s+neither\s+box\s+is\s+touching\s+the\s+{COLOR}\s+line)?$')
HEIGHT_SIMILAR = re.compile(
    rf'^the\s+height\s+of\s+the\s+{COLOR}\s+box\s+is\s+similar\s+to\s+the\s+height\s+of\s+the\s+{COLOR}\s+boxes?'
    r'(?:\.\s*it\s+is\s+acceptable.*)?$')
NO_VERTICAL_GAP = re.compile(
    rf'^there\s+is\s+(?:a|an)\s+{COLOR}\s+and\s+(?:a|an)?\s*{COLOR}\s+square\s+below\s+and\s+there\s+is\s+no\s+vertical\s+gap\s+between\s+the\s+squares$')
APPROX_SAME = re.compile(r'^the\s+following\s+two\s+lines\s+should\s+look\s+approximately\s+the\s+same:?')
NOT_JAGGED = re.compile(r'^there\s+is\s+a\s+single\s+box\s+below\s+and\s+the\s+top\s+edge\s+is\s+not\s+jagged$')

# --- Batch 2 (2 November): the next ~2,000 formerly-unsupported twin-less cases. ---
TO_PASS_PREFIX = re.compile(r'^to\s+pass,\s*', re.I)
NOT_TOUCHING = re.compile(
    rf'^the\s+{COLOR}\s+and\s+{COLOR}\s+boxes\s+below\s+are\s+not\s+touching'
    r'(?:\s+and\s+there\s+is\s+no\s+red\s+visible\s+on\s+the\s+page)?$')
TOUCHING = re.compile(
    rf'^there\s+is\s+no\s+(?:space|white\s+space)\s+between\s+the\s+{COLOR}\s+(?:and\s+the\s+)?{COLOR}\s+'
    r'(?:boxes|box\s+below\s+and\s+the\s+lines)$')
CORNER = re.compile(
    rf'^the\s+(?:filled\s+)?{COLOR}\s+(?:box|square)\s+is\s+in\s+the\s+(lower-right|upper-left|upper-right|lower-left)\s+corner'
    rf'\s+of\s+the\s+(?:hollow\s+)?{COLOR}\s+(?:box|square)$')
RIGHT_OF = re.compile(rf'^the\s+{COLOR}\s+box\s+is\s+to\s+the\s+right\s+of\s+the\s+{COLOR}\s+box$')
GAPS_EQUAL = re.compile(
    rf'^the\s+(vertical|horizontal)\s+space\s+between\s+the\s+two\s+{COLOR}\s+boxes\s+is\s+the\s+same\s+as\s+the\s+space\s+between\s+the\s+two\s+{COLOR}\s+boxes$')
GAP_BETWEEN = re.compile(
    rf'^there\s+is\s+a\s+{COLOR}\s+and\s+{COLOR}\s+square\s+below\s+and\s+there\s+is\s+a\s+(vertical|horizontal)\s+gap\s+between\s+the\s+squares$'
    rf'|^there\s+is\s+a\s+{COLOR}\s+and\s+{COLOR}\s+square\s+below\s+and\s+there\s+is\s+no\s+horizontal\s+gap\s+between\s+the\s+squares$')
BOX_COUNT = re.compile(
    rf'^(?:there\s+(?:is|are)\s+)?(?:a\s+single\s+|one\s+|only\s+one\s+|only\s+|two\s+|three\s+|four\s+)'
    rf'(?:{COLOR}\s+)?(separate\s+)?(box|boxes|square|squares|rectangles?)\s+'
    r'(?:appears?\s+)?(?:below(?:\s+this\s+line)?|on\s+the\s+page)$')
SAME_SIZE = re.compile(
    r'^there\s+are\s+two\s+boxes\s+on\s+the\s+page\s+and\s+they\s+are\s+the\s+same\s+height$'
    r'|^the\s+two\s+dots\s+\(boxes\)\s+below\s+are\s+the\s+same\s+size$'
    rf'|^the\s+{COLOR}\s+box\s+is\s+the\s+same\s+size\s+as\s+the\s+{COLOR}\s+box$'
    r'|^the\s+following\s+four\s+boxes\s+are\s+the\s+same\s+size$')
SHADE_BOX = re.compile(rf'^the\s+(?:box|line)\s+(?:below\s+)?is\s+a\s+shade\s+or\s+shades\s+of\s+{COLOR}$')
HALF_HEIGHT = re.compile(
    rf'^the\s+{COLOR}\s+and\s+{COLOR}\s+boxes\s+below\s+are\s+half\s+the\s+height\s+of\s+the\s+{COLOR}\s+box$')


# Rules by phase: (order, rule) pairs the family modules register at import time.
RULES: dict[str, list] = {'sentence': [], 'raw': [], 'clause': []}


def rule(phase: str, order: int):
    """Register a template reader with `visual_check`: it takes the sentence ('sentence' phase)
    or the clause ('raw', 'clause') and returns a check, or None to let later rules try."""
    def register(fn):
        RULES[phase].append((order, fn))
        return fn
    return register


def ordered_rules(phase: str) -> list:
    rules = sorted(RULES[phase], key=lambda entry: entry[0])
    orders = [entry[0] for entry in rules]
    assert len(set(orders)) == len(orders), f'duplicate {phase} rule order'
    return [fn for _, fn in rules]


def visual_check(sentence: str | None) -> dict | None:
    """A machine check for the stated condition, when the whole sentence matches a known
    template (Css21/VisualChecks.cs evaluates it). Anything unmatched stays unchecked."""
    if not sentence:
        return None
    for sentence_rule in ordered_rules('sentence'):
        if check := sentence_rule(sentence):
            return check
    match = passes_re.search(sentence)
    if match:
        clause = ' '.join(match.group(1).strip().lower().rstrip('.!').split())
    else:
        # Some cases state the condition without "passes if": sentences that begin
        # "To pass, ..." or "This ..." (the test element speaks about itself).
        stripped = TO_PASS_PREFIX.sub('', sentence.strip())
        # "Scroll this document. …" opens with the stated interaction itself.
        if re.match(r'^(?:the|there|both|this|you|only|a|scroll|below)\b', stripped, re.I):
            clause = ' '.join(stripped.lower().rstrip('.!').split())
        else:
            return None
    clause = NO_RED_CONJUNCT.sub('', clause)
    # "Test passes if, after scrolling down, …": the comma after "if" is not part of the clause.
    clause = clause.lstrip(', ')
    # Scroll protocols read the clause as written too: some name their interaction in a
    # trailing parenthetical ("… no red below (scroll all the way down if necessary)") that
    # the general strip below removes.
    for raw_rule in ordered_rules('raw'):
        if check := raw_rule(clause.rstrip('. ').rstrip('.!')):
            return check
    # Trailing parentheticals are meta-commentary ("(Note the marker bullet …)", "(so there
    # should be 7 blue lines on this page)"), not part of the stated condition — except the
    # ones that state a condition themselves ("(followed by a bullet on the right)").
    if not re.search(r'\(followed\s+by\s+a\s+bullet', clause, re.I):
        clause = re.sub(r'\s*\([^()]*\)\s*$', '', clause)
    clause = clause.rstrip('. ').rstrip('.!')
    # "words 2 and 4 from left should be blue :" — a stray trailing colon.
    clause = clause.rstrip(' :')
    # --- Batch 3: scroll protocols and paint-log checks come first (they cover sentence
    # --- shapes the visual templates do not).
    for clause_rule in ordered_rules('clause'):
        if check := clause_rule(clause):
            return check
    return None


@rule('clause', 30)
def one_shape(clause: str) -> dict | None:
    if m := ONE_SHAPE.match(clause):
        shape = 'box' if m.group(2) == 'block' else m.group(2)
        return {k: v for k, v in {'kind': 'one-shape', 'shape': shape, 'color': m.group(1)}.items() if v}


@rule('clause', 40)
def one_shape_predicate(clause: str) -> dict | None:
    if m := ONE_SHAPE_PREDICATE.match(clause):
        shape = 'box' if m.group(1) == 'block' else m.group(1)
        return {'kind': 'one-shape', 'shape': shape, 'color': m.group(2)}


@rule('clause', 50)
def same_dimension(clause: str) -> dict | None:
    if m := SAME_DIMENSION.match(clause):
        count = 2 if m.group(1) or clause.startswith('both') else None
        return {k: v for k, v in {'kind': 'same-dimension', 'dimension': m.group(4), 'count': count}.items() if v}


@rule('clause', 80)
def look_same(clause: str) -> dict | None:
    if m := LOOK_SAME.match(clause):
        # "two columns": the test and control stand side by side (margin-collapse-145..148),
        # so the judge splits them on a horizontal gap instead of by lines.
        if (m.group(1) or m.group(2) or m.group(3) or '').startswith('column'):
            return {'kind': 'look-same', 'variant': 'columns'}
        return {'kind': 'look-same'}


@rule('clause', 160)
def centered_right(clause: str) -> dict | None:
    if m := CENTERED_RIGHT.match(clause):
        return {'kind': 'shape-relation', 'relation': 'centered-right', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 170)
def size_relation(clause: str) -> dict | None:
    if m := SIZE_RELATION.match(clause):
        return {'kind': 'shape-relation', 'relation': m.group(2), 'colorA': m.group(1), 'colorB': m.group(3)}


@rule('clause', 180)
def beneath(clause: str) -> dict | None:
    if m := BENEATH.match(clause):
        check = {'kind': 'shape-relation', 'relation': 'beneath', 'colorA': m.group(1), 'colorB': m.group(2)}
        if m.group(3):
            check['lineColor'] = m.group(3)
        return check


@rule('clause', 190)
def height_similar(clause: str) -> dict | None:
    if m := HEIGHT_SIMILAR.match(clause):
        # Some variants add "it is acceptable to have the blue box height be shorter or
        # taller" — the reviewed reading keeps the comparison as a factor-of-two band
        # (VisualChecks 'height-band'); a plain "similar" stays an equality read.
        if re.search(r'acceptable', clause):
            return {'kind': 'shape-relation', 'relation': 'height-band', 'colorA': m.group(1), 'colorB': m.group(2)}
        return {'kind': 'shape-relation', 'relation': 'height-similar', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 200)
def no_vertical_gap(clause: str) -> dict | None:
    if m := NO_VERTICAL_GAP.match(clause):
        return {'kind': 'shape-relation', 'relation': 'no-vertical-gap', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 340)
def approx_same(clause: str) -> dict | None:
    if APPROX_SAME.match(clause):
        return {'kind': 'look-same', 'approx': True}


@rule('clause', 350)
def not_jagged(clause: str) -> dict | None:
    if NOT_JAGGED.match(clause):
        return {'kind': 'one-shape', 'shape': 'box'}


@rule('clause', 530)
def not_touching(clause: str) -> dict | None:
    if m := NOT_TOUCHING.match(clause):
        return {'kind': 'shape-relation', 'relation': 'not-touching', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 540)
def touching(clause: str) -> dict | None:
    if m := TOUCHING.match(clause):
        return {'kind': 'shape-relation', 'relation': 'touching', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 550)
def corner(clause: str) -> dict | None:
    if m := CORNER.match(clause):
        return {'kind': 'shape-relation', 'relation': f'corner-{m.group(2)}',
                'colorA': m.group(1), 'colorB': m.group(3)}


@rule('clause', 560)
def right_of(clause: str) -> dict | None:
    if m := RIGHT_OF.match(clause):
        return {'kind': 'shape-relation', 'relation': 'right-of', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 640)
def gaps_equal(clause: str) -> dict | None:
    if m := GAPS_EQUAL.match(clause):
        return {'kind': 'shape-relation', 'relation': 'gaps-equal', 'dimension': m.group(1),
                'colorA': m.group(2), 'colorB': m.group(3)}


@rule('clause', 650)
def gap_between(clause: str) -> dict | None:
    if m := GAP_BETWEEN.match(clause):
        if 'no horizontal gap' in clause:
            # The no-gap branch's colours are the alternation's second pair (4, 5); (3) is the
            # "vertical|horizontal" gap word of the other branch.
            return {'kind': 'shape-relation', 'relation': 'no-horizontal-gap', 'colorA': m.group(4), 'colorB': m.group(5)}
        return {'kind': 'shape-relation', 'relation': f'{"vertical" if m.group(3) == "vertical" else "horizontal"}-gap',
                'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 670)
def box_count(clause: str) -> dict | None:
    if m := BOX_COUNT.match(clause):
        body = re.sub(r'^there\s+(?:is|are)\s+', '', clause)
        head = re.match(r'^(a\s+single|only\s+one|only\s+|one|two|three|four)\b', body)
        count = {'a single': 1, 'only one': 1, 'only ': 1, 'one': 1, 'two': 2, 'three': 3, 'four': 4}.get(
            head.group(1) if head else None)
        return {k: v for k, v in {'kind': 'box-count', 'count': count, 'color': m.group(1)}.items() if v}


@rule('clause', 680)
def same_size(clause: str) -> dict | None:
    if m := SAME_SIZE.match(clause):
        if 'same height' in clause:
            return {'kind': 'same-dimension', 'dimension': 'height', 'count': 2}
        if m.group(1):
            return {'kind': 'same-dimension', 'dimension': 'size', 'count': 2,
                    'colorA': m.group(1), 'colorB': m.group(2)}
        return {'kind': 'same-dimension', 'dimension': 'size', 'count': 4 if 'four' in clause else 2}


@rule('clause', 690)
def shade_box(clause: str) -> dict | None:
    if m := SHADE_BOX.match(clause):
        return {'kind': 'one-shape' if clause.startswith('the box') else 'solid-line',
                'color': m.group(1), 'shades': True}


@rule('clause', 820)
def half_height(clause: str) -> dict | None:
    if m := HALF_HEIGHT.match(clause):
        return {'kind': 'shape-relation', 'relation': 'half-height',
                'colorA': m.group(1), 'colorB': m.group(2), 'colorC': m.group(3)}


@rule('clause', 930)
def presence(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+(?:anything\s+displayed|at\s+least\s+one\s+box)\s+below(?:\.\s*it\s+is\s+ok\s+to\s+have\s+one\s+letter\s+["\']x["\'])?\s*$', clause):
        return {'kind': 'presence'}


@rule('clause', 940)
def one_shape_2(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+a\s+tiny\s+box\s+below$', clause):
        return {'kind': 'one-shape', 'shape': 'box', 'variant': 'tiny'}


@rule('clause', 1000)
def one_shape_3(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+is\s+a\s+(?:{COLOR}\s+)?(?:filled\s+)?(?:green\s+)?box\s+below\s+and\s+no\s+red\s*\.?$', clause):
        return {'kind': 'one-shape', 'shape': 'box', 'color': m.group(1) or 'green'}


@rule('clause', 1060)
def one_shape_4(clause: str) -> dict | None:
    if re.match(r'^there\s+is\s+a\s+(?:green\s+or\s+yellow|yellow\s+or\s+green)\s+box\s+below$', clause):
        # §14.2.1 background two-value fallback: either stated colour satisfies.
        return {'kind': 'one-shape', 'shape': 'box', 'colors': ['green', 'yellow']}


@rule('clause', 1100)
def shape_relation(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+is\s+no\s+space\s+between\s+the\s+{COLOR}\s+and\s+{COLOR}\s+boxes\s+below$', clause):
        return {'kind': 'shape-relation', 'relation': 'touching', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 1110)
def shape_relation_2(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+are\s+only\s+two\s+boxes\s+below\s+and\s+there\s+is\s+space\s+between\s+the\s+{COLOR}\s+box\s+and\s+the\s+{COLOR}\s+box$', clause):
        return {'kind': 'shape-relation', 'relation': 'not-touching', 'colorA': m.group(1), 'colorB': m.group(2)}


@rule('clause', 1130)
def one_shape_5(clause: str) -> dict | None:
    if m := re.match(r'^there\s+is\s+a\s+filled\s+(black|green|blue|red)\s+rectangle$', clause):
        return {'kind': 'one-shape', 'shape': 'box', 'color': m.group(1)}


@rule('clause', 1140)
def box_count_2(clause: str) -> dict | None:
    if m := re.match(rf'^there\s+are\s+(\d+)\s+filled\s+{COLOR}\s+rectangles?\s*(?:and\s+no\s+red\s*)?$', clause):
        return {'kind': 'box-count', 'count': int(m.group(1)), 'color': m.group(2)}


@rule('clause', 1320)
def shape_relation_3(clause: str) -> dict | None:
    if m := re.match(rf'^in\s+the\s+following\s+test,\s+the\s+{COLOR}\s+(?:blocks|squares)\s+must\s+be\s+just\s+inside\s+the\s+top\s+and\s+sides\s+of\s+the\s+{COLOR}\s+rectangle$', clause):
        return {'kind': 'shape-relation', 'relation': 'inset-top-sides', 'colorA': m.group(1), 'colorB': m.group(2)}
