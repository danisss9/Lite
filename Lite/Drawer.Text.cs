using Lite.Extensions;
using Lite.Interaction;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Lite.Rendering;
using SkiaSharp;

namespace Lite;

internal static partial class Drawer
{
    /// <summary>Draws a block's own text run (the step-5 half of a text-bearing block whose
    /// background painted during the step-3 pass).</summary>
    private static void DrawNodeText(SKCanvas canvas, LayoutNode node)
    {
        if (string.IsNullOrEmpty(node.DisplayText)) return;
        using var font = TextMeasure.CreateFont(node);
        using var paint = new SKPaint { Color = node.GetColor(), IsAntialias = true };
        DrawWrappedText(canvas, node, node.BidiVisualBlockText(node.Box.ContentBox.Width, font),
            node.Box.ContentBox.Left, node.Box.ContentBox.Top, node.Box.ContentBox.Width, font, paint);
    }

    // -------------------------------------------------------------------------
    // Text elements (H1-H6, P, LABEL)
    // -------------------------------------------------------------------------

    private static void PaintTextBlock(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var box = node.Box;

        DrawBoxShadows(canvas, box, node);

        var bgColor = node.GetBackgroundColor();
        if (bgColor != SKColors.Transparent)
        {
            var (rx, ry) = node.GetBorderRadius(box.PaddingBox.Width, box.PaddingBox.Height);
            // Square backgrounds paint unantialiased — see PaintBlockDecorations.
            using var bgPaint = new SKPaint { Color = bgColor, IsAntialias = rx > 0 || ry > 0 };
            if (rx > 0 || ry > 0) canvas.DrawRoundRect(box.PaddingBox, rx, ry, bgPaint);
            else canvas.DrawRect(box.PaddingBox, bgPaint);
        }

        // §5.12.1: a ::first-line background paints the first line's band. P/H1-H6/LABEL paint
        // through this painter, not PaintBlock/PaintBlockDecorations, so their own-text bands
        // never painted (c25-pseudo-elmnt-000's white-on-white <p>s); layout records the band's
        // edges for own-text blocks in BoxEngine's own-text path. Scoped to own-text nodes: a
        // mixed-content P's edges come from LayoutInlineRun with line-box geometry, whose fringes
        // outside the text content areas read as failure red (first-line-pseudo-014/015) —
        // painting those bands is a separate, pre-existing gap.
        if (!string.IsNullOrEmpty(node.DisplayText))
            PaintFirstLineBackground(canvas, node);

        // §14.2: a P/H/LABEL box paints its background layers like any block — without the
        // image pass here, `p { background: url(...) }` painted only the colour half of the
        // shorthand (case-sensitive-001).
        var textGradient = node.GetLinearGradient();
        if (textGradient != null) DrawLinearGradient(canvas, box, node, textGradient);
        DrawBackgroundImage(canvas, node, box);

        DrawBorders(canvas, box, node);
        PaintOutline(canvas, box, node);

        // CSS 2.1 §8.1: a margin is outside the element — the box an element occupies for hit
        // testing is its border box, padding included. Registering a P/H/LABEL from its MARGIN box
        // made a paragraph answer for everything in its 100px bottom margin (mousedown, mouseup,
        // click, the hover target and the input-action dispatch all landed on the paragraph:
        // click-on-body.html wanted <body> and got <p id=guineapig>). The border box keeps the text
        // lines and the padding inside the region, so text still resolves to the block, and an empty
        // block of zero height is legitimately unclickable.
        _hitRegions.Add(CursorRegion(box.BorderBox, node, node.Href, node.NodeKey));

        if (string.IsNullOrEmpty(node.DisplayText)) return;

        // Appendix-E step discipline: during the step-3 descent the text runs belong to step 5 —
        // the block was collected there; drawing here would put P/H1/LABEL text under floats.
        if (_stepFloats != null)
        {
            Defer(_stepInlines!, canvas, node);
            return;
        }

        using var font = TextMeasure.CreateFont(node);
        using var paint = new SKPaint { Color = node.GetColor(), IsAntialias = true };

        DrawWrappedText(canvas, node, node.BidiVisualBlockText(box.ContentBox.Width, font),
                        box.ContentBox.Left, box.ContentBox.Top, box.ContentBox.Width, font, paint);
    }

    // -------------------------------------------------------------------------
    // List item
    // -------------------------------------------------------------------------

