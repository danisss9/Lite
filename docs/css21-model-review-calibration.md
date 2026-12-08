# CSS 2.1 model-review calibration — results (2026-11-22)

Route: `scripts/review-css21-renders-llm.py`, session-reviewer channel
(model `account:zai-start-plan/GLM-5.3-Flash` via ZCode subagents, vision-only:
Read/Write tools, no pixel measurement; 3 independent variants per group — full
page, 2× test-region zoom, 4× detail crop; pass only on 3× agreement with
≥0.8 confidence and no incoherent clauses). The Anthropic API channel remains
available in the same tool for a reproducible re-run with a different model.

## Corpus

- 641 dumped cases: 321 known-pass + 320 known-fail sampled from
  `artifacts/css21-full-screen-baseline.csv` by reftest-twin / strict-check /
  red-scan routes, plus 170 valid deliberately-broken renders (element-targeted,
  family-matched; unchanged and colliding alterations skipped; 0 mixed-truth
  groups after the pixel-diff, collision and `attacks()` guards).
- 609 reviewable groups × 3 variants = 1,827 judgments, all merged
  (`model-review-records.jsonl`; model id, prompt hash, channel and per-call
  evidence in every record).

## Gate result: the route fails; no family may be enabled

```
609 groups: 322 pass, 241 fail, 46 unsure (92.4% decided), 0 call errors

False-pass gate (95% Clopper-Pearson upper; exit rule ≤ 1%)
  known-fail (baseline)   95/236 false passes (40.3%), upper 45.8%
  broken renders           5/140 false passes ( 3.6%), upper  7.4%

True-pass sensitivity (known-pass judged pass): 222/233 (95.3%)
```

Every family's false-pass upper bound is far above the gate, and the sample
floors (≥299 clean truth-fail samples per family at the 1% gate) are unmet, so
formally every family reads "not measurable"; substantively, a 40% disagreement
rate needs no interval to disqualify the route as pass evidence.

## Why the 95 baseline false passes happen (decomposed against the
current harness, re-run on all 95: all still fail today, so the truth is not
stale)

| class | n | what it is |
|---|---|---|
| twin pixel-mismatch | 44 | render ≠ reference; the stated sentence may still hold visually (oracle checks more than the sentence) |
| strict-check geometry | 22 | machine checks measured precision (2px vs 656px centering gaps, segments not one straight line, square-vs-round dot, 0/2 shapes) |
| other machine checks | 22 | painted-text token counts, ink-band counts, bidi ink analysis |
| strict-check detector misfires | 5 | e.g. "missing lines (0 blue, 0 orange)" while both bars plainly render |
| failure-red | 2 | genuine red visible — see below |

Verified by eye (this reviewer re-inspected the renders):

- **Genuine reviewer miss** — `column-horizontal-alignment-003` ("Filler Text"
  horizontally centered): the render has the text flush left (harness: gaps
  2px and 656px); the reviewer wrote "roughly equal side gaps" and passed at
  0.85. A visible miss, not a precision artifact.
- **Genuine reviewer miss** — `content-142` ("only the words PASS PASS appear
  in the box"): the reviewer's own evidence notes "a small black square just
  below the box's bottom-left border" — a disallowed painted token — and still
  passed at 0.85.
- **Harness oracle error** — `c5525-fltmult-000` ("four blocks … matching cross
  section"): failed for "10638 red pixels", but the red is a labelled *Red*
  block of the test content itself; the render plainly satisfies the sentence
  and the reviewer's pass is visually correct.
- **Harness oracle error** — `padding-top-applies-to-008/010` ("space between
  the blue and orange lines"): failed as "missing lines (0 blue, 0 orange)"
  while both bars render clearly. The reviewer's pass is visually correct.

## Controlled-defect escapes (5 of 170)

- 3 are corpus noise: the alteration cannot violate the sentence as written
  (`deleted` removed glyphs the sentence doesn't count; `reddened` reddened a
  text glyph when the sentence forbids only red *borders*).
- 2 are real near-miss acceptances: an 18° hue-shifted green background read as
  "green" (#507), and a 2px horizontal shift read as "edges aligned" (#608).
- Net real false-pass rate on controlled defects ≈ 1.4–3.6% — at or above the
  1% gate even before the oracle-disagreement problem.

## Conclusions

1. **The model-review route must not be enabled** — not as pass evidence and,
   at this configuration, not for blind pre-screening either: a 40% disagreement
   rate with the harness oracle on known-fails means a model "pass" carries no
   evidence weight.
2. The disagreement is dominated by **oracle-vs-sentence divergence** (the
   harness's machine checks measure more than the stated sentence, and two
   detector families demonstrably misfire) — not purely model error. But the
   exchange standard for an evidence route is agreement with the deciding
   oracle, so the distinction changes the diagnosis, not the verdict.
3. Real vision misses exist and are material (visible layout errors accepted at
   0.85 confidence), confirming the plan's pixel-precision risk and adding a
   presence-family risk the plan did not anticipate.
4. **The calibration harness itself paid for its keep**: it exposed two harness
   oracle bugs worth fixing independently —
   - `padding-top-applies-to-008/010` line-detector reports "missing lines"
     when the lines render;
   - the red-scan counts test-content red (`c5525-fltmult-000`'s labelled Red
     block) as failure red.
5. The tooling stays: `prepare`/`review`(API)/`merge`/`report` are reusable for
   a calibration of a different reviewer (a stronger model via the pinned API
   channel), and the calibration corpus + records are the baseline any future
   route must beat.

## Re-run instructions

    python scripts/review-css21-renders-llm.py prepare  Lite.Conformance/artifacts/css21-llm-calibration/dump --index calibration-index.json
    ANTHROPIC_API_KEY=... python scripts/review-css21-renders-llm.py review Lite.Conformance/artifacts/css21-llm-calibration/dump --index calibration-index.json --resume
    python scripts/review-css21-renders-llm.py report  Lite.Conformance/artifacts/css21-llm-calibration/dump --index calibration-index.json
