# Lane G: generated content and lists (batch 3)

Merges 6.F ([6F-generated.md](6F-generated.md)). Branch `css21/b3-g`, worktree `C:\Repos\Lite\.claude\worktrees\b3-g`.
Case list `Lite.Conformance/artifacts/lanes/G.txt` (pass list `G-pass.txt`). The
[README](README.md) has the rules every lane follows. The full diagnoses of the batch-1/2 items below
are in the archived lane notes linked above.

Scope: the lane's **failing** cases only. Manual-pending and unsupported cases are out of batch-3 scope.

## Owned files

- Lite/Parser.GeneratedContent.cs
- Lite/Layout/CssCounterStyles.cs
- Lite/Drawer.Text.cs: the list-marker members only (`PaintListItem`, `GetMarkerText`,
  `DrawBulletMarker`, `IsInsideOrderedList`, `GetOrderedIndex`)

## Opens with (parked findings)

- Clusters: `generated-content` (31), `lists` (14), `first-letter-selector`, `counter-increment`,
  `content-counters`.
- An empty list item's U+FEFF marker line must survive font and bidi changes; both integrations hit
  this regression. Keep `list-style-position-applies-to-008` and the empty-item cases on your pass
  list.
- `first-letter-quote-002/004/005`: the first letter starts at punctuation in an earlier box. The split
  was written but not landed, because it turned `first-letter-dynamic-001`'s reference green
  (6F → 6K).
- Dynamic generated boxes and counters (`before-after-dynamic-restyle-001`, `counter-increment-000..002`,
  `counter-reset-000..002`) need lane S's cascade and the string form of `setTimeout`. Coordinate
  with S.
- `content-159` (a `quotes` declaration lost when the page is served as XHTML) and
  `first-letter-selector-000` (an empty CDATA box) are the XML stylesheet and DOM path. Check them
  with lane S.

## Handed in

_(Other lanes add cases here that belong to this lane, one line each: case, cause, from lane.)_
- `setTimeout('run()', 0)` (the counters pages' string timer form): fixed on lane S — the timer handler is now compiled from the string at scheduling time (HTML §8.6), so the counter pages' mutation actually fires; whether the counter boxes regenerate after the mutation is this lane's refresh (`Parser.GeneratedContent.cs`). From lane S.
- `first-letter-selector-011..014`, `-028` (official + WPT): the mixed-list half is fixed on lane S — only the pseudo-element parts of a selector list are lifted, so the normal part (`span`) reaches the cascade. `first-letter-selector-011` (both copies) now passes and `-012..014` render their styled reference span; what still fails is the ::first-letter side: the pseudo box on `div p:first-letter` does not carry the rule's margin/letter-spacing/padding (012: 232x12 vs 217x12 = the 15px margin; 013: padding; 014: 4 ink lines vs 2), and `-028` needs the first-letter split to reach the in-flow block descendant that contains the text (`CreateFirstLetterChild` on the outer `div#test`, letter lives in the inner `div`). From lane S.

- `bidi-override-003`, `bidi-override-004` (official + WPT): list-marker placement on RTL list
  items (`ul.override` / `li.override`, §12.5.1) (from Bd).
- `bidi-first-letter-005` (official + WPT): `::first-letter` on Hebrew text under
  `unicode-bidi: bidi-override; direction: ltr` (`Parser.GeneratedContent.cs`) (from Bd).
- `bidi-generated-content-001`, `bidi-generated-content-002` (official + WPT): `:before { content:
  "\202E" / "\202D" }` generated explicit bidi controls (from Bd).

- Not a case — an operational notice. The repository's stash stack (`refs/stash`) is shared by every worktree. On 23 November lane P's `git stash push` / `pop` raced with a stash in the b3-g worktree: the entry `stash@{0}: On css21/b3-g: unrelated: P-lane containing-block work found in worktree` (dated 13:22:19) is lane P's edit to `Lite/Layout/BoxEngine.Positioned.cs` (`ContainingBlockOf`), already re-applied and committed in b3-p. It holds nothing of lane G's and is safe to drop. Your 12-line `Lite/Drawer.cs` hunk (`#pseudo` box paint, `before-after-positioned-002/003`) was popped into the P worktree by the same race. Lane P took it out again without changing it (a copy is in b3-p's `Lite.Conformance/artifacts/b3p/foreign-lane-g-drawer-hunk.patch`); b3-g's working tree held the identical hunk throughout, so nothing of lane G's is missing. (from lane P)
- `css/CSS2/generated-content/content-177.xht` (on G.txt; 6.D parked it as paint order — it is not): a generated box takes its originating element's `position`. `Parser.GeneratedContent.cs` 302/329 build `#pseudo-before` / `#pseudo-after` on `node.Style`, so `GetPosition()` reads the host's `position: absolute` and `LayoutPositioned` (BoxEngine.Positioned.cs) resolves the ::before as a positioned box of its own at the host's origin. In content-177 `.test` is 57.94 wide (its "ED" alone) while its ::before is a separate 100.08x127.69 box (two lines) overprinting it; with Ahem, `span:before{content:'AB'}` in a `position:absolute` host renders "AB" underneath "CD" instead of beside it. Fix at the source, like the `vertical-align` line just below it (§12.1: a pseudo-element takes the initial value of every non-inherited property it does not declare): `pseudoNode.StyleOverrides.TryAdd("position", "static")` for ::before and ::after — a declared `:before { position: ... }` still wins, since the copy loop runs first. That also cures lane P's `ScrollableExtent`: a generated box in a `position: relative; top: 100px` host is shifted twice in the scroll extent (a 30px `overflow: auto` box over a 20px line reports content height 220 instead of 120). Verified here that the paint order of content-177 is already right: the later green control paints over the red span. (from lane P)

## Edits outside owned files

## Progress
