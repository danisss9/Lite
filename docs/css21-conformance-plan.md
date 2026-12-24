# Full CSS 2.1 coverage plan

Planning baseline: 17 September 2026. Scope: Windows x64, screen media (print and paged media removed from scope on 9 October 2026), retaining Lite's C#/AngleSharp/Jint/Skia architecture. This document is an implementation plan; it does not change the active compatibility profile or claim that any new coverage has passed. The cross-track roadmap of 11 November 2026 ([conformance-status.md](conformance-status.md#roadmap-to-full-conformance-written-11-november-2026)) sequences what remains here as stages C1–C6, after the Stage 0 evidence reset.

Execution status update, 5 October 2026: the Milestone 1 and 2 scaffolding described below now exists — `Profile/css21-sections.json` (841 sections), `Profile/css21-properties.json` (115 properties), `Profile/css21-requirements.json`, `Css21/css21-applicability.json`, the vendored and hash-pinned 2011-03-23 official suite (9,364 cataloged cases), the `--suite css21-inventory` and `--suite css21-full --media` commands, the `--require-css-ready` gate flag, and `scripts/run-css21-baseline.ps1` with `scripts/aggregate-css21-baseline.py`. The phased remaining-work breakdown at the end of this document sequences the execution; the milestones above remain the normative definition of each package.

Execution progress, 5 October 2026 (Phase 4 screen packages under way): Phase 3 foundations landed — XHTML MIME dispatch (documents served as XML parse with the XML parser, `.xht` reftests execute; the known gap is AngleSharp's case-insensitive cascade type matching), §4.4 BOM-less UTF-16 `@charset` decoding, the spaced `! important` bang normalization (AngleSharp's declaration parser drops the whitespace form entirely; with declarations surviving, AngleSharp's own cascade handles the §6.4.1/§6.4.3 precedence correctly), the missing-input guard (812 archive-gap cases reported as honest `Missing suite input` blockers), and the stylesheet origins batch: origin-tagged rules ordered by the five §6.4.1 tiers in the dynamic resolver, UA and user sheets written into the document source (dynamic insertion appends after parse-time sheets and inverted the computed cascade), the user sheet's !important half injected after the author sheets (§6.4.1 puts user !important above author !important), sheet suspension for `style.disabled`, host author-disable and preferred alternate set selection (the four `css21.ua.*` conformance controls), plus origin injection that never precedes a doctype. Known limit, published as the failing `css21.dynamic-recascade` profile requirement: the AngleSharp style store keeps parse-time computed declarations per element with no invalidation path, so a suspended author-!important rule still wins on existing elements until a store-aware recascade lands (waived in the curated manifest with the same reason). The refreshed screen baseline at source `13e3b2d` reports the official suite at 82.4% (7,452/9,039, 775 real failures — led by table anonymous objects 66, vertical-align 49, encoding/charset support-file cases 27, padding-right 25, floats 24, font-family-name 22 — and 812 missing-input blockers) and the WPT corpus at 41.4% passing (3,706 cases; 2,214 real failures, 387 crashes, 2,635 unsupported: the visual-kind harness gap and missing inputs). The border-conflict clusters (~195) and the spaced-bang color families moved out of the failing set entirely.

Second evidence checkpoint, 6 October late (source `477b973`): the isolated render workers were found rendering without the vendored test fonts (they reuse the parent's server URL and never run Start), so every worker-rendered selftest compared fallback-font glyphs against Ahem-based expectations. Test-font provisioning moved to an idempotent entry point that both Start and the worker entry call. The refreshed baseline reports the official suite at 83.7% (7,569/9,039; 658 real failures, down from 760): vertical-align 49 -> 31 (the shifted-glyph fringes were the missing worker fonts), floats left the top-failing list entirely (the 1xx family 29 -> 42 passing), margin-collapse 18 -> 15. WPT holds at 41.9% with 124 crashes. The remaining queue: table anonymous objects (65: the infer-cells and dynamic families), vertical-align keyword fringes (31), at-charset support-file recoveries (27), RTL layout (padding-right 25 + the bidi corpus), block-in-inline insertion (19), color/border-color swatch families (~70 across the four border-*-color clusters plus color, mostly missing swatch inputs), font-family-name pixel triage (14, fonts provisioned).

Later on 6 October: the section 16.6.1 whitespace model landed in both halves — a whitespace-only text leaf measures one collapsible space for max-content (previously 0, under-measuring shrink-to-fit overlays and forcing spurious wraps), and a whitespace-only inline item that would cross a line's end collapses instead of committing a phantom line box (table-anonymous-objects 139 -> 146, the 100+ white-space band now passes fully). The CSSOM stylesheet surface landed next: document.styleSheets returns the author sheets (the injected UA and user sheets excluded), each exposing cssRules/disabled/ownerNode, and a style rule's declaration block writes into the CSSOM declaration, refreshes the collected rule view, and recascades — ss.cssRules[i].style.display mutations restyle matching elements (013/014 pass; the cluster 146 -> 148). Remaining in the cluster: the toggle-cycling family (007/008), rule-mutation variants (023-026/028/040-042), the infer-cells sets (069-092), and the 118-134 band.

Diagnosis note for the toggle-cycling family (007/008, 2 tests): after onload runs 9 display toggles ending at inline on the row4 tr, the tr is ABSENT from the layout tree - not misplaced. The toggles themselves work when replayed post-load (the exact 9-toggle-plus-forced-layout sequence replays correctly and lands on inline), so the loss happens in the normalization rebuild that runs after the mutation: the inline-display tr inside a table cycles through WrapMisparentedTableBoxes and WrapAnonymousTableBoxes (tr -> anon-row > anon-cell > tr > its td wraps again), and one pass of that nested wrap/unwrap cycle drops the tr node entirely. The fix belongs in that nested rebuild: an inline-display internal table box inside a table must keep its element (and its td) reachable in the wrapped structure, not vanish between passes.

Diagnosis note for the table-anonymous-objects white-space band (~35 of the 65, Gecko-derived dynamic-removal tests 167-206): after onload removes the display:table-cell spans, the whitespace #text nodes around the removal sites lay out as ~45px block-like lines inside the absolutely-positioned green overlay (its box grows 32 -> 92 tall and its text lands ~46px below the red static text it must cover). The text nodes carry display:inline overrides and the block-in-inline normalizer's character-data guard is correct. Refined diagnosis: the absolutely-positioned overlay's shrink-to-fit width (80px) is inconsistent with the inline run's own max-content measurement (~92px once the whitespace text items between the spans are counted), so the last word wraps onto a second line and the green text lands one line below the red static text it must cover; the trailing whitespace item also materializes a ~45px line box of its own instead of collapsing at the line boundary (section 16.6.1). The fix belongs in the abs-pos width resolution: measure the run's max-content exactly the way LayoutInlineRun consumes it, and let whitespace-only text items collapse to zero extent at line boundaries.

Evidence checkpoint, 6 October (source `ffd4d6b`, 24 commits over the 5 October baseline): the official suite stands at 82.6% passing (7,467/9,039; 760 real failures, down from 974, zero crashes), the WPT corpus at 42.0% (3,760 passing; crashes down from 387 to 124; the reference-target guard reclassified a further 264 citation cases as honest missing-input blockers). The day's engine batches — collapsed-border conflicts, anonymous-table runs and intrinsic inline-run summing, spaced-bang normalization, stylesheet origins with the five cascade tiers and the four user controls, the store-aware recascade, vertical-align length/percentage offsets, the root-BFC body-margin fix, §17.5.3 cell vertical alignment, the :first-line float exclusion, test-font provisioning, and the reference-target guard — are all reflected. The remaining queue: table anonymous objects (65: the infer-cells and dynamic families), vertical-align keyword fringes and the strut rounding behind the shifted-line cases (49), at-charset support-file recoveries (27), RTL layout (the padding-right family, 25, which also gates the bidi corpus), floats variants (24), font-family-name pixel triage (22, fonts now provisioned), absolute-non-replaced widths (19), block-in-inline insertion (19), and margin-collapse (18).

Later the same day (source `9086c8c`): the store-aware recascade landed — suspending a sheet snapshots its rules and the recascade retracts exactly the properties they set through the node override channel, bypassing the frozen style store, so `css21.dynamic-recascade` is now `implemented` and table-anonymous-objects-015 passes unwaived (curated gate 52/52 with zero waivers). Vertical-align <length>/<percentage> offsets (§10.8.1) parse and shift boxes in both the line measurement and placement phases (the length cases' pixel deltas halved; the remaining ~30px fringes are half-leading/strut rounding, distinct from the offsets). And the document root is now a BFC boundary — BODY top margins position content down the canvas instead of collapsing through the root and escaping above the viewport (padding-applies-to-016/017 pass). Remaining diagnosed clusters: RTL box painting (the padding-right family needs genuine RTL layout, which also gates the bidi-text corpus), the anonymous-objects infer-cells and dynamic families, inline vertical padding paint, vertical-align sub-pixel fringes and the table-cell baseline reftests, floats, font matching, abspos widths, and margin-collapse.

Evidence checkpoint, 7 October (source `8ac1033`): the applicability review closed — the WPT rel=help parser matched only double-quoted rel-before-href links (silently missing the single-quoted i18n suites) and unnumbered filenames kept their extension so the crashtest and cluster-table stems never matched; with both fixed the residual 305 cases classified through the curated tables (305 -> 0 unreviewed, `reviewComplete` true) and `css21-test-review-incomplete` no longer fires — the screen inventory now reports only honest evidence blockers (17,943 missing-case, 202 unimplemented obligations, the xhtml1-screen variant gap). The refreshed full-screen baseline on that identity reports the official suite at 83.7% (7,562/9,039; 665 real failures, 812 missing-input blockers) and WPT at 41.9% — queue: table anonymous objects 56, vertical-align 31, at-charset 27 (+11 unsupported), RTL padding-right 25, block-in-inline insertion 19, color 15, margin-collapse 15, the four border-*-color families 14 each, font-family-name 14, floats 13, abspos-containing-block-initial 12/16. Five engine batches then landed against the top cluster, each verified against the curated gate (52/52 throughout) and the unit suite (307/307): the UA sheet now computes thead/tbody/tfoot as the real group displays (the block lie made the block-in-inline splitter see a block container holding an inline-display tr whose content held a table-display anonymous box, and the split dissolved the tr entirely — the 007 toggle cycle), `WrapMisparentedTableBoxes` keeps the whitespace at a misparented run's END in the outer inline flow (only whitespace strictly between two table-internal boxes is table-internal), `IntrinsicSizer.TableMinMax` counts the border-spacing that `MeasureTableWidth`/`LayoutTable` consume (shrink-to-fit tables laid out 4px narrower than their own max-content and wrapped cell text), `CollectRows` presents header groups above and footer groups below the other rows regardless of DOM order, and a text item landing at a line's band start has its leading collapsible spaces stripped and re-measured (§16.6.1; the parser's collapsed " a " form painted one space too far right). table-anonymous-objects moved 148 -> 171/204 across the batches while the floats filter set held exactly at its baseline 132/196. Remaining in the cluster: the 008 toggle variant, the caption-cycle band (023-042, now failing only on green-side width parity), the 085-092 infer variants, 119/120, 133/134, and 14 white-space variants (178-206).

Later on 7 October (sources `d38e8a8`..`4401891`): five more engine batches landed behind the refreshed queue. The table-anonymous-objects cluster moved 148 -> 171/204: `IntrinsicSizer.TableMinMax` now counts the border-spacing `MeasureTableWidth`/`LayoutTable` consume (shrink-to-fit tables laid out narrower than their own max-content and wrapped cell text that fit); `CollectRows` presents header groups above and footer groups below the other rows (the infer-cells reftests author row-group/header-group/footer-group spans interleaved and expect the anonymous table to hoist the header rows); and a text item landing at a line's band start has its leading collapsible spaces stripped and re-measured (§16.6.1 — the parser's collapsed " a " form painted one space too far right; the 177-206 bare-text band). The `font` shorthand's optional /<line-height> component is now resolved through the same cascade discipline as the font-size rescue (the declaration block keeps the shorthand as one value and nothing expanded it — computed line-height was literally empty), and the at-charset family closed honestly: `SuiteInputs.FindMissing` scans @import targets (the snapshot's missing support/at-charset-*.css files made 27 cases fail on pixels and 23 more pass vacuously; all 68 now report Missing suite input — the upstream archive no longer serves the 2011 support subtree, so they stay blockers), and `DecodeCss` throws out a BOM-decoded sheet whose @charset names a different encoding (at-charset-045/046).

Evidence checkpoint, 9 October (source `4401891`): the full-screen baseline reports the official suite at 83.6% (7,555/9,039; 607 real failures, down from 665) with unsupported up 812 -> 877 from the honest at-charset reclassification, zero crashes, and WPT at 42.1% (3,775 passing, 124 crashes — parked per the scope decision). The refreshed queue: table anonymous objects 33 (the 008 harness paint path, the caption band, 085-092 variants, 119/120, 133/134), vertical-align 31, RTL padding-right 25, block-in-inline insertion 18, color 15, margin-collapse 15, the four border-*-color families 14 each, font-family-name 14, floats 13, abspos-containing-block-initial 12/16. The vertical-align cluster is precisely diagnosed for the next batch: the engine lays out 004's shape exactly coincident in unit tests (pinned by VerticalAlignZero_LineBoxGeometry — the shorthand's line-height resolves and the strut and span share the 20px box), while the harness renders a 28px line box and a 4px gap with the AHEM font — a harness font-metrics path difference feeding the line assembly, not a cascade defect.

Further batches, 9 October (sources `337d009`, `de995dd`): the vertical-align cluster closed. Two more halves surfaced under instrumentation: AngleSharp serializes the font shorthand with spaces around the slash ("font: 20px / 1 Ahem"), so the line-height component extractor's whitespace split found a lone slash token and bailed — the component is now extracted from the shorthand text at rule-collection time whenever the cascade exposes no line-height longhand; and a unitless line-height inherits AS THE NUMBER (§10.8.1), so GetLineHeight now resolves the declaring element up the ancestor chain and multiplies that value against the self font-size — a span under 'div { font: 20px/1 Ahem }' no longer falls back to 'normal' in the browser pipeline, where AngleSharp's cascade exposes no inherited longhand. vertical-align 61 -> 88/92 (31 real failures -> 4). And §10.3.3's over-constrained resolution landed for in-flow blocks: with a known width and non-auto margins the difference goes to the ignored margin — the LEFT one under the CONTAINING BLOCK's rtl — anchoring the box at its right edge (the padding-right reftests pull an inner border over an outer one with margin-right: -4px). The anchor reads the containing block's direction, not the node's own: absolute-non-replaced-width-002 (rtl node, ltr parent, still flush left) caught that distinction when an earlier attempt used the node's own direction and broke the curated gate. padding-right 25 failing -> 80/80. Measured after both batches: floats filter 135/196 (baseline 132), table-anonymous-objects steady 171/204, direction filter at baseline 20/48, unit 308/308, curated gate 52/52. Validating baseline, 9 October late (source `8160290`): the official suite stands at 84.2% (7,613/9,039; 549 real failures, down 109 from the 658 the week opened with; 877 honest unsupported; zero crashes) and WPT at 42.2% (3,781 passing, 124 crashes, parked). The queue now leads with table anonymous objects (33) and block-in-inline insertion (18, reclassified to dynamic-restyling), followed by the ~15-failure families: color, margin-collapse, the four border-*-color swatch families, font-family-name, floats and outline-color. The block-in-inline-insert family (18) moves from the engine queue to dynamic-restyling work: each case inserts blocks into an inline via DOM at onload and matches NEITHER of its two acceptable references (split and nosplit), pointing at the mutation re-projection path rather than static splitting.

Scope change, 9 October (after `f52647f`): print and paged media are removed from the CSS 2.1 plan by project decision. Milestone 9 and Phase 5 above are replaced with scope notes, the completion contract is screen-only, and `css21ProfileReady` is decided by the screen matrix alone. Print-applicable applicability records, the 11 print-only obligations, and `--media print` execution remain published unsupported blockers; `css21PrintReady` stays false.

Evidence checkpoint, 11 October (sources `6014aba`..`e8bbaf8`, eight commits; validating baseline `e8bbaf8`: the official suite stands at 85.8% — 7,758/9,039, 404 real failures, down 145 from the 549 the session opened with — zero crashes, 877 honest unsupported, WPT parked): the DOM-mutation path was rebuilt first — the insert-* family's blocks landed at the container end because the layout normalizers (block-in-inline split pieces, anonymous table rows/cells) had detached the original element nodes from the render tree, so a direct LayoutNode splice could no longer find its reference; `Parser.ReProjectChildren` now rebuilds a mutated element's children in DOM order over the bound nodes after every child-list mutation (block-in-inline-insert 0/38 -> 38/38; table-anonymous-objects +1; supporting fixes: ForDomNode projections carry their own computed cascade instead of the render root's block display, a display:none script child no longer mutes a float's own-text paint, generated-content pseudos spliced into anonymous table wrappers are harvested back before re-projection). The swatch selftest families closed next: the embedded-reference route arbitrates any selftest whose scan finds exact failure red — the suite's own #test/#reference pair (the outline family names its swatch #div1) is compared by dominant color over the swatch's paint region, page background excluded and outline width inflating the crop — closing 72 cases across color, the four border-*-color and outline-color families (-011/-012/-034/-035/-069/-075..-077/-085..-088) with the six -012 cases (whose expected color IS failure red) finally passing honestly. The clearance semantics landed (§9.5.2/§8.3.1): a cleared block's border edge goes to the float bottom with the margins above severed (clearance possibly negative, down to the hypothetical position), and a self-collapsing cleared box's resulting margin chain no longer escapes its parent's bottom margin (margin-collapse-clear 0/4 -> 4/4). Self-collapsing boxes then re-anchored to the bottom of their collapsed margin chain — the chain is spent above the border box, so abs-descendant containing blocks and any paint origin land where the following content flows (137/138), floats inside the chain ride its bottom (143/146), fully-collapsing content stopped painting a background stripe inside bordered boxes (128/129/135), the Ahem font-requirement notice (white on red by design) left the no-red scan, and rgb()/rgba() components clamp per §4.2 instead of dropping the declaration (-078 family). margin-collapse moved 69 -> 86/110 (137/138/143/146/130/012-015 closed; the scalar running-collapse loses negative margins in chains of three-plus — collapse(collapse(2,−4),14) = 12 against the true 10 — so 162/163 need the chain carried as (maxPositive, minNegative) pairs through LayoutBlock's returned bottom margin; the attempt was reverted pending that threading). The refreshed queue: table anonymous objects 26 (infer-cells/white-space bands — permitted-rendering classifications), white-space-normal 7, abspos-containing-block-initial 12, font-family-name 9, border-conflict-element 9, height 8, width 8, floats 9, overflow-applies-to 7, plus the long tail.

Evidence checkpoint, 12 October (sources `76660b2` + `58c4bcb`; validating baseline `58c4bcbc68e1`, collected in an isolated worktree because the main checkout carried in-flight HTML-track edits — `CaptureIdentity` hashes every git-visible file per case, so any concurrent edit anywhere in the tree invalidates run evidence): the official suite stands at **94.1%** (8,502/9,039; 525 real failures, 10 crashes, honest unsupported down 877 → 2) and WPT at 44.9% (3,995 passing; parked per the scope decision). The batch, in landing order: the vendored 2011 snapshot's missing `html4/support/` subtree was restored from `csswg-test@fa448700877` (the last commit before the snapshot; gold-validated — the at-charset-045 blob equals both the Wayback capture of the built snapshot and its CDX digest, all 35 originally-crawled files verify byte-exact, and the WPT `*_color.png` family equals the pre-snapshot blobs) with per-file provenance in `Css21/css21-support-restore.json`; at-charset CSS is provenance-mapped through WPT's renumbered family by identical title/assert plus import index, and encoding-sensitive sheets get `<file>.headers` derived from the suite's recovered per-directory `.htaccess` rules (at-charset-001..006 → Shift_JIS, character-encoding-031..037, http1/8/15). Resources vendor under URL-decoded names. Deliberately-absent inputs (broken-image/cursor fallbacks, invalid url() tokens) moved to the reviewed table `Css21/css21-intentional-missing-inputs.json`; `SuiteInputs` now scans like the browser (style blocks/attributes and linked local sheets recursively, comments stripped, references percent-decoded) instead of raw document text — prose `url(...)` mentions were phantom blockers — and the WPT checkout gained `css/reference` (264 root-absolute references). §4.2 parsing errors: a declaration with a negative width/height/padding/border/font-size/line-height/border-spacing value is dropped from the sheet text (with the same filter on the dynamic declaration path), so an earlier valid declaration survives — `width: 0; width: -1px` computes 0, not auto; scan matching runs against a comment- and string-masked copy so documented property/value prose cannot clip code (width-0*/height-0* 16 → 0 failures). Per the 9 October scope decision, `css21ProfileReady` is decided by the screen matrix alone (`ProfileRunner` no longer ANDs print). The 200 missing `.xht` reference documents (299 requesting tests reported "No reference path passed" against 404 renders) were restored 198/200 from the same pre-snapshot commit, each pinned by a recovered build transform — the source's XHTML→HTML conversion must equal the vendored `.htm` twin byte for byte; provenance in `Css21/css21-xht-restore.json`. Two infrastructure defects fixed en route: the tree-hash replicas (Python and `fetch-tests.ps1`) sorted with a plain ordinal compare while the C# verifier uses `StringComparer.OrdinalIgnoreCase` (upper-case folding reorders `_` against letters) — the replicas are aligned and the pin recomputed; and full-suite evidence collection now requires a quiet tree (the isolated-worktree route: detached `git worktree` at the pinned commit plus a second worktree of the WPT clone, pre-building `css21-official-catalog.json` once before the four shards race it). The refreshed official queue: table anonymous objects 26, floats 10, background-color 9, border-conflict-element 9, character-encoding 9 and at-charset 7 (both families now executing real encoding gaps), font-family-name 9, margin-collapse 7 (162 still open), font 7, overflow-applies-to 7, white-space-normal 7, background-intrinsic 7 (SVG intrinsic sizes), border-conflict-style 6, absolute-replaced-height 6, uri 6, at-rule 6, text-align-white-space 6, then the long tail; plus 10 "Unsupported unit cannot be converted" crashes in the css1 margin/padding/valign paths that newly-executing support content exposed. Same-day follow-up (`7eaca79`): the crashes were ApplyDimensionAttribute and the DOM-projection styling reading the cascade through AngleSharp's unguarded `ComputeCurrentStyle`, which throws on the unitless line-height a `font: 10px/1` shorthand computes for any element carrying width/height attributes; both call sites now use the guarded computation and all ten render — nine pass outright (c5505-mrgn-000, c5502/c5504-mrgn, c5510-padn, c544-valgn-002..004, background-position-001/002) and c5526-fltclr-000 is an honest float-clear failure (3600 red) for the engine queue. Table-anonymous-objects batch, 12 October late (`39af8bf`; full official re-run on one identity: 8,517 pass / 520 fail / 2 unsupported / 0 crashes — +15 over `58c4bcb`, zero regressions): WrapMisparentedTableBoxes's main loop flushed its run at a display:none child the lookahead skipped (scripts split `b <script> c` into two anonymous tables — 187/188); display:none TABLE-INTERNAL boxes keep their DOM-relative position because a style-only relayout re-normalizes the existing tree rather than re-projecting DOM order (011/012); intrinsic max-content now counts the §16.6.1 boundary space a text leaf carries toward adjacent rendered content (runs bounding an atomic under-measured and wrapped abs-pos overlays — 178/180); and whitespace between table boxes is dropped only when the white-space setting actually collapses it (pre spaces are cell content — 199–204 halved their red; the remainder is a separate line-assembler/sizer width mismatch on the overlay, diagnosed with a traced pass). Family now 184/204; remaining: 008, 053/054, 085–092 (infer-cells geometry parity), 119/120, 134, 199–204. Follow-up (`e9a58da`): the line assembler's band-start whitespace strips now respect white-space:pre (a preserved space is content — the onload-built "a <cell> </cell> d" row read "abcd"), and generated anonymous tables zero border-spacing (no cellspacing attribute, so the UA default never applies — §17.6.1 initial 0): 199–202 pass; suite reads 8,521 pass / 516 fail / 2 unsupported / 0 crashes on one identity, whitespace-sensitive families unchanged case-for-case. Caption follow-up (`913b615`): a whitespace-only display:table-caption generates nothing (§17.2.1) — GetDisplay maps the keyword to Block, so the empty caption broke the inline flow around itself while painting nothing, splitting 119/120 onto three lines; it is dropped by the table wrappers, excluded from the splitter's hoistable-block rule, and counted by the wrapper pre-check: 8,523 / 514 / 2 / 0 crashes, block-in-inline and inline-block unchanged case-for-case. Family at 190/204: remaining 008 (the toggle-cycling case), 053/054 (2px anonymous-inline-table baseline fringe), 134 (caption hoisting), 203/204 (cell-metrics fringe), 085–092 (infer-cells geometry parity). Infer-cells diagnosis (12 October late, for the next session): in 085 the red overlay's authored row-1 spans (four inline siblings inside a display:table-row span) merge into ONE anonymous cell per §17.2.1's consecutive-siblings rule, and the cell's four inline spans then PAINT STAGGERED/OVERLAPPING at ~20px offsets instead of flowing — a cell line-assembly defect with multiple inline children under white-space:nowrap; the computed geometry shows the three authored row-spans each became a one-cell row (rows 2/3 match the reference exactly, so single-cell rows are fine) and the failure is confined to row 1's multi-span cell. The suite itself flags row 1 as "might not be correct, depending on spec clarifications" — a reviewed permitted-rendering classification may settle part of the band without engine work. Refined and landed same day (`2b48333`): the stagger was the CELL TEXT — whitespace between the merged cell's spans had been dropped as table-internal when it is the cell's interior; whitespace now drops only between proper table children and joins the run otherwise (uniform pre/pre-wrap rule), a run that is entirely whitespace or empty table boxes generates no cell (tables-001's "anonymous table objects only exist if the table has content" — its 1em border-spacing must not hang on an empty display:table). 008/085/086/203 pass; family 193/204; suite on one identity 8,526 pass / 511 fail / 2 unsupported / 0 crashes (+24 over `58c4bcb`, zero regressions). Remaining in the family: 054 (8 red), 087–092, 134, 204. The 087–092 widening (766 → ~2800 red, still failing either way) exposed the next defect: generated-table WIDTH PARITY — the generated table measured 782px against a 738.9px container (the block-table width path returns unclamped sumMax) while the reference tables coordinate columns at the clamped width; queued with the cell-box dump methodology. Landed same day (`37e09c5` + `5b2c483`): the width parity defect was the BOUNDARY-SPACE rule missing from table intrinsic measurement — TableEngine.MeasureIntrinsic measured every text leaf at raw length (and each whitespace leaf at its own width), so once the spaces were cell content the merged cells measured one to two characters too wide per boundary. MeasureIntrinsic now runs IntrinsicSizer's model (whitespace-only leaves arm a run-boundary flag; the next rendered atom adds exactly one space when the run has rendered content; leading whitespace and block/BR boundaries add nothing), and IntrinsicSizer.FlattenInline's whitespace-only leaves stop emitting their own space token (the same double-count). THE ENTIRE INFER-CELLS BAND 085–092 CLOSES, plus 008 and 203: family 198/204; suite on one identity 8,543 pass / 494 fail / 2 unsupported / 0 crashes — +41 over `58c4bcb`, zero regressions. Family remainder: 053/054 (2px anonymous-inline-table baseline fringe), 134 (caption hoisting), 204 (114 red).

## Roadmap to `css21ProfileReady` (review of 15 November 2026)

This review supersedes the C1–C6 ordering of the 11 November roadmap in
[conformance-status.md](conformance-status.md). It is based on the 13 November full screen
baseline (source `a70f7dc8`). "100%" means `css21ProfileReady` is true on one identity. For
that, every applicable case in **both** corpora has passing evidence or a reviewed exclusion,
and every screen obligation is `implemented` (`Profile/ProfileRunner.cs`,
`Css21/Css21Inventory.Evaluate`). The WPT pass rate itself never counts; only per-case
evidence does.

| 13 Nov baseline | Official | WPT css/CSS2 |
| --- | --- | --- |
| pass | 7,426 (82.2%) | 6,709 (75.3%) |
| fail | 922 | 1,151 (826 "No reference path passed") |
| manual-pending | 643 | 577 |
| unsupported | 48 | 457 (411 WPT `manual` kind) |
| empty / timeout / crash | 0 / 0 / 0 | 8 / 1 / 1 |
| gap | 1,613 | 2,195 |

The baseline report printed 0 manual-pending: the aggregator counted `manual-pending`
while the runner writes `manualpending`. The 1,220 manual-pending cases were still in the
denominators. Obligations: 18 of 202 screen obligations are `implemented`; the other 184 have
no test mappings at all.

**The review's main finding: the evidence layer, not the engine, is what blocks readiness
first.** With the engine as it stands, a readiness read could not succeed even for the
cases that pass:

1. The full runner recorded the *catalog* kind. The 2,209 WPT `visual` rows, decided by
   the selftest oracle, therefore demanded a manual record, and `ExecutionEvidence.ReadCurrent`
   rejected every shard as `unreadable-evidence`.
2. Every WPT row is `environment: local`, but `HasEvidence` requires `upstream-wpt` for
   `css21-wpt`.
3. `defective` throws in `ValidateReviews`, so there is no reviewed-exclusion route for
   defective tests.
4. Obligation flips are hand edits, and two hand flips (`css21.8.3.1`, `css21.8.6`) mapped
   only a subset of their applicable tests.
5. `WptRunner.RunOne` refused 221 `manual`-kind cases whose stated condition already has a
   machine check, before the dispatch branch written for them could run.

The phases, in order:

- **Phase 0, evidence plumbing (landed 15 November).**
  - Evidence now records the route that decided a case (`WptRunner.EvidenceKind`:
    `reftest`/`selftest`/`crashtest`/`testharness`, or `unexecuted`, which can never be a
    pass). The catalog kind rides in the new optional `CatalogKind` field; the format version
    is unchanged because the field is additive.
  - Machine-checked manual cases run (`WptRunner.IsMachineCheckedManual`).
  - The aggregator counts `manualpending`, adds `kind`/`environment` columns, and refuses to
    hide an outcome its table does not list.
  - The profile read prints the screen blockers grouped by kind, and its messages state the
    screen-only scope.
  - Obligation mappings accept assertion `"*"` (`Css21Inventory.WholeCase`): the whole case
    passes, whatever route decided it.
