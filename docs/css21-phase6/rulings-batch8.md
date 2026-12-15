# Batch 8 ruling sheet (11 December 2026)

This sheet holds the route-queue cases that no machine judge can read. Lane J found them while sorting the
route lanes' exclusion proposals (R1–R5) and its own `J.txt`. Each row gives a recommendation and one
alternative. Mark each row **R** (take the recommendation) or **A** (take the alternative), or write your
own ruling. Lane J records the rulings in `Lite.Conformance/Css21/css21-applicability.json` after you rule.
Nothing below has been written to that file yet. Nothing in the engine has changed.

**The rule this sheet follows.** Your 8 December ruling clears the route queue by machine judges only,
never by eye or by a model. A case is on this sheet only if both of these hold:
- the stated condition cannot be read by any check without someone judging a picture or rewriting the
  sentence;
- or the page contradicts the spec or its own markup.

Cases that a check can read, even an unwritten one, are not here. They are in `J-judges.md`
("Batch 8 (lane J)") as judge gaps for wave 2. Cases waiting on an engine fact are listed there too.

**Evidence.** The readings come from this worktree (`css21/b8-j`, base `5aad01d4`), run one case list at
a time through `Lite.Conformance` (screen medium). They are not baseline shards.

**What a defective ruling needs.** The inventory validator (`Css21Inventory.ValidateReplacements`)
accepts a `defective` row only if every replacement meets all four conditions:
- it is an `applicable` case in its own suite;
- it covers the same media;
- it shares at least one obligation id;
- it passes.

The replacements named below meet all four today.

## Triage of the exclusion proposals (for context)

R1 and R4 proposed nothing. R2, R3 and R5 proposed **146 case copies**; the lanes' notes list a few twins
once, so their own arithmetic reads 139. J sorted each copy into one bucket:

| Bucket | Cases | Where it goes |
|---|---|---|
| 1. Judge gap, fixed in J's files this batch | 4 | `inlines-007`, `outline-color-001/002`, `border-bottom-color-057` now pass on a machine route |
| 2. Judge gap, for wave 2 | 112 | named fixes per route lane, in `J-judges.md` |
| 3. Engine fact missing | 27 | side channels for lane T (small-caps, resolved variant and generic family), and the `:visited` harness fact |
| 4. True residue | 3 | rows 3 and 4 below |
| **Total** | **146** | |

Four further cases of bucket 3's class are not in these proposals: `escapes-001` ×2 and
`margin-collapse-020/021` ×2 sit on `J.txt` as lane T's hand-ins (the UA default font, ruling 10's ground).

Rows 1 and 2 come from `J.txt`, not from a proposal.

## Index

| # | Item | Recommendation | Moves | Kind of ruling |
|---|---|---|---|---|
| 1 | `html-precedence-005` (WPT) | defective `contradicts-target` → `html-precedence-002` (WPT) | 1 | Clear |
| 2 | `vertical-align-sub-001`, `vertical-align-super-001` (×2), `content-177` (WPT) | keep applicable; J adds a reviewed edge-blend budget for the reftest | 5 | Choice |
| 3 | `border-color-applies-to-008` (WPT) | defective `self-contradiction` → official `border-color-applies-to-008` | 1 | Clear |
| 4 | `white-space-mixed-004` (×2) | `no-machine-oracle` | 2 | Clear under the 8 December rule |
| | **Total** | | **9** | |

## Rows

### 1. `html-precedence-005` (WPT)

- **Cases (1, fails):** `css/CSS2/cascade/html-precedence-005.xht`. There is no official copy.
- **Stated sentence:** "This text should be green." It applies to
  `<font color="red" class="green">`, under the prerequisite user sheet
  `#hixie-cascade-tests .green { color: green; }`.
- **Why no check can pass it:** the check reads the sentence correctly, and the engine paints the text
  red, which follows the spec.
  - §6.4.4 treats a non-CSS presentational hint as an author rule with specificity 0, placed at the start
    of the author style sheet.
  - §6.4.1 ranks author normal rules above user normal rules.
  - So `color="red"` beats the user's `.green`, and the text is red.
- **How the defect arose:** the WPT `rel="alternate"` points at Hixie's `cascade/non/css/002.xml`. That was
  an XML document, where `<font>` carries no presentational hint, so the user rule won. The conversion to
  XHTML put `<font>` in the XHTML namespace, where the hint applies.
- **The sibling agrees with the spec:** `html-precedence-004` reverses the attributes
  (`<font color="green" class="red">`) and expects green.
- **Checks tried:**
  - `text-color` green, anchored at the instruction: fails with 257 red pixels;
  - the inline-user-sheet session (this batch), which serves the stated `<pre>` as the user sheet: still
    red, as the spec requires.
- **Proposal:** defective, `contradicts-target`. Replacement: `css/CSS2/cascade/html-precedence-002.xht`,
  `authored-equivalent`. It tests the same hint-versus-sheet rule and shares `css21.6.4.4`; it passes today
  on its `text-color` check.
- **Alternative:** `html-precedence-004` as the replacement instead. It is the true sibling, but it now
  waits on lane R5's three-paragraph reading (see `J-judges.md`), so it could be recorded only after that
  lands.
