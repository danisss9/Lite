# Batch 9 queue: the 82 failing cases (17 December)

Measured on `vibe/b9-row1d` (`ed922241`). The 82 paths were re-run in one batch and every one failed exactly
as the sharded baseline reported, so none of them is a shard flake. `difference` compares a case's render with
its FIRST reference (the least of its reference graph), which is what the case is judged by.

| Case | Suite | Difference | First cause |
| --- | --- | --- | --- |
| `c544-valgn-000` | official | — (fail-closed check) | text-in-box: box 2 (top 115) is not lower than box 1 (top 118) |
| `containing-block-018` | official | — (fail-closed check) | 1800 red pixels (diagnostic) |
| `default-attribute-selector-007` | official | — (fail-closed check) | Stated pass condition holds (one green square): the shape at (7,50) 102x101 is not rectangular |
| `default-attribute-selector-008` | official | — (fail-closed check) | Stated pass condition holds (one green square): dominant color #ffa0a0a0, not green |
| `first-line-selector-016` | official | — (fail-closed check) | text-in-box: no green box below the instructions |
| `font-matching-rule-014` | official | — (fail-closed check) | painted-font: no painted run resolved the stated italic face (families: Arial) |
| `html-attribute-021` | official | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `html-attribute-022` | official | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `inline-formatting-context-018` | official | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `inline-formatting-context-019` | official | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `rtl-borders-001` | official | — (fail-closed check) | text-in-box: first line has no orange border on its right |
| `rtl-borders-001` | WPT | — (fail-closed check) | text-in-box: first line has no orange border on its right |
| `html-attribute-021` | WPT | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `html-attribute-022` | WPT | — (fail-closed check) | text-in-corner: no green box below the instructions |
| `html-precedence-005` | WPT | — (fail-closed check) | the filler text is green: ink is #ffff0000 |
| `c544-valgn-000` | WPT | — (fail-closed check) | text-in-box: box 2 (top 115) is not lower than box 1 (top 118) |
| `font-family-015` | WPT | — (fail-closed check) | 11 red pixels (diagnostic) |
| `font-matching-rule-014` | WPT | — (fail-closed check) | painted-font: no painted run resolved the stated italic face (families: Arial) |
| `font-size-116` | WPT | — (fail-closed check) | 27 red pixels (diagnostic) |
| `font-weight-016` | WPT | — (fail-closed check) | Stated pass condition holds (one green solid line): the shape 122x42 is not a line |
| `inline-formatting-context-018` | WPT | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `inline-formatting-context-019` | WPT | — (fail-closed check) | first-line-wider: first line (142px) is not wider than the second (142px) |
| `absolute-non-replaced-width-028` | WPT | — (fail-closed check) | the green scroll box shows inactive scrollbars: a scrollbar shows a thumb: it is active (vertical track 100%/thumb 92%, horizontal track 100%/thumb 0% |
| `default-attribute-selector-007` | WPT | — (fail-closed check) | Stated pass condition holds (one green square): the shape at (7,50) 102x101 is not rectangular |
| `default-attribute-selector-008` | WPT | — (fail-closed check) | Stated pass condition holds (one green square): dominant color #ffa0a0a0, not green |
| `first-line-selector-016` | WPT | — (fail-closed check) | text-in-box: no green box below the instructions |
| `text-decoration-va-sub-super-003` | WPT | — (fail-closed check) | the filler text has the stated lines: no under line is visible |
| `margin-em-inherit-001` | official | 1 rows / 392 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `padding-em-inherit-001` | official | 1 rows / 400 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `margin-em-inherit-001` | WPT | 1 rows / 392 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `padding-em-inherit-001` | WPT | 1 rows / 400 px | the auto height carries the strut's descent below the baseline (193.13px at 40px), so its last row is 13% covered; the reference paints a whole 194px box |
| `escaped-newline-001` | official | 12 rows / 652 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `escaped-newline-001` | WPT | 12 rows / 652 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `abspos-024` | official | 15 rows / 2814 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c5502-imrgn-r-006` | official | 15 rows / 450 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `escapes-001` | official | 15 rows / 1722 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `margin-collapse-020` | official | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `margin-collapse-021` | official | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `cascade-import-dynamic-control` | WPT | 15 rows / 853 px | HTML track (parked): script-driven iframe paint |
| `c5502-imrgn-r-006` | WPT | 15 rows / 450 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `margin-collapse-020` | WPT | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `margin-collapse-021` | WPT | 15 rows / 1318 px | same ground as the escapes: the reference's bars come from the UA default font |
| `abspos-024` | WPT | 15 rows / 2814 px | unclassified: reftest mismatch, needs its own diagnosis |
| `escapes-001` | WPT | 15 rows / 1722 px | the UA default font: the reference's cell grid comes from a face the default does not match |
| `root-box-002` | official | 16 rows / 2902 px | unclassified: reftest mismatch, needs its own diagnosis |
| `root-box-002` | WPT | 16 rows / 2902 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c42-ibx-ht-000` | official | 20 rows / 1300 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c42-ibx-ht-000` | WPT | 20 rows / 1300 px | unclassified: reftest mismatch, needs its own diagnosis |
| `list-style-position-024` | official | 24 rows / 128 px | unclassified: reftest mismatch, needs its own diagnosis |
| `list-style-position-024` | WPT | 24 rows / 128 px | unclassified: reftest mismatch, needs its own diagnosis |
| `floats-line-wrap-shifted-001` | WPT | 27 rows / 1420 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c542-letter-sp-001` | official | 30 rows / 3600 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c542-letter-sp-001` | WPT | 30 rows / 3600 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c25-pseudo-elmnt-000` | official | 36 rows / 14014 px | unclassified: reftest mismatch, needs its own diagnosis |
| `c25-pseudo-elmnt-000` | WPT | 36 rows / 14014 px | unclassified: reftest mismatch, needs its own diagnosis |
| `cross-domain-iframe-paint-order.sub` | WPT | 40 rows / 1600 px | HTML track (parked): script-driven iframe paint |
| `content-177` | WPT | 41 rows / 3438 px | unclassified: reftest mismatch, needs its own diagnosis |
| `abspos-inline-007` | WPT | 42 rows / 7610 px | unclassified: reftest mismatch, needs its own diagnosis |
| `bidi-002` | official | 49 rows / 3335 px | unclassified: reftest mismatch, needs its own diagnosis |
| `bidi-002` | WPT | 49 rows / 3335 px | unclassified: reftest mismatch, needs its own diagnosis |
| `bidi-004` | WPT | 61 rows / 6713 px | unclassified: reftest mismatch, needs its own diagnosis |
| `vertical-align-sub-001` | official | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `vertical-align-super-001` | official | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `vertical-align-sub-001` | WPT | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `vertical-align-super-001` | WPT | 70 rows / 1466 px | the static positions agree; the green run paints over the red run, so every glyph edge is green-at-63%-over-red where the reference has green over the page |
| `c5502-imrgn-r-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5504-imrgn-l-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5507-ipadn-r-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5509-ipadn-l-003` | official | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5502-imrgn-r-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5504-imrgn-l-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5507-ipadn-r-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `c5509-ipadn-l-003` | WPT | 75 rows / 150 px | the text bar's cells land where the reference's swatch row has none: the span's `margin-right: -4em` |
| `inherit-static-offset-003` | WPT | 100 rows / 5000 px | unclassified: reftest mismatch, needs its own diagnosis |
| `overflow-propagation-001b` | WPT | 150 rows / 6190 px | HTML track (parked): script-driven iframe paint |
| `overflow-propagation-001c` | WPT | 150 rows / 6190 px | HTML track (parked): script-driven iframe paint |
| `root-canvas-001` | official | 160 rows / 25600 px | embedded documents (parked) |
| `root-canvas-001` | WPT | 160 rows / 25600 px | embedded documents (parked) |
| `floats-wrap-bfc-006` | official | 202 rows / 34258 px | unclassified: reftest mismatch, needs its own diagnosis |
| `floats-wrap-bfc-006` | WPT | 202 rows / 34258 px | unclassified: reftest mismatch, needs its own diagnosis |
| `abspos-001` | official | 494 rows / 118459 px | unclassified: reftest mismatch, needs its own diagnosis |
| `abspos-001` | WPT | 494 rows / 118459 px | unclassified: reftest mismatch, needs its own diagnosis |

## Shape of the queue

| Difference | Cases |
| --- | --- |
| fail-closed check (not a reftest) | 27 |
| a band | 26 |
| 15-20 rows | 17 |
| wholesale | 8 |
| one device row | 4 |

## The three diagnosed groups

- **One device row: `margin-em-inherit-001` and `padding-em-inherit-001` (4 copies).** The green box's auto
  height carries the strut's descent below the baseline (193.13px at a 40px font), so its last row is 13%
  covered; the reference paints a whole 194px box. Matching it means rounding a painted box's outer edge
  onto the device grid — the paint-time snapping batch 8 and 9 both parked because the global form lost 12
  cases. The targeted form (snap only a background's outer edge, only when the box is fractional) is the
  experiment to measure. It is worth at most the four copies above plus whatever in the "15-20 rows" bucket
  is the same fractional edge: the buckets below show that most of the queue is NOT a sub-pixel artefact, so
  this is a small lever, not the batch.

- **`vertical-align: sub`/`super` on an abspos box: `vertical-align-sub-001`, `-super-001` (4 copies).** Both
  spans already sit at the same static position; the difference is compositing. Our green run paints over
  the red run, so each antialiased glyph edge is green at 63% over red, while the reference has green over
  the page. No browser composites the reference's way either, so this group needs a ruling (a fringe
  tolerance, as the batch-9 row-1 budget already gives the look-same pair), not engine work.

- **The `c55xx` text-vs-swatch bars (10 copies).** The `span`'s `margin-right: -4em` puts the following cells
  where the reference's swatch row has the leading white cell. The same geometry bug in all five tests.