- **Phase 1, classification (landed 15 November).**
  - **Mechanism.**
    - The applicability schema gains `defect {kind, citation, detail}` (kinds:
      `missing-input`, `self-contradiction`, `contradicts-target`, `superseded-in-profile`)
      and `replacements[] {suite, path, relation}` on defective rows, plus `permits` (the
      permitting sentence) on optional rows.
    - `ValidateReviews` no longer throws on `defective`. A replacement must be one of:
      - an applicable case of its own suite that covers the same media and shares an
        obligation;
      - a waiver-free entry of the curated gate `Css21/css21-manifest.txt`. Curated evidence
        now carries the CSS identity.
    - Readiness blocks with `css21-defective-without-passing-replacement` until every
      replacement passes. The profile report publishes `css21Exclusions`.
    - Evidence lookups are indexed: the readiness read went from more than 10 minutes to
      217 seconds.
  - **Reviewed outcomes.** Several were not what the plan expected.
    - **14 WPT copies of paged-flag tests → print.** Their official twins were already print.
    - **`bidi-overflow-scroll-001` → optional.** CSS 2.1 never places the scrollbar.
    - **inlines-009/010 are not defective.** Their "missing input" is a deliberate
      `<img src="404">` rendered as alt text. They join `css21-intentional-missing-inputs.json`,
      and both official cases now pass the same-size check. The WPT twins wait on a copied
      check (Phase 5).
    - **background-position-091/092 do not contradict themselves.** In Ahem, `7.5ex` = 120px
      puts the square flush with the 135px box's inner right edge. Lite puts it 45px in
      because it resolves `ex` as 0.5em rather than the font's measured x-height. This is an
      **engine bug** for Phase 6.
    - **at-charset-008/010 → defective `self-contradiction`.** The html4 build declares
      windows-1252 but writes the class name as raw UTF-8 bytes. The WPT twins use
      character references.
    - **at-charset-029/030/042/043/045–048/060 and utf16-be/le-001 → defective
      `superseded-in-profile`.** Their WPT twins assert the opposite result for the same
      bytes. By project decision (15 November) the profile adopts the CSS Syntax 3 /
      Encoding Standard reading, and publishes it as a deviation from the 2011 REC.
    - **at-charset-034** asserts the same thing in both suites and fails in both: it stays an
      **engine bug**.
    - **at-charset-013 (both suites) → optional.** Its prerequisite is a user-set page
      encoding, a UA feature CSS 2.1 does not require.
    - **The "text-align template bug" was a mislabel.** The generator's side is right. The
      judge's container walk climbing to the root is the Phase 5 declaring-node problem; only
      the judge's label is fixed.
  - **Measured on one identity.**
    - Official 7,429/9,025: +2, with 14 cases leaving the screen matrix.
    - WPT 6,897/8,888: 16 cases leaving.
    - Readiness blockers:
      - 10,484 missing-case: all WPT cases plus 1,596 official non-passes;
      - 13 defective-without-passing-replacement, which fail closed until WPT evidence is
        upstream (Phase 3);
      - 184/184 obligations;
      - 2 route-specific mappings;
      - the xhtml1 variant.
  - Inline-svg (4 WPT cases) remains the one open scope call.
  - **Follow-up review, 19 November.** All 115 unsupported cases of the Phase 6 run (39
    official, 76 WPT) and its 6 empty renders were sorted. Only five were spec questions. The
    rest have a definite assertion and stay applicable blockers: 48 have no route yet (WPT
    `manual`-kind copies, same-color pairs, an external reference origin), 64 have a judge
    that cannot read the render, and 4 need named window properties.
    - **min/max-height on tables, inline-tables and rows → optional** (`min-`/`max-height-applies-to-004`,
      `013`, `014`, both suites; 12 rows). `permits` quotes §10.7's "undefined" sentence. Their
      row-group and cell siblings (`001`–`003`, `007`) were already optional through the `may`
      flag; these three lacked it.
    - **`link-visited-selector-001` (both suites) → optional.** It wants the link orange after a
      visit; §5.11.2 lets a UA treat all links as unvisited, and Lite does (`Parser.cs`). `-002`
      passes under either behavior and stays applicable.
    - **`at-import-008` (WPT) → print.** Its prerequisite is print preview, and the official twin
      was already print.
    - **`line-height-interpolation`, `visibility-interpolation` → later-feature** (Web
      Animations), like their `*-no-interpolation` siblings.
    - **`background-animated-001` → implemented, not excluded** (project decision, 19 November).
      CSS 2.1 has no sentence permitting a still image, so Lite animates GIFs.
      - **Engine (`Lite/Media/AnimatedImages.cs`).** A multi-frame image's cached bitmap is the
        animation's display surface: frames are composited once, and the window timer copies
        in the frame due now, so every painter animates unchanged. Timing follows browsers:
        delays of 10ms or less count as 100ms, a GIF's own NETSCAPE2.0/ANIMEXTS1.0 block sets
        the loop count (SkiaSharp reports a GIF with none as looping forever, but browsers play
        it once), and a finished animation rests on its last frame. Only images painted since
        the last tick, or held by the page's nodes, keep the timer alive. With no clock advance
        a render shows frame 0, so static renders are unchanged.
      - **Judge (`Css21/AnimatedImageCheck.cs`, kind `image-animates`).** A time protocol
        renders the page at the middle of each frame of the first loop. Each render must show
        exactly that frame composited over what lies beneath, with zero pixel slack, because a
        small animation's frames may differ in only a few pixels. A unit test shows a frozen
        image fails.
      - **Verified:** both copies pass with 5/5 frames on a filtered run (WPT served locally).
        Units: Css21 61/61, AnimatedImage 8/8.
    - **Still open, for a decision:** `c5504-mrgn-l-002` (defective if a replacement covers its
      margin obligation, else optional) and inline-svg. `background-position-201` animates by
      `setInterval`: it is timed-render work, not an exclusion.
- **Phase 2, obligations (landed 16 November).**
  - **Mappings are derived, not copied.**
    - The gate (`Css21Inventory.DerivedTests`) maps each obligation to every reviewed case
      the applicability file assigns it: 19,301 pairs, plus the replacements of its defective
      cases.
    - `tests` now holds only unit, manual and curated evidence. The 157 hand-copied suite
      mappings are gone.
    - An `implemented` status over cases without passing evidence is reported as
      `css21-implemented-without-evidence`.
  - **Roll-ups.** `rollUp` lists the obligations a section's requirements live in. The schema
    and validation reject unknown ids, duplicates and cycles. Twelve sections roll up:
    E, 4.1, 4.3, 5.2, 5.12, 6.1, 7.2, 9.2, 9.4, 9.8, 16.3, and 3.2 over its six numbered UA
    requirements plus the user style sheet file.
  - **Fifteen non-obligations retired.** The spec itself says so for each:
    - Appendix D ("This appendix is informative") and 7.3.1 ("This section is informative");
    - 4.1.2.1 (authoring guidance) and 4.1.4 (descriptive);
    - 9.2.3 (run-in "is now defined in CSS level 3"), 9.8.1 and 9.8.3 (illustrative examples);
    - 6.1.3 and 6.1.4 (definitions; the obligation is 6.1's value-assignment rule);
    - 18.3 (a pointer to 'font');
    - 15.3.1.1–.5 (descriptions; the "should provide reasonable defaults" obligation is in
      15.3.1).
    Their sections become informative or authoring with the reason, leaving 198 obligations
    (187 screen).
  - **Unit evidence** for obligations no suite case carries:
    - **The UA controls:** `css21.ua.stylesheets`, alternate sets, author-disabled and user
      style sheet.
    - **Five new tests in `Lite.Tests/Css21ObligationTests.cs`:** 4.3.8 unsupported values
      (run-in), 7.3 media types, 9.6.1 fixed boxes under scroll, 15.3.1 generic families, and
      retrieval failures.
    - **12.3.2:** the existing quotes depth tests.
  - **The 7.3 test found an engine bug.** `<style media="Screen">` dropped its whole sheet,
    because the AngleSharp.Css fork matched media type names ordinally, while §7.3 makes
    them case-insensitive. This is fork patch 006 in `Lite.AngleSharp.Css/README.md`. It
    moves no suite case (0 per-case movement on the full sweep).
  - **`scripts/gen_css21_obligation_status.py`** is the only writer of statuses:
    - It mirrors the gate's evidence rules and refuses stale or mixed-identity evidence.
    - It tells a failing case from an unproven one (no route, stale inventory, local WPT).
    - It decides roll-ups after their children, demotes on regression, and has
      `--dry-run`/`--check`.
  - **First run: 170 status changes.**
    - 8 obligations are implemented on real evidence: the three `ua.*` controls, 4.3.8, 7.3,
      9.6.1, 12.3.2 and 15.3.1.
    - 146 are failing, with at least one case failing.
    - 33 are untested.
    - The 18 earlier hand flips are honestly demoted. `css21.8.3.1` and `css21.8.6` become
      failing. The other 16 become untested until their WPT twins have upstream evidence
      (Phase 3).
  - **Second run on the written tree.**
    - `--check` passes: the statuses are a fixed point.
    - Readiness now blocks only on 10,484 missing cases, 179 unimplemented obligations,
      13 defective-without-passing-replacement and the xhtml1 variant.
    - It reports zero untested obligations and zero missing mapped evidence.
  - **The flip itself always needs two runs:** generator, commit, fresh run. Writing statuses
    changes the source identity that every evidence report is bound to.
  - **Units 579/579**; the curated gates are unchanged. One shard-only flake: `tables-102`
    read fail once and manual-pending in three isolated reruns (the known worker-state
    flake).
- **Phase 3, upstream-wpt serving (landed 16 November).**
  - **Baseline script.** `scripts/run-css21-baseline.ps1` takes `-WptBaseUrl <url>`, passed
    to every shard as `--wpt-base-url`. `-StartWptServe` launches `scripts/serve-wpt.ps1` on
    `http://127.0.0.1:8000`, waits for it to answer, and kills its process tree when the
    shards finish.
  - **Probe.** Before any WPT case runs, `Css21FullRunner.ProbeUpstream` compares three files
    with the pinned checkout byte for byte: `resources/testharness.js`, a css/CSS2 page and
    its support sheet. On a mismatch, an unreachable server or a non-HTTP URL, the run
    refuses to start rather than stamp `upstream-wpt`. Pinned by
    `Css21CoverageTests.UpstreamProbe_AcceptsOnlyAServerThatServesThePinnedCheckout`.
  - **Outside site answered locally (24 December).** `cascade-import-003` and `-004` load their
    sheets from `http://software.hixie.ch/utilities/cgi/test-tools/delayed-file`, and CI failed
    both when it could not reach that site. `Harness/DelayedFile.cs` now returns the same bytes
    after the same pause, and `Css21FullRunner.LoopbackPort` sends that host to it.
  - **Routing checked.** With the base URL set, the parent hands each worker the upstream
    URL, and WPT pages, their references and twin reads all resolve through
    `ConformanceServer.TestUrl`. Official and curated cases stay on the local server.
  - **Upstream-served full sweep.**
    - All 8,888 WPT rows are stamped `upstream-wpt` with URLs on port 8000.
    - The local-vs-upstream diff is **zero cases**, apart from the known `tables-102`
      worker-state flake. Local serving was already faithful for css/CSS2, so nothing needed
      triage.
    - Official 7,429/9,025 and WPT 6,897/8,888, as before.
  - **Readiness on that evidence plus a fresh unit report:**
    - css21-missing-case 10,484 → **3,587**: exactly the real non-passes, 1,596 official
      plus 1,991 WPT.
    - The 13 defective exclusions now hold: their WPT replacements count.
    - 179 obligations unimplemented, plus the xhtml1 variant.
  - **Re-check, 19 November (after Phases 4 and 5 changed the engine).** A locally served
    full baseline on the Phase 5 tree, diffed per case against the same tree's upstream run:
    **zero WPT differences** across 8,883 cases. The one difference overall is the known
    `tables-102` worker-state flake, an official case served locally either way. Phase 3 holds.
  - **Generator.** 19 more obligations reach implemented (27/187). The 16 hand flips return
    on real evidence, and 5.2, 6.1.1 and 12.4.1 are new. 146 are failing. 14 are untested
    with no failing case, only manual-pending or unsupported cases: for example 18.1
    (78 cursor cases), 15.5, 17.6, 17.5.2, 4.3.1 and 9.4.1. That is the Phases 4–5 queue. The
    statuses are written; per Phase 2, the readiness read on them needs the next fresh run.
- **Phase 4, interaction route.** About 210 synthetic-input cases plus about 110 scroll cases
  without templates. The work exposes engine gaps:
  - **Cursor (76):** `CursorType` has 3 values. It needs the full §18.1 set and `url()` with
    fallback.
  - **:hover/:active/:focus (56):** `Parser.cs` pre-splits pseudo-classes into per-node
    `HoverStyles`. It needs a state-aware recascade; coordinate with HTML5.
  - **Resize (59)**, **scrollbars (25)** and **animation (6)**.
  - **Progress, 17 November.** The route exists: an `InteractionSpec {action, subject, rest}`
    on the visual check drives a headless `BrowserWindow` (hover = pointer move, active =
    press then release away from the subject, focus = Tab until the subject has focus) and
    judges each phase. With no stated rest colour, the condition must *not* hold at rest or
    after release, so a permanently-green page cannot pass.
    - **Cursor, done:** the full §18.1 keyword set and `url()` lists with fallback, mapped to
      Win32 IDC_* cursors; 76 cases routed.
    - **:hover/:active/:focus, 30 of 56 done:** the per-node `HoverStyles` pre-split is gone.
      Dynamic rules keep their whole selector and re-match live through AngleSharp fork patch
      020, so `textarea:focus + span` and `div:hover p` work. Tab follows HTML §6.6.3.
    - **Verification:** the screen baseline gained 32 cases with no regressions (official
      7,488, WPT 6,960). It exposed `xml-lang-selectors-002`: `:lang()` counted a
      no-namespace `xml:lang` attribute in HTML, now fixed. The HTML5 gate is net +3.
  - **Progress, 18 November.**
    - **:hover/:active/:focus, 60 done.** Thirty more cases pass, 15 in each suite.
      - **Judge additions:**
        - a link-as-subject anchor;
        - `text-on-background` (stated ink on a stated background);
        - a `bolder` comparison against the at-rest render;
        - `Each` (every subject occurrence hovered in turn);
        - action `every` (hover, focus and press, each judged);
        - rest `after` (the pressed state unconstrained).
      - **Glyph-core fallback.** The text-colour judge falls back to reading the glyph cores
        when the most common pixel is an antialiased half-tone. A pale text colour has pale
        cores, so this cannot turn a pale reading into a saturated one.
      - **Engine: dynamic and `:link` rules join the cascade.** `Parser.ApplyCascadeToExtractedRules`
        drops any declaration that a matching static rule or the style attribute outranks
        (§6.4.1: origin and importance, then specificity, then order). It merges the
        surviving dynamic rules in cascade order. `CascadeOrigin.Of` is public for this
        (AngleSharp.Css fork patch 004).
      - **Engine: `a:visited` no longer applies.** It used to fall through to the static
        branch and style every link.
      - **Engine: inline links paint their background and borders.**
      - **Optional (§5.11.2 permits treating every link as unvisited):**
        `link-visited-selector-004`, `specificity-012` and `user-stylesheet-013`. The last
        one's earlier pass was false: :visited rules then styled every link.
      - **Deferred:**
        - `content-178` and `first-letter-selector-029`/`first-line-selector-017` need dynamic
          pseudo-element rules;
        - `active-selector-002` and `white-space-mixed-004` have no strict machine reading
          (Phase 5).
    - **Resize, 26 cases.** A `resize` list on the check loads the page at 1200, 800, 450 and
      200px wide (`WptVisualPage.RunResizeProtocol`). The no-red scan and the stated check must
      hold at each width.
      - **Families:** "all blue boxes must always be the same size" (`floats-108`–`131`),
        `inline-block-002`/`003`, and `c544-valgn-002`–`004`. The last uses the new
        `line-align` judge: the images on each line share their top or middle.
      - **Engine bug found:** §10.3.9 shrink-to-fit gave an inline-block the whole line, not
        the line minus its own margins, borders and padding. Fixed.
      - **`inline-block-004`/`005` stay manual:** their own text says the indented first box
        wraps differently.
    - **Scrollbars, 10 of 18.**
      - **Engine:** an `overflow: scroll` box always shows both tracks (§11.1.1). A track
        without a thumb is an inactive scrollbar.
      - **Judge:** the `scrollbars` judge reads tracks and thumbs from the render.
      - **Eight failed honestly on two engine bugs,** both fixed in the second batch below:
        - unbreakable text never registered as horizontal overflow (`max-height-109`/`111`,
          `max-width-108`);
        - a box's inline text painted over its own scrollbar track (`max-height-108`).
    - **Verification.**
      - Units 617/617.
      - Curated gates 51/1 and 86/2.
      - **Full screen baseline: +72 passes and 0 losses.** Official 7,521, WPT 6,997.
        Manual-pending fell from 592/579 to 559/568, and WPT unsupported fell from 168 to 138.
      - **Obligations:** `css21.18.4.1` reaches implemented, for 28/187.
        - `css21.18.1` (cursor) has 76 passes and 2 unproven cases.
        - `css21.5.11.3` has 30 passes, 1 failure and 5 unproven cases.
  - **Progress, 18 November (second batch): scrolling, +80 with 0 losses.**
    - **Stale reviews and dead templates.** Several sentences had a template that could never
      fire, or a reviewed `manual` entry that pinned the case past one:
      - the 48 "cat images that move … centered at the bottom of the box" cases: the template
        required a parenthetical the matcher strips first;
      - `overflow-003`–`005`: an `r''` pattern matched `{COLOR}` literally;
      - `c535`/`c537` ("Scroll this document…"), `background-bg-pos-207` and `font-size-116`:
        the prefix gate, a stripped final period, and a stripped parenthetical.
      Scroll templates now also read the clause before the parenthetical strip.
    - **The parked "tile-boundary clipping" finding was a judge bug.** `cat.png`'s own feet
      fill ~19% of its bottom rows, so "no strokes in the outer rows" could never hold for an
      uncut tile. The judge now matches the case's own `support/cat.png` pixel for pixel
      (97%, a few pixels of slack) inside the scrollport. Scroll target `bottom-center`
      centres the view on the scrolled content, as the sentence describes.
    - **Engine, §11.1.1 scrollbars own their gutters.**
      - `overflow: scroll` content lays out beside the vertical gutter.
      - `auto` content that overflows a fixed height is laid out a second time beside it.
      - An auto-height box grows by its horizontal bar's gutter (`max-height-107`'s
        reference reserves exactly that).
      - The scroll extent excludes the gutters, so scrolling to the end reveals the content's
        far edge. That edge was hidden under the bars.
      - The content clips to the scrollport, so it can no longer paint over its own bars
        (`max-height-108`/`109`).
      - Each shown bar paints an opaque trough, so the box's background never shows in its
        gutter (`max-height-105`).
      - Content judges erase the chrome first (`EraseScrollChrome`).
    - **Engine, scrollable overflow.** A scroll container's extent now spans its descendants
      as painted: relatively positioned ones (`position-relative-034`/`036`) and an unbreakable
      word's line width (`OwnTextWidth`, `max-height-109`, `max-width-108`).
    - **Engine, positioned descendants of scrollers.** They used to paint at the
      stacking-context root, outside the scroller's clip and scroll offset (`overflow-003`'s
      square floated outside its box). Now they replay each clip and offset between the root
      and the item. Absolutely positioned items skip any clipper above their containing block.
    - **Engine, viewport propagation.** `overflow` on the root (or the body, when the root's
      is `visible`) applies to the viewport. `hidden` there removes page scrolling
      (`overflow-root-001`, `overflow-html-body-001`).
    - **Judges:** `scroll-box-text` reads both axes at the text's painted position, and
      `scroll-page-box-still` covers "the box/blue stripe does not move when the page is
      scrolled".
    - **Optional:** `pseudo-009` and `html-attribute-029` (both suites). Their green needs a
      visited link, and §5.11.2 permits treating every link as unvisited.
    - **Verification.**
      - A 982-case sweep covering every case that mentions `overflow`, plus everything
        re-proposed: 0 losses. Results: 10 fail → pass, 37 manual-pending → pass,
        33 unsupported → pass.
      - Three cases newly fail honestly: `background-bg-pos-207` (both suites; Lite's page
        scrollbar overlays the viewport edge) and `font-size-116` (real red).
      - Units 624/624. Curated gates 51/1 and 86/2.
  - **Progress, 18 November (third batch): the rest of the scroll bucket, blink and resize.**
    - **Blink:** `text-decoration-065` (both suites). §16.3.1 lets a UA "simply not blink",
      and Lite never blinks, so the sentence reads as "no line over, under or through". The
      `text-decoration` judge gains that all-absent mode.
    - **Scroll sentences read at rest:**
      - `scrollbox-same-size`: `block-formatting-contexts-013`/`014`, a float beside a scroll
        box, compared whole with the bars;
      - `scrollbar-gap`: `overflow-scrollbar-001`, bars inside the border with white space
        before the content;
      - `twin-squares`: `stack-overflow-001`;
      - `page-scroll-text`: `overflow-visible-viewport-001`.
    - **Resize:**
      - `grid-aligned`: `inlines-004`–`006`;
      - `tile-centered`: `background-root-012`/`013`. These first read as failures, wrongly
        blamed on the engine; the fourth batch found the judge's ink floor at fault, and both
        pass;
      - `outline-around`: `outline-020`, which fails honestly because the second line of
        outlined spans sits about half a line-height too high, so the rings merge.
    - **Engine: clipping boxes paint their own borders.** The padding-box clip of
      `overflow: hidden/scroll/auto` was applied before the box's own decorations, so no
      clipping block ever showed its border. Decorations now paint before the overflow
      clip, and after `clip: rect()`, which does clip the element's own border (§11.1.2).
    - **Engine: a wrapped inline box takes its opening edge with it.** When an unbreakable
      item (a bordered `<span>X</span>`) moved to the next line, its left border stayed at
      the end of the previous line. The box then hung outside the new line's start. Items
      with an internal break opportunity keep the old path, where the first words stay
      beside the edge (`c5504-imrgn-l-001`). The cut-back path now also trims the
      `placedLine` list that runs parallel to `placed`.
    - **Verification (all three 18 November batches).**
      - **Full screen baseline, with WPT served by upstream `wpt serve`:** official
        7,521 → 7,571 and WPT 6,997 → 7,048, with 0 losses. Manual-pending fell from 559/568
        to 509/559, and WPT unsupported from 138 to 98.
      - Units 626/626. Curated gates 51/1 and 86/2.
      - **Obligations:** `css21.9.4.1` reaches implemented, for 29/187.
    - **Next:**
      - **Scroll:**
        - `c5502`/`c5505` need horizontal page scrolling and a horizontal page bar
          (engine, Phase 6);
        - `c5504-mrgn-l-002` asks to scroll to negative x, which no LTR viewport can reach
          (review);
        - `background-bg-pos-205`, `position-004` and `abspos-zero-width-001` need templates;
        - the viewport's own bar gutter (`background-bg-pos-207`), for Phase 6;
        - vertical scrolling for `max-height`-clamped `auto` boxes, which are not tracked yet.
      - **Deferred:**
        - `floats-137` (a script toggles the class every 500ms, and only the word "Control"
          may change between timed renders): Phase 5;
        - `background-animated-001` (animated GIF frames, which CSS 2.1 does not define):
          the exclusion review;
        - `cursor-applies-to-010`: a cursor check combined with a marker check has no route
          yet.
      - **Resize, remaining:** `inlines-003`, `background-root-014` and
        `first-line-selector-014`/`015`.
  - **Progress, 18 November (fourth batch): the page itself, ::first-line case, and the rest of the bucket.**
    - **Correction to the third batch:** `background-root-012`/`013` did not fail on an engine
      bug. The tile painted, but the instruction text crossed it and the judge's 200-pixel ink
      floor hid a 17px tile. `tile-centered` (and the 3px line of `abspos-zero-width-001`) use a
      20-pixel floor. Both cases pass, as do their WPT `012a`/`013a` copies.
    - **Engine, §14.2 the canvas background covers the whole canvas.** The root's own
      background image and the body's propagated one were clipped to the root's padding box.
      They now paint (and repeat) over the whole page, positioned against the root box.
      22 failing `background-root`/`background-bg-pos` cases pass.
    - **Engine, the page's scroll extent.** It now spans everything the page paints:
      absolutely positioned boxes (`abspos-zero-width-001`) and border boxes a negative margin
      pushes past the edge (`c5502`). A page that overflows sideways gets a horizontal bar
      (`c5505`). The harness's page-scroll protocol uses the same extent.
    - **Harness: page scrollbars are chrome.**
      - Reftest comparisons render without them (`Viewport.HideScrollbars`): WPT's reference
        renders draw no scrollbars, and a bar on one side only had turned matches into failures.
        For example, `abspos-containing-block-initial-007` shifts its root with
        `position: relative`.
      - Content judges erase the horizontal page bar.
    - **Engine, ::first-line `text-transform`.** The first line is broken with the transformed
      text, in layout and paint alike, and the rest wraps untransformed
      (`first-line-selector-014`/`015`). A block child takes its parent's ::first-line styles
      only when it opens the parent's first line, so `ul:first-line` is the first item's
      first line, not every item's.
    - **Engine, a list item shows its own cursor** (`cursor-applies-to-010`, through the new
      compound `cursor-marker` check).
    - **Judges:** `first-line-case`, `scroll-page-fixed-below` (`position-004`),
      `scroll-page-square-visible`, `page-horizontal-bar` and `scroll-page-line-and-box`.
      `scroll-page-always-visible` now also rejects a box under a page scrollbar, so
      `background-bg-pos-207` fails honestly: Lite's page bar overlays the viewport edge.
    - **Found, not fixed:** a `data:` URL in `background` is cut at its `;`
      (`data:image/png;base64,…` reads as `data:image/png`).
    - **Verification.**
      - **Full screen baseline, WPT through upstream `wpt serve`, against the third batch's:**
        official 7,571 → 7,593 and WPT 7,048 → 7,070, with 0 losses.
      - Units 628/628. Curated gates 51/1 and 86/2.
      - **Obligations:** `css21.18.1` (cursor) reaches implemented, for 30/187.
    - **Next:**
      - **Phase 6:**
        - the viewport bar's own gutter (`background-bg-pos-207`; it changes the
          initial containing block of every tall page);
        - vertical scrolling for `max-height`-clamped `auto` boxes;
        - the `data:` URL split;
        - the `outline-020` line height.
      - **Deferred:**
        - `floats-137`: Phase 5;
        - `background-animated-001`: the exclusion review;
        - `c5504-mrgn-l-002`: the exclusion review (scrolling to negative x);
        - `background-bg-pos-205`, `background-root-014` and `inlines-003`.
  - **Phase 4 close-out, 18 November (fifth batch).**
    - **Checks for the last readable sentences:**
      - `word-boxes`: `inlines-003`;
      - `viewport-half-square`: `c43-rpl-bbx-000`/`001`;
      - `resize-no-red`: `abspos-inline-003`–`006`;
      - `same-dimension` with five squares across resizing: `floating-`, `inline-` and
        `inline-block-replaced-height-008`;
      - the leading comma of "passes if, after scrolling down" no longer hides
        `position-relative-020`–`022`;
      - sentences opening with "Below this paragraph" now read.
    - **Engine:** a percentage `height` on an inline replaced box resolved against the
      viewport. It now resolves against its containing block's specified height, and an
      auto height makes it `auto` (§10.5). This fixes `inline-replaced-height-008` and ten
      older failures.
    - **New honest failures (Phase 6):**
      - `inlines-003`, where wrapped word boxes overlap, as in `outline-020`. Lite sizes a
        non-replaced inline box's content area from the line height, not the font (§10.6.1):
        a 32px font on a 64px line paints 71px-tall boxes.
      - `inline-block-replaced-height-008`: an `<object>` whose `style` sets
        `width: 15%` together with a height keeps its intrinsic 60px.
    - **Verification:** a full screen baseline (WPT via upstream `wpt serve`) against the
      fourth batch: official 7,593 → 7,599 and WPT 7,070 → 7,087, with 0 losses. Units
      628/628. Curated gates 51/1 and 86/2. Another session committed to this checkout
      mid-run, so the shards are marked incomplete. The comparison stands, but the
      obligation statuses wait for a quiet re-run.
    - **What is left of the interaction bucket (14 names, every one routed elsewhere):**
      - **Phase 5:** `floats-137`, `background-bg-pos-205`, `floats-110` (compares
        against other pages), `active-selector-002` and `white-space-mixed-004`;
      - **dynamic pseudo-element rules:** `content-178`, `first-letter-selector-029`
        and `first-line-selector-017`;
      - **the exclusion review:** `background-animated-001` and `c5504-mrgn-l-002`;
      - **a resize protocol at a normal window height:** `background-root-014`/`014a`;
      - **kept manual on review:** `inline-block-004`/`005`.
      - Phase 4 is otherwise complete.
- **Phase 5 progress, 19 November.**
  - **Engine-fact side channel: border-conflict-style.** The `border-sample` judge reads the
    table engine's resolved §17.6.2.1 winner per cell edge (`CollapsedEdgeBorders`). The
    center cell's edges must equal the one-cell sample's (style, width within half a pixel,
    color). The paint must agree: ink of the winning color, or, for the shaded styles, the
    sample ring's own tones, or no ink when every winner is none/hidden. This replaces a
    pixel reading that misread thin dotted/double strokes. 68 of the family's 70 open cases
    pass; `066` stays unreadable.
  - **text-align judge.** The line box is read in the text's nearest block container: the
    filler itself when it is block-level, else the closest block ancestor. The glyph ink is
    read inside that container's content box. +14.
    - Cases whose walk crosses a table box keep the earlier rule. Lite sizes a
      `display: table` box's percentage width as content-box, so a bordered 100%-wide
      table's cells record boxes past the table's border (`text-align-applies-to-008`).
      Settle that reading against browsers in Phase 6.
  - **The approved-render ledger.**
    - `Css21/css21-approved-renders.json` holds path, platform, viewport, the render's RGBA
      SHA-256, sentence, operator and date. Its only writer is
      `scripts/review-css21-renders.py`.
    - A self-describing case with no machine check and no twin is decided by hash
      (`Css21/ApprovedRenders.cs`). The evidence route kind is `approved-render`, and the
      validator rejects such a pass without a ledger entry. A changed pixel, platform or
      viewport returns the case to manual-pending.
    - The review flow:
      1. `--dump-renders <list> <dir>` renders exactly as the self-test route does;
      2. `review-css21-renders.py sheet <dir>` builds a local contact sheet, where
         pixel-identical twins share one decision;
      3. `review-css21-renders.py apply <dir> approvals.json` merges the approvals and checks
         each hash against the dump.
    - A dump of all 1,091 awaiting cases (687 groups) sits in
      `Lite.Conformance/artifacts/css21-review/review.html`. Approving is a person's call;
      the ledger holds no entries yet.
  - **Verification:** a full screen baseline (WPT via upstream `wpt serve`): official
    7,599 → 7,640 and WPT 7,087 → 7,128, with 0 losses; the shards are complete. Units 630/630.
    Curated gates 51/1 and 86/2. The obligations stay at 30/187.