- **Moves:** 1 failing.

### 2. Reftests that draw green text over identical red text

- **Cases (5, fail):**
  - `css21-official/html4/vertical-align-sub-001.htm` and `vertical-align-super-001.htm`, judged through
    their WPT twins;
  - `css/CSS2/linebox/vertical-align-sub-001.xht` and `vertical-align-super-001.xht`;
  - `css/CSS2/generated-content/content-177.xht`.
- **Stated sentence:** "Test passes if there is no red" (and, for content-177, "a jumble of green letters
  and symbols that makes no sense"). The cases are reftests with a green-only reference. The
  vertical-align pair shares `vertical-align-sub-001-ref.xht`.
- **Why no check can read it as written:** the red and the green glyphs are laid out identically, and the
  engine places them correctly (`position: absolute` blockifies both spans, so `vertical-align` has no
  effect).
  - Every anti-aliased edge pixel still blends some red. For edge coverage *a*, the test pixel differs
    from the reference by a(1−a)·(red − white). That is at most 64 per channel, at a = ½.
  - The exact comparison fails on those fringes: diff at most 50 per channel, over 1,466 and 3,438
    differing pixels in the two measured runs.
  - No layout or paint fault is visible in the comparison. The WPT manifest carries no fuzzy metadata for
    these files, so the runner has no budget to apply.
- **Checks tried:**
  - the exact reftest compare;
  - the `no-red` scan, which finds the blended fringe pixels and fails.
- **Proposal:** keep applicable. J adds a reviewed **edge-blend budget** to these five reftests: a per-case
  fuzzy limit of `maxDifference ≤ 64` with a pixel cap equal to the reference's glyph-edge pixel count.
  - The bound comes from the blend arithmetic above, not from the observed diff.
  - A real failure (red text displaced, or red not covered) differs by about 255 at its pixels and still
    fails.
  - This is a judge change in J's files (`WptVisualPage.cs` or the reftest fuzzy lookup). It is on the
    sheet because it relaxes a reference comparison, which only you should allow.
- **Alternative:** `no-machine-oracle`. The pages ask for an exact overlay that a sub-pixel anti-aliasing
  rasteriser cannot meet.
- **Moves:** 5 failing (expected to pass under the budget; J verifies before recording).

### 3. `border-color-applies-to-008` (WPT)

- **Cases (1, fails):** `css/CSS2/borders/border-color-applies-to-008.xht`. The official copy passes.
- **Stated sentence:** "Test passes if there is a hollow green square." The markup is an inline
  `<div>Filler Text</div>` with `border: solid green`.
- **Why no check can read it:** every conforming render is a green ring around one line of text, about
  76×24 px, which is not a square. A check could pass this page only by reading "square" as "rectangle",
  which rewrites the stated condition. The official copy states "a green box below", which a check reads
  as written.
- **Checks tried:** `subject-box` hollow square (R3; the template is now excluded for this sentence).
- **Proposal:** defective, `self-contradiction`. Replacement:
  `css21-official/html4/border-color-applies-to-008.htm`, `authored-equivalent`, `css21.8.5.2`; it passes.
- **Alternative:** J judges the WPT copy through the official copy's sentence (a reviewed
  `twinDefect`-style route, as in batch 7 row 1). The page would stay applicable, but the profile would
  judge one page by another page's text.
- **Moves:** 1 failing.

### 4. `white-space-mixed-004`

- **Cases (2, fail as unsupported):** `css/CSS2/text/white-space-mixed-004.xht` and
  `css21-official/html4/white-space-mixed-004.htm`.
- **Stated sentence:** "The picture below should change from a smiley-face to a landscape when you hover
  over it."
- **Why no check can read it:**
  - The hover is easy: J's interaction spec can hover the `div`.
  - The condition is what the Ahem blocks depict, "a smiley-face" and then "a landscape". Neither
    picture has a reference, and no colour, box or text reading separates a landscape from any other
    arrangement of the same blocks.
  - A check of "the render changes and shows green, brown and lime" would pass many wrong layouts of the
    `white-space` switch the test exists for.
- **Checks tried:** `InteractionSpec("hover")` with a colour inventory (a partial reading; rejected as a
  false-pass risk).
- **Proposal:** `no-machine-oracle`, `css21.16.6.1`.
- **Alternative:** an approved render (`css21-approved-renders.json`) of the hovered state. This would need
  an exception to the 8 December ruling, because someone approves the picture by eye.
- **Moves:** 2 failing.

## Cases that move, per outcome (if every recommendation is taken)

| Outcome | Rows | Failing |
|---|---|---|
| defective `contradicts-target` | 1 | 1 |
| defective `self-contradiction` | 3 | 1 |
| keep applicable, J's reviewed edge-blend budget | 2 | 5 |
| `no-machine-oracle` | 4 | 2 |
| **Total** | | **9** |

Excluded by an applicability ruling alone: 4 cases (rows 1, 3 and 4). Row 2 needs J's judge change after
you rule.

**Order of recording.** Rows 1, 3 and 4 can be recorded at once: their replacements pass today, or they
need none. Row 2 needs no applicability change; J lands the budget and re-runs the five cases and the
curated gates before it counts.
