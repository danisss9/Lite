# Lane Bd: bidi (batch 3)

Merges 6.G ([6G-bidi.md](6G-bidi.md)). Branch `css21/b3-bd`, worktree `C:\Repos\Lite\.claude\worktrees\b3-bd`.
Case list `Lite.Conformance/artifacts/lanes/Bd.txt` (pass list `Bd-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Layout/Bidi.cs
- Lite/Layout/BidiClassTable.cs
- Lite/Layout/BoxEngine.Inline.cs: `ReorderForBidi` and its helpers. Agree any line-assembly change
  with lane T, which merges before you.

## Opens with (parked findings)

- Clusters: `bidi-text` (19), the bidi cases of `css/CSS2/text` (12), `bidi`, `text-align-bidi`,
  `bidi-list`, `bidi-override`, `bidi-border-collapse`.
- `text-align-bidi-008..010`: justified RTL lines end 10px apart. This is the known RTL start-edge
  asymmetry (6M → 6G).
- `border-conflict-element-029`: rtl column order and the conflict winner. Coordinate with lane Tb on
  `BuildGrid`/`CellX`.
- Keep the UAX #9 §5.2 rule: strip only RLE/LRE/RLO/LRO/PDF from rendered text, never BN. Breaking it
  caused a batch-2 regression.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_

- `css21-official/html4/containing-block-018.htm` (official only; the WPT twin has no filler text): under `direction: rtl` the inline boxes of a line stay in left-to-right order. `#test`'s first line lays `#first-box` at [192.09..486.33], a space, then `#last-box`'s first "Filler Text" at [490.77..561.15]; in an rtl paragraph the first logical inline box starts at the right content edge (506.15) and the next follows to its left, the leftover space at the line's left. The text runs themselves are ltr and read correctly inside their boxes. Depends also on lane T's fragment fixes for the same case (T-text.md). (from lane P)
- `css/CSS2/positioning/abspos-024.xht`, `abspos-027.xht` and their official twins (on P.txt): the engine has no presentational hint for the HTML `dir` attribute — `GetDirection` reads the computed `direction` style only, and nothing in the parser maps `dir="rtl"` to `direction: rtl` (HTML 4 §B.3.1: `[dir=rtl] { direction: rtl; unicode-bidi: embed }`, and the mirror for ltr). Both tests set rtl on `<body dir="rtl">`: abspos-024's abs-pos green box must take its static position at the body's right content edge (over the control's 4em red right border) and abspos-027's auto-margin table centres under rtl; ours lays both out as ltr. `Select-String` over `Lite/` finds no `dir`-attribute handling. (from lane P)

## Edits outside owned files

## Progress