    private static void PaintListItem(SKCanvas canvas, LayoutNode node, int viewportWidth)
    {
        var box = node.Box;

        DrawBoxShadows(canvas, box, node);

        // Background
        var bgColor = node.GetBackgroundColor();
        if (bgColor != SKColors.Transparent)
        {
            var (rx, ry) = node.GetBorderRadius(box.PaddingBox.Width, box.PaddingBox.Height);
            // Square backgrounds paint unantialiased — see PaintBlockDecorations.
            using var bgPaint = new SKPaint { Color = bgColor, IsAntialias = rx > 0 || ry > 0 };
            if (rx > 0 || ry > 0) canvas.DrawRoundRect(box.PaddingBox, rx, ry, bgPaint);
            else canvas.DrawRect(box.PaddingBox, bgPaint);
        }

        // Background image and gradient — the list item is a block box whose decorations this
        // painter draws itself, so §14.2's image layer must be painted here too.
        var listGradient = node.GetLinearGradient();
        if (listGradient != null) DrawLinearGradient(canvas, box, node, listGradient);
        DrawBackgroundImage(canvas, node, box);

        DrawBorders(canvas, box, node);
        // §18.4: outlines apply to all elements. The list-item painter draws its own
        // decorations and left the outline out (outline-applies-to-010 and its color/style/
        // width twins: only the marker painted). PaintOutline queues it for Appendix E step 10.
        PaintOutline(canvas, box, node);

        // §18.1: a list item's box shows its own cursor like any block (cursor-applies-to-010:
        // 'cursor: pointer' on a display:list-item box showed the default arrow).
        // Keep an anchor's link target on its hit region when a list item is also a link
        // (`a { display: list-item }`, list-style-applies-to-009).
        if (!node.GetPointerEventsNone())
            _hitRegions.Add(CursorRegion(box.BorderBox, node, node.Href, node.NodeKey));

        var listStyleType = node.GetListStyleType();
        var listStylePos = node.GetListStylePosition();
        // §12.5.1 / §9.10: an 'outside' marker sits outside the principal box on the side its
        // lines START from: the left under 'ltr', the right under 'rtl'. The item's own
        // 'direction' decides (inherited, so an rtl list puts every item's marker on the right;
        // bidi-override-003/004).
        var markerOnRight = node.GetDirection() == "rtl";
        float insideMarkerWidth = 0f; // track width consumed by inside marker

        // §12.5.1: the marker belongs to the item's first line box, and a line box takes the band
        // the floats of its formatting context leave it (§9.5). Beside a float the first line
        // starts at the float's edge and the marker goes with it. Measured from the item's own
        // box, an outside marker landed off the left edge under the float and an inside marker
        // was drawn under it too (list-style-applies-to-017 and its image/type/position twins).
        // The generated marker slot, once layout has given it its line box.
        var markerSlot = node.Children.FirstOrDefault(c => c.TagName == "#pseudo-marker") is { } found &&
                         found.Box.ContentBox.Height > 0f ? found : null;
        var (lineStart, lineEnd, lineTop) = FirstLineStart(node, box, markerSlot);

        // list-style-image: when set and loadable, the image replaces the bullet/number marker.
        var listImageUrl = node.GetListStyleImage();
        SKBitmap? listImage = listImageUrl is null ? null : ResourceLoader.FetchImage(listImageUrl,
            node.DocumentState?.BaseUrl, node.DocumentState?.Session);

        if (listImage is not null)
        {
            var lineH = node.GetLineHeight(node.GetFontSize());
            float imgW = listImage.Width, imgH = listImage.Height;
            // An inside image is the marker box, the first inline box of the first line (§12.5.1):
            // it sits where layout put the marker slot.
            var (insideLeft, insideTop) = markerSlot is not null
                ? (markerSlot.Box.ContentBox.Left, markerSlot.Box.ContentBox.Top)
                : (box.ContentBox.Left, box.ContentBox.Top);
            // Outside, the image stands on the baseline of the first line 7px clear of the item,
            // where browsers put it, on whole pixels so its edges stay sharp.
            const float outsideGap = 7f;
            var outsideLeft = SnapToDevicePixelY(canvas, markerOnRight
                ? box.BorderBox.Right + outsideGap - lineEnd
                : box.BorderBox.Left + lineStart) - (markerOnRight ? 0f : imgW + outsideGap);
            var outsideTop = SnapToDevicePixelY(canvas, FirstLineBaseline(node) is { } baseline ? baseline - imgH : lineTop);
            var dest = listStylePos == ListStylePosition.Inside
                ? new SKRect(insideLeft, insideTop, insideLeft + imgW, insideTop + imgH)
                : new SKRect(outsideLeft, outsideTop, outsideLeft + imgW, outsideTop + imgH);
            using var imgPaint = new SKPaint { IsAntialias = true };
            canvas.DrawBitmap(listImage, dest, imgPaint);
            if (listStylePos == ListStylePosition.Inside) insideMarkerWidth = imgW + 4f;
        }
        else if (listStyleType != ListStyleType.None)
        {
            using var markerFont = TextMeasure.CreateFont(node);
            using var markerPaint = new SKPaint { Color = node.GetColor(), IsAntialias = true };

            var markerText = GetMarkerText(listStyleType, node);
            var ascent = TextMeasure.LayoutVerticalMetrics(markerFont).Ascent;

            // §12.5.1: a generated '#pseudo-marker' is a real inline child of the item now, so
            // it lays out and paints through the ordinary inline path. Painting it here as well
            // would draw it twice and indent the text a second time.
            if (listStylePos == ListStylePosition.Inside &&
                !node.Children.Any(c => c.TagName == "#pseudo-marker"))
            {
                // Inside: marker is part of content flow — draw it and offset content
                if (!string.IsNullOrEmpty(markerText))
                {
                    var markerStr = markerText + " ";
                    insideMarkerWidth = markerFont.MeasureText(markerStr);
                    canvas.DrawText(markerStr, box.ContentBox.Left, box.ContentBox.Top + ascent,
                                    SKTextAlign.Left, markerFont, markerPaint);
                    Rendering.PaintLog.Record(markerStr, box.ContentBox.Left, box.ContentBox.Top + ascent, markerFont, SKTextAlign.Left);
                }
                else
                {
                    var bulletSize = markerFont.Size * 0.2f;
                    insideMarkerWidth = bulletSize * 2 + markerFont.Size * 0.3f + 4f;
                    DrawBulletMarker(canvas, listStyleType, box.ContentBox.Left + markerFont.Size * 0.3f,
                                     box.ContentBox.Top + markerFont.Size * 0.55f, markerFont.Size, markerPaint);
                }
            }
            else if (listStylePos == ListStylePosition.Inside)
            {
                // An inside marker that is a generated child lays out (and supplies the line and
                // hanging indent), but §12.6.2's disc/circle/square are drawn as figures, not
                // text: paint the figure over the child's transparent glyph slot, wherever the
                // line put it.
                if (!CssCounterStyles.HasTextMarker(CssCounterStyles.Keyword(listStyleType)))
                {
                    var slotBox = markerSlot?.Box.ContentBox ?? box.ContentBox;
                    DrawBulletMarker(canvas, listStyleType, slotBox.Left + markerFont.Size * 0.3f,
                                     slotBox.Top + markerFont.Size * 0.55f, markerFont.Size, markerPaint);
                }
            }
            else
            {
                // §12.5.1 'outside': "The marker box is outside the principal block box." It is
                // placed against the box's left BORDER edge, as browsers place it — measured from
                // the content edge, a 1in left border (or wide padding) covered it, and an empty
                // item with 'border-left: 1in solid' showed no marker at all
                // (border-left-width-applies-to-010). The first line's own band moves it with the
                // line it belongs to: a float shortens the band (§9.5) and a centred, right or
                // rtl line moves its content inside the band (§16.2). Under 'rtl' the placement
                // mirrors against the RIGHT border edge.
                // A text marker ends in the space that separates it from the item, as every browser
                // writes it ("1. "); a drawn bullet keeps a fixed gap.
                var gap = string.IsNullOrEmpty(markerText) ? 6f : markerFont.MeasureText(" ");
                var markerX = markerOnRight ? box.BorderBox.Right + gap - lineEnd
                                            : box.BorderBox.Left - gap + lineStart;
                // A marker lands on whole device pixels like the line's own glyphs, whose baseline
                // the line painter snaps. A fractional marker baseline split the antialiased ring
                // of a 'circle' marker into two components a row apart, so the bullet reading
                // counted two shapes (list-style-type-002).
                var markerY = SnapToDevicePixelY(canvas, lineTop);
                var markerAlign = markerOnRight ? SKTextAlign.Left : SKTextAlign.Right;

                if (!string.IsNullOrEmpty(markerText))
                {
                    // §15.3: a marker's characters fall back per character like any text — the
                    // 'georgian' marker's U+10D0 has no glyph in Arial and drew its missing-glyph
                    // box (list-style-type-012). The run is placed by its fallback-aware width and
                    // painted, and logged, in the face each of its segments resolved to.
                    var markerW = TextMeasure.MeasureRun(markerText, markerFont, node);
                    var markerLeft = markerAlign == SKTextAlign.Right ? markerX - markerW : markerX;
                    DrawMarkerRun(canvas, markerText, markerLeft, SnapToDevicePixelY(canvas, markerY + ascent),
                                  markerFont, markerPaint, node);
                }
                else
                {
                    var bulletOffset = markerFont.Size * 0.2f * 2;
                    // The disc or ring is centred on a whole device pixel for the same reason the
                    // run baseline is: a fractional centre puts the antialiased rim of a 'circle'
                    // on two rows, and the hollow-shape read counts the split rim as two shapes.
                    DrawBulletMarker(canvas, listStyleType, markerOnRight ? markerX + bulletOffset : markerX - bulletOffset,
                                     markerY + markerFont.Size * 0.55f, markerFont.Size, markerPaint);
                }
            }
        }

        // Paint own text — offset by inside marker width if applicable
        if (!string.IsNullOrEmpty(node.DisplayText) && node.Children.Count == 0)
        {
            using var font = TextMeasure.CreateFont(node);
            using var paint = new SKPaint { Color = node.GetColor(), IsAntialias = true };
            DrawWrappedText(canvas, node, node.BidiVisualBlockText(box.ContentBox.Width - insideMarkerWidth, font),
                            box.ContentBox.Left + insideMarkerWidth, box.ContentBox.Top,
                            box.ContentBox.Width - insideMarkerWidth, font, paint);
        }

        PaintChildrenSorted(canvas, node, viewportWidth);
    }