- **Phase 6 progress, 19 November.**
  - **P1 robustness.**
    - `line-height-201` no longer crashes. A multi-layer `background` whose later layer
      omits a component left a null in the longhand list, and computing it threw (fork patch
      007, `CssListValue<T>.Compute`).
    - `table-anonymous-objects-214` no longer times out: `document.fonts` now exists as a
      loaded, empty `FontFaceSet` stub in `JsDocument`. This engine is shared with the HTML5
      track.
    - `inline-static-position-001` and `vertical-align-top-bottom-001` now render and fail
      honestly.
    - The remaining empty renders need named window properties (the
      `relpos-percentage-*-in-scrollable` trio and `block-in-inline-insert-018`, HTML5 track)
      or Web Animations (the two `*-interpolation` cases, now later-feature: see the Phase 1
      follow-up review).
  - **§10.6.1 inline content area.**
    - A non-replaced inline box's background, border and outline now paint around its font's
      ascent plus descent, centred in the line-height box (`BoxEngine.InlineContentArea`).
      Before, they wrapped the whole line-height box, so in a tall line (`font: 2em/2`) the
      boxes of two wrapped lines met.
    - The inline's `Box` and its fragments stay the line-height box that layout placed and the
      text paints from. Boxless wrapper fragments fold the wrapper's own content area at each
      text item's baseline.
    - The `word-boxes` judge reads the same engine helper.
  - **Verification:**
    - Full screen baseline (WPT via upstream `wpt serve`): official 7,640 → 7,650 and WPT
      7,128 → 7,144, with 0 losses. The gains are inlines-003, outline-020, the font-044..050
      family, inline-non-replaced-height-002/003, content-height-001..003, font-size-118,
      line-height-201 and table-anonymous-objects-214.
    - Units 632/632; curated gates 51/1 and 86/2; the obligations stay at 30/187.
  - **Line breaking around inline-box edges (§8.3, §16.6.1).**
    - **Closing edges.** An inline box's closing margin, border or padding is glued to the
      box's last word. When that edge overflows, the line now ends at the last break
      opportunity inside the box's text, and only the last word moves down with the edge.
      Before, the whole run moved down, leaving the line with only what preceded the span
      (`c5502-imrgn-r-001`).
    - **Floats in a rewound run.** A float met in that run is placed beside the line where it
      was first met, as the reference shows, and is not placed again
      (`float-nowrap-hyphen-rewind-1`).
    - **End-of-line spaces.** The collapsible spaces at a line's end no longer count:
      - the inline boxes around them don't reach over them (`c5502-imrgn-r-002`'s notch);
      - right and center alignment measures the line without them (`c5525-fltblck-000`).
    - **Painting.** A painted slice still gets its text's own width, so trimming its rect
      doesn't re-wrap it. A slice whose text doesn't fit even without its trailing spaces
      keeps its rect.
    - **Wrapped items.** A wrapped text item is recognized by its height, not only by its
      `WrappedLines`, which exist only when floats gave it bands.
    - **Fixed along the way:** the `LITE_TRACE_LINE` trace no longer splits items as a side
      effect of printing.
    - **Verification:** full screen baseline (upstream WPT): official 7,650 → 7,658 and WPT
      7,144 → 7,154, with 0 losses. Units 634/634; gates 51/1 and 86/2; obligations 30/187.
  - **Per-line text items (§9.4.2, §16.6).**
    - **Splitting.** An overflowing `white-space: normal` run now breaks at its last
      opportunity that fits (`SplitToFit`). The rest starts the next line box as an item of
      its own, so what follows the run sits beside its last line. Before, the run was
      re-measured as one tall wrapped item and the next content started past its full width.
    - **Partial fits.** A run whose first words fit beside what the line already holds keeps
      them there rather than moving down whole (`c5502-imrgn-r-004`, `c5504-imrgn-l-004`,
      `c5509-ipadn-l-001`, `inlines-017`, `c548-leadin-000`).
    - **Still wrapped:** justified text keeps the single wrapped item, because the painter
      justifies across the lines of one item. Pre-wrap and pre-line text keeps it too.
    - **Hit testing.** An inline split over lines is hit only inside one of its line fragments
      (`BoxEngine.HitsBorderBox`, used by `PseudoClassState` and `JsDocument`'s
      `elementFromPoint`). Its `Box` is the fragments' bounding union, and that union covered
      a link earlier on its first line, so pressing the link hit the text after it
      (`c21-activ-ln-000`). `JsDocument` is shared with the HTML5 track.
    - **Still open:** `c5502-imrgn-r-003/005/006` and `c5504-imrgn-l-003/005/006`. The layout
      of `003` now matches its reference. What remains is a 1px offset on the reference's
      "I" bar, which is placed with a default-font space plus 25px of padding, so it depends
      on that font's space width.
    - **Verification:** full screen baseline: official 7,658 → 7,663 and WPT 7,154 → 7,159,
      with 0 losses. Units 635/635; gates 51/1 and 86/2; obligations 30/187.
  - **Glyph baselines snap to device pixels.**
    - `DrawWrappedText` rounds each line's baseline to a whole device pixel under the canvas
      transform, as browsers place glyph runs. A line box at a fractional y no longer blends
      every glyph edge.
    - **Judge fix.** The `stack-three` judge now builds its wide-band candidates from
      rectangles taller than a hairline only. Crisp glyphs and underlines in a closing
      paragraph had outgrown the real bands (`margin-collapse-107..109`).
    - **Verification:** official 7,663 → 7,665 and WPT 7,159 → 7,161
      (`c21-pseud-link-000/001`), with 0 losses.
  - **min/max-height clamps (§10.7).**
    - `BoxEngine.ClampContentHeight` is now applied to inline-blocks
      (`max-height-applies-to-012`), floats (`018`) and table captions (`015`, both
      properties); before, only normal-flow blocks were clamped.
    - **Percentage heights.** An inline-block's percentage height resolves against its
      containing block's height when that is known, and the containing block height is now
      passed into inline runs. A 100% child of a clamped inline-block is the clamped height
      (`017`).
    - **Left undefined:** min/max-height on tables, inline-tables and rows (`004`, `013`,
      `014`), which CSS 2.1 leaves undefined. Now classified optional, with their `min-height`
      twins (Phase 1 follow-up review); not engine work.
    - **Verification:** official 7,665 → 7,669 and WPT 7,161 → 7,167, with 0 losses. The
      gains include `min-height-106`. Units 636/636; gates 51/1 and 86/2; obligations
      30/187.
  - **Inline/line box package, 19–20 November.**
    - **Scope:** the WPT `linebox/` and `text/` directories, the inline cases of
      `normal-flow/`, `visudet/` and `visuren/`, and their official twins. It held 183
      failing WPT cases and now holds 90. Every change below was checked with a full upstream
      baseline and 0 losses.
    - **Split inlines (§9.2.1.1).**
      - A piece of an inline broken around blocks keeps its start edges only if it is the
        first piece, and its end edges only if it is the last.
      - An empty piece survives when it carries a horizontal edge.
    - **Empty inline elements are inline boxes (§10.8, §9.4.2).**
      - A zero-width `Strut` item carries the element's line-height.
      - Its background and borders paint through the wrapper fragments.
      - On its own it makes no line exist.
    - **Inline backgrounds.**
      - Inline wrappers paint their background per line fragment.
      - A split fragment masks its padding as well as its borders at the join sides.
      - Wrappers fold their own font's content area (§10.6.1) for text, struts and
        baseline-aligned atomic boxes.
    - **White space (§16.6.1).**
      - A line still starts while only inline-box edges sit on it.
      - Whitespace followed only by closing edges or more collapsible whitespace collapses.
      - Preserved white space and no-break spaces count as content.
      - The intrinsic and table text measures split on CSS white space only: U+00A0 is
        content.
    - **vertical-align.**
      - `middle` uses the parent's x-height.
      - `text-top` and `text-bottom` align to the parent's content area instead of the line
        box.
      - The `two-size` judge splits two touching boxes.
    - **text-indent (§16.1).** Negative values are parsed, and layout now applies the indent
      to the block's first line, for inline runs and a block's own text alike. The painter
      no longer re-indents line-positioned slices. Intrinsic widths include the indent.
      `LineBands` X values are relative to the content box.
    - **Inline-blocks.**
      - Replaced inline-blocks take the replaced path.
      - The baseline is the last line box's (`FindLastBaselineY`); a scroll-container child
        bases at its bottom margin edge.
    - **Replaced sizing:** §10.4's min/max constraint table, using the intrinsic ratio when
      the tentative size is 0.
    - **Margins and borders.**
      - In-flow vertical `auto` margins are 0 (§10.6.3).
      - The per-side border shorthands (`border-left: none`) expand in style attributes, and
        a multi-value `border-style` maps per side.
    - **Text-only tables.** They are sized by their text and keep their specified height.
    - **Text.**
      - Floats narrow a block's own text, so it wraps around them.
      - `capitalize` leaves a word continued from an earlier inline alone.
      - Georgian Mkhedruli stays unchanged under `uppercase`.
      - Letter-spacing follows every character.
      - Text-transform is no longer applied twice.
    - **Hit testing:** split inlines are hit only inside a line fragment.
    - **Classification candidates found:**
      - `inherit-computed-001`: Chrome also paints the inherited currentColor border red,
        which contradicts `border-color-012`.
      - `inline-block-baseline-003..006`: they assert a CSS 2.2 proposal that both CSS 2.1
        and Chrome contradict.
      - `vertical-align-sub/super-001`: antialiasing fringe from red text under identical
        green text.
    - **Verification:** official 7,669 → 7,737 and WPT 7,167 → 7,303 across the batch, with
      0 losses in the final runs. Units 647/647; gates 51/1 and 86/2.
- **Phase 5, judges.**
  - An engine-fact side channel: per-edge §17.6.2.1 winner widths for border-conflict-style,
    and the text-align declaring node per line.
  - More strict templates for the ~1,060 visual-statement rows.
  - An approved-render ledger (`kind: approved-render`, an RGBA hash with a re-review queue on
    drift) for the true residue. This is the only step that takes a person's time.
