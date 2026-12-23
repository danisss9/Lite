# Ruling sheet, batch 12 — cases no machine check can settle

**Ruled on 23 December 2026.** Row 1: option (a), keep the browsers' behaviour and publish the
deviation. Rows 2 to 8: exclude as proposed. The twelve copies are recorded in
`Lite.Conformance/Css21/css21-applicability.json`.

These were the last open cases: the other 17,791 applicable copies pass. An exclusion as defective
is only valid while a passing case carries the same section, named in the last column. Each row says
what the case asks, why it cannot be judged as it stands, and the ruling proposed.

| # | Cases | What they ask | Why they are stuck | Proposed ruling | Stands in |
| --- | --- | --- | --- | --- | --- |
| 1 | `collapsing-border-model-005`, `-006` (official and WPT) | The table's outer border width comes from the first row only; wider borders below it spill into the margin (§17.6.2). | The cases are right by the 2011 text: §17.6.2 says user agents **must** take the width from the first row. `border-collapse-006` (WPT, newer) asks for the opposite: its green square is only filled when the widest border of every row sets the table's edge. Both cannot pass. Edge follows `border-collapse-006`, and so does Lite, which is a deviation from the 2011 text. | Either (a) keep the browsers' behaviour, exclude the four copies as superseded in this profile and publish the deviation; or (b) follow the 2011 text, change the engine and exclude `border-collapse-006` instead. | (a) `border-collapse-006` (WPT); (b) `collapsing-border-model-005` (WPT) |
| 2 | `content-inherit-001` (WPT only) | `.test:after { content: inherit }` should print the body's `content: 'PASSED'`. | §12.2: on elements, `content` always computes to `normal`, so there is nothing to inherit. The page states no pass condition. | Exclude as contradicting §12.2. | `content-160` (WPT), which asks for the same `content: inherit` and accepts an empty result |
| 3 | `background-attachment-004` (official) | A comparison with images on `www.w3.org`. | The page needs remote images; the evidence run has no network. The WPT copy is judged. | Exclude the official copy; the WPT copy stands for it. | `background-attachment-004` (WPT) |
| 4 | `font-weight-018` (WPT only) | Text whose parent has weight 100, 200 or 300 and that asks for `bolder` should look bold. | The table in §15.6 says `bolder` against 100, 200 or 300 is 400, which is normal weight. Edge and Lite both follow the table, and so do the suite's `font-weight-bolder` references. | Exclude as contradicting §15.6. | `font-weight-rule-004` (WPT): `bolder` against 400 |
| 5 | `font-size-114` (WPT only) | `larger` and `smaller` should change the size of the Xs. | The page's own later rule, `span { font: 900 1em … }`, sets the size again, so every X is the same size in any engine that applies the cascade. | Exclude as defective. | `font-size-110` and `-111` (WPT): `larger` and `smaller` |
| 6 | `table-caption-003` (official and WPT) | Two green lines: the caption, then one line made of two cells. | In the page the caption stands between the two cells. §17.2.1 wraps only consecutive cells into one anonymous row, so each cell gets a row of its own and there are three lines. Edge and Lite both show three. | Exclude the two copies as contradicting §17.2.1. | `table-caption-002` (WPT): captions among cells and rows |
| 7 | `background-18` (WPT only) | A styled XML page. | Its style sheet, `18.css`, does not exist in the suite. Edge shows the page unstyled, and so does Lite. | Exclude as defective: a missing support file. | `background-20` (WPT), the same subject in XML |
| 8 | `font-147` (WPT only) | `font: 10px inherit, Ahem` is listed among the valid declarations, so its text should be set in Ahem. | §15.3: a family name that is the same as the keyword `inherit` has to be quoted, so the declaration is invalid. Edge drops it as well. | Exclude as contradicting §15.3. | `font-family-rule-004a` (WPT): `inherit` inside a list of names |