    /// <summary>§15.3: paints an 'outside' marker's text and records it in the paint log, one
    /// entry per resolved face. A marker is not a line of the item's text, so it does not go
    /// through the line painter: without the split the log named the item's own face for the
    /// whole run, and a character that fell back (the 'georgian' marker's U+10D0) read as that
    /// face's missing-glyph box (list-style-type-012).</summary>
    private static void DrawMarkerRun(SKCanvas canvas, string text, float x, float baselineY,
                                      SKFont font, SKPaint paint, LayoutNode node)
    {
        var runs = TextMeasure.MixedRuns(text, font, node);
        var weight = TextMeasure.ComputedFontWeight(node);
        var penX = x;
        foreach (var (seg, face) in runs)
        {
            if (face.Equals(font.Typeface))
            {
                canvas.DrawText(seg, penX, baselineY, SKTextAlign.Left, font, paint);
                Rendering.PaintLog.Record(seg, penX, baselineY, font, SKTextAlign.Left);
                penX += font.MeasureText(seg);
                continue;
            }
            using var segmentFont = TextMeasure.SegmentFont(face, font.Size, weight);
            canvas.DrawText(seg, penX, baselineY, SKTextAlign.Left, segmentFont, paint);
            Rendering.PaintLog.Record(seg, penX, baselineY, segmentFont, SKTextAlign.Left);
            penX += segmentFont.MeasureText(seg);
        }
    }

    /// <summary>Where the list item's first line box sits, for an 'outside' marker (§12.5.1):
    /// how far the line box's left edge is in from the item's border-box left edge and its right
    /// edge in from the right one (§9.5 floats narrow the band; §16.1 'text-indent' narrows it
    /// too), and the top of the line box. Layout records it on the block container that owns the
    /// line (<see cref="LayoutNode.FirstLineEdges"/>, lane T's <c>7a044082</c>), or as the per-line
    /// bands of a block's own text (<see cref="LayoutNode.LineBands"/>); when the item holds no
    /// line itself the first in-flow block descendant that does supplies it. Failing that, the
    /// generated marker slot is the first inline box of the first line, and layout has put it
    /// where that line starts — but only where the content is aligned to the start edge (§16.2),
    /// since a centred, right or rtl line moves its content without moving its band.</summary>
    private static (float Left, float Right, float Top) FirstLineStart(LayoutNode node, BoxDimensions box, LayoutNode? markerSlot)
    {
        // §9.5: the item's own text records the band of each line it wrapped against.
        if (!string.IsNullOrEmpty(node.DisplayText) && node.LineBands is { Count: > 0 } bands)
            return (Math.Max(0f, bands[0].X), 0f, box.ContentBox.Top);

        // §12.5.1: the marker belongs to the item's first line box, wherever that line is. A
        // float pushes the band in (§9.5), so a marker measured from the item's own edge landed
        // under the float (c565-list-pos-001).
        if (FirstLineBand(node) is { } line)
        {
            // The band is relative to its owner's content box; express both edges as a distance
            // in from the item's border box, which is where the marker is placed from.
            var contentLeft = line.Owner.Box.ContentBox.Left;
            var contentTop = line.Owner.Box.ContentBox.Top;
            return (Math.Max(0f, contentLeft + line.Left - box.BorderBox.Left),
                    Math.Max(0f, box.BorderBox.Right - contentLeft - line.Right),
                    Math.Max(box.ContentBox.Top, contentTop + line.Top));
        }

        if (markerSlot is null) return (0f, 0f, box.ContentBox.Top);
        var top = Math.Max(box.ContentBox.Top, markerSlot.Box.ContentBox.Top);
        if (node.GetTextAlign() is TextAlign.Center or TextAlign.Right || node.GetDirection() == "rtl")
            return (0f, 0f, top);
        var indent = node.GetTextIndent(box.ContentBox.Width, node.GetFontSize());
        return (Math.Max(0f, markerSlot.Box.ContentBox.Left - box.ContentBox.Left - indent), 0f, top);
    }

    /// <summary>The baseline of the item's first line box, its own or its first in-flow block
    /// descendant's; null when layout recorded none.</summary>
    private static float? FirstLineBaseline(LayoutNode node) =>
        node.FirstLineEdges is { } own ? node.Box.ContentBox.Top + own.Baseline
        : FirstLineBand(node) is { Owner: { FirstLineEdges: { } edges } owner } ? owner.Box.ContentBox.Top + edges.Baseline
        : null;

    /// <summary>The band of the first line box the item's first IN-FLOW BLOCK DESCENDANT holds:
    /// its owner (the block container whose content box the X/Y are relative to), the line's left
    /// and right edges, and its top (§9.4.2). The item's own line is not read from here: §12.5.1
    /// places its marker against the principal box, and the -014 assert states that a float the
    /// item itself holds leaves the marker's position alone.</summary>
    private static (LayoutNode Owner, float Left, float Right, float Top)? FirstLineBand(LayoutNode node)
    {
        foreach (var child in node.Children)
        {
            if (child.GetDisplay() is DisplayType.None or DisplayType.Inline or DisplayType.InlineBlock) continue;
            if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            if (child.GetFloat() != FloatType.None) continue;
            if (child.TagName is "#pseudo-marker" or "#text") continue;
            if (child.FirstLineEdges is { } edges) return (child, edges.BandLeft, edges.BandRight, edges.Top);
            // §9.5/§16.1: a block's own text records the band of each line it wrapped against.
            if (child.LineBands is { Count: > 0 } own && !string.IsNullOrEmpty(child.DisplayText))
                return (child, own[0].X, own[0].X + own[0].Width, 0f);
            if (FirstLineBand(child) is { } found) return found;
        }
        return null;
    }

    private static string? GetMarkerText(ListStyleType type, LayoutNode node)
    {
        var index = GetOrderedIndex(node);
        // All text marker styles take the "." suffix and share the §4.3.1 counter-style
        // table with the content property; the bullets return null and draw as glyphs.
        var style = type switch
        {
            ListStyleType.Decimal => "decimal",
            ListStyleType.DecimalLeadingZero => "decimal-leading-zero",
            ListStyleType.LowerAlpha => "lower-alpha",
            ListStyleType.UpperAlpha => "upper-alpha",
            ListStyleType.LowerRoman => "lower-roman",
            ListStyleType.UpperRoman => "upper-roman",
            ListStyleType.LowerGreek => "lower-greek",
            ListStyleType.Armenian => "armenian",
            ListStyleType.Georgian => "georgian",
            ListStyleType.Hebrew => "hebrew",
            ListStyleType.Hiragana => "hiragana",
            ListStyleType.HiraganaIroha => "hiragana-iroha",
            ListStyleType.Katakana => "katakana",
            ListStyleType.KatakanaIroha => "katakana-iroha",
            ListStyleType.CjkIdeographic => "cjk-ideographic",
            _ => null,
        };
        return style is null ? null : Layout.CssCounterStyles.Format(index, style) + ".";
    }