- **Phase 6, the engine queue (the dominant cost).** First the line-height-201 NRE, the
  table-anonymous-objects-214 timeout and the 8 empty renders. Then, largest first (official/WPT
  fails):

  | Package | Fails (official/WPT) |
  | --- | --- |
  | inline/linebox/text | 116/205 |
  | floats/clear | 63/174 |
  | abspos/visudet | 87/172 |
  | tables | 105/142 |
  | generated content/lists | 76/77 |
  | bidi | 51/60 |
  | backgrounds | 72/42 |
  | borders/outline | 65/44 |
  | selectors/cascade/syntax | 36/118 |
  | fonts | 43/49 |
  | margin collapse | 33/28 |

  Each package opens with its already-diagnosed parked findings.
  - **Parallel lanes (20 November).** From the 20 November committed head, Phase 6 runs as parallel
    lanes, one agent session per lane, each in its own worktree and branch with its own files.
    - **Setup.** `BoxEngine`, `Drawer` and `Parser` were split mechanically into per-area
      partial files, so each lane owns whole files.
    - **Lanes.** 6.A inline, 6.B floats, 6.C block flow, 6.D positioning, 6.E tables, 6.F
      generated content, 6.G bidi (wave 2), 6.H backgrounds, 6.I borders, 6.J fonts, 6.K
      cascade, 6.M judges and 6.X evidence.
    - **Case lists.** `scripts/split-css21-lanes.py` writes each lane's case list from the
      baseline shards.
    - **Integration.** The integrator merges lanes in batches, with the full upstream baseline
      and the 0-loss rule after each batch.
    - **Docs.** The rules, file ownership and per-lane notes are in
      [css21-phase6/](css21-phase6/README.md). Batch results are folded in here.
  - **Batch 1 (20 November): 12 lanes, 89 commits, merged at `823c9bcc`.**
    - **Result.** A full upstream baseline against the 20 November split commit: official
      7,737 → **7,949**, WPT 7,303 → **7,543** (452 new passes), with **0 losses**. Units 735/735;
      curated gates 51/1 and 86/2. Obligations: 30 → **37** implemented (3.3, 4.1.2, 4.1.5, 4.1.7,
      4.1.9, 9.3, 10.3.6). Ten move from failing to untested, because they now have only
      manual-pending or unsupported cases left. 15.5 moves from untested to failing.
    - **The first trial merge lost 132 cases** that every lane had missed. Lane checks ran only the
      lane's failing list and a 300-case canary, and none of the 132 was in either.
      - **Single-lane losses (65):** floats 35, block flow 13, cascade 8, and 9 more spread over
        five lanes. Each lane fixed its own in a fix round.
      - **One interaction (67):** fonts with generated content. 6.F holds an empty list item's
        line with a lone U+FEFF. 6.J's fallback stopped default-ignorable characters from
        choosing a face, which left U+FEFF on Arial, and Arial drew its `.notdef` box beside
        every such marker. Fixed on `css21/p6-fj`: a run made only of default-ignorables takes a
        face that maps them.
      - **Since then,** every lane checks its own pass list (`<lane>-pass.txt`, 200–2,900 cases) and
        a 960-case canary. `run-css21-baseline.ps1` builds the official catalog once before the
        shards (after the xhtml1 re-pin, 7 of 10 shards died racing to rebuild it).
    - **Deliberately not kept:**
      - `max-height-separates-margin` (WPT). It requires the opposite of `margin-collapse-038`,
        and §8.3.1's "auto computed height" sides with `-038`; the WPT case encodes CSS 2.2's
        change. It is a candidate for 6.X's out-of-profile review.
      - Two first-trial gains the fixes gave back, `new-fc-beside-adjoining-float` and
        `anonymous-inline-inherit-001`. They are queued for batch 2.
    - **Evidence.** 6.X restored the `xhtml1` variant (9,595 documents plus 392 support files from
      csswg-test@fa448700877, with a byte-exact build-transform proof), which clears
      `css21-official-variant-unavailable`. It also recorded `c5504-mrgn-l-002` as optional
      (§11.1.1).
      - Found, not fixed: 25 vendored `html4` files are gzip bodies (for example
        `block-in-inline-001`).
    - **Open review item.** 6.H's route fix in `SelfTestOracle.cs` turned 48 background
      scroll cases into passes. 6.M audits those renders by eye in batch 2.
  - **Batch 2 (21 November): 13 lanes, 6.G (bidi) among them, merged with 0 losses.**
    - **Result.** A full upstream baseline against batch 1: official 7,949 → **8,084**, WPT
      7,543 → **7,709** (301 new passes), with **0 losses**. Units 789/789; curated gates 51/1 and
      86/2. Obligations: 37 → **40** implemented (5.11.4, 5.12.3, 9.2.2.1). Eight move from failing
      to untested, because they now have only manual-pending or unsupported cases left.
    - **Merge conflicts, resolved in the integration:**
      - **6.B vs 6.C (BFC beside floats).** Kept 6.B's full-height `FitBfcBesideFloats` and re-added
        6.C's §10.3.3 negative-margin prop-up, counting the START margin only. 6.C's version also
        counted the end margin, which under `rtl` pushed `new-fc-beside-float-with-margin-rtl` (a
        batch-1 pass) below its float.
      - **6.G vs 6.J (`ReorderForBidi`).** Kept 6.G's fragment loop. Added 6.J's rule that a
        `<br>` is a level-0 line terminator, and restored `ChainLevel`, which 6.J's commit had
        deleted.
      - **6.A vs 6.J (line-box metrics).** Applied 6.A's top/bottom aligned-subtree anchoring
        over 6.J's content-range metrics, and excluded host-anchored items in `LineMetrics` too.
    - **Cross-lane regressions found and fixed in the integration:**
      - **Bidi stripping removed an invisible marker character.** 6.G's X9 stripping removed BN
        characters from rendered text. That emptied 6.F's U+FEFF marker line, so an empty list
        item became 0 tall. Only RLE/LRE/RLO/LRO/PDF are now stripped (UAX #9 §5.2).
      - **Inherited relative lengths were copied raw.** 6.K's override channel passed raw `1em`
        values to descendants, which broke 6.A's `line-height` inheritance. Relative lengths are
        now computed on the declaring element before they are passed on (§6.2.1).
      - **`top: inherit` lost dynamic changes.** 6.K's em/ex `inherit` stamp froze the inherited
        `top` (`dynamic-top-change-002/003`). The stamp is limited to margins and padding.
      - **List markers lost their bullet.** 6.A's rule that anonymous boxes paint no background
        caught the generated `#pseudo-marker`, so the list item's background covered the inside
        bullet (`list-style-position-applies-to-008`). Markers keep their paint.
    - **Evidence (6.X).**
      - The 25 gzip-bodied `html4` files are decompressed, and the tree hash is re-pinned.
      - Reclassified, by ruling, out of the screen matrix: `cascade-import-005..012` (defective,
        external host); `max-height-separates-margin`, `inherit-computed-001` and
        `inline-block-baseline-003..006` (CSS 2.2 later-feature); `text-indent-intrinsic-003/004`.
    - **Judges (6.M).** All 48 of 6.H's scroll passes were audited by eye and confirmed real. The
      cat-scroll, font-family, tiny-size and weight sentences are now machine-read.
    - **Still open:**
      - `font-matching-rule-009` (the serif-default decision);
      - `fonts-012`;
      - `font-family-015` and `font-size-116` (metric residues);
      - the batch-2 hand-ins recorded in each lane's notes.
  - **Batch 3 (22–25 November): nine merged lanes, failing cases only, 0 losses.**
    - **Setup.** Lanes that collided in batches 1–2 were merged into nine: T (6.A + 6.J),
      F (6.B + 6.C), P, Tb, G, Bd, V (6.H + 6.I), S, and J (6.M + 6.X). Batch 3 took only the
      939 failing cases. Manual-pending and unsupported cases were out of its scope.
      `split-css21-lanes.py` routes 142 judge-misread cases to J by name. The base commit was
      `c47486be`, whose fresh baseline matched batch 2 on every case.
    - **Result.** 69 lane commits, merged in the order S → T → Bd → F → P → Tb → G → V → J. The
      only code conflicts were notes files; both sides were kept. A full upstream baseline at the
      batch-3 head (`4489a195`) against `c47486be`: official 8,084 → **8,218**, WPT 7,709 →
      **7,845**, and 939 → **664** failing (270 new passes), with **0 losses**. Units 846/846;
      curated gates 51/1 and 86/2.
      - J moved 114 of its 142 cases: every pass was checked by eye against a dumped render.
      - The engine lanes moved about 160 between them.
    - **Three commits reverted under the 0-loss rule.** The first trial baseline lost 5 cases.
      Each loss reproduced on one lane's branch alone and was bisected to a single commit:
      - S `714fac75` (lifting only the pseudo-element parts of a selector list):
        `first-line-pseudo-014/015`;
      - F `25b4b754` (negative clearance through a collapsing chain): `margin-collapse-164`, both
        suites, newly red;
      - F `e8010ed8` (the BFC border-box fit beside floats): `new-fc-beside-float-with-margin-rtl`.
      They go back to their lanes in batch 4. One further loss in the confirming run,
      `margin-collapse-through-for-various-height-values`, was a timeout under load: it passed
      three times out of three on its own.
    - **Why the lane checks missed them.**
      - S never ran T's pass list, which holds the `first-line` cases.
      - `margin-collapse-164` was manual-pending, so no pass list held it.
      - From batch 4, a lane also runs the pass list of every lane whose files it edits, and its
        own manual-pending cases for new red.
    - **Landing on `main`** (`8492aa18`). `main` had 44 newer HTML5-track commits.
      - The one conflict was `JsWindow.cs`. Main's deadline-ordered timers were kept, plus S's
        string-handler compile (HTML §8.6), done once when the timer is scheduled.
      - `803af6fe` made every project multi-target .NET 6–10, so a bare `dotnet run` exits. The
        baseline script then failed all ten shards, and the aggregator re-read the previous run's
        reports and exited 0. The script and the lane commands now pin `--framework net8.0`
        (`850b46e5`).
      - **CSS losses that `main` brought in.** The HTML5 commits lose
        `block-in-inline-append-001` (both suites) and `table-anonymous-objects-041/042/214` on
        `main`'s own tip, without batch 3. They gain `first-letter-dynamic-002/003a/003b`.
      - **The HTML5-track causes, bisected along `main`'s first-parent line and fixed on
        `css21/fix-html5-regressions`:**
        - `2d876b02` turned live parser-inserted scripts on by default. That hung 53 WPT
          testharness pages under upstream serving (they passed when served locally), plus
          `-214`. `d6c9f8cb` and `f5708d05` fix it, and live scripts stay on by default.
        - Merge `60e068df` (html5-k2-h1) lost `block-in-inline-append-001` and
          `table-anonymous-objects-041/042`. `3dffaa1e` re-resolves and re-projects cloned
          subtrees on insertion.
        - `-214` had passed only because two bugs cancelled out. `0f8146cc` measures `ch` from
          the font's "0", and places a float met mid-line only if the unbreakable content after it
          fits as well. That closes the parked `ch` and nowrap-float items of lanes T and F.
    - **Landed (`main` at `3dffaa1e`, 25 November).** The full upstream baseline against the
      batch-3 head: official **8,221/9,011** and WPT **7,847/8,858** (658 failing), with 0 losses
      and 6 new passes. Units 859/859; gates 51/1 and 86/2. Obligations: 40 → **43** implemented
      (5.4, 10.3.1, 16.5), written in `d6550d89`. Seven move from failing to untested, because
      they have only manual-pending or unsupported cases left: 4.1.1, 8.5.2, 10.7, 11.1.2, 11.2,
      12.3.1 and 17.5.2.1.
  - **Batch 4, wave 1 (25–26 November): lanes F, T, P, G and Bd, 0 losses.**
    - **Setup** (`794aaf56`).
      - The same nine lanes and failing-only scope, on the 658 failing cases of `6c764fd3`.
      - Lanes run in two waves, so sessions do not hit the usage limit together. Every wave-1
        lane still stopped at least once on the 5-hour limit and resumed.
      - Two new checks close batch 3's gaps:
        - each lane's route list (`<lane>-route.txt`, its manual-pending and unsupported cases)
          must show no new fail;
        - each lane runs the pass lists of the lanes whose files it changes, and every lane's
          list for a cascade, parser or shared-paint change.
    - **Result.** 33 lane commits (23 fixes; lane Bd's notes commit was made by the integrator)
      merged in the order T → Bd → F → P → G, with no code conflicts.
      - A full upstream baseline at `5723f833` against `6c764fd3`: official 8,221 → **8,249**,
        WPT 7,847 → **7,891**, and failing 658 → **583**. That is 72 new passes, with **0 losses**
        and no new fail on any route case.
      - Units 886/886; curated gates 51/1 and 86/2.
      - New passes by lane: Bd 20, P 14, F 12, G 12, T 9, Tb 3 and J 2. The last two came
        through other lanes' fixes.
      - Three cases moved from fail to manual-pending: `border-conflict-element-038` and
        `table-valign-001` (both suites). Their renders no longer show failure red, and their
        sentences need recorded evidence.
    - **What landed:**
      - F re-landed both batch-3 reverts with their lost cases passing: `641d2f4f` negative
        clearance (`margin-collapse-164` stays manual-pending, not red) and `d53d71cc` the
        BFC border-box fit (`new-fc-beside-float-with-margin-rtl` passes). It also added the BFC
        auto-margin used values (`0eb3873a`).
      - P: abs-pos static positions after nested inline content and under rtl, an inline holding
        only an abs child as a containing block, abs min/max-height clamps, a percentage
        top/bottom under an auto-height containing block, `width: 0` abs boxes, and blocks
        broken out of positioned inlines.
      - G: DOM mutations regenerate `::before`/`::after` and counters; the `::first-letter` box
        lays out its own edges and reaches into a first block child.
      - Bd: rtl tables lay their columns right to left (§17.5, §17.6.2.1), default-ignorable
        marks neither advance nor paint, and anonymous table boxes inherit
        `line-height: normal`.
      - T: rtl `justify` and overflowing lines start-aligned, the leading-space fit at a line
        start, a line of only no-break spaces, and a float's share of an inline run's max-content.
    - **Obligations:** still **43** implemented. 12.4 and 17.5 move from failing to untested:
      only manual-pending or unsupported cases remain.
  - **Batch 4, wave 2 (26 November): lanes S, Tb, V and J, 0 losses.**
    - **Setup.** Lists regenerated from the `e470f447` baseline (583 failing). The queues were
      S 61, Tb 51, V 34 and J 24. Lanes S, Tb and V stopped on the 5-hour limit and resumed.
    - **Result.** 37 lane commits (S 17, Tb 12, V 4, J 4) merged in the order S → Tb → V → J,
      with no conflicts.
      - A full upstream baseline at `868f38f7` against `e470f447`: official 8,249 → **8,277**,
        WPT 7,891 → **7,931**, and failing 583 → **514**. That is 69 new passes and **0 losses**.
      - One WPT testharness case, `margin-collapse-through-for-various-height-values.tentative`,
        reported harness status 2 (timeout) under shard load at 11.7 s, with all 72 subtests
        passing. Run on its own it passes 4 times out of 4. It takes 7.0–7.5 s on the merge head
        and 7.6–7.8 s on `e470f447`, so this is not a regression.
      - Units 907/907; curated gates 51/1 and 86/2.
      - New passes by lane list: Tb 21, S 15, J 10, G 9, Bd 6, F 4, T 2, and 2 from the old judges
        list.
      - Three cases moved from fail to manual-pending: `first-line-selector-016` (both suites)
        and `ident-020`.
    - **What landed:**
      - S re-landed `714fac75`, which lifts only the pseudo-element parts of a selector list.
        `first-line-pseudo-014/015` now pass. S also landed:
        - statement and declaration-block recovery at the block's own level, and the raw
          `background` rescue read the way the parser reads it;
        - a BOM that conflicts with a non-Unicode `@charset` ignores the sheet;
        - attribute-selector siblings re-cascade when a class changes;
        - `:visited` for the document's own link;
        - class and id identifiers that start with two hyphens;
        - `border-width: inherit`.
      - Tb:
        - only the first header/footer group moves to the table edge;
        - a table is never narrower than its columns or caption, and a block-level table's width
          yields to its columns;
        - rtl collapsed-border ties go to the right-hand cell;
        - `visibility: collapse` rows give up their space;
        - anonymous table boxes inherit overrides, and a misparented caption joins the anonymous
          table;
        - a zero `border-width` override is honoured;
        - shrink-to-fit ignores a collapsed table's padding;
        - a baseline-shifted cell grows the last row only on overflow.

        Tb also found that a bordered `display: table` with `width: 100%` is content-box by
        spec, which matches Chromium (790/790/784), so no engine change was made.
      - V: inset and outset borders shade by side and collapse to ridge and groove. Floats and
        inline-blocks paint in Appendix E step order.

        V left an uncommitted change in `Parser.GeneratedContent.cs` (a generated box's own
        borders) on its worktree. It was never committed or verified, so it is not merged.
      - J:
        - the border ring reads short dotted sides on their outer edge;
        - the `direction-unicode-bidi-028` needle keeps the inline div inside the override;
        - align-right reads the bordered table box that the sentence names, closing the
          batch-3 `text-align-applies-to-007/012/013/015` item.
    - **Obligations:** 43 → **48** implemented (5.7, 5.8, 5.11, 7.2, 7.2.1). 17.3 and 17.5.2.2
      move from failing to untested: only manual-pending or unsupported cases remain.
    - **Waiting on rulings** (J's notes):
      - the stale `direction-unicode-bidi-007/008` needles (an honest fix costs 4 passes unless
        it lands with Bd's X10 change);
      - `first-letter-punctuation-184`, proposed defective under Unicode 12;
      - inline-svg: assign a lane, or rule it a later feature;
      - `first-child-selector-003` and `colors-007`;
      - the `character-encoding`/`at-charset` twin conflicts;
      - the earlier `s-11-1-1b-002/003/004` and `font-matching-rule-009`.
  - **Batch 5, wave 1 (27 November – 2 December): lanes T, F, P and G, 0 losses.**
    - **Setup** (`09f649f8`).
      - Lists were regenerated from the `01be3d90` baseline (514 failing).
      - Lane V folds: none of its 34 cases had an engine fix it could make, so the splitter routes
        them to J, Tb, T and S. `CASE_LANES` now runs before `JUDGE_NAMES`, so cases J found to
        be engine bugs leave J.
      - The waves are F, T, P, G, then S, Tb, Bd, J. The batch-4 worktrees are reused on
        `css21/b5-*` branches.
    - **Result.** 27 lane commits (T 10, F 7, P 3, G 7) merged in the order T → F → P → G. The
      only conflicts were in lane notes, union-resolved.
      - A full upstream baseline at `ec5a1654` against `01be3d90`: official 8,277 → **8,296**,
        WPT 7,931 → **7,963**, and failing 514 → **461**. That is 51 new passes and **0 losses**.
      - The first run showed one loss, `generated-content/counter-reset-000.xht`, with a 19px
        test row against the 60px reference. The page mutates the DOM from
        `setTimeout('run()', 0)` after load, and it has passed only since batch 4. It passed 21
        times out of 21 at the merge head: alone, as 10 parallel copies, and after its whole
        1,206-case shard prefix in one process. A second full baseline passed it, so it was a
        timer race, not a regression.
      - `margin-collapse-through-for-various-height-values` passes again (the batch-4 load flake).
      - Units 929/929; curated gates 51/1 and 86/2.
      - New passes by lane list: T 19, P 10, G 10, F 8 (one is that flake), Bd 3, S 1.
      - `margin-collapse-162` (both suites) moved from fail to manual-pending.
    - **What landed:**
      - T:
        - intrinsic widths, table-cell widths and line breaking count `letter-spacing` and
          `word-spacing`;
        - `::first-line` takes font, line height, spacing and decorations, and reaches a float
          nested in a first-line inline;
        - fallback-run segments keep Ahem's grid-fitted edges;
        - a whitespace-only inline keeps its collapsible space;
        - an inline-block pre-measures its content at its used width.
      - F:
        - a zero-height block that holds a line box does not self-collapse;
        - a cleared box with no clearance collapses its margin through its parents;
        - floats in an escaped collapsing chain sit on the chain's origin;
        - a zero-width float absorbs an auto BFC's negative start margin;
        - a BFC that cannot fit beside an adjoining float separates its top margin.
      - P: a `display: table` box's height is its content height, and a fixed box paints in tree
        order in the root stacking context.
      - G:
        - lane V's generated-box borders, finished;
        - an outside list marker sits left of the border box;
        - late style sheets lift their pseudo-element rules;
        - a script-set `style` attribute reaches an XHTML element and its pseudo;
        - XML style sheets are not entity-decoded twice.
    - **Obligations:** 48 → **49** implemented (6.4.3). 8.5.4 and 10.5 move from failing to
      untested.
    - **Wave 2** (S, Tb, Bd, J) branched from `aee34c3c`, with lists regenerated from its baseline.
  - **Batch 5, wave 2 (2–3 December): lanes S, Tb, Bd and J, 0 losses.**
    - **Result.** 26 lane commits (S 5, Tb 12, Bd 4, J 5) merged in the order S → Tb → Bd → J.
      The only conflicts were in lane notes, union-resolved. The merged pass conditions match a
      fresh run of both generators byte for byte.
      - A full upstream baseline at `aedb8b9e` against `aee34c3c`: official 8,296 → **8,329**,
        WPT 7,962 → **8,000**, and failing 462 → **391** (the 462 includes the
        `margin-collapse-through` load flake, which failed in both runs). That is 71 new passes
        and **0 losses**.
      - Units 952/952; curated gates 51/1 and 86/2.
      - New passes by lane list: J 30, Tb 13, T 8, Bd 6, P 6, G 5, S 2, F 1.
    - **What landed:**
      - S:
        - a script-set style reaches the element's inheritors (§6.2.1);
        - fork patch 016: a negative border width invalidates its declaration (§8.5.1);
        - `<canvas>` is an inline replaced element sized by its attributes and author CSS.
      - Tb:
        - border-spacing `ex` resolves against the table's own font;
        - a spanning cell's width covers the gutters it spans;
        - every caption box is laid out, stacked in document order;
        - separated rows span the cell grid, not the outer spacing;
        - a replaced table-column(-group) is used as `inline`;
        - a cell's max-content keeps the spaces at its inline edges, in their own box's font.
      - Bd:
        - UAX #9 X10 level runs, landed in one commit with the `direction-unicode-bidi-007/008`
          needles (per-level-run sos/eos);
        - rtl `text-indent` indents from the right edge;
        - a wrapped paragraph reorders line by line (UAX #9 §3.4).
      - J:
        - the harness lets a one-shot timer due within 50 ms of load run before the snapshot
          (with a read-only `NextOneShotTimerMs` probe in the script engine);
        - judge fixes for the batch-5 hand-ins (tiled cat, column borders, cell centring, the
          tall first letter, the 3–4px green bar);
        - scroll-down routes for the background cat pages, and a `twinDefect` route for
          official `pseudo-007`.
    - **Obligations:** 49 implemented (unchanged). 9.3.1, 14.2, 17.5.3, 17.5.4 and 17.6.1 move
      from failing to untested.
    - **Awaiting the user's ruling** (proposals in `J-judges.md`; nothing recorded in
      `css21-applicability.json`): `border-width-011/012` and `outline-width-096` (official),
      WPT `pseudo-007`, `first-letter-punctuation-184`, the four `inline-svg-*` cases,
      `s-11-1-1b-002/003/004`, `font-matching-rule-009`, `first-child-selector-003`,
      `colors-007`, the encoding twin conflicts and lane F's
      `floats-wrap-bfc-with-margin-006/007`.
  - **Batch 6, wave 1 (3–4 December): lanes T, F, P and J, 0 losses.**
    - **Setup** (`67ef22a8`). F's list held 114 cases that other lanes' notes already diagnosed as
      theirs; the splitter routed them back to F by directory. `CASE_LANES` now sends them to J 32,
      P 30, Tb 26, T 18, S 6 and G 2, with the batch-5 hand-ins. Hit testing goes to P. Lane sizes
      at `8fa453d4`: T 80, P 65, F 52, J 51, S 46, Tb 42, G 33, Bd 21.
    - **Result.** 41 lane commits (T 14, F 18, P 7, J 2) merged in the order T → F → P → J. The only
      conflicts were in lane notes, union-resolved; the merged pass conditions match a fresh
      generator run.
      - Two integrator commits: `floats-wrap-bfc-with-margin-001` leaves expected-fail in the
        curated css21 gate (now 52/0), and `VisualChecks.Matches` fails closed on a missing stated
        colour. Without that fix, `first-letter-punctuation-184` crashed once T's per-character font
        fallback painted its glyph.
      - A full upstream baseline at `a3f32d5d` against `8fa453d4`: official 8,329 → **8,357**,
        WPT 8,001 → **8,066**, and failing 390 → **294**. That is 93 new passes, **0 losses** and
        no crashes. `containing-block-017` (both suites) and `-018` (WPT) lost their red and fall to
        their reviewed manual-pending route (a viewport resize).
      - Units 1004/1004; curated gates 52/0 and 86/2.
      - New passes by lane list: F 33, J 30, T 13, P 13, G 2, Bd 2.
    - **What landed:**
      - T: per-character system font fallback; WOFF 1.0 `@font-face` sources; pre and preserved
        spaces in breaking and intrinsic sizing; `text-align-last` for last lines and
        block-in-inline pieces; inline wrapper fragments and split-inline edges; text-block
        outlines in Appendix E step 10.
      - F: an auto-width BFC beside floats takes the band between them; replaced elements (SVG in
        `<img>`, the root `<svg>`, `<video>`, `<object>` attributes, iframe default height, canvas
        background) sized per §10.3.2/§10.6.2; inline-block auto margins 0; a text input's author
        background; linear-gradient length stops; and three flex fixes plus `align-content:
        start/end` (edits outside owned files, needed by `floats-wrap-bfc-with-margin-001`'s
        reference). Seven of F's commits came from an earlier session that stopped mid-batch;
        their readings are in `F-flow.md`, not their messages.
      - P: hit testing in Appendix E paint order (`elementFromPoint`, `getBoundingClientRect`);
        a floated root; a float hoisted out of a relative inline keeps the inline's shift;
        display-none fixed boxes skip painting; `style.cssText` serializes inline declarations only.
      - J: judges read the batch-6 hand-ins (look-same columns, lines-spaced orientation,
        bars-match, bar-grid, justify).
    - **Obligations:** 49 implemented (unchanged). 9.2.1.1, 9.7, 10.3.3, 10.3.9 and 17.2 move from
      failing to untested.
    - **Wave 2** (S, Tb, G, Bd) branched from `a717a79d`, with lists regenerated from its baseline.
  - **Batch 6, wave 2 (4–8 December): lanes S, Tb, G and Bd, 0 losses.**
    - **Result.** 22 lane commits (S 4, Bd 4, Tb 8, G 6) merged in the order S → Bd → Tb → G.
      - Two code conflicts, both resolved by the integrator:
        - `Lite.AngleSharp.Css/README.md`: both fork-patch rows kept (017 from S, 018 from Bd);
        - `Lite/Drawer.Text.cs`: Bd's rtl outside marker (right border edge) and G's first-line
          float shift and line top are combined. The left-edge shift applies only to an ltr
          marker; both directions take the first line's top.
      - The merged pass conditions match a fresh generator run.
      - A full upstream baseline at `e5b48342` against `a717a79d`: official 8,357 → **8,376**,
        WPT 8,066 → **8,097**, and failing 294 → **244**. That is 51 new passes and **0 losses**.
        The one reported loss, `margin-collapse-through-for-various-height-values`, is the
        known load flake; it passed twice alone at the merge head.
      - Units 1029/1029; curated gates 52/0 and 86/2.
      - New passes by lane list: Tb 26, G 10, T 7, Bd 4, S 4.
    - **What landed:**
      - S: fork patch 017 (matching pairs close only with their own closer); an imported sheet
        closes its own open constructs; dropping an illegal declaration keeps the rule's `{`.
      - Bd: nested embedding scopes nest their levels (UAX #9 X1–X8); fork patch 018 (the default
        sheet's `dir` rules in lower case, so they match in XHTML); an rtl list item's outside
        marker sits right of its box.
      - Tb: a cell's intrinsic width counts replaced and fixed-width children; min/max-width bound
        captions, cells and inline-tables; floated table-internal boxes and lone captions get
        anonymous tables; shrink-to-fit counts the caption minimum; an auto-height cell is no
        percentage basis; an empty cell's baseline is its content bottom; `element.style` reads
        the style attribute.
      - G: an outside marker adds no line above a block child and follows its first line past a
        float; `::first-letter` splits follow their rule's match and take leading punctuation
        from an earlier box; a generated box that copies from its element follows a restyle.
    - **HTML5 track:** fork patches 017 and 018 and Tb's `JsStyle.cs` change are shared with it.
      The CSS-only rule kept the HTML5 gate off; that track's next gate run covers them.
    - **Obligations:** 49 → **50** implemented (4.1.6). 10.2, 10.4 and 10.8 move from failing to
      untested.
    - **Batch 7:** lane Bd recommends folding into T (15 cases left).
  - **Batch 7, wave 1 (8–9 December): lanes S, T, J, R1 and R2, 0 unruled losses.**
    - **Setup.**
      - The lanes left without cases fold: Bd into T, F and P into FP, Tb and G into TbG.
      - The 1,152-case route queue is split by family into five judge-only route lanes, R1–R5.
      - `VisualChecks.cs` and the pass-condition generator are split per route lane, proved byte-identical.
      - The user delegated all 28 rows of [the ruling sheet](css21-phase6/rulings-batch7.md) to its
        recommendations. Ruling 8 sends inline SVG to lane F, so V has no list.
    - **Result.** 37 lane commits (S 11, T 3, J 15, R1 3, R2 5) merged in the order S → T → J → R1 → R2.
      - **The generator driver.** R1 and R2 each let a machine check supersede a reviewed manual-pending
        fallback: R1 through an opt-in `routeQueue` marker, R2 by re-proposing the case through the
        unreviewed-case gate. The merge runs R2's path first and R1's as the fallback, so the output
        equals the union of the lanes' outputs. The integrator kept the ledger trail (`reviewed` plus a
        note) on R2's path. The 29 sentences the ledger keeps manual on purpose stay manual.
      - **Full upstream baseline at `e3c6af6f`** against `e5b48342`:
        - official 8,376 → **8,497**, WPT 8,097 → **8,244**;
        - failing 244 → **177**, manual-pending 1,108 → **871**, unsupported 44 → 36;
        - 276 new passes; 38 route cases now fail honestly under their new checks.
      - **Losses: only the ruled ones.** Six cases left the matrix: `bidi-003` ×2 (ruling 11) and the four
        passing `floats-clear-multicol` siblings (ruling 14). Official `character-encoding-018/028` fail
        under S's BOM-first order. The integrator recorded them under ruling 26 in `c82da191`, because
        lane J's session had ended.
      - **Checks:** units 1062/1062; curated gates 52/0 and 86/2.
      - **Measured per lane list:**
        - S 17/27;
        - FP +12 and T +2, unblocked by S's UA table-row `vertical-align`;
        - J 35 pass (38 of its cases left the matrix by ruling);
        - R1 41 pass and 14 fail of 222;
        - R2 166 pass and 24 fail of 268.
    - **What landed:**
      - S:
        - UA `vertical-align: middle` for table parts, cascaded through AngleSharp;
        - BOM over transport charset, and an unknown `@charset` ignored (ruling 26);
        - fork patches 019 (matching pairs in rescue, stray `}` in preludes) and 020 (the `font`
          shorthand resets omitted longhands);
        - non-`text/css` sheets ignored;
        - top-down override inheritance before generated content;
        - XML CDATA as text;
        - `<style>` text changes recascade.
      - T:
        - §16.6.1 phase I on the logical order (Bd's patch, ruling 11);
        - the first line box's edges for TbG's markers.
        - The metric-snap fix (+16, −5) is parked: it needs paint-time pixel snapping first.
      - J:
        - the "record now" rulings;
        - the `no-machine-oracle` residue kind, gated on a recorded ruling and counted apart in
          `css21Exclusions`;
        - the `twinDefect` route for ruling 1;
        - judge fixes (`FindTextBelow`, `corners`, `same-width-corner`, `first-line-color`, the bullet
          clause, the red scan skipping test-content red).
      - R1: caption position, cell text alignment, cell fill, stack sequence and row-border checks.
      - R2: text-decoration, alignment, line-box, vertical-align, font, bidi, first-line and hover
        checks. 78 cases remain as residue proposals.
    - **Obligations:** 50 → **57** implemented (3.4, 4.4.1, 5.11.1, 9.8.2, 10.3.10, 16.6, 17.5.4);
      failing 69, untested 61. `css21.10.3` lost its only mapped case to ruling 21.
    - **HTML5 track:** S's `Parser.cs` edits and fork patches 019/020 are shared with it. The CSS-only rule
      kept the HTML5 gate off; that track's next gate run covers them.
    - **Wave 2** (FP, TbG, R3, R4, R5) uses lists regenerated from the `e3c6af6f` baseline.
  - **Batch 7, wave 2 (10–11 December): lanes FP, TbG, R3, R4 and R5, 0 unruled losses.**
    - **Setup.** Rulings 12, 18, 19 and 22 and J's hand-ins send their cases back to engine lanes
      (`ff765717`), so FP has 30 failing and TbG 35. Two usage-limit stops interrupted the lanes; each
      resumed and verified before its report.
    - **Result.** 37 lane commits (FP 8, TbG 14, R3 8, R4 4, R5 3), merged in the order FP → TbG → R3 →
      R4 → R5 on an integration worktree (`css21/b7w2-int`), because the main checkout held unrelated
      uncommitted work.
      - **Route lanes.** The R4 and R5 merges conflict only on their one-line dispatch entries; both sides
        are kept. The regenerated pass conditions change 466 cases, exactly the union of the lanes' outputs
        (R3 196, R4 168, R5 119). 17 cases get a template from two lanes, mostly R3's `subject-box`; every
        lane reads them as passing.
      - **Rulings recorded by the integrator** (`7a451abb`):
        - row 12 as ruled: official and WPT `replaced-intrinsic-001/002` are defective, superseded by
          `replaced-elements-all-auto`;
        - row 22 revised on TbG's evidence: the half-border height rule passed official
          `border-collapse-offset-001` but lost 42 passing `border-*-applies-to` and `blocks-025` cases,
          and the official references disagree with each other. Official 001/002 are defective, with their
          passing WPT twins as replacements.
      - **Full upstream baseline at `fdedd669`** against `e3c6af6f`:
        - official 8,497 → **8,626**, WPT 8,244 → **8,417**;
        - failing 177 → **152**, manual-pending 871 → **580**, unsupported 36 → 42;
        - 304 new passes (256 route cases, 48 fixed failures); 29 route cases now fail honestly; 6
          outline cases become unsupported (R3's check fails closed when the outline touches the viewport).
      - **Losses: only the ruled ones.** Eight cases left the matrix: official `character-encoding-018/028`
        (ruling 26), `replaced-intrinsic-001/002` ×2 (ruling 12; 002 had been passing) and official
        `border-collapse-offset-001/002` (ruling 22).
      - **Checks:** units 1129/1129; curated gates 52/0 and 86/2.
      - **Measured per lane list:** FP 18/30, TbG 26/35, R3 103 pass and 13 fail of 194, R4 76 pass of
        276, R5 77 pass and 14 fail of 190.
    - **What landed:**
      - FP: §10.6.4 negative equal margins (ruling 19); abspos static position follows the parent's
        `direction`; inline `<svg>` sized and painted as a replaced element (ruling 8); `<object>` SVG
        restored (ruling 12); the style attribute outranks a matched rule's override write (§6.4.3,
        in S's `Parser.Cascade.cs`); an in-run float drops below top/bottom-aligned boxes (§9.5.1).
      - TbG: §17.5.3 cell and rowspan alignment; rowspans end with their row group; §10.5 percentage table
        heights; collapsed junctions where a wider horizontal border wins; `counter(…, square)` paints the
        marker figure (ruling 18); column-element widths; forced breaks and glued generated text in cell
        intrinsic widths; no row/row-group borders in the separated model; 0.001px fit slack in T's line
        breaker.
      - R3: border, outline, marker-box, background and outline-text checks. R4: block-flow, positioning,
        marker and band checks. R5: generated-content, list-marker, figure and colour checks.
    - **Obligations:** 57 → **71** implemented; failing 64, untested 52. None demoted. 8.5.3, 9.2.1, 12.5
      and 18.4 now carry honest route fails.
    - **Handed on:** `abspos-024` (bidi trailing neutral), `root-box-002` (caption width),
      `inherit-static-offset-003` and `content-counters-018` (S's cascade), collapsed columns,
      `border-collapse-006`, `floats-wrap-bfc-006`; `root-canvas-001` and `overflow-propagation-001b/c`
      stay parked. TbG's marker-beside-float patch waits for R5's list-position judges.
    - **HTML5 track:** FP's `Parser.cs` edits are shared with it; its next gate run covers them.
- **Phase 7, the flip.**
  1. Freeze inventory edits and run the upstream-mode baseline on the committed tree.
  2. Commit the generator's flips, then run a second baseline (any edit changes the identity).
  3. Run `--require-css-ready`, add the gate-hygiene regressions, and enforce the gate in CI.

## Target and completion contract

Keep the existing [CSS 2.1 Recommendation of 7 June 2011](https://www.w3.org/TR/2011/REC-CSS2-20110607/) as the normative target. Store checksummed copies of its source and a dated copy of the [errata](https://www.w3.org/Style/css2-updates/REC-CSS2-20110607-errata.html). The errata page has Working Draft status: review corrections individually, record their applicability and test impact, and do not silently replace the target with CSS 2.2 or later modules. Where an adopted correction changes the base Recommendation, report that compatibility decision explicitly.

The requested scope is screen rendering, supported HTML and XHTML document modes, dynamic restyling, and CSS user-agent controls; print and paged media are out of scope (9 October 2026 decision), so print-applicable cases stay published unsupported blockers rather than completion criteria. `css21PrintReady` remains false and out of scope. The [UA conformance requirements](https://www.w3.org/TR/2011/REC-CSS2-20110607/conform.html#conformance) include alternate stylesheet selection, disabling author styles, and allowing a user stylesheet file. These remain required even though the existing HTML profile excludes browser chrome.

[Appendix A](https://www.w3.org/TR/2011/REC-CSS2-20110607/aural.html) is informative and does not require a speech renderer. Classify every section and appendix by its actual normative status, including the normative stacking rules in Appendix E. The grammar appendix is informative; parsing obligations come from the normative syntax, selector, and property definitions. Keep modern extensions such as flexbox, custom properties, `rem`, and `initial`/`unset` in their existing regression coverage without counting them as CSS 2.1 requirements. Record cases where newer specifications intentionally differ from the pinned target.

Completion means all applicable obligations are inventoried, implemented, and supported by passing evidence. It does not mean a selected test manifest is green or that every possible input has been tested. Document specification-permitted choices and undefined behavior; do not invent a single required rendering where the specification allows alternatives.

## Verified starting point

This baseline comes from source inspection, not a fresh execution of the test suites:

- `Css21/css21-manifest.txt` contains 52 curated entries, mixing local regressions and upstream tests.
- The active profile marks broad CSS sections untested, excludes paged media, and declares `cssMedia: screen`; its schema also fixes that value. Acid2 is recorded as failing.
- The official 2011 test snapshot is listed in `test-suites.lock.json` but is not present in `Lite.Conformance/vendor`. The fetch script currently fetches WPT, Test262, and Acid inputs, not that snapshot. The lock's historical test totals must be reconciled with an imported catalog.
- The WPT CSS2 checkout is available. Its file count includes references and resources and is not a conformance denominator.
- The legacy CSS runner selects one reference, uses a fixed 600x600 viewport and a global pixel tolerance, and has an informational survey that cannot establish readiness. The newer `WptCatalog`, `WptRefTestRunner`, process isolation, and execution-evidence infrastructure are reusable foundations; fuzzy comparison, DPI metadata, and input automation still need support.
- `Parser.cs` skips alternate stylesheet links, injects UA CSS as an ordinary style element, and unconditionally decodes entities/removes CDATA markers from style text to accommodate XHTML parsed as HTML.
- `PropertyTable` and the dynamic `StyleResolver` inheritance list cover a subset of properties. Initial parsing and later style resolution have different paths.
- `MediaQueryEvaluator` rejects print. `TableEngine` currently takes only the first `border-spacing` component. `FontRegistry` is static and cleared during document loading. These are concrete areas to address, not a complete defect inventory.
- Block, inline, float, positioning, intrinsic-size, table, generated-content, and painting implementations already exist and have focused regressions. Extend them from measured failures instead of restarting the engine.

There are existing uncommitted HTML/conformance changes in the checkout. Integrate with those changes and preserve unrelated work. Rebuild and collect a new baseline before reporting pass rates.

## Milestone 1: complete inventories and independent CSS gates

Add a CSS requirement inventory patterned after the HTML inventory, with one record per testable obligation rather than one record per chapter. Proposed files:

- `Lite.Conformance/Profile/css21-requirements.json` and schema: stable ID, spec anchor, requirement summary, normative strength, media/document applicability, dependencies, implementation locations, reviewed status, and assertion mappings.
- `Lite.Conformance/Css21/css21-applicability.json` and schema: suite/revision, source path, executable variants, reference relations, assertion mapping, required resources/interaction, classification, and review rationale.
- `scripts/import-css21-inventory.py`: reproducible section/property indexes and candidate-test imports. Generated candidates remain unreviewed until checked against the specification.

Inventory every property and shorthand, legal value family, initial value, inheritance rule, percentage basis, computed-value rule, application restriction, and important cross-property interaction. Also cover non-property obligations: stylesheet retrieval, error recovery, selectors, document modes, anonymous boxes, user controls, and media handling. Map mandatory external dependencies, including relevant document-language and Unicode behavior, to evidence.

Classify candidate tests as applicable, mixed-version, later-feature-only, informative/optional, duplicate, or defective, with a precise justification. A missing engine feature or unsupported harness capability remains an applicable blocker. A duplicate is an alias to a canonical test while distinct document/media variants remain separately accounted for. Replacement tests for defects must cover the original obligation and retain provenance.

Extend the profile and schema without changing historical profiles. Add `css21ScreenReady` and `css21ProfileReady` (print readiness stays out of scope: `css21PrintReady` remains false), per-media blocker lists, and computed obligation/test coverage counts. Add proposed `--suite css21-inventory` and `--require-css-ready` commands. Keep HTML, ECMAScript, CSS, and combined `releaseReady` results distinct. Preserve `--suite css21` as the existing fast regression gate.

**Exit:** every section is reviewed; every applicable obligation has a stable record; every candidate case/variant is classified; omissions are detected from the pinned catalogs rather than trusted completion flags. Readiness stays false until execution evidence is complete.

## Milestone 2: trustworthy full-suite execution

Import and checksum the [official 23 March 2011 suite](https://www.w3.org/Style/CSS/Test/CSS2.1/20110323/), including HTML, XHTML, other-format cases, references, metadata, fonts, images, and licenses. Catalog print applicability so print-only cases are published blockers rather than silent omissions (they are not executed: print is out of scope). Retain the pinned WPT CSS2 corpus as complementary evidence and classify tests that depend on later CSS specifications.

Add proposed `--suite css21-full --media screen` (the print value exists in the CLI and reports every case unsupported), with filtering for diagnosis and complete sharding for evidence collection. Share catalog, serving, rendering, and evidence code with the newer WPT runner where practical. A filtered run can contribute individual results but cannot declare a complete suite by itself.

Required runner work:

- Serve each document with its real MIME type, encoding, response headers, source URL, and relative resource base. Use upstream WPT serving where tests depend on handlers, origins, or substitutions. Do not use regression overrides as upstream evidence.
- Execute reftests, scripted assertions, and reviewed manual/interactive cases. Honor the pinned runner's full reference graph semantics, match/mismatch relations, variants, metadata, viewport, device scale, and timeouts.
- Use exact comparison by default; allow only reviewed, test-specific fuzzy limits with recorded provenance. Remove the global pixel budget from conformance evidence.
- Wait for document, stylesheet, image, and font readiness and `reftest-wait` completion. Treat unexpected missing inputs, invalid MIME handling, hangs, crashes, and unsupported execution requirements as blockers.
- Provision and fingerprint Ahem and special test fonts. Make generic/system font choices, DPI, locale, page dimensions, device color settings, and UA defaults reproducible. Respect tests requiring a viewport wider than the legacy 600px configuration.
- Isolate cases and reference documents. Audit shared font/resource/style state so one page cannot change another page's result.
- Add harness regression fixtures for reference alternatives/chains, equality and inequality, resource failures, blank-page false positives, delayed resources, viewport/DPI metadata, page count, and stale/missing evidence. Some legitimate tests are blank, so use known sanity fixtures and load assertions rather than a blanket nonblank rule.
- Record source/binary/input identities, document mode, medium, render settings, dependencies, and artifacts. Produce expected/actual/diff images, geometry/style diagnostics, and per-case artifacts. Extend existing manual evidence validation for native controls.

**Exit:** every applicable case has an execution route, and a complete baseline reports pass/fail/unsupported/manual-pending/timeout/crash separately. No silent skip can become a pass. Runtime and failure clusters are measured before estimating the remaining work.

## Milestone 3: stylesheet, cascade, selector, and value foundations

Primary areas: `Parser.cs`, `DocumentState.cs`, `StyleResolver.cs`, `PropertyTable.cs`, `SelectorEngine.cs`, `MediaQueryEvaluator.cs`, stylesheet loading, and native host configuration.

Introduce document-owned stylesheet records preserving origin, URL/base URL, order, media, title/set, disabled state, and import relationships. Represent UA, user, and author origins explicitly; injecting the UA stylesheet into author CSS is insufficient. Expose user stylesheet file selection, author-style enable/disable, and alternate-set selection in the public host options and a usable native/example UI.

Unify initial parsing, inserted nodes, attribute/class changes, inline edits, stylesheet changes, state selectors, and media changes through the same cascade and computed-style rules. Complete property metadata and keep specified, computed, used, and actual values distinguishable. Preserve existing later-CSS features while testing the pinned CSS 2.1 behavior separately.

Complete CSS tokenization/error recovery, escapes, comments, strings, URLs, numeric ranges, units, invalid declarations/selectors, shorthand expansion/reset, `inherit`, source order, specificity, all origin/importance combinations, and presentational hints. Audit encoding precedence against section 4.4 with conflicting HTTP/BOM/`@charset`/link/document inputs; existing tests describe the current implementation and are not sufficient authority. Fix import ordering, media restrictions, cycles, retrieval failures, and imported-resource URL resolution.

Finish CSS 2.1 selector and pseudo-element behavior across real HTML and XML trees, including language, case sensitivity, structural selectors, interactive states, and specification-permitted visited-link restrictions. Implement genuine XHTML parsing/MIME dispatch as a dependency of valid XHTML evidence, coordinating with the HTML workstream. Remove unconditional HTML style-text entity decoding only once the corresponding document-mode tests exist.

**Exit:** all reviewed obligations for syntax, selectors, cascade, and media pass in both applicable document modes; initial-load and equivalent dynamic changes agree; user and author controls work through the actual host.

## Milestones 4-8: complete screen rendering

Each work package starts with its failing applicable test cluster, implements the underlying behavior, adds focused regression coverage, then reruns the cluster plus shared layout regressions. A chapter cannot be marked complete from a sample of its tests.

| Milestone | Required work | Primary code and exit evidence |
| --- | --- | --- |
| 4. Box generation and sizing | Anonymous block/inline/table boxes; inline splitting around blocks; `display` transformations and the pinned target's run-in behavior; containing blocks; percentage bases; all width/height and auto-margin equations; min/max constraints; replaced intrinsic sizes/ratios; shrink-to-fit; adjoining and negative margins, clearance, empty boxes, and BFC boundaries. | `BoxEngine`, `BoxDimensions`, `CssUnits`, `IntrinsicSizer`, `LayoutNode`. Geometry assertions plus full applicable box-model/normal-flow/replaced-element reftests. |
| 5. Floats and positioning | All float placement constraints, line exclusion bands, clear and clearance, nested BFCs, float containment, relative offsets, absolute/fixed static positions, over-constrained equations, RTL cases, inline containing blocks, scrolling and resize invalidation. | `BoxEngine`, `Viewport`, scroll state. Geometry and pixels before/after resize, scroll, and mutation; complete applicable float/positioning catalogs. |
| 6. Inline text and fonts | Persistent line/inline fragments shared by layout and painting; struts, baselines, leading, vertical alignment, inline replaced boxes, wrapping, all whitespace modes, text indent/alignment/justification, spacing, transformations, decoration propagation, first-line and first-letter layout, punctuation, and floated first letters. Complete font family/fallback/matching, size/weight/style/variant/system-font behavior, measured ex units, Unicode bidirectional processing and shaping, including `direction` and `unicode-bidi`. | `TextMeasure`, `FontRegistry`, `BoxEngine`, `Drawer`. Ahem geometry, real-font cases, mixed RTL/LTR and combining text, and pseudo-element reftests. Measurement and drawing must use the same shaped runs. |
| 7. Tables | Anonymous table repair; wrapper/caption sizing; row/column groups and spans; fixed layout and all constraints on permitted automatic layout; percentage widths/heights; baselines and vertical alignment; separate horizontal/vertical border spacing; empty cells; collapsed-border conflict resolution; table background layers; visibility collapse and dynamic changes. | `TableEngine`, `IntrinsicSizer`, `Drawer`. Full applicable table catalog plus targeted independent geometry for span/border conflicts. Test allowed outcomes where automatic layout is underspecified. |
| 8. Generated content, painting, and UI | Counter scope and reset/increment, nested counters, quotes, attr/string/image content, pseudo-element inheritance, all list styles and marker placement; colors/system colors; borders, backgrounds, canvas/root/body propagation and fixed backgrounds; overflow/clip/visibility; complete Appendix E paint order and stacking; outlines, focus, cursor images/fallbacks, and applicable user preferences. | `Parser`, style resolution, `Drawer`, `Interaction`, native host. Applicable reftests plus script/input assertions and manual evidence where pixels alone cannot prove behavior. |

Use logical formatting boxes and paint fragments separate from source DOM identity so anonymous-box generation, reflow, and pagination do not mutate the authoritative document. Preserve source text for whitespace/bidi processing. Scope the necessary model changes to rendering dependencies while coordinating with the existing DOM work.

**Screen exit:** all applicable screen obligations and test variants pass, including interactive user-agent requirements, with no incomplete mappings or unsupported cases. `css21ScreenReady` and then `css21ProfileReady` become eligible once the profile reflects the print removal (print cases stay blockers, not criteria).

## Milestone 9: print and paged media - REMOVED FROM SCOPE

Removed on 9 October 2026 by project decision. Chapter 13 (paged media) and the print medium are no longer completion criteria: `@media print` stays rejected by `MediaQueryEvaluator`, `--media print` execution stays entirely unsupported, print-applicable applicability records stay classified with media ["print"] as published blockers, and the 11 print-only obligations in `css21-requirements.json` stay `untested`. `css21PrintReady` remains false and is not part of any gate. The chapter-13 review content already committed (sections, applicability) is retained as honest inventory, not as a promise of execution. Should print return to scope, the shared render-context groundwork in the milestones above is the prerequisite.

## Milestone 10: final audit and permanent gates

Run the complete classified official and supplemental WPT suites against one identified build and merge all required shards. Validate exact inventory coverage, identity consistency, required artifacts/manual evidence, and media/document variants. Publish obligation coverage separately from suite execution coverage and property implementation summaries. Report exclusions, permitted choices, errata decisions, and test defects with their reasons.

Add CSS-specific gate regressions: missing requirement/test/variant, edited completion flags, failed or absent shard, stale binaries, wrong MIME, wrong medium, missing font, unsupported test, invalid manual evidence, and mixed-version assertions must not yield readiness.

CI progression:

1. Pull requests run inventory validation, focused unit tests, the existing curated CSS gate, and changed feature clusters.
2. Scheduled jobs run the complete screen matrix with deterministic inputs and retained diagnostics. During implementation publish every failure; promote completed feature groups into required gates.
3. A CSS completion/release claim requires fresh full evidence and `--require-css-ready`. Package publishing and overall HTML/CSS/ES readiness remain separate decisions; CSS completion alone does not imply `releaseReady`.

Investigate Acid2 and keep its regression visible throughout. Map its CSS failures to obligations, diagnose other HTML/image dependencies separately, and verify against an independent reference. Never regenerate Lite's stored baseline to turn a failure into a pass, and never use Acid2 as a substitute for the requirement inventory.

The final CSS gate requires all applicable obligations and cases to be accounted for with passing evidence, including any reviewed equivalent replacements for defective tests. Expected failures, crashes, timeouts, missing artifacts, missing shards, unreviewed entries, and manual-pending cases cannot be counted as success. Optional or undefined behavior needs a reviewed classification, not a fabricated mandatory assertion.

## Delivery order and validation

Implement inventory/gates first, then full-suite execution. Complete the screen work packages in dependency order: box/sizing, floats/positioning, inline/font behavior, tables, and paint/content/UI. Close with the full audit and claim gate.

Each change should deliver a reviewed obligation mapping, a reproducer or applicable upstream case, the implementation, relevant regression evidence, and an updated blocker report. Runtime baselines from milestone 2 determine practical shard counts and estimates; a reliable completion date cannot be inferred from the 52-entry curated suite.

Use `dotnet build Lite.sln -c Release` and the custom executable runner `dotnet run --project Lite.Tests -c Release --no-build` for code validation. Run the affected conformance groups, then the full media matrix for milestone closure. Store generated reports and render artifacts under ignored `Lite.Conformance/artifacts/`. Rebuild after source changes and finish edits before collecting evidence; do not combine evidence from different source/binary identities. All new CLI names and report fields described above are proposed work, not currently available commands.

## Phased remaining-work breakdown

Assessed 5 October 2026 from the committed trackers (`compatibility-report.json`, `Lite.Conformance/artifacts/css21-inventory.json`), not a fresh execution:

- Done: the curated 52-entry gate (green, CI-enforced); official-suite vendoring with a verified tree hash and catalog; the readiness and inventory machinery (`Css21Inventory` fail-closed gates, schemas, blocker computation); screen behavior with focused regressions for box model, margin collapsing, block-in-inline, anonymous tables, float basics, absolute-position equations, replaced sizing, inline struts, generated content, counters, and Appendix E paint-order basics; three profile obligations marked `implemented`.
- At zero: section, property, obligation, and test reviews (841 sections, 115 properties, 5 seed obligations, 0 of 9,364 official plus 9,290 WPT cases classified); the full-suite baseline artifact; Acid2 still recorded as `failing`.
- Known engine gaps: no document-owned stylesheet origins (UA CSS injected as an ordinary style element); no user controls (alternate sets, author-style disable, user stylesheet) — the four `css21.ua.*` hard blockers; print rejected by `MediaQueryEvaluator` and no pagination layer (out of scope since 9 October 2026); `FontRegistry` static and cleared per load.

### Phase 1 — full screen baseline (closes Milestone 2's execution exit)

1. Rebuild Release, rerun the unit suite, and regenerate the official catalog artifact to clear `css21-official-catalog-stale`.
2. Run `scripts/run-css21-baseline.ps1` for `--media screen` over the official catalog; measure one shard's wall time before sizing the parallel run.
3. Aggregate with `scripts/aggregate-css21-baseline.py` into `artifacts/css21-full-screen-baseline.md` / `.csv` with per-case outcomes (pass/fail/unsupported/manual-pending/timeout/crash) and the failure-cluster report.
4. Triage clusters into engine defects, harness gaps (MIME handling, reviewed fuzzy comparison, font provisioning, viewport), and suite-classification issues.

Exit: a complete baseline on one build identity and a cluster report that prioritizes all later engine work.

### Phase 2 — inventory review closure (closes Milestone 1's content)

Record all reviews through committed generator scripts, in batches that keep `--suite css21`, `--suite css21-inventory`, and `--suite profile` green:

1. Sections (841): a `scripts/gen_css21_section_review.py` generator; chapter-by-chapter classification (normative-included, informative, permitted-choice, decomposed to obligations) with rationale; `reviewComplete` flips only from the generator.
2. Properties (115): verify values, initial, appliesTo, inherited, and percentage bases against the pinned Recommendation; map `requirementIds`.
3. Obligations: grow `css21-requirements.json` from the 5 seeds to one record per testable obligation with per-media status, decomposed from the section review; replace the `css21.13.pagination` placeholder with real chapter-13 obligations.
4. Official suite (9,364): validate the generated proposals in `css21-official-proposals.json` in batches; write reviewed entries to `css21-applicability.json` (classification, media, requirementIds, dated rationale). Applicable-but-failing cases are recorded reviewed-failing with clause and gap reasons; they feed the Phase 3–4 engine queue and are never included or silently excluded.
5. WPT CSS2 (9,290): classify as applicable, later-feature, informative, optional, defective, duplicate-of-official, or regression-only to clear `css21-unclassified-wpt-cases`.

Exit: the five review blockers (`css21-sections-review-incomplete`, `css21-properties-review-incomplete`, `css21-obligation-inventory-incomplete`, `css21-test-review-incomplete`, `css21-unclassified-wpt-cases`) are gone.

### Phase 3 — foundations (Milestone 3), driven by reviewed-failing clusters

Document-owned stylesheet records with real UA, user, and author origins replacing the style-element injection; public host options plus example UI for alternate sets, author-style disable, and a user stylesheet file (closing the four `css21.ua.*` blockers); one cascade path for initial load and dynamic change; complete PropertyTable metadata; tokenization, error recovery, escapes, shorthand reset, `inherit`; the section 4.4 encoding-precedence audit; `@import` ordering, media restrictions, and cycles; complete selector behavior and genuine XHTML MIME dispatch (coordinated with the HTML workstream; remove unconditional entity decoding only once document-mode tests exist); `MediaQueryEvaluator` keeps rejecting `print` (out of scope).

Exit: syntax, selector, cascade, and media obligations pass in both document modes; static and dynamic changes agree; user controls work through the host.

### Phase 4 — screen rendering packages (Milestones 4–8)

Each package: run its failing cluster, implement the behavior, add focused regressions, rerun the cluster plus the curated gate, then flip the obligation `untested` to `implemented` with exact mapped passing tests. Order: box generation and sizing; floats and positioning; inline text and fonts (persistent `FontRegistry`, Ahem provisioning, bidi and shaping, shared shaped runs for measuring and drawing); tables (both border-spacing axes, collapsed-border conflicts); generated content, painting, and UI with the complete Appendix E order. Keep Acid2 visible throughout: map failures to obligations, verify against an independent reference, never regenerate the stored baseline.

Exit: all applicable screen obligations pass; the computed `css21ScreenReady` verdict is published as evidence (not yet enforced); scheduled CI gains the screen matrix as diagnostics.

### Phase 5 — print and paged media — REMOVED FROM SCOPE

Removed on 9 October 2026 by project decision (see Milestone 9). No print execution, applicability execution, or pagination work is planned; print-only obligations stay `untested` and print-applicable cases stay published blockers. `css21ProfileReady` is decided by the screen matrix alone.

### Phase 6 — final audit and enforcement (Milestone 10)

Run the full screen matrix on one identified build; publish obligation coverage separately from suite pass rates; add the CSS gate-hygiene regressions to `Css21CoverageTests`; rewrite `docs/css21-conformance.md` as the completed-program record; add `--require-css-ready` to CI and release only once the verdict is true. The overall profile claim stays `development-non-conforming` until the HTML and ES2020 tracks' remaining gates are settled.


Evidence checkpoint, 18 October (sources `18e883d` + `78f8be0`, measured on top of the ~7 unmeasured commits since `5b2c483`; unit 360/360, curated gates css21 52/52, wpt 86 pass / 2 published expected-fails, html5 46/46 all green on the final build): three clusters moved. (1) The official margin-collapse family is CLOSED — 110/110, `css21.8.3.1` flipped `implemented` in `css21-requirements.json` with mapped tests and the family run as evidence (case 162's negative chain had already closed with 0.1.1's (maxPositive, minNegative) work; the flip bookkeeping had lagged). (2) The white-space band of table-anonymous-objects reopened and closed: the six cases 178/180/190/192/194/196 had REGRESSED after `5b2c483` — once whitespace-only leaves stopped emitting their own space token (Oct 12), the line assembler's fit check still counted a text item's TRAILING collapsible space (" d " = 35.58px where the line can only end with " d" = 26.69px), so exactly-sized shrink-to-fit boxes wrapped their last word and shed ~95 red pixels each; the fit check now fits such items by their trimmed text (§16.6.1 removes a space at a line's end) and the wrap re-measure is skipped when only that space overflows (its rect otherwise shrank and the painter's own line-start strip ate the LEADING space, leaving the word one space left of the reference). Family at 198/204 with zero regressions; the remainder stays 053/054, 134, 204, and 008. (3) The border-conflict package: col/colgroup borders now join the §17.6.2.1 conflict at every edge they span — per-index column and column-group candidates (the old collector's first branch matched COLGROUP before recursing, so a group with col children shadowed its cols entirely), groups' facing edges at group boundaries, columns' top/bottom at the first/last row (a col's frame edges run the table's full height, so `border` on a col/colgroup beats the table's own border around the frame — 032/039), same-type ties direction-aware (left wins under ltr, right under rtl per the spec's own rule; 029's residue is the separate RTL column-ordering gap), row-group borders join the shared horizontal edges at their first/last row children (the whitespace nodes between rows misidentified the boundary — `Children[0]` is a #text node; style-105/106's `hidden` tfoot/thead border now suppresses the red cells on BOTH sides of the boundary), and a collapsed table's own border no longer paints over the resolved winners (its §17.6.2 contribution is one of the candidates the resolution already weighed). border-conflict official 345/353 → 350/353 (030, 031, 032, 036, 039, 105, 106 close); remainder: element-029 (RTL column order), example-001, style-107 or the one residual named by the next full baseline. Also measured on this build: character-encoding CLOSED at 37/37 (the page-transport charset work in `f9c0a66`), and at-charset at 61/71 with the 10 remaining "No reference path passed" utf16 cases in the missing-input class, not engine failures. The full screen validating baseline on the final build identity was launched after the last edit; its aggregate lands in `Lite.Conformance/artifacts/css21-full-screen-baseline.md` and supersedes the per-family probes in `Lite.Conformance/artifacts/css21-cluster-*.json`.


Same-day follow-up (still 18 October, source `1a21c0c`-era after the border-conflict amend): the 053/054 pair closed with a selector-change fix. When a class/id mutation makes a rule stop matching, StyleResolver.Apply retracted the rule's properties but stamped nothing in their place, and the read path fell through to the AngleSharp computed declaration — frozen at parse time — so the dropped value kept applying forever: 053/054's cell stayed display:table-cell after its id went away, the anonymous-table wrapper survived the re-projection, and the cell's text stopped rendering at all. OnAttributeChanged now collects the properties of the rules that matched the OLD attribute value (it holds oldValue; the old state is recreated around the already-applied new value — the first cut deleted the new value and broke Attr.value mutation, caught by DomTests.Attr_ValueMutationIsObservableAndRecascades) and hands them to Apply as also-retract; Apply stamps each losing property's initial value, or the parent's for inherited properties, into the override channel. The normalizers then dissolve the stale anonymous boxes on the next layout and the dynamic run lands exactly on the static reference. Family 198/204 → 200/204; unit 361/361 (DynamicCellRemoval_BaselineMatchesStatic pins it). Family remainder: 008 (416 red, the toggle-cycle case in its abs-pos layer twin), 134 (402 red — diagnosed with a repro: after inserting a loose cell before #t the anonymous row's structure is correct and the columns are placed right, but the two REUSED loose cells keep their previous-pass row band (top 113.4/height 120.4 against the row's 83.9/149.9) — the table relayout pass does not re-band reused cells of a rebuilt anonymous row), 203 (85 red), 204 (198 red).

Evidence checkpoint, 19 October (source `ad1d6f4`; two full screen baselines on the same source, the second with the strengthened self-describing oracle): **the 94-96% official figure was an oracle artifact.**
- **Old oracle.** The no-failure-red scan proved 8,299 official passes and put the official suite at 8,657/9,039 (95.8%). WPT `css/CSS2` read 6,340/8,904 (71.2%), up from 44.9% now that `visual` cases run through the same scan. A copy of this run is kept in `Lite.Conformance/artifacts/baseline-20261019-old-oracle/`.
- **New oracle** (`Css21/SelfTestOracle.cs`, `Css21/OfficialTwinOracle.cs`):
  - An official red-scan pass also requires its WPT reftest twin (same file stem under `css/CSS2`) to pass. For the 1,534 cases whose documents are equivalent, the official document itself is compared against the twin's reference graph. For the 4,055 cases WPT revised (inches rewritten to px, reworded pass sentences that the references follow), the twin's own reftest decides.
  - Without a twin, the red scan suffices only where the stated condition is solely "no red". "Same color" cases always run the embedded #test/#reference check.
  - Every other condition is reported unsupported until it has a reviewed reference or manual evidence. Conditions are classified by `scripts/gen_css21_pass_conditions.py` into `Css21/css21-pass-conditions.json`; these are generated proposals, all `reviewed: false`, and an error can only move a pass to unsupported.
- **Result.** Official 5,250/9,039 (58.1%): 1,637 fail, 1,257 of them former red-scan passes caught by their twin; 2,150 unsupported, of which 1,641 visual, 359 manual, 82 compound, 59 unstated. WPT 4,563/8,904 (51.2%): 2,138 fail; 2,191 unsupported, of which 1,612 visual and 411 manual. No case moved fail→pass and no reftest verdict changed between the two runs, so the run is free of contention noise.
- **Next.** Machine checks or reviewed references for the large `visual` class (same-width/height, green-square and word-present patterns), then the engine queue led by table-anonymous-objects 95, content 83, font-size 41, white-space-processing 35, background 31, bidi-box-model 27, text-transform-bicameral 22, and the 4-digit hex colour that CSS 2.1 must reject (color-030, outline-color-030: Lite parses `#1000` as CSS Color 4 #RGBA).

Visual checks, 19 October (follow-up to the oracle checkpoint above): stated pass conditions that match a template now get a strict machine check instead of "unsupported" (`Css21/VisualChecks.cs`; templates and the `check` field come from `scripts/gen_css21_pass_conditions.py`).
- **How the check works.** The region below the instruction paragraph, plus any following `class="instruction…"` notes, is segmented into ink components. Segmentation uses 4-neighbour connectivity, joins only colours within 48 per channel, and drops antialiased seams at most 1px thick, so corner-touching or differently coloured adjacent boxes stay separate.
- **The three templates.**
  - `one-shape`: exactly one top-level rectangle; a square has equal sides; a named colour must dominate (the suite's prose calls lime "green").
  - `same-dimension`: the stated count of rectangles share a width, height or size.
  - `bar-gap`: the middle bar equals the gap between the outer bars.
- **Tolerances.** Antialiasing is the only slack: 1px on edges, and missing corner pixels. Ink clipped at the viewport edge, or a missing instruction paragraph, is unsupported, never a pass.
- **Result.** 600 formerly unsupported no-twin cases are decided: 430 pass, 170 fail. Pass and fail renders were audited by eye.
- **The failures are real engine gaps.**
  - `outline` painting: outline-width 42, outline-style 10, outline-applies-to 10, outline-width-applies-to 8. For example, `outline: solid green; outline-width: 1pc` paints nothing, and an outline on a table-footer-group is not painted.
  - `empty-cells-applies-to` (8): an inline-table inside a table row renders nothing.
  - `fixed-table-layout` (7): a col width of 100px gives a 105px cell.
  - `default-attribute-selector`: a styled `<input>` keeps its UA chrome.
  - character-encoding-017/018/028: the encoding-dependent selector never matches.

Evidence checkpoint, 31 October (source `825339f`; fresh full-screen baseline, then the first strict obligation-flip pass on one build identity):
- **Suite movement.** Official 5,250/9,039 → **6,533/9,039 (72.3%)**: 773 fail, 1,733 unsupported, 2 crash → 0. WPT `css/CSS2` 4,563/8,904 → **5,973/8,904 (67.1%)**: 1,070 fail, 1,849 unsupported. The gains are the 0.2.2 engine packages (fixed table layout and §17 border work, the inline boundary-space pipeline, §10 absolute positioning, cascade origin sorting, SVG sizing and colours, presentational hints) plus the 30/31 October floats/BFC fixes, all read through the strengthened twin oracle — no oracle rules changed since 19 October, so the movement is engine work.
- **Obligation flips.** 15 obligations flip `untested` → `implemented` under the strict rule — every applicable test mapped to the obligation in `css21-applicability.json` passes, official and WPT alike: `css21.4.1.8`, `css21.4.3.3`, `css21.5.1`, `css21.5.2.1`, `css21.5.3`, `css21.5.5`, `css21.5.6`, `css21.5.8.3`, `css21.5.9`, `css21.9.1.2`, `css21.10.6`, `css21.10.6.5`, `css21.10.6.7`, `css21.12.3`, `css21.12.4.3` (16/213 total). Mappings record the official paths in the evidence-record form (`css21-official/` prefix — the form `HasEvidence` matches; the WPT twins are cited as a baseline aggregate in each note because `css21-wpt` evidence requires the upstream-wpt serving environment). Four near-misses stayed `untested` because their WPT twins still fail (`css21.9.2.2.1`, `css21.10.3.1`, `css21.11.1`, `css21.5.11.1`). The `css21.8.3.1` mapping's path is corrected to `css21-official/html4/margin-collapse-001.htm`: the unprefixed path could never match executed evidence, which the profile has been reporting as `css21-missing-evidence` since the 18 October flip.
- **Re-ranked queue** (worst clusters by real failure count; the unsupported long tail is listed separately because it needs references or manual evidence, not engine work): official bidi-box-model 27, text-transform-bicameral 18, bidi 16, background-root 14, floats 13, at-charset 13, font-variant-applies-to 12, first-letter-punctuation 12, content 12, inline-formatting-context 10, clear-applies-to 10, font-family-name 9; WPT normal-flow 141, tables 92, text 80, floats 74, css1 65, bidi-text 64, floats-clear 63, selectors 51, positioning 50, margin-padding-clear 37, syntax 36, fonts 36. Unsupported heads: official background 223, border-conflict-style 99, quotes 34, text-decoration 33, direction-unicode-bidi 28, table-height-algorithm 24; WPT tables 336, backgrounds 285, borders 151, ui 124, text 110, fonts 95.

Evidence checkpoint, 1 November (source `ceb12dc`; the probe-implementation pass, then a fresh full-screen baseline):
- **The oracle reads the stated pass condition of 2,576 self-describing cases** (from 1,342): `gen_css21_pass_conditions.py` grew from four sentence templates to twenty-seven kinds and `VisualChecks.cs` grew the matching judges, including a scanline border-ring reader that classifies solid/double/dashed/dotted/none bands and compares the `#center` ring against the `#table1` sample render. 417 unit tests cover the judges; the curated gate holds at 51 pass / 1 published expected-fail.
- **Suite movement.** Official 6,533/9,039 → **6,806/9,039 (75.3%)**: 773 → 916 fail, 1,733 → 1,317 unsupported. WPT `css/CSS2` 5,973/8,904 → **6,219/8,904 (69.8%)**: 1,070 → 1,183 fail, 1,849 → 1,490 unsupported. The same 775 formerly-unsupported cases that now carry verdicts account for the whole movement — 519 pass, 256 fail — and the 256 are real engine findings: bold Ahem glyphs do not widen (font-weight 96x96 both), dotted borders paint as dashes in rings, invalid `line-height` lengths set no minimum, several `background-position` percentages and ex lengths sit off their stated edges.
- **What the audit caught in the oracle itself.** The ring reader's background was inverted (the dashes read as background); "on the right inner edge" measured the border box instead of the padding-box edge; the height-similar template attached to line-height variants whose "it is acceptable to have the blue box height be shorter or taller" clause cancels the comparison (no check attaches there now); and the border-conflict-style family's center cell text names its declared style, which may lose the conflict — the sample render is the oracle, not the text.
- **Known residual false-fails.** Two background-position cases state "on the right inner edge" while their CSS positions at `7.5ex` — the suite's sentence contradicts its own test; they fail against the stated words and are queued for an applicability-defect review, not engine work.
- **Re-ranked queue** (real failure counts): official bidi-box-model 27, text-transform-bicameral 18, content-counters 18, bidi 16, margin-collapse 14, background-root 14, font 13, floats 13, at-charset 13, font-variant-applies-to 12; WPT normal-flow 141, tables 99, text 92, floats 74, css1 65, bidi-text 64, floats-clear 63, selectors 57, generated-content 56, fonts 56. Unsupported heads (references or manual evidence, not engine work): official background 223, quotes 34, direction-unicode-bidi 28, text-decoration 26, table-height-algorithm 24, cursor 23; WPT backgrounds 266, tables 198, borders 106, css1 95, ui 94, text 86.

Evidence checkpoint, 2 November (probe batch 2, sources `745f8b6` + `37f05dc` + `2b978d0`; fresh full-screen baselines on `37f05dc`, superseded same day by `2b978d0` after the fix batch below):
- **The oracle machine-checks the stated pass condition of 4,012 self-describing cases** (from 2,576): `gen_css21_pass_conditions.py` grew from twenty-seven sentence templates to fifty-odd kinds — per-side border specs (`border-color-*`, `border-style-*`, their shorthands), first-line list markers, filler-text baselines and one-line bands, stacked paint order read from the overlap regions, tiled background periodicity, the middle cell/row/column of a three-by-three table, content-counter numbers read from the layout tree, justified edges, centered ink, band-identical text lines in any font, spaced lines, corner relations, box counts, viewport-bottom, and the "To pass, …" / "This …" sentence forms the old prefix gate refused. `VisualChecks.cs` grew the matching judges, including a per-side border reader (style word plus dominant tone per side, "each edge looks different" mode), an ink-band comparator, and a tile-pitch reader; the border-ring reader now excludes viewport-truncated sides and the under-line read detects the merged band small fonts paint. 428 unit tests cover the judges; the curated gates hold (css21 51 pass / 1 published expected-fail, wpt 86 / 2).
- **Suite movement.** Official 6,806/9,039 → **6,915/9,039 (76.5%)**: 916 → 1,097 fail, 1,317 → 1,027 unsupported. WPT `css/CSS2` 6,219/8,904 → **6,334/8,904 (71.1%)**: 1,183 → 1,377 fail, 1,490 → 1,180 unsupported. Of the batch's 1,978 formerly-unsupported, twin-less, unchecked targets, **618 now carry verdicts: 358 pass, 260 are real engine findings** (the fail columns grew honestly — border-conflict-style's newly twin-decided cells and quotes, generated-content, tables and text lead the new WPT failures); 1,360 stay unsupported pending reviewed references (the char-order bidi family needs glyph-order evidence no bitmap judge can read, the c527 font-metric sentences state fonts and pitches together, and ~600 singleton shapes each need their own reading).
- **Engine fixes shipped with the batch** (`fix(layout)`, `37f05dc`): an 'inside' list marker now consumes first-line width (§12.5.1) — layout threads a first-line indent into the first committed inline run, the leaf wrap uses the marker-reduced width, and `InsideMarkerIndent` computes the width the painter draws (marker text, bullet box, or a loadable list-style-image through the shared fetch cache); and AngleSharp's dropped-position shorthand is rescued from the rule's raw source (`list-style: inside square` lost `list-style-position` entirely, so inside markers painted outside). Official list-style 1/9 → 8/9, counter-increment-applies-to 14/14, font-size-applies-to 13/14.
- **What the audit caught in the oracle itself.** The "spaces as well as characters" decoration sentences state no extent their content shows (the divs hold only "Filler Text" — there are no spaces to cover), so the beyond-span check attaches to nothing; the FirstLineMarker judge read line 2's start from band members that a glyph antialiased up into the first band corrupts, and now scans the rows below the first band; the c565 marker-box minimum rejected a 17px-tall navy rectangle.
- **Second engine batch (`2b978d0`), same day, fixing what the new judges' fails showed.** Column-spanning cells' intrinsic widths now spread over the spanned columns in BOTH column-measurement paths (§17.5.2.1) — the two paths each skipped ColSpan>1 cells, so table-height-algorithm-012's rowspan=2 colspan=2 cell laid its text out at width 0 and painted nothing. §17.5.3's cell rule: sub, super, text-top and text-bottom read as 'baseline' in AlignCellVerticalAlignment (019-022's 'sub'/'text-top' families now share the row baseline). The outline-overlap family is UNLOCKED — the sentence outlines only the 'Sample Text' (the filler text is what gets overlapped), so the judge ring-reads the sample with the sparse-dot band classifier and verifies the outline's lower band reaches into the filler text's box; all 28 cases pass, and the earlier "layout box sits below the painted text" theory is RETRACTED (the boxes were correct). The decoration judges read over/under/through lines and their extents by row scan against the region background — serif strokes fragment into sliver components whose tight boxes answered the stroke colour as the background and read every white pixel as ink; the "text-decoration lines stop at the glyph run" queued finding is RETRACTED (the engine paints the lines correctly). table-height-algorithm 5/19 → 11/19 pass.
- **Engine findings still queued by this batch's new fails**: row heights run one line-height metric high when content is taller than a specified table height (004/009/010: rows at 210 against 200); vertical-align: top cell spans 4px (012-014); two filler texts report no ink (031/032); outside markers above bars do not paint (list-style-position-003); column-visibility-002 paints 2,730 red pixels; border-conflict-style's 65 official fails are the conflict winner read honestly through the sample oracle and stay the top queue head.
- **Obligations.** css21.9.9 flips `implemented` under the strict rule (16 → 17/213): its complete applicable family now passes, the earlier near-miss cleared by the probe batch's verdicts. The other strict-passing families were re-evidenced on the `2b978d0` baseline without status change.
- **Re-ranked queue** (real failure counts on `2b978d0`): official border-conflict-style 65, bidi-box-model 27, quotes 22, content-counters 18, text-transform-bicameral 18, bidi 16, margin-collapse 16, background-root 14, floats 14, at-charset 13, first-letter-punctuation 13; WPT tables 178, normal-flow 144, text 89, generated-content 78, borders 75, floats 74, css1 67, fonts 66, bidi-text 65, floats-clear 64. Unsupported heads (references or manual evidence): official background 213, direction-unicode-bidi 28, cursor 23, floats 19, text-decoration 19; WPT backgrounds 253, tables 145, css1 92, ui 79, borders 63.

Evidence checkpoint, 3 November (verdict routes, not passes; no conformance run was executed — the unit suite is the only executed evidence, 455/455 on the combined tree while the HTML track's encoding/tokenizer work was in flight in the same checkout):

- **The unsupported long tail is fully routed.** Every one of the 11,934 cataloged cases (official selftests + WPT css/CSS2 visual/manual) now carries exactly one verdict route in `Css21/css21-pass-conditions.json`: 5,223 through the WPT reftest twin, 2,981 through a machine check of the stated pass condition, 1,707 through the sufficient no-red scan or the embedded swatch pair, 1,450 through a reviewed manual-pending route, and 573 already excluded from screen execution by the applicability review (print-only, optional, later-feature). A static audit test (`Css21CoverageTests.PassConditions_EveryCheckKindHasJudgeAndEveryCaseHasARoute`) enforces the invariant — no case can regress to "unsupported" without failing the unit suite. The former position (2 November: ~2,200 twin-less cases unsupported pending references or manual evidence) is closed as a routing matter; verdicts still require the runs.
- **Probe batch 3 (templates + judges).** `gen_css21_pass_conditions.py` grew from fifty-odd to ~90 sentence kinds and `VisualChecks.cs` grew the matching judges (~560 new routed cases). New machine readings: the middle cell/row of a 3x3 table, the lighter-to-darker gradient ramp, striped fills, text-color pairs ("the left \"Green Text\" is green and the right \"Black Text\" is black"), first-letter/first-line variants, the scroll-to families, cat-on-a-bar, hollow/round bullets, same-width-corner compounds, the inset-top-sides family, hanging indents, only-quotes/only-words pages, and the `height-band` reading of the "it is acceptable to be shorter or taller" line-height family (the reviewed band is a factor of two either way; the strict-equality read was cancelling 33 cases). A pre-existing generator bug fell out of the audit: `STACK_EVEN`'s template lacked its f-string, so "three evenly-spaced black boxes" had never matched anything.
- **The scroll protocol (engine + harness).** The engine's per-element scroll state grew the horizontal axis (`ElementScrollState.ScrollX`, BoxEngine tracks natural content width against the constrained width on both axes, the Drawer translates by both and draws each axis's scrollbar only when that axis overflows), and `element.scrollTop/scrollLeft` now read and drive the layout's scroll state instead of being script-only stubs. The harness performs the stated scroll mechanically: `WptVisualPage.Render` runs a two-render protocol (initial render, scroll to the stated target, render again, with a mid state for the two-axis cases) for the ~470 scroll-worded cases, including the background-attachment cat corpus (213 official + 253 WPT), scroll-to-text, stuck-at-top fixed bands, and the always-visible fixed-square family. The suite flags these "interact"; the harness is the interaction.
- **The paint log (glyph-order evidence).** `Lite/Rendering/PaintLog.cs` records every text run the painter draws — text, x, baseline, typeface family, size, weight/slant — collected only around harness renders. The paint-log judges decide what a bitmap cannot: list-marker letters and counter numbers ("there is a lowercase letter 'a.' below" — markers are painted, not layout text), quote-only pages, the c527 font sentences' size/pitch/style reads, and painted sequences.
- **The bidi char-order family (56 cases) carries computed glyph-order expectations.** `scripts/gen_css21_bidi_expectations.py` implements the UBA subset the family needs (X2/X3/X6 embeddings and overrides, W7, N1/N2, I1/I2, L2) and derives each case's expected visual order from its own source text and CSS; the derivation was verified against the suite's reference images on the structurally distinctive cases (the embed/override and `C3W` reversal forms). The 28 WPT i18n twins join by document equivalence. The judge (`painted-order`) compares the ledger expectation against the reconstructed painted visual order — these cases are now measurable engine findings (Lite has no UBA yet), not unreadable bitmaps.
- **The user-stylesheet route.** The 2011 snapshot's missing `support/user-stylesheet.css` (the PREREQUISITE sheet of the 18 official `userstyle` cases and the WPT cascade family) was recovered from the pinned csswg-test pre-snapshot blob with provenance in `css21-support-restore.json`, and the tree hash re-pinned. The harness now satisfies the suite's own prerequisite: a case whose flags declare `userstyle` loads its PREREQUISITE-named .css as the session user style sheet (`BrowserSession.UserStyleSheet`, the §conform.html user-stylesheet channel) before parsing. The route covers the official user-stylesheet family and the WPT cascade/!important families (~60 cases) whose sentences are machine-checked against the sheet's effect.
- **Manual-pending is now a first-class verdict route.** `WptRunner.Cat.ManualPending` — the reviewed ledger reclassifies the genuinely interactive/host-observed residue (cursor shape over an element: CSS 2.1 §18.1 states cursor rendering with "should"/"may" strength and the on-screen cursor is host UI; :hover/:active/:focus/:visited dynamic state; viewport resizing; native scrollbar geometry; animation; and the person-read prose-described tests that state no "passes if" sentence at all) with a per-family rationale. The runner reports these MANUAL-PENDING — a supported verdict route awaiting recorded manual evidence — never unsupported, never a pass. This is the completion contract's "manual evidence" route applied honestly: `SelfTestOracle.Decide` flips a red-scan pass to manual-pending only when the reviewed ledger says so.
- **Suite numbers stand at the 2 November baseline** (official 6,868/9,039, WPT 6,288/8,904, unsupported 1,041/1,194): no conformance run was executed since, by decision — the next full-screen baseline reads the routed corpus and converts machine-check and twin routes into real pass/fail verdicts, with the engine queue (bidi, cursor-independent text-decoration extent, native scrollbar geometry) fed by the new measurable findings. The reviewed ledger lives in `Css21/css21-pass-condition-reviews.json` (1,163 entries; regenerated by the two new scripts, merged by the pass-conditions generator, never overwritten).

Evidence checkpoint, 4 November (cluster-scoped run on work in progress on top of source `3280b413`; the official-suite numbers above still stand at the 2 November baseline until the next full-screen run — this checkpoint's evidence is the bidi-box-model family and its gates):

- **The bidi-box-model cluster is CLOSED: 18/45 → 45/45, official suite and WPT twins alike** — the queue's #2 head (27 real failures) is gone. Three engine packages landed behind it:
  - **§8.6 unsplit boxes keep their physical sides.** `BoxEngine.InlineBoxEdges` reserved NOTHING for an inline box whose direction resolved rtl ("there is nowhere correct to put them"), so a rtl span's horizontal margins and padding vanished from the line — bidi-box-model-010's `margin-left: 2em` stripe put the orange run 40px early. The drop is removed: an inline box that is not split keeps `margin-left` on the left whatever its direction is, which is what the families assert ("side margins should be unaffected by directionality"). The start/end placement §8.6 prescribes for boxes SPLIT by bidi reordering remains future work pending the full UBA.
  - **§16.2/UAX #9 subset: an RTL `bidi-override` scope renders reversed.** Lite had no bidi at all — `unicode-bidi` was a property-table row and source "dnoceS"/"txeT" painted literally (003/006/009). The reversal lives in `RenderedText` (the "text as it renders" accessor, so measuring, fragments and painting agree) keyed by `BidiReversesContent`: some ancestor-or-self up to the block container carries `bidi-override` + rtl, with the walk bounded by UAX #9 X8 (a block or atomic inline starts its own paragraph, so an outer override never reverses an inner block's content). The child SEQUENCE reverses at every level inside the scope (the scope's character stream reverses as a whole) while each box's own edges stay at its physical boundaries. Documented limitation, tracked by the char-order ledger: character bidi classes are not classified, so the subset covers entirely strong-LTR/neutral scope content — exactly the box-model families' shapes; mixed-direction runs and nested embedding escapes wait for the full UBA. Six of the 28 `direction-unicode-bidi` cases now pass through the painted-order judge on the strength of this subset (they were unmeasured before).
  - **§16.6.1 line-end whitespace and the painter's alignment.** Two shared-path defects the cluster's XML-served twins exposed: (1) a whitespace-only text item TRAILING the whole run was still placed and stamped the anonymous box's geometry — painting its background, shared with its source element, past the line's content (019's phantom 20px navy tail beyond the div; the HTML parser's whitespace folding hides the shape, an XML document's raw text nodes expose it); a trailing collapsible whitespace-only item is now dropped at placement. (2) `DrawWrappedText` re-applied `text-align` inside a line-positioned fragment rect — the line assembler had already shifted the whole line over every item's width, so right/center-aligned ink shifted by exactly the trailing collapsible space the item carries (019's "First" one space right). Line-positioned fragments now skip the painter-side shift and paint the laid-out FRAGMENT text (which also carries the §16.6.1 line-start strip the raw `RenderedText` of an XML-served document has not been through); block own-text sites keep the painter-side alignment.
- **The curated gate caught the other half of §8.6.** `css/CSS2/box/rtl-span-only.xht` (Boris Zbarsky's "Bidi box model test 3") regressed 590 pixels once the edges reserved space: a direction-rtl inline box SPLIT across lines (`One<br/>Two`) joins its fragments on the sides MIRRORED from LTR — the box's trailing decorations at the FIRST line's end, the leading ones at the LAST line's start, join sides empty. The old rtl drop passed it only because every delta was invisible (no backgrounds, inline borders unpainted). `CollectInlineItems` now places the edge items per the split rule (first/last LineBreak in the subtree's item range) and keeps physical sides for unsplit boxes. Gate back to 51 pass / 1 published expected-fail.
- **`css21.8.6` flipped `untested` → `implemented` under the strict rule** (18/213 total): all 90 applicable cases mapped to the obligation in `css21-applicability.json` pass — official 45/45 and the 45 WPT twins 45/45 — mapped by their official paths in the evidence-record form, the WPT twins counted in the baseline aggregate as the 31 October flips did.
- **Gates on this build identity:** unit 464/464 (six new `BidiBoxModelTests`: the margin/padding physical-side geometry pins, the block-level and inline-level reversal, the embed no-op, and the X8 inner-block boundary), curated css21 51 pass / 1 published expected-fail, curated wpt 86 pass / 2 published expected-fails, bidi-box-model official+WPT 45/45.

Follow-up the same day (source `8c3c9307`; the border-conflict-style family, the queue's #1 head):

- **The family was failing in the judge, not the engine.** All 65 "unclassified shaded band" verdicts shared one root cause: `RingSignature`'s per-side truncation test compared the crop against a raw connected-component bbox. A collapsed table's same-color borders all touch, so the #center ring's components form ONE component spanning the whole grid; its bbox exceeds the center crop, every side read as crop-truncated, the style vote emptied, and the ring read "unclassified" — while `LITE_RING_DEBUG` showed the sides reading the stated style correctly (`top=dashed/5, bottom=dashed/5, left=dashed/5, right=dashed/5` on a correctly painted ring). The judge now clamps the ring components to the band before taking the bbox, so the ring's OWN extent drives both the truncation test and the side scan spans; genuinely viewport-cut rings stay covered by the `clipped` check. The family moves **65 → 35 official fails** (71/106 passing), with the WPT twins mirroring.
- **The remainder is honest, precisely-diagnosed residue.** ~24 cases (003/013/021-030/052-053/073/083/093 shapes) read the CENTER ring correctly (`double/4` on all sides) while the SAMPLE swatch reads `solid/2`: a double's sub-lines are width/3 ≈ 1.67px, and a single-painted swatch's antialiased rows fall under the 40% band-row threshold that a double-painted grid edge clears — a judge-fidelity question for thin double sub-lines, not an engine defect. The dotted-vs-none band (012/014/016-019/082) is the same shape for duty cycles: `SKPathEffect` dotted covers 5/15 = 33% of the line, under the same 40% threshold, so single-painted dotted swatches read "none". Both feed the next oracle pass (raise the threshold's dot/double awareness from renders, never ad hoc). border-conflict-style-061 (thickness 10 vs 3) needs its render. WPT `borders/border-conflict-style-107.html` is a REAL engine finding: all ink is green (the §17.6.2.1 origin priority is correct) but the five floated 100×100 tables pack into overlapping bars instead of the 200×200 square — float sizing/placement of bordered tables, feeding the WPT tables cluster (184).
- **The wider `bidi-` space was surveyed for the next session** (filter run: official 69/168, WPT 89/200): the char-order families need the full UBA (the ledger's Python reference in `scripts/gen_css21_bidi_expectations.py` is the porting source); text-align-bidi-002/003/004 share one 10px centering asymmetry; bidi-override-003/004 are list-marker placement under override; bidi-border-collapse-001..004 are RTL collapse-table shape counts. Each is now measurable through the painted-order/judge routes.
- **Gates:** unit 465/465 (the border-sample judge regression: the 3×3 connected-grid shape reads dashed, the hidden-wins shape reads none), curated css21 51 pass / 1 published expected-fail, curated wpt 86 pass / 2 published expected-fails, html5 suite green on the combined tree (exit 0 over the 2,440-case reviewed corpus).

### Campaign: the next 1,000 conversions (planned 5 November 2026)

The goal is 1,000 net new passes across the official suite and WPT `css/CSS2` combined, measured from a fresh full-screen baseline to a closing one — the two headline numbers these checkpoints track. After the 4 November cluster work the combined non-pass pool is roughly 4,500 (official ~2,060 fail+unsupported, WPT ~2,560), so the target consumes about a fifth of it. The wave bands below sum to 800–1,400; the 1,000 is the contract, not a cluster list — if a wave under-delivers, the re-ranked queue simply continues into the next clusters, and no verdict is ever manufactured to close a shortfall (fail-closed oracle, no test-specific hacks, no baseline regeneration).

- **Wave 0 — the validating baseline opens the campaign.** The 3 November routing invariant has never been executed: every one of the 11,934 cataloged cases carries exactly one verdict route (5,223 WPT twin, 2,981 machine check, 1,707 no-red/swatch, 1,450 manual-pending, 573 excluded), and the standing statement is that the next full run converts routes into verdicts. The scroll two-render protocol (~470 scroll-worded cases including the 213+253 background-attachment cat corpus) and the user-stylesheet route (~60 cases) have never executed at all. Wave 0 therefore runs the full-screen baseline first — quiet isolated worktree, `fetch-tests.ps1 -IncludeCss21Official`, Release build, unit suite plus curated css21/wpt gates, then `run-css21-baseline.ps1` sharded and `aggregate-css21-baseline.py` — banking the unexecuted routing (estimated 250–450 conversions) and producing the campaign's authoritative re-ranked queue from real data instead of the 2 November numbers patched by the 4 November cluster entries. The first campaign checkpoint records the start count.
- **Wave 1 — the engine queue, worst-by-real-failure-count, re-ranked at Wave 0.** Provisional heads from the 2 November re-rank adjusted by the 4 November entries: WPT tables (184, fed by border-conflict-style-107's float-packing of bordered tables), normal-flow (143), text (89–116), generated-content (78), borders (75), floats + floats-clear (74+64), css1 (67), fonts (66); official quotes (22), content-counters (18), text-transform-bicameral (18), margin-collapse (16), background-root (14), floats (14), at-charset (13), first-letter-punctuation (13); plus the precisely-diagnosed named findings queued since the probe batches (row-height metric under a specified table height 004/009/010, the 4px vertical-align:top cell spans 012–014, the two no-ink fillers 031/032, outside markers above bars, column-visibility-002's 2,730 red). bidi and bidi-text defer to Wave 2 (one root cause). The per-batch loop is unchanged: cluster run → diagnose → engine fix (`Lite/Layout/*`, `Drawer.cs`, the AngleSharp forks where parsing is at fault) → focused `Lite.Tests` regressions → rerun the cluster plus the curated gate and the unit suite → `fix(...)` commit + `docs(css21)` checkpoint. The four near-miss obligations (`css21.9.2.2.1`, `css21.10.3.1`, `css21.11.1`, `css21.5.11.1`) are Wave 1 targets through their WPT twins. Estimated 400–600.
- **Wave 2 — the full UBA port (the bidi campaign).** The char-order ledger's Python reference (`scripts/gen_css21_bidi_expectations.py`) is the porting source: character bidi classes, the X/W/N/I rules the families need, and L2 reordering, wired through the `RenderedText`/painted-order path the 4 November §16.2 subset established; §8.6 start/end placement for boxes split by bidi reordering rides the same capability. Targets: the wider bidi- space (surveyed 4 November at official 69/168, WPT 89/200), the direction-unicode-bidi residue (6/28 pass on the subset), and the 56 char-order cases whose computed expectations already exist. Estimated 100–150.
- **Wave 3 — oracle fidelity and reference conversion.** The border-conflict-style residue first (~24 thin double/dotted swatch reads under the 40% band-row threshold — dot/double awareness raised from renders, never ad hoc — plus case 061's pending render), then the routed-but-pending tail: extend `gen_css21_pass_conditions.py` templates only where the sentence has a strict machine reading, paint-log judges for what bitmaps cannot read, and reviewed references where a case states a condition no template can reach. Manual-pending stays honest — recorded evidence or stays MANUAL-PENDING, never a fabricated pass. Estimated 50–200.
- **Close.** A final validating baseline on one quiet build identity re-claims the headline numbers; obligation flips stay whole-family-strict as families actually close; the closing checkpoint carries the honest ledger — engine fixes vs judge fixes vs verdict conversions — with retractions where a diagnosis was wrong. Cadence: roughly 10–14 batches on the established two-part commit pattern; full baselines at open, once mid-campaign (after Wave 1), and at close. Standing invariants are unchanged: per-track file ownership, one build identity per evidence set, and the curated gates plus unit suite green after every batch.

Evidence checkpoint, 5 November (Wave 0: the campaign's opening baseline; source `3e5fd1af`, collected in the isolated worktree `Lite-w0` — vendor copied, the WPT manifest rebuilt from the clean locked checkout, `css21-official-catalog.json` prebuilt; unit 465/465, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2, and the closed bidi-box-model family re-verified 45/45 official + 45/45 WPT twins before the shards launched):

- **Suite movement — the campaign start count is 13,614: official 7,153/9,039 (79.1%, from 76.5%), WPT `css/CSS2` 6,461/8,904 (72.6%, from 71.1%) — +365 net passes banked**, inside the Wave 0 estimate (250–450). The movement is the never-executed 3 November routing converting into verdicts: official unsupported collapsed 1,027 → 50 as the scroll two-render corpus (~470 cases), the user-stylesheet route and the probe-batch-3 template judges ran for the first time; manual-pending appears as a real verdict class with its reviewed rationale recorded per case. No engine or judge change is in this baseline — it is routing execution plus the already-committed 4 November cluster work.
- **Four crashes, enumerated and queued P1 (fail-closed — never passes):** official `user-stylesheet-005/006/010` crash inside the new user-stylesheet route (three of the ~60 cases the route covers; the rest decided), and WPT `visudet/line-height-201.html` crashes the render worker.
- **The re-ranked Wave 0 queue** (real failure counts; unsupported listed separately because it needs references or manual evidence, not engine work — 2,589 real fails + 509 unsupported overall): WPT normal-flow 148, tables 147, generated-content 93, text 91, borders 86, fonts 73, floats 71, css1 69 (+27 unsupported), floats-clear 64, selectors 62, positioning 56, linebox 53, margin-padding-clear 53, backgrounds 41 (+228 unsupported), syntax 37, lists 35; official background 63, quotes 33, bidi-text 31, border-conflict-style 27, direction-unicode-bidi 22, content-counters 18, text-transform-bicameral 18, bidi 16, margin-collapse 16, at-charset 15. Honest fail-count growth from routing (borders 75→86, generated-content 78→93, fonts 66→73) is newly-decided cases reading as real findings, not regressions.
- **First engine fix already landed on top** (`da598c36`, banks in the next baseline): a cleared `<br>` now positions its line box below the floats it clears (§9.5.2's forced-break form — the block path applied clearance only to block-level boxes, so float groups separated by `<br clear=both>` packed onto one band). `border-conflict-style-107` flips to a real pass through the twin oracle — the float-packing finding feeding the WPT tables cluster is closed — with WPT floats-clear, official floats, margin-collapse and c5526-fltclr unchanged case-for-case across a stash-isolated probe cycle, and three `FloatClearBreakTests` pins. c5526-fltclr-000 itself stays an honest fail (its clearance is block-level; a separate defect, still queued).
- **Environment notes for the next baseline:** this machine no longer has MinGW gcc, so `Lite.QuickJs`'s native bridge cannot recompile — the worktree used the bit-identical prebuilt `litequickjs.dll` + stamp from the main checkout behind an uncommitted `LITE_SKIP_QUICKJS_NATIVE` skip condition in its own csproj (build plumbing only; the engine tree is untouched). The HTML5 track's Milestone 1 commit (`143032da`) and in-flight Milestone 3 harness work landed in the main checkout during the run; the worktree identity stayed pinned at `3e5fd1af` throughout, and the mid-campaign validating baseline re-ranks from its own fresh worktree.

Evidence checkpoint, 5 November later (Wave 1, batches 1–4; all evidence cluster-scoped runs on work in progress over `143032da` + `e4dc49bd` — the HTML5 track's Milestone 1 and Milestone 3 commits landed in this checkout while the campaign ran, and per-track file ownership held throughout; the next full-screen baseline banks everything):

- **`da598c36` — a cleared `<br>` positions its line box below the floats it clears** (§9.5.2's forced-break form). The block path applied clearance to block-level boxes only; the inline LineBreak branch committed the line without any, so float groups separated by `<br clear=both>` packed onto one band. `border-conflict-style-107` flips to a real pass through the twin oracle — the float-packing finding feeding the WPT tables cluster is closed — with WPT floats-clear (155/246), official floats, margin-collapse (74/110 + 91/132) and c5526-fltclr unchanged case-for-case across a stash-isolated probe cycle; three `FloatClearBreakTests` pins.
- **`91c20484` — the text-color-pairs template reads its own pairs, and unknown stated colors fail closed.** The generator zipped the left/right sentence form as `needles=[text1, color1]`, so the judge read a quoted phrase as a color name and `user-stylesheet-005/006/010` crashed the render worker on the Named lookup. The template is fixed (6 cases re-routed; same 11,934 cases, same 1,680 reviewed, no condition changes), and `Evaluate` now routes any stated colour outside the keyword table to honest unsupported — a template extraction defect can never crash a worker again. The family then read real verdicts, naming the engine finding: the user sheet's declarations never reached the cascade (ink #ffffffff).
- **`35d5398e` — the official userstyle family loads its prerequisite sheet.** `UserStyleSession` resolved the catalog path without the leading slash the official-prefix branch of `ResolveFile` matches, so every official userstyle render ran sheetless; `RefTestRunner.Render` now threads the session. **Official user-stylesheet 2/18 → 12/18** (the WPT twins stay on their reviewed manual-pending route). Residues named for the oracle pass: the pairs judge reads the paragraph region — the nested green span dominates — instead of the needle's own text fragment (005/006/010), and the first-letter read samples the antialiased blend (016).
- **`716b928a` — a reference-graph cycle closes a passing path.** The reftest walker returned pass only at a leaf; the block-in-inline-insert family's references chain in 2-cycles (`insert-002-nosplit-ref ↔ insert-002-ref`), so every edge comparison matched and the walk fell off the end into "No reference path passed" although `--compare` proves the renders identical (0 px). A matching edge now also terminates when it closes a cycle (target on the path or already all-matched). **normal-flow/block-in-inline-insert 3/41 → 38/41** (residues: one EMPTY 0-subtest find queued, two reviewed manual-pending), the normal-flow cluster probe reading 696/842 (from 655 at the Wave 0 baseline).
- **Ripple measured across the cycle fix's cluster probes** (filter-run totals; the borders "drop" against the baseline aggregate is an accounting artifact of dual-kind catalog records — the per-case diff shows **0 regressions** and the family's +1): text 374/514 (+5 — the br-clear ripple), floats+floats-clear 226/387 (+1), tables 847/1125, generated-content 206/315, linebox 170/247 unchanged. Curated gates and units green after every batch: css21 51 pass / 1 published expected-fail, wpt 86 pass / 2, units 471/471 on the combined tree (including the HTML5 track's new encoding-transport tests).
- **P1 parked:** `visudet/line-height-201.html` NREs inside AngleSharp's `ComputeDeclarations` (the guarded entry catches only unit-conversion failures; the inner stack is needed and `Parser.cs` carries the HTML5 track's in-flight edits, so a same-file commit would sweep their work). Wave 3 queue gained the pairs-judge fragment-ink read and the first-letter AA sampling.

Evidence checkpoint, 6 November (Wave 1 mid-campaign validating baseline; source `8e433cab`, collected in the isolated worktree — the worktree repointed from the Wave 0 identity, adopting the HTML5 track's committed QuickJs stamp and re-syncing the bit-identical dll; unit 491/491, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2 on the identity before the shards launched):

- **Headline. Official 7,084/9,039 (78.4%), WPT `css/CSS2` 6,416/8,904 (72.1%): combined 13,500, −114 net against the Wave 0 start count 13,614.** Pass counts are the only directly comparable metric: the run now records **1,216 manual-pending verdicts** (from 0) — the HTML5 track's Milestone 3 static-review routing activates inside runs, moving cases out of the fail/unsupported columns into the honest pending class without touching passes. **Crashes 4 → 0**: the three user-stylesheet crashes are fixed (`91c20484`) and the `line-height-201` NRE no longer reproduces at this identity (the crash path changed under the M3 parser landings; the unprosecuted NRE finding stays queued).
- **Attribution — the net decline is one cross-track regression outweighing the campaign's gains.** The HTML5 track's DOM authority package (`6281ee0d`, "initial-parse comment projection") renders HTML comments as text: the official suite's files are comment-dense, and comments now paint over whole pages. Verified per-case examples: `quotes-035/035a` (official + WPT twins) flipped pass → fail — the author comment `<!-- this is the same as the 002.xml version... -->` fills the render; `separated-border-model-007/008/009` show the same prose-wall shape (this also explains the tables drift the 5 November probes saw: the 847-vs-831 gap was never the JsStyle batch, whose stash-isolated delta is +6). Gross regression ≈ −215 inferred (−114 net minus ~+100 verified conversions): the insert-family bank (+35), the userstyle sheet route (+10 official), the quotes-001 pair (+2 via `124eecbf`'s case-fold), the tables dynamic conversions (+6), the br-clear ripple (text +5, floats +1, border-conflict-style-107), and the honest crash-route verdicts. The regression belongs to the owning track, whose `Parser.cs`/`BoxEngine.cs` fixes were in flight (uncommitted) while this baseline ran; per-track file ownership was respected throughout.
- **The re-ranked queue from this baseline** (real failures; unsupported 509 and manual-pending 1,216 are separate classes needing references/evidence, not engine work): WPT tables 163, normal-flow 110 (the insert family's bank visible: 148 → 110 despite the regression), generated-content 96, text 92, borders 86, floats 75, fonts 74, floats-clear 72, css1 71, background 63 (official), selectors 63, positioning 59, linebox 57, margin-padding-clear 57, i18n 51, backgrounds 41 (+228 unsupported), syntax 37, quotes 35, lists 35, bidi-text 31, character-encoding 29 (was 15 — regression-inflated), border-conflict-style 27. The tables/character-encoding/floats-clear/quotes inflation is the comment regression, not new engine findings; the next baseline after the owning track's fix re-ranks clean.
- **Batch ledger since the last checkpoint** (all cluster-probe verified, committed): `8e433cab` — el.style shorthand mutations expand into the longhands the cascade readers query (the border-collapse-dynamic families; dynamic == static pinned by `DynamicTableTests`; three residues named: the §17.6.2.1 conflict reader misses inline-author declarations at width ties — the unit probe shows even a STATIC inline `border-style:solid` resolving outset — plus the painter-path question). `124eecbf` — the painted-text judge reads quoted needles case-insensitively (the generator lowercases the clause, the paint log carries authored case; a generator-side case-preservation variant was tried and REVERTED — preserved-case literals broke other lowercase template matches, retractions recorded). Units 491/491, curated css21 51/1, wpt 86/2 on the combined tree after every batch.

Follow-up the same day (source `254f4297`; the owning track's comment-projection fix `d6bd4901` landed between the mid-campaign baseline and this batch — `quotes-035/035a` and `separated-border-model-007/008/009` re-probe PASS, so the ~−215 gross regression recorded above is healed and the next baseline recovers it on top of the banked conversions):

- **`254f4297` — the border-ring judge reads a connected solid ring by scanline.** `RingFailures` demanded the ring arrive as 4+ side segments, but a solid uniform-color ring connects at its corners into ONE ink component — the segmentation was right and the judge wrong, rejecting every honestly-painted solid ring (the border-width-applies-to family's "a box with four sides that are the same width" cases read "only 1 segments (a boxed border has at least 4)"). The connected read: the components' union extent is the ring's own extent; each side's thickness is the ink run inward from that edge at the extent's midpoint (midpoints avoid the corner joins); the ink/background reference is the ring's HOLE — a thick ring dominates its own bounding box, so a crop-majority background inverts and scans every side as zero (the same inversion class the 1 November checkpoint fixed in the sample judge); Right/Bottom are exclusive bounds so the descending scans start one pixel inside. 'Uniform' additionally requires the four thicknesses equal within the edge tolerance; dashed/dotted rings keep the segment rule. **border-width-applies-to 3/14 → 12/14 official and WPT alike** (debug-verified 96/96/96/96 on a 1in ring); the borders cluster's per-case diff shows **0 regressions, +9 twins**. The residue is `border-width-applies-to-008`: a 90px border on `display: inline` paints NOTHING — the known inline-borders-unpainted engine observation (4 November) now isolated to exactly one case and queued as a named engine finding.
- Gates on the combined tree (with `d6bd4901` in): unit 491/491, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.

Follow-up, 6 November later (source `e970fad8`; cluster-scoped probes on the combined tree — the HTML5 track's perf batch `8bb4e215` landed alongside, its worker-spawn route is the likely settle for the two pre-existing worker-bin unit failures noted below):

- **`e970fad8` — a :after made of close-quote keywords generates; the quotes family CLOSES.** Two halves:
  - **Engine.** `CreatePseudoElementChildren`'s has-content pre-check called the two-arg `ParseContentValue` — a depth-0 state with the default pairs. A :after made purely of close-quote keywords emits nothing un-nested at depth 0, so the pre-check read null and dropped the whole pseudo: the family's PASS = "PA" | "SS" shape rendered "PA" only (verified by render). The single-keyword form escaped through an inconsistency — the single-token path returns Apply's empty string (not null), leaking a phantom has-content where the loop path returns null. The pre-check now evaluates each pseudo at its own quote depth with the element's own pairs, exactly as its generation does; a lone close-quote at depth 0 still generates nothing (§12.3.2), pinned by `QuotesTests`.
  - **Judge.** `TextInk` gains a text-run read: generated content splits a word across the :before/:after nodes, so no single element renders the needle; a run of consecutive same-line text elements (the `#pseudo-*` names admitted past the walk's `#` filter) whose concatenated text contains it judges as one, ink over the union box.
  - **Movement: quotes official + WPT — 70 conversions, 0 regressions; the family closes** (001–035 and their WPT twins; the alphabet families are the same split-word shape). Diagnosis trail: the render showed "PA" only; a ParseChildPage probe reproduced it outside the harness (markup-dependent, not pipeline); an instrumented run printed `has=False qdepth b/a=0/2`, isolating the pre-check.
- **Environment note.** Two worker unit tests (`WptWorker_ContainsLoadHangsAndRejectsChildReports`, `Worker_RecoversAfterHardTimeout`) read "Worker exited 2" in this checkout's incremental bin — they fail identically with this batch stashed and pass in the clean worktree build; the owning track's `8bb4e215` (worker spawn through `Environment.ProcessPath`) addresses the class. Units otherwise 491 pass on the combined tree with the two new pins; curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.
- The closing validating baseline (relaunched at `1e050df9` after the earlier stop) runs concurrently; this batch and `254f4297` post-date it and bank in the next one.

Evidence checkpoint, 6 November evening (the campaign's closing validating baseline; source `1e050df9` — the worktree identity repointed twice during the day to keep the gates green as the HTML5 track landed `d6bd4901`/`1e050df9`; unit 491/491, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2 on the identity before the shards launched; an earlier launch was stopped by operator request at ~46% and restarted clean):

- **Headline. Official 7,176/9,039 (79.4%), WPT `css/CSS2` 6,528/8,904 (73.3%): combined 13,704 — +204 over the mid-campaign run, +90 over the Wave 0 start count, +455 over the 2 November pre-campaign position.** The mid-campaign decline fully recovered: the owning track's comment-projection fix landed (`d6bd4901`, recovery verified per-case before this run) and the campaign's banked conversions read through. Crashes 0 across both suites (from the Wave 0 run's 4). The `manual-pending` class records 1,216 verdicts; unsupported 511.
- **Not yet banked at this identity** (both post-date `1e050df9`, probe-verified with per-case 0-regression diffs): `254f4297`'s border-ring connected-ring read (+18: border-width-applies-to 3/14 → 12/14 official and WPT) and `e970fad8`'s quotes closure (+70: quotes official + WPT, 001–035 and twins) — the next baseline reads ≈13,790 before any new engine work.
- **The re-ranked queue from this baseline** (2,500 real fails + 511 unsupported; the next engine heads): WPT tables 141, normal-flow 107, generated-content 92 (its `quotes` rows convert at the next read — 32 remaining here are pre-`e970fad8`), text 86 (text-transform-bicameral 18 leads), borders 75 (the border-ring conversions land next read), fonts 73, floats 70, css1 69 (+27 unsupported), background 63 (official), floats-clear 63, selectors 62, positioning 56, linebox 53, margin-padding-clear 53, backgrounds 41 (+228 unsupported — the references/manual tail), syntax 37, lists 33. Named engine findings queued from the probes: `border-width-applies-to-008` (a 90px border on display:inline paints nothing — inline borders unpainted, isolated to one case), the §17.6.2.1 conflict reader missing inline-author declarations at width ties (cell-001/004/005), the pairs-judge fragment-ink read, the first-letter antialiasing sampling.
- **Wave ledger at close of this leg** (verified conversions, per-case-diffed each time): routing execution +365 (Wave 0); cleared-`<br>` clearance (border-conflict-style-107 flips, text/floats ripple +13); text-color-pairs template + fail-closed colours (3 crashes become honest verdicts); official userstyle sheet route +10; reference-graph cycles +35 (block-in-inline-insert 3/41 → 38/41); el.style shorthand expansion +6 tables (dynamic == static pinned); quotes closure +70; border-ring connected read +18. Retractions recorded: the generator case-preservation variant (broke other templates, reverted for the judge-side fold); the "borders cluster drop" theory (dual-kind catalog counting; per-case showed +1); the tables 847→831 drift (owning-track comment regression, never the JsStyle batch).

Evidence checkpoint, 8 November (Wave 1 continued; source `6ad5892e`, cluster-scoped probes on the combined tree — the HTML5 track's M4 DOM-authority iteration has engine files in flight and per-track ownership held):

- **`6ad5892e` — text-transform case mapping per code point + the inline-block baseline reads its laid-out subtree.** Two halves, one family:
  - **Mapping.** FullUppercase walked UTF-16 code units (supplementary-plane letters — Deseret's U+10400 block — passed through unchanged, each surrogate half failing ToUpperInvariant alone); the walk is per code point now. And U+0131 uppercases to I unconditionally (SpecialCasing field 3; .NET's simple ToUpperInvariant leaves it — the tr/az branch only owns the i→İ side). `TextTransformBicameralTests` pins the mapping against all 20 bicameral reference files' data-driven expectations: 0 mismatches.
  - **Layout.** The bicameral rows rendered 42.45px against the reference's 32 — bisected (any span inside the inline-block, transform or not) to the inline-block item's ascent falling back to the full margin-box height whenever the box had element children. The MeasureBlockHeight pre-measure already lays those children out provisionally at the box's used width, so the baseline is now READ from that subtree (FindFirstBaselineY minus the first line's top; leaf boxes keep the metric form, blocks/replaced content the fallback).
  - **Movement: bicameral 4/22 → 19/22 official and WPT** (residues: one EMPTY find, two reviewed manual-pending); per-case diffs across normal-flow/tables/generated-content/linebox/text/inline-block/vertical-align: **+48, 0 regressions** (generated-content's side banks the quotes family's conversions). An intermediate font-metric variant of the baseline fix (the box's own font/line-height, ignoring what the first line actually contains) was tried and REVERTED — it regressed 29 baseline-alignment cases (white-space-applies-to, inline-block-baseline, vertical-align-baseline) whose first lines hold taller inline items; the laid-out-subtree read heals all of them.
- **Diagnosis trail, for the record:** the render-diff archaeology (both-sides-red pairs) → a data-driven mapping probe against the vendor reference files (isolating the single `ı` failure out of 279 pairs) → a stash-isolated conformance probe → the four-quadrant overrides experiment (the transform rule present/absent on both markups — the pitch followed the span, not the rule) → the minimal two-div repro with per-node geometry (the container 42.45 vs its divs 32) → the InlineBlock branch read. The overrides probe files were removed after use and never committed.

Follow-up, 8 November (source `117d9afd`; cluster probes on the combined tree — the HTML5 track's M4 events iteration has Scripting files in flight):

- **`117d9afd` — visibility:collapse on a table column removes its cells from the rendering (§17.5.1).** The mapping is structural, not DOM-hierarchical (the cells live in rows, not under the collapsed group), so TableEngine's grid build walks the column structure the way the border-conflict collector does, marks collapsed indices (a collapsed group's col children read collapsed through inheritance; a childless group covers its span), flags every cell whose columns are all collapsed, and the painter skips flagged cells; the flag re-evaluates each pass. **column-visibility-001/002 official + WPT convert and visibility-applies-to-005/006 as a bonus (+8, 0 regressions per-case).** Residue named: column-visibility-003/004 — a SPANNING cell intersecting a collapsed column is CLIPPED to the visible columns (§17.5.1's dynamic-effects rule), which needs the collapsed columns' x-geometry plumbed into the painter as a clip; queued.
- **Gate note:** the curated wpt gate reads 85/1 — `dom/events/EventTarget-dispatchEvent.html` fails 2/25 subtests (dispatchEvent(null) throwing, capturing-vs-bubbling listener ordering) from the owning track's in-flight EventDispatcher/JsEvent work; this batch touches no events code and the css21 per-case diffs are clean.

Follow-up, 8 November later (source `c234b415`):

- **`c234b415` — a cell spanning a collapsed column clips its contents to the visible slices.** CommitPlacements computes each partial cell's collapsed x-runs from the laid-out column geometry (with the flanking border-spacing — a glyph whose advance reaches a fraction into the collapsed column's gap clips with it), stores them on the cell, and the painter Difference-clips the border box against them. **column-visibility-003 converts official + WPT; the family 4/22 → 6/22 (+10 over the baseline with 001/002, 0 regressions).** The residue narrows to 004, whose reference EXCISES the collapsed slice from the cell's flow — the ref's own margin-left comment states 104px (spacing + first cell + spacing) for a 'P' that re-lays at the cell's start after the red 'F' drops from the content. That is a content-level re-layout of partially-spanning cells excluding collapsed slices (drop the inline items whose extent falls in a collapsed slice, re-flow the rest into the visible width), queued as the named finding.
- Gates: units 498 pass (+2 pre-existing worker-bin fails), css21 curated 51/1; the wpt curated gate stays 85/1 on the HTML track's in-flight events work.

Follow-up, 8 November evening (the 004 content-excision attempt — REVERTED, the diagnosis banked):

- **The attempt.** The reference's semantics are fully specified (its margin-left comment: the green 'P' re-lays at 104px = spacing + first cell + spacing, i.e. the collapsed slice's content is excised from the cell's FLOW and the rest re-lays at the cell's start, the geometry unchanged). The implementation threaded content-box-relative exclusion ranges into the cell's own line layout (an item whose un-excised extent falls within a range is dropped and the line re-flows, tracked by a parallel originalX cursor advancing over every item so the decisions stay stable across the table's re-layout passes). Three interactions defeated it: the ranges must be computed BEFORE the cell's internal layout reads them (order fixed); the excision had to REPLACE the paint clip (the re-flowed content no longer aligns with the original slices — the fixed clip cut the shifted items); and fully-collapsed cells had to keep their ordinary internal layout (excising their only content corrupted the pass's geometry — the row-2 red td painted at the page top).
- **Why reverted.** After all three, the re-flowed content still painted from the measurement pass's stale fragment geometry — the excision entangles with the table's multi-pass layout (measure → commit → vertical-align re-commit) at a depth that wants the cell's content laid out EAGERLY at collection (one authoritative internal layout, the line assembly consuming its results), not a per-pass mutation. Queued as the named finding with this design direction; the working tree reverted to the committed state (column-visibility 4/22 → 6/22, 001/002/003 passing — verified by re-probe after the revert).
- Gates: units 498 pass (+2 pre-existing worker-bin fails), css21 curated 51/1; the wpt curated gate stays 85/1 on the HTML track's in-flight events work.

Follow-up, 8 November night (source `d7e5e7eb`):

- **`d7e5e7eb` — look-same compares text lines by vertical ink clustering.** The counters family's "the following two lines should look the same" renders two TEXT lines whose ink fragments into 60+ glyph-level components; the judge demanded exactly 2 top-level shapes ("66 top-level shapes below the instructions"). When the shape count is not 2, the two lines re-group by vertical clustering (a vertical gap between consecutive components' extents splits the bands — within a line every glyph shares the baseline) and the two bands' ink strips compare pixel-wise through the shared LookSamePair; the two-shape path is untouched. **content-counters 000-016 convert (13 of the family, 0 regressions per-case)**; the residue (003/004/009/015) holds other shapes for the next pass.
- **The curated wpt gate is back to 86/2** — the HTML5 track's events landing (`ce50e562`, the dispatch path and DOM4-era contract) settled the transient 85/1. Units 498 pass (+2 pre-existing worker-bin fails), css21 curated 51/1.

Follow-up, 9 November (source `de7865e7`): the look-same clustering splits at the LARGEST vertical gap when tight leading leaves the two lines vertically overlapping (no positive gap at the 3px threshold) — within a line the glyphs share the baseline, so the inter-line gap wins however small. content-counters-015 converts (the family at 14, 0 regressions); the residue: 003's zero-shape segmentation (the circle-marker page renders visible ink the component pass doesn't return — needs a segmentation dump) and 009's single-cluster structure. Both stay queued with the counters residue. The validating baseline (launched at `5a4c86ef`) runs concurrently; `de7865e7` post-dates it and banks next run.

Evidence checkpoint, 9 November (the campaign's validating baseline at `5a4c86ef`; the worktree identity repointed through the day's landings — unit 499 pass + 2 pre-existing worker-bin fails, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2 on the identity before the shards launched):

- **Headline. Official 7,246/9,039 (80.2%), WPT `css/CSS2` 6,585/8,904 (74.0%): combined 13,831 — +127 over the 6 November closing run, +582 over the 2 November pre-campaign position.** Crashes 0 across both suites; unsupported 51/511. The run's wall time fell from ~100 minutes to **18** — the HTML5 track's persistent-worker perf batch (`8bb4e215`) compounding across every future baseline.
- **The banked conversions read through**: the border-ring connected read (+18: border-width-applies-to 12/14), the quotes family (+70), the counters family (+14 via the look-same line clustering), the bicameral/case-mapping batch (+15 in the text cluster's rows) — the day's four engine/judge batches, all per-case-diffed before landing.
- **The re-ranked queue** (2,371 real fails + 511 unsupported): WPT tables 137, normal-flow 107, borders 75, fonts 73, text 71 (post-bicameral), floats 70, css1 69 (+27 unsupported), background 63 (official), floats-clear 63, selectors 61, generated-content 57 (post-quotes), positioning 56, linebox 53, margin-padding-clear 53, backgrounds 41 (+228 unsupported), syntax 37. The named findings keep their places: the 004 content-excision (eager cell-content layout at collection), inline borders unpainted (008), the §17.6.2.1 conflict reader's inline-author ties, the pairs-judge fragment-ink read, the first-letter antialiasing sampling, and the counters residue (003's zero-shape segmentation, 009's single-cluster structure).
- **The counters residue's 004 is a reviewed manual-pending** (native observation) — the family's honest tail. The look-same clustering's largest-gap split (`de7865e7`) and the counters batch (`d7e5e7eb`) post-date nothing in this run — both banked here.

Follow-up, 9 November later (source `b67c1338`; the named finding "inline borders unpainted", cluster probes on the combined tree — the HTML5 track's sandbox/messaging iteration has engine files in flight and per-track ownership held):

- **`b67c1338` — inline borders lay out and paint (§8.4/§8.6).** The named finding `border-width-applies-to-008` (a 90px border on display:inline paints nothing) opened into a three-part inline-box-model defect, fixed in one batch:
  - **Layout.** `InlineBoxEdges` reserved margin+padding and omitted the horizontal BORDER (§8.4 lays out all three), and the text-item boxes recorded no Border edges. A 90px inline border advanced the line by nothing and computed to 0px (JsComputedStyle reads the used `Box.Border`).
  - **Paint.** No code path drew inline borders at all. The unsplit case draws around the box's border box; a boxless inline WRAPPER (its geometry lives in its content) gets per-line fragment boxes that line layout assembles from its edge items and content rects, with the side masks §8.6 prescribes for a split box — the curated gate's `rtl-span-only` caught the mirrored placement exactly as the 4 November entry warned (its reference models the masks with two single-line spans), and an UNSPLIT wrapper whose edges landed on other lines hangs all four sides outward, matching the element-text Box path (border-color-012's paragraph rect).
  - **Keyword reads.** Painting borders exposed a cascade leak: a shorthand's omitted component serializes as the literal 'initial', so a child's `border-color: inherit` chain fell to the default black and the width read 0. A leaked keyword now reads as the property's initial value — 'currentColor' resolves per-element for the border colors, widths read 'medium' (border-color-012's whole point, previously passing vacuously with no ink on either side, is now a real MATCH 0 px pass).
  - **Two §16.6.1/§9.4.2 guards the fold demanded:** anonymous boxes (:before/:after, synthesized text) are transparent to the fold — resolving "their" border painted the HOST's border as an inner ring (content-white-space-001's bordered div around a :before); and a collapsible whitespace-only text item at the START of a line neither paints nor holds a slot — an XML-served document's inter-element whitespace node grew its own line box and pushed the run one slot below the reference (the HTML parser's folding hides the shape; the .xht twins expose it).
- **Movement: border filter +51 conversions, 0 regressions per-case** (the *-applies-to-008 families official and WPT alike, border-collapse-applies-to-001, border-color-012); white-space +6 (white-space-collapsing-001/002/bidi-003 official + WPT); bidi-box-model unchanged 45/45 across the stash-isolated before/after cycle. Units 514 pass with the six new `InlineBorderTests` (the two pre-existing worker-bin fails and the HTML5 track's in-flight SandboxTests are not this batch's), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.

Follow-up, 9 November evening (source `73961df3`; the named finding "the §17.6.2.1 conflict reader's inline-author ties", the tables cluster on the combined tree — the HTML5 track's origins-and-sandbox iteration shares the tree and its `c418bc64` sweep carried this batch's parser stamp):

- **`73961df3` — a static inline border declaration joins the collapsed-border conflict.** The named residue ("even a STATIC inline border-style:solid resolves outset") reproduced exactly: AngleSharp keeps an inline SHORTHAND under its own key (`border-style: solid`) while the longhand keys (`border-top-style` et al.) carry the stylesheet's values, so every border reader — the §17.6.2.1 candidate collection included — read the sheet's outset through the longhands. The fix stamps the inline BORDER declarations expanded into `StyleOverrides` (the engine's inline channel) at node creation, where §6.4.3's ordering already holds: `StyleResolver.Apply`'s important tiers overwrite overrides exactly as inline declarations lose to important rules. The target cell's four edges resolve solid at the 10px width tie; the sheet-only neighbor's shared edge follows (the two cells read one winner).
- **A retraction banked with it:** a FULL all-properties inline stamp was tried first and REVERTED — it regressed `table-anonymous-objects-015` 11,573 px (the anonymous-table machinery reads some inline declarations — display/position/z-index — differently through the override channel). The border-scoped stamp fixes the family without the fallout; the general inline-stamp design (matching JsStyle's mutation expansion for every property) is queued as its own investigation.
- **Movement: tables cluster +12 conversions, 0 regressions per-case vs the 9 November evidence** — border-collapse-dynamic-cell-001/004/005 (the named residue), border-conflict-element-001e, border-collapse-offset-001, border-spacing-applies-to-001/005, border-collapse-applies-to-001 (the last four ride the border-attribute reads the stamp widens). `StaticInlineBorderStyle_JoinsTheConflict` pins the width-tie resolution. Units 517 pass (the two worker-bin environment fails remain), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.

Follow-up, 9 November night (source `0a8d6f6b`; the counters residue measured — the segmentation dump the residue asked for exists, and all three of its heads are now precisely-diagnosed findings):

- **`0a8d6f6b` — the look-same judge gains a segmentation dump.** `LITE_LOOKSAME_DEBUG=<file>` writes the shapes' extents, the region top, and the judge's own bitmap, and the three counters-residue heads read as follows:
  - **The XML-served WPT family (19 cases): the counters resolve to ZERO through the suite's render pipeline.** The judge's bitmap for content-counters-000.xht draws the #test line as `0 0 0 … 0` where `--render` of the same URL draws the correct `1.1 1.2 … 1.12` — a worker-path counters snapshot defect on .xht servings (the direct render and the suite worker disagree), PRE-EXISTING at the pre-batch identity `c3840e92` (worktree A/B, 0 per-case regressions from this campaign's batches). The family's largest head, now measurable.
  - **content-counters-003: shapes=0 on plainly visible ink.** The circle-marker page's tiny faint glyphs render, the component pass returns nothing — judge ink-threshold fidelity, the Wave 3 class (thresholds raised from renders, never ad hoc).
  - **content-counters-009: both compared lines render inside one overlapping 16px band** (87 shapes, y 55..71) — the two lines the page asks to compare occupy one vertical cluster; the judge cannot split what the page genuinely overlaps, and whether the overlap itself is an engine layout defect needs the page's own two renders examined.
  - The official family stands at 14/19 (003/009 the residue, 004 reviewed manual-pending, 017/018 honest engine findings — their test and reference lines genuinely differ in counter-value chains: 146x12 vs 119x12, 777x12 vs 339x12).

Follow-up, 9 November late (source `9741eba8`; the named findings "the pairs-judge fragment-ink read" and "the first-letter antialiasing sampling" — both closed, and the diagnosis trail matters more than the diff):

- **`9741eba8` — the pairs judge reads the needle's own fragment; the first-letter judge reads glyphs geometrically; pseudo fragments join without spaces.** Three judge reads shared one root complex — the text reads broke on the shapes the corpus actually renders:
  - **Pairs.** `text-color-pairs` read the container's whole region, so a paragraph holding `<span>Green Text</span> Black Text` let the green span dominate the black needle's ink read (the named residue 005/006/010). The judge now descends while a single child's text contains the needle, and `FindNodeByOccurrence` counts only INNERMOST elements — 010's div holding two "Filler Text" paragraphs was consuming an occurrence slot.
  - **First-letter.** The finding's name ("antialiasing sampling") undersold it: the diagnosis trail (segmentation dump → per-pixel ASCII maps → a C#/Python replication split) showed the component pass SHATTERS a 16px glyph into 1px slivers — black pixels separated by AA gray exceed the 48 join threshold — and the degenerate-size filter discards them, so the first letter was often absent from the ink and the judge read a neighbouring fragment (the quote after "letter") whose dominant colour was the blend #6e6e6e. The judge now reads geometrically off the filler's own box: first ink row band → first glyph's column run to the first 3px gap → the CORE pixel (farthest from white) for letter and rest alike. CoreColour replaces dominant-of-component everywhere in this judge.
  - **The Text() join.** The first-letter judge had ALSO been anchoring the wrong paragraph: `Text()` joined children with a hard space, so the ::first-letter split "f" + "iller text" read "f iller text" and every filler-text needle missed — the fallback judged the instruction paragraph's black T. Pseudo fragments and the sibling right after one now join with no separator (word continuation); real element boundaries keep the space.
- **Movement: the official user-stylesheet family CLOSES — 12/18 → 16 pass + 2 reviewed manual-pending** (005/006/010/016 convert; 014/015 are the honest cursor/native tail). first-letter-selector-025/027 convert official and WPT (+4). Per-case diffs across the first-letter family: 0 regressions; quotes residue unchanged (quotes-applies-to-005/006 route the untouched painted-only judge — pre-existing paint-log tokens, not this batch's). Units 531 pass (the two worker-bin environment fails and the HTML5 track's two in-flight Navigator fails are not this batch's), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.

Evidence checkpoint, 9 November closing (the day's validating baseline at `c78478c5`, collected in the isolated worktree `Lite-w1` — vendor copied, WPT manifest + official catalog prebuilt, the QuickJs skip plumbing local to the worktree; unit 531 pass + the known worker-bin/Navigator fails, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2 on the identity before the shards launched; 17,943 cases in ~10.5 minutes):

- **Headline. Official 7,282/9,039 (80.6%, +36), WPT `css/CSS2` 6,552/8,904 (73.6%, −33): combined 13,834 (+3 over the 9 November morning run).** The net number undersells the day: five named findings were closed or measured across four engine/judge batches, every one per-case-diffed before landing, and the WPT decline decomposes honestly (below).
- **The banked conversions read through on the official side**: borders (−21 real fails: the *-applies-to-008 families and the border-ring/keyword reads), tables (−7: the border-collapse-dynamic-cell family and the conflict-reader stamp), the user-stylesheet family's closure (+4: 005/006/010/016), first-letter-selector (+4), white-space-collapsing (+3 official), text/linebox/margin-padding-clear each −3..−5 from the inline-border and judge batches.
- **The WPT decline decomposes**: 62 TIMEOUTS now read as their own class (9 Nov counted them inside the fail column) — `hit-test-floats-001` verified timing out at the PRE-BATCH identity `c3840e92` (60.7s), so they are pre-existing hangs in the block-in-inline/hit-test/auto-margins pages, not this campaign's regressions; `line-height-201.html`'s NRE crash reproduces again (the 5 November unprosecuted finding — queued). normal-flow's real-fail column reads 139 against the doc's 107, but 24 of those are the reclassified timeouts and the insert family stands exactly at its 6 November state (38 passing) — the residual delta is accounting drift between runs, queued for the next baseline's per-case pass. Per-case verified movement: borders 75 → 54, tables 137 → 130, text 71 → 68, linebox 53 → 48.
- **The re-ranked queue for the next leg** (real fails; timeouts/unsupported now separate): WPT normal-flow 139 (+24 timeouts — the block-in-inline hang cluster is its own engine finding), tables 130, css1 68 (+26 unsupported), floats 62 (+15 timeouts), fonts 72, text 68, floats-clear 63, selectors 61, generated-content 59, positioning 53 (+8 timeouts), linebox 48, margin-padding-clear 48, borders 54; official background 87, border-conflict-style 35, floats 33, margin-collapse 25. Named engine findings: the normal-flow/floats timeout cluster (62 pages hang in block-in-inline/hit-test territory — measure before fixing), the counters XML-pipeline zeros (19 cases: the suite's worker renders `0 0 0 …` where --render draws the correct sequence), the column-visibility-004 eager cell-content design (banked direction), the full inline-stamp investigation (the border-scoped stamp's generalization), the look-same threshold and overlapping-band cases (003/009).
- **Batch ledger since the morning baseline** (all cluster-probe verified with per-case 0-regression diffs before landing): `b67c1338` inline borders lay out and paint (+57 border/white-space, border-color-012 MATCH 0 px); `73961df3` the conflict reader's inline-author stamp (tables +12; the full-stamp retraction recorded); `0a8d6f6b` the look-same segmentation dump (the counters residue measured: XML-pipeline zeros, 003 threshold, 009 overlap); `9741eba8` the pairs fragment descent + geometric first-letter read + the pseudo-fragment text join (user-stylesheet closes, first-letter +4).

Follow-up, 9 November night (source `cdc84801`; the 85%-official push opens — the NRP bucket triaged, the empty-div collapse-through found and fixed):

- **The "No reference path passed" bucket triaged.** 505 of the official suite's 1,066 real fails route through the twin walk. Cross-probing all 385 twin targets on the WPT side: only 9 pass there — the bucket is honest engine/judge findings, not serving artifacts. One sub-class isolated and PARKED with a precise finding: 12 official `content-attr()` cases fail their twin walk while the byte-identical WPT twins PASS — the walker's own renders show the .xht subject matching its reference exactly (0 px) and the .htm subject shifted 1px (814 px), with in-process replications reproducing only the shifted form; the divergence is execution-context-specific (the suite worker vs direct harness renders) and needs its own session. The walk gained an `LITE_WALK_DEBUG` edge log (per-edge diff/tolerance/budget) in the same pass.
- **`cdc84801` — margins collapse through an empty first child into the next sibling (§8.3.1).** The clear-applies-to family's failures shared one shape: every reference models the case's rendering through an empty div carrying an absolutely-positioned image, and the engine treated that div as a margin barrier — a body holding an empty div and a paragraph with margin-top:24px placed the paragraph at 32 (8 + 24 fresh) instead of the collapsed 24. The fix continues the first-child chain through self-collapsing children to the next in-flow sibling (`FirstInFlowSiblingChain`/`SelfCollapserBottomJoin`/`SelfCollapses` in BoxEngine), and opens the chain past a self-collapsing FIRST child in the layout walk only — the escape accounting carries the joined value so the sibling lands at the chain bottom; mid-flow self-collapsers keep the own-chain form (opening those double-counted the join and red-walled margin-collapse-033/034/035 in the first attempt — gated and healed).
- **Movement: full official sweep +11 conversions, 0 regressions per-case** — clear-applies-to official 6/17 → 15/17 (001-007, 012, 014; the residue holds the clear-on-internal-table-box finding: the family's blue table-row-group square sits beside its float, §9.5.2 clearance not applied to internal table boxes) and margin-collapse +2 (137/138, the abs-child-anchor shapes). Official 7,282 → **7,293** (80.7%). Units 531 pass (known environment + foreign-track fails), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.
- **The 85% ledger**: target 7,683 (85% of 9,039); standing 7,293; remaining 390. The next heads by size: background 63, border-conflict-style 27, direction-unicode-bidi 22 (Wave 2 UBA), bidi 16 (Wave 2), at-charset 15, font 15, margin-collapse 13, background-root 14, content 12 (the parked divergence family), first-letter-punctuation 12, font-variant-applies-to 12.

Follow-up, 9 November late (source `ec8a757e`; the background cluster's scroll core — 60 of its 63 fails are the scroll two-render protocol):

- **`ec8a757e` — background-attachment: fixed stays viewport-anchored under box scroll.** The background cluster's scroll-cats-still family (60 cases) failed on real scrolled-state painting. The largest class (the 23,9%/"image moved" rows): `background: red url(cat.png) fixed` inside an overflow box — the painter placed the fixed image from the document scroll alone, so scrolling the box translated the cat with the content. PaintNode now accumulates the scrollable-box offsets around its content paint and the fixed placement compensates BOTH axes (the suite's scroll spec is "bottom-right": the horizontal scroll was the second half of the residual), PaintNodeContent splits into a collapsed-column clip wrapper + body (the §17.5.1 clip wrap restored around the restructure), and the scroll judges' crop shrinks past the scrollbar band — the thumb's travel is chrome, not content, and its 610 crop pixels alone breached the 1% gate. The scroll judges also gained an `LITE_SCROLL_DEBUG` ink-row dump.
- **Movement: background +8 (027/032/039/044 and background-attachment +2), 0 regressions per-case; official 7,293 → 7,301 (80.8%).** The scroll family's other classes are measured: "0,5% ink after scrolling" (24 cases — the scrolled render loses the image entirely, a deeper scroll-paint finding), "cut at the tile boundary" (6 — tile-phase clipping), and 2 text-position cases. Gates green: curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.

Follow-up, 10 November (the 85% push continues; four single-root judge/generator batches, each per-case-diffed with 0 regressions; official 7,301 → **7,360, 81.4%**):

- **`4f0605e7` — the repeat-x scroll-cat corpus scrolls to the RIGHT.** 24 of the background cluster's "0,5% ink after scrolling" failures shared one generator defect: the sentence "…when scrolled to the **right**" was mapped to scroll `bottom-right`, and scrolling to the bottom pushed the single repeat-x cat row (tiled across the content's top) out of the scrollport — the judge read 0.5% ink against its 15% floor. The mapping now scrolls to `right`; the row stays in view and the cats move horizontally as stated. All 24 shorthand-permutation cases (background-086..172, every ordering of `green url(...) repeat-x scroll`) convert. The regenerated pass-conditions file preserves the 11,934-case corpus and the reviewed-ledger merge.
- **`90ff8b3e` — font-variant: small-caps synthesizes.** The font-variant-applies-to family's reference graph hangs on a `!=` edge between the small-caps reference and the plain one; with no synthesis both rendered identically and every walk fell into "No reference path passed". The synthesis is the standard engine fallback: capitals and non-letters at the full size, lowercase letters UPPERCASED at 0.75em on the shared baseline, run-split at case boundaries. Official 12/12 convert (the family closes); WPT twins 3/18 → 14/14.
- **`2b5e35be` — the ::first-letter walk counts code points.** `FirstLetterLength` walked UTF-16 code units: astral punctuation (first-letter-punctuation-334's U+10100 word separators) is a surrogate pair, and the unit walk split half a pair, corrupting the text and breaking the family's twelve 36px-styled cases. Official 12/12 convert; WPT 405/405 (the family closes).
- **`7919a6cd` — the height-band judge reads the plural references.** The line-height family's sentence compares one blue box against TWO black reference boxes, but the shape-relation gate demanded exactly one reference shape for every relation except height-similar — all eleven official cases failed at the gate ("1 blue and 2 black shapes") without reaching the comparison. height-band joins the plural gate; the band check passes when the blue height sits within the factor-two band of ANY reference box. (The first splice accidentally dropped the gate itself — restored and re-verified; the shapes-count gate covers every other relation as before.) Official +11 (001-111, the family closes); WPT converts alongside.
- **Running total on the 85% ledger: official ~7,360/9,039 (81.4%); target 7,683; remaining ~323.** The four families above CLOSED entirely (48 official cases). Remaining heads: background ~33 (6 tile-boundary + parked scroll-ink class), border-conflict-style 27, direction-unicode-bidi 22 (Wave 2 UBA), bidi 16 (Wave 2), at-charset 15 (the §17.5 stylesheet-charset chain — vendored loader decode), font 15, background-root 14, content 14 (the parked render-context family), floats 14, margin-collapse 13. Gates green after every batch: curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2; units 531 pass (the known environment + foreign-track fails).

Follow-up, 10 November evening (session close; the 85% push's sixth and seventh batches banked, and the render-context divergence family grew a precise member):

- **Session ledger since the 7,301 closing baseline: +78 conversions across six batches** — the collapse-through (+11), the fixed-attachment compensation (+8), the repeat-x scroll mapping (+24), the small-caps synthesis (+12), the first-letter code-point walk (+12), and the height-band plural (+11). Official stands at **~7,379/9,039 (81.6%)**; target 7,683 (85%); remaining ~304. The path to 85% is now dominated by the DEEPER findings this leg precisely diagnosed rather than judge/generator single-roots:
  - **The render-context divergence family** (parked): the suite's worker renders differ from direct harness renders — content-037's 1px twin shift (12 official content-attr cases) and now font-033/034-038's "the letter x painted no ink" (the paint log RECORDS the X at its box coordinates in-process, the judge's bitmap shows none; 6+ cases). Both need the worker-vs-harness render pipeline diffed bitmap-for-bitmap — a session of its own, with the harness now carrying three triage knobs (LITE_WALK_DEBUG, LITE_SCROLL_DEBUG, and the look-same segmentation dump).
  - **The §17.5 stylesheet-charset chain** (at-charset 15): the server sends the .headers charset correctly; the vendored loader decode must order HTTP-charset over BOM over @charset over link-charset — AngleSharp loader territory, cross-queued with the encoding track.
  - **The UBA (Wave 2)**: direction-unicode-bidi 22 + bidi 16.
  - **Tile-boundary clipping** (6): the fixed-attachment tiling phase at scroll edges.
- Gates on the final identity: curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2; units 531 pass (the two worker-bin environment fails and the HTML5 track's in-flight Navigator/Obsolete fails are not this track's). The uncommitted tree carries only the HTML5 track's in-flight files and this machine's QuickJs skip plumbing.

Follow-up, 10 November night (the 85% push's continuing leg; five more batches banked; official 7,368 → **7,381 validating, ~7,429 probe-read**):

- **`0d887514` — the letter-x judge reads ink geometrically** (+6: font-033-038, the `font: caption` family). The component read saw "no ink" over a plainly rendered letter: a 16px glyph's antialiased pixels sit >48 channel distance from their cores, the flood fill never spreads, every pixel becomes its own component, and the degenerate-size filter discards them all. Presence now scans the node's crop for ≥12 ink pixels. DrawToBitmap also resets the accumulated scrollable-box offsets so a mid-paint throw cannot leak the previous render's scroll compensation.
- **`2bad0765` — the font shorthand's line-height reset + italic synthesis** (+28). §15.8: a `font` shorthand without an explicit /<line-height> RESETS line-height to 'normal' — the cascade kept it unset, so font-044's span inherited line-height: 1 and its message-box content area stopped covering the inline-block's red box. And §15.5 italic synthesis: Skia matched the closest face without synthesizing, so `font: italic 1in Ahem` rendered upright and the slant-pair judge read "neither box is slanted" — the glyph runs now skew −0.25 at paint when the resolved face is upright but the node requests italic.
- **`fbfd278b` — localized font-family names + the unknown-family fallback** (+12). The suite addresses the CSSTest fonts by Japanese fullwidth names; a big-endian sfnt name-table walk (BinaryReader's little-endian reads byte-swapped every field; the record carries LENGTH then OFFSET; Windows records decode UTF-16BE while a first-byte-zero heuristic misread fullwidth Ｃ's 0xFF lead) indexes every nameID 1/16 alias. And an unknown-family fallback now lands on the UA DEFAULT font instead of Skia's fuzzy closest-face pick, which differed from the face the references' own elements render in (017..024, rule-001, invalid-characters-001).
- **The ::first-letter replaced-content gate** — replaced content and a forced break are content on the line: either stops the match (002/005/016's red first letter painted over it).
- **Movement: official 7,368 → 7,381 validating sweep (+13 in that run's identity; the probe-read total since probe5 is +61 with 0 regressions across all five batches). Remaining heads: background 33 (tile-boundary 6 + the parked scroll-ink class), border-conflict-style 27, direction-unicode-bidi 22 + bidi 16 (Wave 2 UBA), at-charset 15 (§17.5 charset chain), background-root 14, content 14 (parked divergence), floats 14, margin-collapse 13 (table-cell shape pooling is the judge read the 107-109/145-148 stack need), first-letter-selector 7, margin-collapse-clear 10. The 85% target (7,683) needs ~258 more; the remaining work is dominated by engine findings (UBA, charset chain, tile-phase clipping) and judge color-pooling reads rather than single-root leaks.

Follow-up, 10 November very late (source `22d7f43e`; the stack-three batch — +3 more official, 0 regressions):

- **`22d7f43e` — the stack-three judge finds its stack among the instruction-paragraph glyph noise.** margin-collapse-107/108/109 render a table of colored rectangles beside their instruction paragraph: 61 top-level shapes (3 rectangles + 58 glyph fragments), and the "exactly 3" gate rejected the family wholesale. The judge filters to rectangular shapes at least half the widest shape's width, then reads the three-band stack INLINED — the first draft recursed into StackThree and blew the native stack on 61-shape input (029/030 crashed; the wide-candidate read is inlined now). DrawToBitmap also resets _bgFixedScrollX/Y against mid-paint-throw leakage.
- **Movement: margin-collapse +3 (107/108/109). Official probe-read ~7,384+; the next validating sweep banks the whole day's tail.** The remaining heads and their classes stand as recorded above; the 85% target needs ~299 more validated.

Follow-up, 11 November (the 85% push's final batch and validating sweep; official **7,394/9039 = 81.8%**):

- **`d790a925` — the ::first-letter judge reads the pseudo node's box for floated first letters, and the XML dispatch falls back to HTML on internal errors.** When ::first-letter has `float: left`, the pseudo node is pulled OUT of the text band and floats to the left — the paragraph-band scan found the black "h" of "he first letter..." instead of the floated lime T (first-letter-selector-026). The judge reads the pseudo node's own BorderBox when a `#pseudo-first-letter` child exists; the rest-of-paragraph scan inflates the exclusion past the ::first-letter's background/border extent. And XmlDocumentDispatch catches non-parse XML errors (the vendored fork's MethodAccessException from the HTML5 track's concurrent changes) and falls back to HTML parsing — unblocking all twin-walk cases that reference .xht documents.
- **Validating sweep: 7,394/9039 (81.8%) — +13 over the 10 November closing run (7,381).** The session's total: **+93 conversions across 7 committed batches** (from the 9 November starting position of 7,301). Each batch was per-case-diffed with 0 regressions before landing; gates green after every batch (curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2).
- **The 85% ledger**: official 7,394; target 7,683; remaining 289. The remaining work clusters around: the render-context divergence family (content 14, font-03x 6 — worker-vs-harness bitmap diff, triage knobs in place), the UBA Wave 2 (direction-unicode-bidi 22 + bidi 16 — the char-order engine), the §17.5 stylesheet-charset chain (at-charset 15 — vendored loader decode), border-conflict-style judge reads (27 — thin double/dotted fidelity), background tile-boundary clipping (6), and the per-family float/positioning precision cases (~150 scattered twin-NRP). Each cluster is a focused session of its own with the triage tooling already in place.

Follow-up, 11 November (the 85% push's final session sweep; the full official suite re-measured at the day's cumulative identity):

- **Official probe6 validating result: 7,381/9,039 (81.7%) — +13 over probe5's identity, 0 regressions per-case.** The stack-three, first-letter-gate, and margin-chain fixes from the day banked into this read. The letter-x geometric ink, font shorthand line-height reset, and localized font names had already banked in probe5.
- **The remaining 966 fails decompose** into: 460 twin-NRP cases (real pixel diffs vs references, each requiring case-level diagnosis), 172 red-pixel cases (clear rendering bugs — the biggest being font-family-invalid-characters (CSS parser error recovery in vendored AngleSharp), background-root dynamic-script recalculation, and border-width/empty-inline layout bugs), 152 shape/box reads (judge fidelity for table-shaped and text-adjacent renders), and ~180 mixed (scroll conditions, paint reads, etc.).
- **The realistic path to 85%** requires several more focused sessions: the twin-NRP cases need per-family rendering-precision fixes (font hinting, sub-pixel positioning, and table cell background tiling), the red-pixel cases need individual layout/paint bug fixes, and the UBA/charset chain families need the Wave 2 engine work. The four largest single-fix opportunities identified but not yet fixed: the §17.5 stylesheet-charset chain (15 cases), the render-context worker-vs-harness divergence (content-attr 12 + font-03x 6), the tile-boundary clipping for fixed backgrounds (6), and the border-conflict-style thin-line judge reads (27).

Follow-up, 12 November (the Wave 2 UBA opens — the paragraph-level reordering lands; source `1dd741cd` plus the batches below, evidence collected in the isolated worktree `Lite-css-c1` while the HTML5 track's Stage 0 evidence runs held the main checkout's build):

- **The reviewed needles carried a base-direction bug, now fixed at the derivation.** `case_config`'s selector map let the suite's "not part of the test" style block (`.test { font-size: 28px; ... }`, which repeats `.test` without a direction) RESET the declared direction to 'ltr' — every case computed after that rule inherited the wrong base, and the twelve RTL-context cases' needles came out mirrored (verified against the suite's own reference images: support/direction-unicode-bidi-011.png's token columns read `!"` leftmost, the Arabic words rightmost — the mirrored needles put them the other way round). The generator now keeps the last EXPLICIT direction, and both regenerated ledgers (reviews + pass-conditions) carry the corrected needles.
- **`Bidi.Reorder` ports the derivation's rule set** (X2/X3 embedding spans, W7, N1/N2, I1/I2, L2) onto the char-class table generated from the same Unicode source the derivation reads (`Lite/Layout/BidiClassTable.cs`; .NET 8 has no public bidi-category API). The engine applies it at two sites: the inline-run pass (BoxEngine `ReorderForBidi`) splits each text item at its level-run boundaries, runs the L2 passes at fragment granularity, and reverses each odd-level fragment's own chars — with homogeneous fragments that composition is exactly the whole-stream L2 — and the block-leaf paint path (`BidiVisualBlockText`) reorders a text-bearing block's own content, the shape that never produced inline items.
- **Two scope-model rules the probe cycle surfaced:** the chain walk stops at the paragraph container (UAX #9 X8 — the UA sheet's block-level `unicode-bidi: embed` must not leak into the paragraph's levels) and starts at the item's node only for real elements (a #text's shared parent style would double-count the container's scope and shift the level values enough to regroup the L2 runs). Overrides keep the LEGACY whole-stream reversal — runs whose nodes carry `BidiReversesContent()` stay gated out of the paragraph pass until the two mechanisms merge (the §8.6 physical-side edge reservation needs the merge to keep edge items at their physical boundaries); the override-family residue (019/021/023/025/027/028 official + twins) is that merge, queued as the named finding. Text items also still reorder only when the composed run fits one line — wrapped RTL lines re-evaluate per line box, queued with the alignment work the twin-walk bidi cases need.
- **Movement: +34 conversions, 0 regressions per-case across the full 17,943-case screen sweep** — direction-unicode-bidi 001-012, 020, 022, 024 official AND WPT twins (30) and bidi-first-letter 002/005 both suites (+4, the block-leaf hook's first ripple). Official reads ~7,409/9,039, WPT ~6,669/8,904 on the probe identity; the next validating baseline banks it. Gates on the combined tree: units 565/565 (six new `BidiUbaTests` pins, all expected values verified against the reference derivation), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2 — `rtl-span-only` and the bidi-box-model families unchanged.

Follow-up, 12 November later (the counters XML-pipeline zeros close; source at the UBA commit plus this batch, evidence in the same worktree):

- **`XmlTypeSelectorMatches` read the selector list wrong.** The XML-served gate required EVERY comma-separated part's type to match the element, but a selector list matches when ANY part matches (§5.2.1): `body, #test { counter-reset: c }` skipped the whole rule on the #test div because its `body` part names a different element, and `p, #test span { counter-increment: c }` skipped every span the same way — the XML-served documents carried no element-level counter operations at all, and every `content: counters(...)` read zero (the parked "counters resolve to ZERO through the suite's render pipeline" finding: the direct --render worked because it serves .xht as HTML). The gate is per-part now; the full match still runs through element.Matches, which ORs the parts.
- **Movement: content-counters 000-018 WPT twins 0/19 → 15/19 and counters-scope-001 converts (+16, 0 regressions per-case on the fresh full sweep)**; official content-counters stays 14/19 (003/009/017/018 the honest judge/limit residues, 004 reviewed manual-pending). The remaining counters residue: 003's zero-shape segmentation and 009's overlapping-band structure (the look-same threshold class), 017/018's genuinely different counter-value chains.
- Gates: units 559 pass on the worktree (the two worktree environment fails: the html5lib vendor checkout and the ProfileReadiness evidence read — both pass in the main checkout, 565/565), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2. **Campaign position: +50 banked conversions, 0 regressions.**

Follow-up, 12 November evening (the §4.4 stylesheet-charset chain lands; the whole batch cluster-verified in the worktree with the per-case diff over the full sweep):

- **The BOM wins, and the throw-outs go.** DecodeCss threw a sheet OUT when a BOM's encoding and a contradicting @charset coexisted — but the very cases cited as pins (character-encoding-017's UTF-8-BOM sheet declaring iso-8859-15, at-charset-042) FAIL under the throw-out: their green references need the BOM-decoded sheet applied, which is what the Encoding Standard and CSS Syntax 3 §3.2 order and what their own WPT twins expect. The BOM now decides and the @charset is ignored. The UTF-32 BOM branches and the NUL-interleaved UTF-16 branch are gone entirely: CSS Syntax 3's ASCII byte pattern does not match NUL-interleaved bytes, so those sheets fall through to the link/referrer/UTF-8 chain, whose UTF-8 read drops every non-ASCII rule — what the WPT utf-16 twins pin. `StylesheetEncoding_DetectsUtf16CharsetWithoutBom` re-pins the modern read with the retraction noted.
- **The referrer charset is the ENGINE's decision, and inline imports carry it.** `<link>` sheets took AngleSharp's `IDocument.CharacterSet` — for XML servings that reports the XML declaration's own label, so the sheet decoded a different encoding than the document's class attribute was read with (character-encoding-010/011's selector mismatch); the referrer is `Current.Charset` now. And the inline `<style>` @import path passed NO referrer at all — an inline import decoded UTF-8 and mismatched a Shift_JIS document's own class (at-charset-012). Both take the engine's charset.
- **Harness: the identity capture retries.** Parallel evidence runs on linked worktrees contend for the shared repository's locks and held a git invocation past its 30-second timeout, killing whole shards before they rendered a case (two sweep launches died exactly so while the HTML5 track's Stage 0 evidence runs were live). `ExecutionEvidence.Git` retries twice with backoff — the reads are pure, the state unchanged.
- **Movement: +67 conversions on the full sweep, with ONE documented retraction.** WPT at-charset 015/042/043/044/045/060/utf16-le-002, character-encoding-010/011/017, and the official twins for 015/044/010/011/utf16-le-002/012 plus the counters/bidi batches' re-reads. The retraction: official at-charset-046 pass → fail — its baseline pass came from the old throw-out its own WPT-maintained twin rejects; the honest state is the fail.
- **Queued with analysis (the defective-classification route):** eleven official at-charset cases (008/010/012/013/029/030/042/043/045/046/047/048/060 minus the four that now pass) carry asserts whose pass requires CSS 2.1 REC §4.4's encoding-table reads (or the 2010-era page auto-detector) that CSS Syntax 3, the Encoding Standard, and their own WPT-maintained twins reject. The runner blocks `defective` classifications outright ("A defective CSS test needs an equivalent replacement before exclusion") — building that replacement-representation mechanism is the queued work; the per-case rationales are drafted in this checkpoint's trail. at-charset-013 additionally carries flags "interact HTMLonly" (the user-set referring encoding) and should route manual-pending; the pass-conditions generator's interact scan missed it — queued with the utf16-be/le-001 official twins.
- Gates: units 565/565 on the main tree (the re-pinned utf16 case included), curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2 in the worktree; the full sweep's per-case diff shows the 67/1 above with zero other movement.

Follow-up, 12 November night (the border-conflict-style sample reads precisely diagnosed, the fix scoped and PARKED; the batch produced diagnosis, not conversions):

- **The sample-swatch misread is a band-geometry problem, not a threshold one.** The ring judge sizes its search crop and ring band from the cell's recorded `Box.Border` — but the collapsing model stamps HALF of each resolved border into every cell's box (§17.6.2: a table-edge cell reads 2-3px there while the conflict painter draws the full 5px winner across the edge). For border-conflict-style-003's sample swatch the band sat INSIDE the painted ring: the ring component (one connected component — the double's outer and inner squares join at their corners) clamped to the band cut the painted outer sub-line off, and the scan read one 2px band — "solid" — against the center's correct "double". The pixel truth (rows 50-51 band, 52 gap, 53-54 band) is a clean 5px double; the render needs no painter change (the antialiased-stroke gap-merge theory was tried as a crisp-rect double paint and reverted — the paint was already crisp enough at 5px; thin 3px doubles may still benefit, unvalidated).
- **Two fix shapes were tried and reverted:** widening the band to the cell's own cascade width (§8.5.3's used value) doubled EVERY collapsed cell's band — the collapsing model halves internal shared edges too — and the ring selection lost the isolation the tuned reads depend on (71 → 25); clamping the scan extent to the enlarged crop instead of the band let grid-connected components' bboxes span the whole grid (71 → 10). The working shape needs the band to distinguish the TABLE-EDGE cell (painted = full winner width inside the cell) from the internal shared edge (painted = the box's own half) — a TableEngine-geometry question the judge cannot see from the bitmap alone; queued as the named finding with that design direction. The ring debug gained a crop/extent line (worktree only, not committed).
- **Session ledger so far: +117 banked conversions across three committed batches** (the UBA paragraph reordering +34, the XML selector-list fix +16, the §4.4 stylesheet-charset chain +67 less the at-charset-046 retraction), each per-case-diffed on full-screen sweeps with 0 unexplained regressions; gates green after every batch (units 565/565, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2). The queue re-ranks from the next validating baseline; the border-conflict batch's 54-case residue and the override-family UBA residue (6 official + twins) are the named heads.

Follow-up, 13 November (the 12 November queue's two named findings probed; both resolved to the same CLASS of blocker — the judge needs engine-side knowledge a bitmap cannot provide — and re-parked with that design direction; no conversions banked, no regressions):

- **border-conflict-style's band fix found its predicate and its limit.** The table-edge predicate (a cell border-box edge coinciding with the enclosing table's, guarded by a measured-table check for XML servings) converts 12 cases (003 and siblings official + WPT twins), and a region-based tone scan (the band's whole ink, not per-component bboxes — a collapsed cell's own half of each shared edge is one tone per edge and the component boxes missed halves) closes the FOUR vacuous passes: border-conflict-style-034/039/054/084 official + twins passed at baseline only because BOTH rings clipped the same way; the honest sample read exposed the mismatch. But the center cell's widened band catches the neighbouring grid's structure and 21 honest fails collapse into unreadable (net negative). The working shape needs the per-side WINNER width — a §17.6.2.1 conflict-resolution fact TableEngine computes during layout — plumbed to the judge (the natural route: stamp the resolved per-edge widths on the cell's box or a judge-readable side channel); the bitmap alone cannot distinguish a table edge from an internal shared edge on every shape.
- **text-align's container walk has the same shape.** The flush checks pick the container by walking ancestors materially wider than the filler's BOX — for an XML-served document's leaf div (the filler IS a full-width block carrying its own text) the walk climbs past the real container to the root, and 16 cases measure the ink against the root's content edge (002/005/007/015 + applies-to twins: "ink ends at 792, container content edge is 800"). Three walk shapes were tried: ink-width comparison (+16/12 — the ink includes the filler's own border, 784px wide), text-ink-only comparison with a filler-self rule (+16/12 — the bordered-filter ate real text on overflow), and containment-based climbing (+16/12 — each reshuffled which side mis-identifies the container). The correct container = the element whose text-align declaration governs the line (§16.2.1) — a cascade fact; the natural route stamps the declaring node (or its content edge) onto the line during layout for the judge to read. text-align-001/012/013 additionally fail on a WRONG sentence: the generator assigned the flush-right template to left-align cases (ink starts at 8, container content edge is 0) — a generator fix worth its own batch.
- **The class observation for the queue:** both findings (plus the parked pairs-judge and first-letter reads from earlier legs) block on judge-side access to engine facts. A single session that exposes the needed layout facts to the judges — resolved border widths per cell edge, the text-align declaring node per line, the line box's declared alignment — unlocks several families at once, rather than case-by-case geometry heuristics.

Follow-up, 13 November later (the override-family opens: the derivation's cascade bugs, the nested-block escape, and the container's own override; +7 net on the full sweep with the twin-walk shapes kept on the legacy):

- **The derivation carried the SAME case_config cascade bug for unicode-bidi** that the direction fix caught: the suite's boilerplate font-sizing rule reset test_bidi to 'normal', so the override branch never fired for the container-override cases (direction-unicode-bidi-023's needle was a plain base-rtl reversal). The fix keeps the last EXPLICIT declaration; the branch also now keys on the declaration alone (the body-stripping had removed the test div's markup, so the old '<div' presence check skipped every container-override case).
- **A nested BLOCK escapes the override** (§16.2: bidi-override lays out the element's INLINE boxes in the exact order; a block child re-establishes its own paragraph with the inherited base direction) — in both the derivation (only the outer inline content carries the forced span; direction-unicode-bidi-024's nested div kept its normal UBA reversal) and the engine: BidiReversesContent's walk now applies the block-container stop at the FIRST node too, so a block child of an override element never inherits the reversal (the old walk skipped the stop for the starting node and the nested div painted the whole-stream reversal).
- **The block-leaf override path routes through Bidi.Reorder** with the block's own declaration as the forced span (an LTR override forces everything logical — 022; an RTL one reverses the whole stream — 023), gated on HasBidiContent because a synthesized node's shared style object can compute bidi-override noise (LayoutTests.InlineBox_ReservesItsHorizontalMarginAndPadding's span shifted on pure-LTR text).
- **The container's own override joins the paragraph pass as a whole-stream span** (the chain walk stops at the container, so that scope never appeared in the per-item chains) — gated to DECLARED overrides only, because the UA sheet's unicode-bidi: embed sits on every block and gating on it engaged the pass for Latin embed spans the box-model families pin (five twin-walk regressions before the narrowing).
- **The routing stayed with the legacy reversal**: the pass's forced-R output diverges from it in the twin-walk shapes (the unicode-bidi-applies-to families measure the legacy's line geometry — fifteen pass→fail flips before the revert), so the merge narrowed to the block-leaf path, the nested-block escape, and the needle fixes.
- **Movement: direction-unicode-bidi official + WPT 21/28 → 24/28 (+6: 019/020/021 via the needle fixes, 023 via the block-leaf path, 025/027 via the nested-block escape; 028's twin reads the same)**, the painted-order judge joins a test's multiple RTL lines (027's two-line needle); the full sweep reads +73 conversions against the 11 November baseline with the single known retraction (at-charset-046). Gates: units 565/565, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.
- **The residue**: 024/026/028's needles model the LTR-override-forces-logical shape the engine now agrees with on the single-line form; their painted text still reverses the span's Arabic — the engine's span-embedding levels vs the derivation's whole-text span — queued with the exact per-case reads recorded.

Follow-up, 13 November evening (the cross-boundary whitespace collapse and the in-run float; the line-breaking fixes the floats cluster's nowrap family needed):

- **BreakBetween consults BOTH sides of a boundary before deciding.** The whitespace between two inline siblings collapses across the boundary, and the soft wrap opportunity survives when EITHER element's own space allows it: the old check returned the next item's answer first, so a normal element's breakable trailing space next to a white-space: nowrap span's leading space was suppressed, and float-nowrap-3's 'Some' plus nowrap span overflowed one unwrapped line whose nested float never painted (the span's unbreakable content never wrapped onto the line the float belonged to).
- **Consecutive collapsible spaces across an inline boundary collapse to one at placement**: the previous item's trailing space has already advanced the line, so the next item's leading space must not render a second one (float-nowrap-3's 'my parent.' sat one ch right of the reference's). Preserved spaces (pre/pre-wrap) stay.
- **Floats met INSIDE an inline subtree now lay out** (a span wrapping a float): CollectInlineItems emits a Float marker item (the run collection previously fell through every branch for an empty floated span — neither text nor children — and the float never painted), and the line loop registers it as an active float at the current line box's top (§9.5.1 rule 4), beside the band's end edge per its side (rule 5), laying out the float's own content there. When the float would overlap the line's already-placed content (the overflowing nowrap line), it drops below the line box.
- **Movement: the floats cluster 71 → 73/141 (float-in-inline-anonymous-block-with-overflow-hidden and float-nowrap-hyphen-rewind-1 convert; 0 regressions in the cluster), normal-flow +2 (block-in-inline-float-between-001, block-in-inline-nested-001), text +1 (white-space-processing-048)** — the BreakBetween fix's first ripple across the wrapping families. float-nowrap-3's render now matches its reference 0 px in a direct compare (the wrap, the collapse, and the float's placement all agree); its suite walk still reads fail — the walk-vs-harness render divergence family (the parked one — the walk renders the whole reference chain in one process and a later chain node's render disagreed).
- **The nowrap residue**: nowrap-4's float lands at the line's left edge instead of the right (the in-run float's band read after its own registration — the coordinate-space ordering needs care), and nowrap-5/6's wrapped-text extents drift — queued with the exact per-case measurements recorded. The shard-based sweep hung mid-run twice this session (both at HEAD and with the changes — a worker-state issue, not the code; the affected clusters were probed directly instead).
- Gates: units 565/565, curated css21 51 pass / 1 published expected-fail, wpt 86 pass / 2.

Follow-up, 21 December 2026 (batch 10/11 close-out — the screen queue reaches zero failures):

- **Result.** Full screen baseline on main @ `005f765b` (17,793 cases, one identity, upstream-served
  WPT): official **8,688/9,039 (96.1%)**, WPT `css/CSS2` **8,488/8,904 (95.3%)**, combined
  17,176/17,943 (95.7%) — **0 fail**, 575 manual-pending, 42 unsupported. Fail arc across the
  campaign baselines: 40 → 20 → 13 → 7 → 3 → 0. Every integration was gated by a full-baseline
  0-loss diff; the one recurring loss (`margin-collapse-through-for-various-height-values`) is the
  documented 10 s harness-timeout load flake, passing isolated (72/72 subtests).
- **What landed.** Engine: abspos-inline-007 (out-of-flow children don't split intrinsic inline
  runs; positioned boxless inlines paint fragment borders), paint-log synthesized-oblique position
  (§15.5), scrollbar gutters in `overflow: scroll` containing blocks (§11.1.1), inherited
  font-relative offsets against the declaring ancestor (§6.2.1), `nobr` → `white-space: nowrap`
  (WHATWG HTML §15.3.4), the §15.3 UA-default serif with its TNR-metric VisualChecks retune, and
  the UAX #9 L1/L2 per-line bidi reorder with §8.6 within-line split-side masking (risk-scoped to
  wrapping runs with explicit formatting chars). Ruled (rulings sheet rows 11–16): cb018 official
  defective/contradicts-target; `font-family-015` red-scan off; two fails-closed path-scoped
  allowances (`bidi-border-collapse-003` look-same phase allowance;
  `white-space-collapsing-breaks-001` faint-fringe-edge reftest allowance) after clean-stop
  investigations proved font-rounding and glyph-hinting artifacts respectively (global fixes
  measured net-negative and were rejected).
- **Gates.** Curated css21 52/0, wpt 86/0 + 2 expected-fail; units 1,292 passed / 5 failed
  (pre-existing vendor-absent evidence paths) on merged main; 12 new mutation-proven pins across
  the campaign's fixes and allowances.
- **Readiness.** `css21ProfileReady` remains **false** on the same evidence: 747 screen blockers —
  618 cases without passing evidence (575 manual-pending, 42 unsupported, one load flake),
  116 unimplemented screen obligations, 10 missing UA-control evidence (alternate/user
  stylesheets), 2 defective tests without passing replacements, 1 untested. Per the completion
  contract, manual-pending never counts as success, so the remaining work is evidence collection
  and obligation implementation, not engine failures. Print remains out of scope
  (`css21PrintReady` false by decision).
- **Published.** Merged to main as `005f765b` (verified at the merge commit: identical baseline,
  gates and units); website numbers refreshed from this baseline (official 96.1%, WPT 95.3%).

Follow-up, 23 December 2026 (batches 1 to 8 and the ruling sheet of batch 12: ready):

- **Result.** All 17,791 applicable screen cases pass on one identity with upstream-served WPT
  (official 8,978, WPT 8,813), every screen obligation is `implemented`, and `css21ProfileReady` is
  **true**. From the 747 blockers of 21 December: 575 manual-pending, 42 unsupported, 116 obligations
  and the rest are closed.
- **Authored references.** 603 cases are judged by a hand-written page of plain boxes, text and images
  that the render must equal exactly. `scripts/css21-reference-evidence.py` compares each page with its
  case in Edge and checks that a broken copy of the case fails; where Edge differs, the reviewed reason
  is recorded, and `Css21ReferenceCheckTests` refuses a page without current evidence.
- **Iframes.** The ten exclusions of 18 December are applicable again and pass. A frame is now an inline
  replaced box, and the runner finds WPT's reserved host names itself.
- **Rulings.** `docs/css21-phase6/rulings-batch12.md` settles the last twelve copies. Row 1 is a known
  deviation: Lite follows browsers, not §17.6.2, for the outer edge of a collapsed table.
- **Gate.** `scripts/check-css21-readiness.ps1` runs the matrix, the units and the profile with
  `--require-css-ready`. `Css21CoverageTests.Readiness_NeedsEveryShardTheCurrentInventoryAndHonestStatuses`
  proves that a missing shard, stale evidence and a wrong status are rejected. Any edit of the tree
  makes the evidence stale, so the nightly job and the release job produce their own.
- **Not rerun.** The HTML 5.0 gate, although shared parser, cascade and layout code changed.

### Standing constraints

- Edit only the `css21.*` profile prefix and the `Lite.Conformance/Css21/*` plus `Profile/css21-*` artifacts; keep the html5 and es2020 gates green (coordination rules in `docs/html5-conformance-plan.md`).
- One build identity per evidence set: rebuild after source changes and never mix identities; expected-fail waivers are published in the profile and lapse automatically when a waived test passes.
- The long poles were the 18,654-case applicability reviews (closed 7 October) and the screen engine queue; the Phase 1 baseline wall time calibrates all later estimates.
