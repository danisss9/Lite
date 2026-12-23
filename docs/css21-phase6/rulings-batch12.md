# Ruling sheet, batch 12 — cases no machine check can settle

Draft, collected while every open screen case is given a verdict. Nothing here is excluded or
changed until it is ruled on. Each row says what the case asks, why it cannot be judged as it
stands, and the ruling proposed.

| # | Cases | What they ask | Why they are stuck | Proposed ruling |
| --- | --- | --- | --- | --- |
| 1 | `collapsing-border-model-005`, `-006` (official and WPT) | The table's outer border width comes from the first row only; wider borders below it spill into the margin (§17.6.2). | `border-collapse-006` (WPT, same directory) asks for the opposite: its green square is only filled when the widest border of **every** row sets the table's edge. Both cannot pass. Edge follows `border-collapse-006`, and so does Lite. | Exclude the four copies as contradicted by the suite's own later test. |
| 2 | `content-inherit-001` (official and WPT) | `.test:after { content: inherit }` should print the body's `content: 'PASSED'`. | §12.2: on elements, `content` always computes to `normal`, so there is nothing to inherit. The page states no pass condition. | Exclude as contradicting §12.2. |
| 3 | `background-attachment-004` (official) | A comparison with images on `www.w3.org`. | The page needs remote images; the evidence run has no network. The WPT copy is judged. | Exclude the official copy; the WPT copy stands for it. |
