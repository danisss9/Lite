# Ruling sheet, batch 12 — cases no machine check can settle

Draft, collected while every open screen case is given a verdict. Nothing here is excluded or
changed until it is ruled on. Each row says what the case asks, why it cannot be judged as it
stands, and the ruling proposed.

| # | Cases | What they ask | Why they are stuck | Proposed ruling |
| --- | --- | --- | --- | --- |
| 1 | `collapsing-border-model-005`, `-006` (official and WPT) | The table's outer border width comes from the first row only; wider borders below it spill into the margin (§17.6.2). | `border-collapse-006` (WPT, same directory) asks for the opposite: its green square is only filled when the widest border of **every** row sets the table's edge. Both cannot pass. Edge follows `border-collapse-006`, and so does Lite. | Exclude the four copies as contradicted by the suite's own later test. |
| 2 | `content-inherit-001` (official and WPT) | `.test:after { content: inherit }` should print the body's `content: 'PASSED'`. | §12.2: on elements, `content` always computes to `normal`, so there is nothing to inherit. The page states no pass condition. | Exclude as contradicting §12.2. |
| 3 | `background-attachment-004` (official) | A comparison with images on `www.w3.org`. | The page needs remote images; the evidence run has no network. The WPT copy is judged. | Exclude the official copy; the WPT copy stands for it. |
| 4 | `font-weight-018` (WPT only) | Text whose parent has weight 100, 200 or 300 and that asks for `bolder` should look bold. | The table in §15.6 says `bolder` against 100, 200 or 300 is 400, which is normal weight. Edge and Lite both follow the table, and so do the suite's `font-weight-bolder` references. | Exclude as contradicting §15.6. |
| 5 | `font-size-114` (WPT only) | `larger` and `smaller` should change the size of the Xs. | The page's own later rule, `span { font: 900 1em … }`, sets the size again, so every X is the same size in any engine that applies the cascade. | Exclude as defective. |
| 6 | `table-caption-003` (official and WPT) | Two green lines: the caption, then one line made of two cells. | In the page the caption stands between the two cells. §17.2.1 wraps only consecutive cells into one anonymous row, so each cell gets a row of its own and there are three lines. Edge and Lite both show three. | Exclude the two copies as contradicting §17.2.1. |
| 7 | `background-18` (WPT only) | A styled XML page. | Its style sheet, `18.css`, does not exist in the suite. Edge shows the page unstyled, and so does Lite. | Exclude as defective: a missing support file. |
| 8 | `font-147` (WPT only) | `font: 10px inherit, Ahem` is listed among the valid declarations, so its text should be set in Ahem. | §15.3: a family name that is the same as the keyword `inherit` has to be quoted, so the declaration is invalid. Edge drops it as well. | Exclude as contradicting §15.3. |
