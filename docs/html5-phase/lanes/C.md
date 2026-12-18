# Lane C — paint and media

Rendering and media against §14 and the replaced-element rules, plus the encoding dependency:
legacy multibyte decoders, embedded content and media states (2014 semantics), obsolete-element
processing, and the layout-coupled semantics residue.

## Custody

`Lite/Layout/**`, `Lite/Drawer*.cs`, `Lite/Parser.{Cascade,Fonts,GeneratedContent}.cs`,
`Lite/Rendering/**`, `Lite/Media/**`, `Lite/Extensions/DrawCommandExtensions.cs`,
`Lite/Encoding/**`, `Lite/EncodingSniffer.cs`, `Lite/EncodingLabels.cs`,
`Lite/EncodingNames.cs`, `Lite/Models/{LayoutNode,MediaQueryEvaluator,DomAttributeDictionary}.cs`,
`Lite/Scripting/Dom/JsCanvasContext2D.cs`.

## Queue

`artifacts/lanes/html5/C.terms` / `C.txt` / `C-pass.txt`. Order:

1. **encoding** — the legacy multibyte decoders (Big5, EUC-KR, Shift_JIS, EUC-JP, ISO-2022-JP)
   are **already on `main`** (`Lite/Encoding/WhatwgLegacyDecoders.cs` + `Tables/`, 10 December);
   `big5-decode.html` passes 3,000/3,000 subtests on 17 December. So the 921-case figure in the
   19 November bank is stale: re-measure `^encoding/` before scheduling it, then take the
   residuals (encoders, `eof-*`, sniffing, unsupported labels).
2. `html/semantics/embedded-content` — `img`/`iframe`/`object`/`embed` loading, sizing, fallback
3. media ready/network states, `MediaController`/`mediagroup`, text tracks
4. `html/rendering/**` UA-stylesheet families (coordinated with the CSS lanes through the
   integration baseline: shared layout and paint)
5. `html/obsolete/**` required processing of applet/marquee/frameset/frame
6. the layout-coupled semantics residue: `tabular-data`, `grouping-content`,
   `interactive-elements`, `menu`, `edits`

## Rules this lane carries

- The encoding work must not change the label table's behaviour for the labels already
  resolving; `document.characterSet` evidence stays green (`dom/nodes/encoding.py` emulation).
- A rendering change that moves a CSS 2.1 case is a cross-track regression until proven
  otherwise; the canary and the integration baseline decide.
- Media evidence for native playback cases belongs to K4, not to a green suite line.

## Ruling log

| Date | Batch | Family | Judgement | Result |
| --- | --- | --- | --- | --- |
| — | — | — | — | — |