    /// <summary>§12.4/§12.6.2 (ruling 18): a generated box whose content is one
    /// <c>counter(…, square)</c> paints the list marker's figure where its glyph
    /// sits, placed as an inside marker's figure is in its slot, so <c>counter(c, square)</c>
    /// renders the same square as <c>list-style-type: square</c> (content-counter-004).</summary>
    private static bool TryPaintCounterBullet(SKCanvas canvas, LayoutNode node, SKFont font, SKPaint paint)
    {
        if (!node.TagName.StartsWith("#pseudo-", StringComparison.Ordinal) ||
            Parser.CounterBulletOf(node) is not { } style) return false;
        var type = style switch
        {
            "disc" => ListStyleType.Disc,
            "circle" => ListStyleType.Circle,
            _ => ListStyleType.Square,
        };
        var slot = node.Box.ContentBox;
        DrawBulletMarker(canvas, type, slot.Left + font.Size * 0.3f, slot.Top + font.Size * 0.55f, font.Size, paint);
        // The paint log records the box's text (the counter's U+25AA), which the figure shows.
        Rendering.PaintLog.Record(node.RenderedText(), slot.Left, slot.Top - font.Metrics.Ascent, font, SKTextAlign.Left);
        return true;
    }

    private static void DrawBulletMarker(SKCanvas canvas, ListStyleType type, float cx, float cy, float fontSize, SKPaint paint)
    {
        // CSS 2.1 §12.6.2 defines the bullet styles as a filled circle, a hollow circle and a
        // filled square; it does not fix their size. 0.2em is the disc's visible diameter in the
        // common UI fonts, and the cap keeps a marker next to 85px text a bullet rather than a
        // banner (the 'inside' marker of list-style-position-003/008/009).
        var radius = Math.Min(fontSize * 0.2f, 11f);
        switch (type)
        {
            case ListStyleType.Disc:
                canvas.DrawCircle(cx, cy, radius, paint);
                break;
            case ListStyleType.Circle:
                using (var strokePaint = new SKPaint { Color = paint.Color, Style = SKPaintStyle.Stroke, StrokeWidth = 1f, IsAntialias = true })
                    canvas.DrawCircle(cx, cy, radius, strokePaint);
                break;
            case ListStyleType.Square:
                canvas.DrawRect(cx - radius, cy - radius, radius * 2, radius * 2, paint);
                break;
        }
    }


    private static bool IsInsideOrderedList(LayoutNode node)
    {
        var p = node.Parent;
        while (p != null)
        {
            if (p.TagName == "OL") return true;
            if (p.TagName == "UL") return false;
            p = p.Parent;
        }
        return false;
    }

    private static int GetOrderedIndex(LayoutNode node)
    {
        // CSS 2.1 §12.4: the marker's ordinal is the 'list-item' counter — the parser
        // implicitly resets it at the list and increments it per item, and an author's
        // `counter-reset: list-item -3` participates (list-style-type-017's negative numbers
        // and counter-reset-increment-002). The list is read at paint time so a script-set
        // 'reversed'/'value' or an appended item renumbers immediately.
        return Layout.CssCounterStyles.ListItemIndex(node);
    }

    /// <summary>The width of line <paramref name="index"/>'s float band, or <paramref name="fallback"/>
    /// when the run has none.</summary>
    private static float LineBandWidth(List<(float X, float Width)>? bands, int index, float fallback)
        => bands is { Count: > 0 } ? bands[Math.Min(index, bands.Count - 1)].Width : fallback;

    /// <summary>True when the node or an ancestor is a float placed directly in a block
    /// container (CSS 2.1 §5.12.1: such a float is not part of the block's first formatted
    /// line, so ::first-line does not style it, first-line-floats-001/003/004). A float nested
    /// in an INLINE element inherits through that inline, which is itself on the first line and
    /// takes the ::first-line styles: `div > span > span[float]` paints in the first-line
    /// colour (first-line-floats-002).</summary>
    private static bool DescendsFromFloat(LayoutNode node)
    {
        for (var n = node; n is not null && n.TagName != "HTML"; n = n.Parent)
            if (n.GetFloat() != FloatType.None &&
                !(n.Parent is { } host && !host.TagName.StartsWith('#') && host.GetDisplay() == DisplayType.Inline))
                return true;
        return false;
    }

    /// <param name="lineAligned">True when <paramref name="x"/>/<paramref name="maxWidth"/>
    /// describe a rect the line assembler already positioned — the §16.2 align shift was
    /// applied there over the whole line box's items, so painting must not apply it again
    /// inside the rect. Block own-text sites keep the painter-side alignment: their rect is
    /// the block's raw content box and the painter is the only aligner.</param>
    private static void DrawWrappedText(SKCanvas canvas, LayoutNode node, string text,
                                        float x, float y, float maxWidth,
                                        SKFont font, SKPaint paint, bool lineAligned = false,
                                        float wordGap = 0f)
    {
        var whiteSpace = node.GetWhiteSpace();
        var textAlign = node.GetTextAlign();
        var textTransform = node.GetTextTransform();
        var letterSpacing = node.GetLetterSpacing(font.Size);
        // A justified line's share of the spare width (§16.2), found by layout for the whole line.
        var wordSpacing = node.GetWordSpacing(font.Size) + wordGap;
        var textIndent = node.GetTextIndent(maxWidth, font.Size);
        var autoCursor = !node.GetPointerEventsNone() && node.GetCursor() == CursorType.Auto;

        // ::first-line styles are resolved from the node or its parent block. CSS 2.1 §5.12.1:
        // they do not apply inside descendant floats — a float's content is not part of the
        // block's first formatted line, so `div:first-line` must not style a floated span's text.
        var firstLineStyles = BoxEngine.FirstLineStylesOf(node, out var firstLineAllLines);
        if (firstLineStyles is not null && DescendsFromFloat(node)) firstLineStyles = null;
        var firstLineTransform = firstLineStyles is null ? TextTransform.None : BoxEngine.FirstLineTransform(node);
        // §5.12.1: a ::first-line that sets the font, spacing or decorations paints the first
        // line with them — the same node layout broke and sized that line with
        // (TextMeasure.WrapTextWithFirstLine).
        var firstLineNode = firstLineStyles is null ? null : BoxEngine.FirstLineTextNode(node);
        using var firstLineFont = firstLineNode is null ? null : TextMeasure.CreateFont(firstLineNode);
        var (firstLineLetterSpacing, firstLineWordSpacing) =
            firstLineNode is null ? (0f, 0f) : TextMeasure.SpacingOf(firstLineNode);

        // Text-transform (§16.5) is already applied: every caller passes RenderedText or a
        // slice of it. Transforming again re-capitalized a word continued from an earlier
        // inline ('T<span>his</span>' painted 'THis', text-transform-cap-002).

        // Layout may have wrapped this text against a per-line band (text beside a float, CSS 2.1
        // §9.5). Painting has to use exactly the same bands or the lines break in different places
        // than they were measured.
        var bands = node.LineBands;
        // A ::first-line 'text-transform' re-breaks the first line with the transformed text,
        // exactly as layout measured it (BoxEngine's own-text wrap).
        var lines = TextMeasure.WrapTextWithFirstLine(text, firstLineTransform, node.GetLanguage(), maxWidth, font, whiteSpace,
                                          node.GetLineHeight(node.GetFontSize()), bands?.Select(b => b.Width).ToList(), node);
        // Layout has already decided that a fragment of spaces has its place in the line; wrapping it
        // alone would drop it, and with it the underline below (§16.3.1, c543-txt-decor-000).
        if (lineAligned && text.Length > 0 && text.All(c => c == ' ') && lines.All(l => l.Text.Length == 0))
        {
            var width = TextMeasure.MeasureLaidOut(text, font, node);
            var (height, ascent) = TextMeasure.NormalLineMetrics(text, font, node.GetLineHeight(node.GetFontSize()), node);
            if (width <= maxWidth + 0.1f) lines = [new TextLine(text, width, height, ascent)];
        }
        // §9.10 / UAX #9 §3.4: a wrapped bidi paragraph reorders LINE BY LINE — the break
        // positions come from the logical order, then each line box's content takes L1/L2 on
        // its own. Every line was painted in logical order (text-align-bidi-009/010).
        if (!lineAligned && lines.Count > 1 && node.BidiReordersByLine(text, maxWidth, font))
        {
            var visualLines = Layout.Bidi.ReorderLines(text, node.GetDirection() != "rtl", lines.Select(l => l.Text).ToList());
            lines = lines.Select((l, k) => l with { Text = visualLines[k] }).ToList();
        }

        // text-overflow: ellipsis — when overflow is clipped and only one line, truncate with "…"
        // Check node itself OR its parent block (text-overflow is non-inherited; inline children
        // get the visual effect from the nearest clipping ancestor).
        static bool HasEllipsisClip(LayoutNode n) =>
            n.IsTextOverflowEllipsis() && n.GetOverflow() != OverflowType.Visible;
        var useEllipsis = HasEllipsisClip(node)
            || (node.Parent != null && HasEllipsisClip(node.Parent));
        if (useEllipsis && lines.Count == 1 && lines[0].Width > maxWidth)
        {
            var (truncText, truncW) = TextMeasure.TruncateWithEllipsis(lines[0].Text, maxWidth, font);
            lines = [new TextLine(truncText, truncW, lines[0].Height, lines[0].Ascent)];
        }

        var lineY = y;
        var textShadow = node.GetTextShadow();
        var isFirstLine = true;

        var lastLineIndex = lines.Count - 1;
        var lastLineAlign = BoxEngine.LastLineAlign(node, textAlign);
        var lineIndex = -1;
        foreach (var line in lines)
        {
            lineIndex++;
            // The first line of a block whose ::first-line sets the font is set in that font.
            var headLine = isFirstLine && firstLineFont is not null;
            var lineNode = headLine ? firstLineNode! : node;
            var lineLetterSpacing = headLine ? firstLineLetterSpacing : letterSpacing;
            var lineBaseWordSpacing = headLine ? firstLineWordSpacing : wordSpacing;
            // Measure actual draw width accounting for letter-spacing
            var lineWidth = line.Width;
            if (lineLetterSpacing != 0f || lineBaseWordSpacing != 0f)
                lineWidth = MeasureWithSpacing(line.Text, headLine ? firstLineFont! : font, lineLetterSpacing,
                    lineBaseWordSpacing, node: lineNode);

            // text-align: justify — widen the inter-word gaps so every line except the last fills
            // the available width (CSS 2.1 §16.2). Last lines and single-word lines stay unmodified,
            // and so does pre/pre-wrap text: §16.2 forbids any justification from altering it.
            var lineWordSpacing = lineBaseWordSpacing;
            var justified = false;
            // §16.2 justifies a line to its LINE BOX's width. A '#text' node's own content box is
            // only the extent of its text (144.9px here), so measuring against it left every
            // justified line inside a block that also holds other inline content unstretched:
            // inline-formatting-context-018's div is 200px wide with 3px borders — a 194px line
            // box — and its first line stayed 142px of ink.
            // Layout has already stretched a line-positioned fragment (its wordGap).
            var justifyWidth = node.TagName == "#text" && node.Parent is { } textParent &&
                               textParent.Box.ContentBox.Width > 0f
                ? textParent.Box.ContentBox.Width : maxWidth;
            // §16.2 justifies every line but the last line OF THE BLOCK. This node's last line is
            // only that line when the block holds nothing after it on a later line: an atomic
            // inline that wrapped past it keeps the block going (inline-formatting-context-018's
            // 'justify' div: its own text is one line, the inline-table is line 2, and the text's
            // line stayed 142px wide against a 200px content box instead of stretching).
            var finalLine = lineIndex == lastLineIndex && !AtomicInlineFollowsOnALaterLine(node);
            if (!lineAligned && textAlign == TextAlign.Justify && whiteSpace is not (WhiteSpace.Pre or WhiteSpace.PreWrap)
                && !finalLine && lineWidth < LineBandWidth(bands, lineIndex, justifyWidth))
            {
                var gaps = line.Text.Count(c => c == ' ');
                if (gaps > 0)
                {
                    lineWordSpacing = lineBaseWordSpacing + (LineBandWidth(bands, lineIndex, justifyWidth) - lineWidth) / gaps;
                    justified = true;
                }
            }

            // Compute x offset for text-align, within this line's own band when floats gave it
            // one. A line-positioned fragment skips both this shift and the band re-anchor: its
            // rect IS the final line position (see the lineAligned parameter).
            var lineX0 = x;
            var lineMaxW = maxWidth;
            if (!lineAligned && bands is { Count: > 0 })
            {
                var band = bands[Math.Min(lineIndex, bands.Count - 1)];
                lineX0 = x + band.X;
                lineMaxW = band.Width;
            }
            // CSS 2.1 §16.2 / CSS Text 3 §7.1: a 'justify' line that is not stretched (the last
            // line, a single word, nowrap, or pre/pre-wrap text) aligns to the START edge — the
            // right edge under 'direction: rtl' (text-align-white-space-005..008).
            // CSS Text 3 §7.2: the block's last line takes 'text-align-last'.
            var drawX = lineAligned ? lineX0 : (lineIndex == lastLineIndex && !AtomicInlineFollowsOnALaterLine(node) ? lastLineAlign : textAlign) switch
            {
                TextAlign.Center => lineX0 + (lineMaxW - lineWidth) / 2f,
                TextAlign.Right => lineX0 + lineMaxW - lineWidth,
                TextAlign.Justify when !justified && node.GetDirection() == "rtl" => lineX0 + lineMaxW - lineWidth,
                _ => lineX0,
            };

            // A justified line visually spans the full width (used for underline/strike extents).
            var drawnWidth = justified ? LineBandWidth(bands, lineIndex, justifyWidth) : lineWidth;

            // Apply text-indent on first line. A line-positioned slice (lineAligned) already
            // sits where layout indented its line (§16.1): shifting it again indented the first
            // line of every inline text node, not just the block's first line. Under 'direction:
            // rtl' the indent sits at the right (start) edge: layout already took it off the
            // first line's band (LineBands), so the start-aligned line ends that far left of the
            // right edge with no shift here (§16.1).
            if (isFirstLine && textIndent != 0f && !lineAligned && node.GetDirection() != "rtl")
            {
                drawX += textIndent;
            }

            // SkiaSharp draws at baseline; add ascent to convert top→baseline. The baseline
            // snaps to a whole DEVICE pixel, as browsers place glyph runs: a line box at a
            // fractional y (a 17.875px paragraph above it) otherwise blended every glyph edge,
            // so Ahem squares never matched a reference built from pixel-aligned images
            // (c5502-imrgn-r-003's "HI").
            var baseline = SnapToDevicePixelY(canvas, lineY + line.Ascent);

            // Determine paint/font for this line (::first-line override)
            var linePaint = paint;
            var lineFont = font;
            SKPaint? tempPaint = null;
            SKFont? tempFont = null;

            if (headLine)
            {
                lineFont = firstLineFont!;
                if (firstLineStyles!.TryGetValue("color", out var headColor))
                {
                    tempPaint = new SKPaint { Color = Rendering.SvgRenderer.ParseColor(headColor), IsAntialias = true };
                    linePaint = tempPaint;
                }
            }
            else if ((isFirstLine || firstLineAllLines) && firstLineStyles != null)
            {
                tempPaint = new SKPaint { Color = paint.Color, IsAntialias = true };
                if (firstLineStyles.TryGetValue("color", out var flColor))
                    tempPaint.Color = Rendering.SvgRenderer.ParseColor(flColor);
                if (firstLineStyles.TryGetValue("font-weight", out var flWeight) && flWeight == "bold")
                {
                    var tf = font.Typeface;
                    var boldTf = SKTypeface.FromFamilyName(tf.FamilyName, (int)SKFontStyleWeight.Bold,
                        (int)tf.FontStyle.Width, tf.FontStyle.Slant) ?? tf;
                    tempFont = new SKFont(boldTf, font.Size);
                    lineFont = tempFont;
                }
                if (firstLineStyles.TryGetValue("font-size", out var flSize))
                {
                    if (flSize.EndsWith("em") && float.TryParse(flSize[..^2],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var em))
                    {
                        tempFont?.Dispose();
                        tempFont = new SKFont(lineFont.Typeface, font.Size * em);
                        lineFont = tempFont;
                    }
                }
                linePaint = tempPaint;
            }

            // §15.6 'font-variant: small-caps': lowercase letters synthesize to small capitals.
            var smallCaps = IsSmallCaps(lineNode);
            // §15.5 italic synthesis: the face resolved upright while the node requested
            // italic — skew the glyph runs (the oblique every browser falls back to).
            var synthItalic = SynthesizesItalic(lineNode, lineFont);
            IDisposable? synthLog = null;
            if (synthItalic)
            {
                canvas.Save();
                canvas.Translate(drawX, baseline);
                canvas.Skew(-0.25f, 0f);
                // The runs now draw at the transform's local origin in an upright face; the
                // paint log must still read their true page position and the slant actually
                // drawn, or every judge that filters runs by position or style misreads a
                // synthesized-oblique line (font-matching-rule-014's slanted box).
                synthLog = Rendering.PaintLog.TransformedDraw(drawX, baseline, slanted: true);
            }
            var runX = synthItalic ? 0f : drawX;
            var runY = synthItalic ? 0f : baseline;
            // §16.6.1: tab stops are measured from the containing block's starting content edge.
            var tabOriginX = drawX;
            if (lineAligned && line.Text.IndexOf('\t') >= 0)
            {
                for (var a = node.Parent; a is not null; a = a.Parent)
                {
                    if (!a.TagName.StartsWith('#') && a.GetDisplay() != DisplayType.Inline)
                    {
                        tabOriginX = a.Box.ContentBox.Left;
                        break;
                    }
                }
            }
            var runTabOriginX = synthItalic ? tabOriginX - drawX : tabOriginX;
            // §E.2 painting order: a decoration paints before the glyphs of its text, so a
            // descender overlaps the underline it runs through (painting-order-underline-001: the
            // red 'p' descenders must cover the div's red underline, leaving only green).
            DrawTextDecorations(canvas, lineNode, lineFont, linePaint.Color, lineY + line.Ascent, drawX, drawnWidth);

            // text-shadow drawn before (behind) the main text
            if (textShadow.HasValue)
            {
                var ts = textShadow.Value;
                var sigma = ts.Blur / 2f;
                using var sp = new SKPaint
                {
                    Color = ts.Color,
                    IsAntialias = true,
                    MaskFilter = sigma > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma) : null,
                };
                if (smallCaps)
                    DrawTextSmallCaps(canvas, line.Text, runX + ts.OffsetX, runY + ts.OffsetY, lineFont, sp, lineLetterSpacing, lineWordSpacing);
                else
                    DrawTextWithSpacing(canvas, line.Text, runX + ts.OffsetX, runY + ts.OffsetY, lineFont, sp, lineLetterSpacing, lineWordSpacing, runTabOriginX + ts.OffsetX, lineNode);
            }

            // ::first-letter is not handled here: the Parser splits it into a real inline box
            // (#pseudo-first-letter) so it takes part in layout, and it paints as ordinary inline
            // content through this same routine.
            if (smallCaps)
                DrawTextSmallCaps(canvas, line.Text, runX, runY, lineFont, linePaint, lineLetterSpacing, lineWordSpacing);
            else
                DrawTextWithSpacing(canvas, line.Text, runX, runY, lineFont, linePaint, lineLetterSpacing, lineWordSpacing, runTabOriginX, lineNode);
            if (synthItalic)
            {
                canvas.Restore();
                synthLog?.Dispose();
            }
            // §18.1 'auto': the UA picks the cursor by context — a text cursor over text. The
            // fragment's region only informs the cursor lookup (clicks and hover skip it).
            if (autoCursor && !string.IsNullOrWhiteSpace(line.Text))
                _hitRegions.Add(new HitRegion(new SKRect(drawX, lineY, drawX + drawnWidth, lineY + line.Height),
                    CursorType.Text, NodeKey: node.NodeKey) { CursorOnly = true });

            isFirstLine = false;
            tempPaint?.Dispose();
            tempFont?.Dispose();
            lineY += line.Height;
        }
    }

    /// <summary>Whether an atomic inline (inline-block/inline-table/inline-flex, or a replaced
    /// element) follows this node in its block on a LATER line — the condition for this node's
    /// last line not being the block's last line (§16.2). Content that shares the line does not
    /// count: the gaps are widened at draw time only, so stretching them would run the text under
    /// the following box.</summary>
    private static bool AtomicInlineFollowsOnALaterLine(LayoutNode node)
    {
        if (node.Parent is not { } parent) return false;
        var seen = false;
        var lastLineBottom = node.Box.BorderBox.Bottom;
        foreach (var child in parent.Children)
        {
            if (!seen) { if (ReferenceEquals(child, node)) seen = true; continue; }
            if (child.GetDisplay() == DisplayType.None) continue;
            if (child.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            if (child.GetFloat() != FloatType.None) continue;
            var atomic = child.TagName == "IMG" || (!child.TagName.StartsWith('#') &&
                child.GetDisplay() is DisplayType.InlineBlock or DisplayType.InlineTable or DisplayType.InlineFlex);
            if (!atomic) continue;
            if (child.Box.BorderBox.Top >= lastLineBottom - 1f) return true;
        }
        return false;
    }

    /// <summary>CSS 2.1 §16.3.1: draws the underline, overline and line-through of every box
    /// whose 'text-decoration' reaches this run (<see cref="StyleExtensions.DecoratingBoxes"/>).
    /// A decoration "must be derived from the 'color' property value of the element on which
    /// 'text-decoration' is set", and it is that element's line: its own font gives the position
    /// and thickness, about its own baseline, so it runs straight across descendants of other
    /// sizes and colours (text-decoration-070/-color-002/-thickness-001/-position-001). A
    /// descendant shifted by 'vertical-align: sub/super/&lt;length&gt;' leaves the line at the
    /// decorating box's baseline (text-decoration-va-sub-super-001); under the other non-baseline
    /// values the run's own baseline stands in for it. The run's own decorations keep its font and
    /// paint (a ::first-line colour included).</summary>
    private static void DrawTextDecorations(SKCanvas canvas, LayoutNode node, SKFont runFont, SKColor runColor,
                                            float baseline, float x, float width)
    {
        var owners = node.DecoratingBoxes();
        if (owners.Count == 0 || width <= 0f) return;
        var drawn = new HashSet<(string, uint, int, int)>();
        foreach (var owner in owners)
        {
            var self = ReferenceEquals(owner, node);
            using var ownerFont = self ? null : TextMeasure.CreateFont(owner);
            var font = ownerFont ?? runFont;
            // §16.3.1 gives the line the decorating box's 'color'. A page may state the colour
            // outright with the 'text-decoration-color' extension instead (content-070's
            // reference makes an 'ins' underline black over green text) — that is the colour it
            // declares, and where it is absent or 'currentColor' the box's own 'color' stands.
            var color = owner.GetTextDecorationColor() ?? (self ? runColor : owner.GetColor());
            // Snapped like the glyphs' own baseline, but only once the shift is taken off: a run
            // raised by a fraction of a pixel drew its part of the line a pixel lower than its
            // neighbours' (text-decoration-087).
            var ownerBaseline = SnapToDevicePixelY(canvas, self ? baseline : baseline - BaselineDrop(node, owner));
            var metrics = font.Metrics;
            var thickness = Math.Max(metrics.UnderlineThickness ?? 1f, 1f);
            void Line(string kind, float y)
            {
                // A decoration is a solid rectangle on the device pixel grid — the font's
                // underline thickness, centred on the font's position — not an antialiased
                // hairline: a 4.7px 64px-font 'overline' at a fractional y blended into #bfbfbf
                // rows and read as a grey line rather than the black one the test states
                // (text-decoration-position-001).
                var m = canvas.TotalMatrix;
                var scaleY = m.ScaleY == 0f ? 1f : MathF.Abs(m.ScaleY);
                var deviceThickness = MathF.Round(thickness * scaleY);
                if (deviceThickness < 1f) deviceThickness = 1f;
                var top = SnapToDevicePixelY(canvas, y - thickness / 2f);
                var height = deviceThickness / scaleY;
                if (!drawn.Add((kind, (uint)color, (int)MathF.Round(top * 8f), (int)deviceThickness))) return;
                using var lp = new SKPaint { Color = color, IsAntialias = false };
                canvas.DrawRect(new SKRect(x, top, x + width, top + height), lp);
            }
            if (owner.HasOwnDecoration("underline"))
                Line("underline", ownerBaseline + (metrics.UnderlinePosition ?? font.Size * 0.1f));
            // 'overline': a line above the text, at the top of the font's ascent.
            if (owner.HasOwnDecoration("overline"))
                Line("overline", ownerBaseline - TextMeasure.LayoutVerticalMetrics(font).Ascent);
            if (owner.HasOwnDecoration("line-through"))
                Line("line-through", ownerBaseline - font.Size * 0.3f);
        }
    }

    /// <summary>How far <paramref name="node"/>'s baseline lies below <paramref name="owner"/>'s:
    /// the 'sub'/'super'/&lt;length&gt;/&lt;percentage&gt; shifts of the inline boxes between them,
    /// as line layout applies them (§10.8.1). 0 when one of them aligns any other way
    /// (top, bottom, middle, text-top, text-bottom), whose shift depends on the line.</summary>
    private static float BaselineDrop(LayoutNode node, LayoutNode owner)
    {
        var drop = 0f;
        for (var n = node; n is not null && !ReferenceEquals(n, owner); n = n.SplitFrom ?? n.Parent)
        {
            if (n.TagName.StartsWith('#')) continue;
            switch (n.GetVerticalAlign())
            {
                case VerticalAlignType.Baseline: break;
                case VerticalAlignType.Sub: drop += Layout.BoxEngine.ParentFontSize(n) * Layout.BoxEngine.SubShiftEm; break;
                case VerticalAlignType.Super: drop -= Layout.BoxEngine.ParentFontSize(n) * Layout.BoxEngine.SuperShiftEm; break;
                case VerticalAlignType.Length or VerticalAlignType.Percentage: drop -= n.GetVerticalAlignOffset(); break;
                default: return 0f;
            }
        }
        return drop;
    }

    /// <summary>A hit region showing <paramref name="cursorNode"/>'s cursor (CSS 2.1 §18.1),
    /// including the url() image a custom cursor loaded.</summary>
    private static HitRegion CursorRegion(SKRect bounds, LayoutNode cursorNode, string? href = null, Guid nodeKey = default)
    {
        var (type, image) = cursorNode.GetCursorSpec();
        return new HitRegion(bounds, type, href, nodeKey) { CursorImage = image };
    }

    /// <summary>Draws text with custom letter-spacing and word-spacing.</summary>
    /// <summary>Rounds a y coordinate to the nearest whole device pixel under the canvas's
    /// current transform (translation and scale only; any other transform leaves it as is).</summary>
    private static float SnapToDevicePixelY(SKCanvas canvas, float y)
    {
        var m = canvas.TotalMatrix;
        if (m.SkewX != 0 || m.SkewY != 0 || m.ScaleY == 0 || m.Persp0 != 0 || m.Persp1 != 0) return y;
        var device = y * m.ScaleY + m.TransY;
        return (MathF.Round(device) - m.TransY) / m.ScaleY;
    }

    private static void DrawTextWithSpacing(SKCanvas canvas, string text, float x, float y,
                                            SKFont font, SKPaint paint, float letterSpacing, float wordSpacing,
                                            float? tabOriginX = null, LayoutNode? node = null)
    {
        // Unicode §5.21: a default-ignorable character paints nothing and
        // does not advance, exactly as TextMeasure measured it (an RLM is no .notdef box).
        var visible = TextMeasure.WithoutInvisibleMarks(text);
        if (!ReferenceEquals(visible, text))
        {
            // The paint log keeps the laid-out string; only the ink loses the invisible marks.
            Rendering.PaintLog.Record(text, x, y, font, SKTextAlign.Left);
            if (visible.Length > 0)
                using (Rendering.PaintLog.Suspend())
                    DrawTextWithSpacing(canvas, visible, x, y, font, paint, letterSpacing, wordSpacing, tabOriginX, node);
            return;
        }
        if (text.IndexOf('\t') >= 0)
        {
            // CSS 2.1 §16.6.1: tabs render as a horizontal shift to the next 8-space tab stop
            // measured from the containing block's starting content edge.
            Rendering.PaintLog.Record(text, x, y, font, SKTextAlign.Left);
            var originX = tabOriginX ?? x;
            var tabX = x;
            var start = 0;
            while (start <= text.Length)
            {
                var tab = text.IndexOf('\t', start);
                var seg = tab < 0 ? text[start..] : text[start..tab];
                if (seg.Length > 0)
                {
                    DrawTextWithSpacing(canvas, seg, tabX, y, font, paint, letterSpacing, wordSpacing, node: node);
                    tabX += MeasureWithSpacing(seg, font, letterSpacing, wordSpacing, node: node);
                }
                if (tab < 0) break;
                tabX = originX + TextMeasure.NextTabStop(tabX - originX, font);
                start = tab + 1;
            }
            return;
        }

        // §15.3 per-character fallback: characters the primary face lacks draw in the face that
        // renders them, advancing exactly as <see cref="TextMeasure.MeasureWithSpacing"/> measured.
        if (node is not null && letterSpacing == 0f && wordSpacing == 0f)
        {
            var runs = TextMeasure.MixedRuns(text, font, node);
            if (runs.Count == 0) return;
            if (runs.Count > 1 || !runs[0].Face.Equals(font.Typeface))
            {
                Rendering.PaintLog.Record(text, x, y, font, SKTextAlign.Left);
                var weight = TextMeasure.ComputedFontWeight(node);
                var curX = x;
                foreach (var (seg, face) in runs)
                {
                    using var segmentFont = TextMeasure.SegmentFont(face, font.Size, weight);
                    canvas.DrawText(seg, curX, y, SKTextAlign.Left, segmentFont, paint);
                    curX += segmentFont.MeasureText(seg);
                }
                return;
            }
            canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
            Rendering.PaintLog.Record(text, x, y, font, SKTextAlign.Left);
            return;
        }

        if (letterSpacing == 0f && wordSpacing == 0f)
        {
            canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
            Rendering.PaintLog.Record(text, x, y, font, SKTextAlign.Left);
            return;
        }

        Rendering.PaintLog.Record(text, x, y, font, SKTextAlign.Left);
        var runsSpaced = node is null ? null : TextMeasure.MixedRuns(text, font, node);
        var curXSpaced = x;
        if (runsSpaced is not null && runsSpaced.Count == 0) return;
        if (runsSpaced is not null && (runsSpaced.Count > 1 || !runsSpaced[0].Face.Equals(font.Typeface)))
        {
            var weight = TextMeasure.ComputedFontWeight(node!);
            foreach (var (seg, face) in runsSpaced)
            {
                using var segmentFont = TextMeasure.SegmentFont(face, font.Size, weight);
                foreach (var ch in seg)
                {
                    var s = ch.ToString();
                    canvas.DrawText(s, curXSpaced, y, SKTextAlign.Left, segmentFont, paint);
                    curXSpaced += segmentFont.MeasureText(s) + letterSpacing;
                    if (ch is ' ' or '\u00A0') curXSpaced += wordSpacing;
                }
            }
            return;
        }
        foreach (var ch in text)
        {
            var s = ch.ToString();
            canvas.DrawText(s, curXSpaced, y, SKTextAlign.Left, font, paint);
            curXSpaced += font.MeasureText(s) + letterSpacing;
            if (ch is ' ' or '\u00A0') curXSpaced += wordSpacing;
        }
    }

    /// <summary>True when <c>font-variant: small-caps</c> (§15.6) — lowercase letters render
    /// as small capitals.</summary>
    public static bool IsSmallCaps(LayoutNode node)
    {
        var raw = node.TryResolveStyle("font-variant", out var ov) ? ov : node.Style.GetPropertyValueSafe("font-variant");
        return raw.Trim().Equals("small-caps", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the node requests italic/oblique but the resolved face is upright —
    /// Skia matched the closest face without synthesizing, and §15.5's oblique synthesis is
    /// ours to paint: a skew around the glyph runs (advances unchanged, outline slanted).</summary>
    private static bool SynthesizesItalic(LayoutNode node, SKFont font)
    {
        if (!node.GetFontItalic()) return false;
        return font.Typeface.FontStyle.Slant == SKFontStyleSlant.Upright;
    }

    /// <summary>Synthesized small-caps drawing (§15.6): capitals and non-letters draw at the
    /// full size, LOWERCASE letters draw UPPERCASED at 0.75em on the same baseline — the
    /// synthesis every engine falls back to when the face carries no real small-caps glyphs.
    /// The reference graph of the font-variant-applies-to family turns on exactly this
    /// visible difference (its != edge requires small-caps text to differ from plain).</summary>
    private static void DrawTextSmallCaps(SKCanvas canvas, string text, float x, float y,
                                          SKFont font, SKPaint paint, float letterSpacing, float wordSpacing)
    {
        // Unicode §5.21: default-ignorable characters paint nothing and do not advance.
        text = TextMeasure.WithoutInvisibleMarks(text);
        using var smallFont = TextMeasure.SmallCapsFont(font);
        var curX = x;
        foreach (var (run, lower) in TextMeasure.SmallCapsRuns(text))
        {
            var runFont = lower ? smallFont : font;
            if (letterSpacing == 0f && wordSpacing == 0f)
            {
                canvas.DrawText(run, curX, y, SKTextAlign.Left, runFont, paint);
                curX += runFont.MeasureText(run);
                continue;
            }
            foreach (var ch in run)
            {
                var s = ch.ToString();
                canvas.DrawText(s, curX, y, SKTextAlign.Left, runFont, paint);
                curX += runFont.MeasureText(s) + letterSpacing;
                if (ch is ' ' or '\u00A0') curX += wordSpacing;
            }
        }
    }

    /// <summary>Measures text width including letter-spacing and word-spacing. Shared with layout
    /// (<see cref="TextMeasure.MeasureWithSpacing"/>) so the two agree on how wide the text is.</summary>
    /// <summary>The width a laid-out line slice paints its text in: never narrower than the
    /// slice's own text. Layout trims the end-of-line collapsible space off a fragment's rect
    /// (§16.6.1: the inline box does not reach over it), but the slice is already one line, so
    /// re-wrapping its spaced text into the trimmed rect would split it and strip the leading
    /// space of " d " (table-anonymous-objects-177). Only a slice whose text fits the rect once
    /// its trailing spaces are dropped is widened.</summary>
    private static float SliceWidth(LayoutNode node, string text, SKFont font, float rectWidth)
    {
        if (text.Length == 0 || !char.IsWhiteSpace(text[^1])) return rectWidth;
        var shown = text; // already transformed (RenderedText or a slice of it)
        var (ls, ws) = (node.GetLetterSpacing(font.Size), node.GetWordSpacing(font.Size));
        // Only the trimmed space is given back: text wider than its rect without it still wraps.
        if (MeasureWithSpacing(shown.TrimEnd(), font, ls, ws, node: node) > rectWidth + 0.5f) return rectWidth;
        return Math.Max(rectWidth, MeasureWithSpacing(shown, font, ls, ws, node: node));
    }

    private static float MeasureWithSpacing(string text, SKFont font, float letterSpacing, float wordSpacing,
        LayoutNode? node = null)
        => TextMeasure.MeasureWithSpacing(text, font, letterSpacing, wordSpacing, node: node);
}
