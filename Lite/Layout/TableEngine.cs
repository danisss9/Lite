using AngleSharp.Css;
using Lite.Extensions;
using Lite.Models;
using SkiaSharp;

namespace Lite.Layout;

/// <summary>
/// Lays out CSS tables: TABLE, TR, TD/TH.
/// Supports colspan and rowspan via a 2D grid placement model.
///   - Column widths: explicit px width on any cell (colspan=1) wins; remaining columns share space evenly.
///   - Row heights: max cell outer height per row, cells with rowspan stretch across multiple rows.
/// </summary>
internal static class TableEngine
{
    /// <summary>Returns true if the table uses border-collapse: collapse.</summary>
    internal static bool IsBorderCollapse(LayoutNode table)
    {
        var raw = table.TryResolveStyle("border-collapse", out var ov)
            ? ov : table.Style.GetPropertyValueSafe("border-collapse");
        return raw?.Trim() == "collapse";
    }

    /// <summary>
    /// Returns the border-spacing value in px. CSS 2.1 §17.6.1 gives 'border-spacing' an initial
    /// value of 0; the familiar 2px comes from the HTML UA stylesheet's <c>table { border-spacing:
    /// 2px }</c>, which matches the TABLE *element* only. A box that is merely
    /// <c>display: table</c> (including an anonymous table box, or a <c>::after</c> with
    /// <c>display:table</c>) therefore gets 0 — defaulting it to 2px indents its content.
    /// </summary>
    internal static (float Horizontal, float Vertical) GetBorderSpacing(LayoutNode table)
    {
        var uaDefault = table.TagName == "TABLE" ? 2f : 0f;
        var raw = table.TryResolveStyle("border-spacing", out var ov)
            ? ov : table.Style.GetPropertyValueSafe("border-spacing");
        if (string.IsNullOrWhiteSpace(raw)) return (uaDefault, uaDefault);
        var tokens = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var fontSize = table.GetFontSize();
        // §4.3.2: 'ex' is the x-height of the element's own font (Ahem's is 0.8em), not the
        // unscoped 0.5em approximation.
        using var fontScope = CssUnits.ForFont(table);
        bool Length(string token, out float px)
        {
            px = 0;
            return !token.Contains('%') && CssUnits.TryParse(token, fontSize, 0, 0, 0, out px) && float.IsFinite(px) && px >= 0;
        }
        // The whole declaration is invalid if either component is invalid.
        if (tokens.Length is < 1 or > 2 || !Length(tokens[0], out var horizontal)) return (uaDefault, uaDefault);
        if (tokens.Length == 1) return (horizontal, horizontal);
        return Length(tokens[1], out var vertical) ? (horizontal, vertical) : (uaDefault, uaDefault);
    }

    public static float LayoutTable(
        LayoutNode table,
        float contentX, float contentY,
        float contentW,
        float viewportW, float viewportH,
        float percentHeightBasis = 0f)
    {
        // §10.3.7 / §10.6.4: an abs-pos child of the table needs a static position (6.D).
        BoxEngine.RecordTableStaticPositions(table, contentX, contentY, contentW);
        var rows = CollectRows(table);
        if (rows.Count == 0) return LayoutCaptionsOnly(table, contentX, contentY, contentW, viewportW, viewportH);

        var collapse = IsBorderCollapse(table);
        var (spacing, verticalSpacing) = collapse ? (0f, 0f) : GetBorderSpacing(table);

        // Build 2D grid placement with colspan/rowspan support
        var placements = BuildGrid(rows, out var colCount, out var rowCount, IsRtl(table));
        if (colCount == 0) return LayoutCaptionsOnly(table, contentX, contentY, contentW, viewportW, viewportH);

        // §17.5.1: 'visibility: collapse' on a column/column-group removes that column from
        // the rendering — the cells occupying it (all of whose columns are collapsed) paint
        // nothing. The mapping is structural, not DOM-hierarchical: the cells live in rows,
        // not under the collapsed group, so the flag is set from the grid here.
        var collapsedColumns = CollapsedColumnIndices(table);
        if (IsRtl(table))
            collapsedColumns = collapsedColumns.Select(c => colCount - 1 - c).ToHashSet();
        // Set on every layout: a column a script shows again brings its cells back.
        foreach (var p in placements)
        {
            p.Cell.CollapsedByColumn = Enumerable.Range(p.Col, p.ColSpan).All(collapsedColumns.Contains);
            p.Cell.CollapsedColumnClip = p.Cell.CollapsedRowClip = null;
        }
        // §17.5.5: "If a row or column is collapsed, ... it is removed from the display, and the
        // space it would normally occupy is made available for other content": the columns after
        // it move left over its width and spacing. Cells are measured at their full span width;
        // a spanning cell's content keeps that layout and is clipped where it meets the collapsed
        // column (column-visibility-004: the 'P' after a collapsed column's 'F' sat a column right).
        var cols = collapsedColumns.Count > 0 ? collapsedColumns : null;

        var colWidths = IsFixedLayout(table)
            ? ComputeFixedColumnWidths(table, placements, colCount, contentW - spacing * (colCount + 1), viewportH)
            : ComputeColumnWidths(table, placements, colCount, contentW - spacing * (colCount + 1), viewportW, viewportH);
        // An auto-width table was sized without its collapsed columns (MeasureTableContentWidths),
        // so the columns are distributed over that width plus the collapsed columns' own: the
        // visible ones keep the widths they would have, and the collapsed ones then drop out.
        var whole = collapsedColumns.Count > 0 && !IsFixedLayout(table) && table.IsAutoWidth()
            ? MeasureTableContentWidths(table, contentW, viewportH, withCollapsed: true).SumMax : 0f;
        if (whole > 0f && contentW >= MeasureTableContentWidths(table, contentW, viewportH).SumMax - 0.5f)
            colWidths = ComputeColumnWidths(table, placements, colCount, whole - spacing * (colCount + 1), viewportW, viewportH);
        else if (whole > 0f)
            for (var pass = 0; pass < 2; pass++)
            {
                var extra = collapsedColumns.Sum(c => colWidths[c] + spacing);
                if (extra <= 0f) break;
                colWidths = ComputeColumnWidths(table, placements, colCount,
                    contentW + extra - spacing * (colCount + 1), viewportW, viewportH);
            }
        var rowHeights = new float[rowCount];

        // Caption (CSS 2.1 §17.4): a block spanning the table width, placed above (default) or
        // below the table box per caption-side. The caption box and the table box are siblings
        // in the wrapper, so the caption sits at the table's BORDER box top and spans its
        // border box width. LayoutTable receives the table's CONTENT origin (the callers have
        // already consumed the table's own border/padding), so the caption moves back out over
        // them: in the collapsing model the table's border holds the outer half of the frame
        // borders (border-collapse-offset-002), in the separated model the caption clears the
        // full border+padding (caption-vs-table-box-001's caption sat 16px low and offset).
        var captionBorder = table.GetBorderWidth();
        var captionPad = collapse ? default : table.GetPadding(contentW, viewportH, table.GetFontSize());
        var captionX = contentX - captionBorder.Left - captionPad.Left;
        var captionY = contentY - captionBorder.Top - captionPad.Top;
        var captionW = contentW + captionBorder.Left + captionBorder.Right + captionPad.Left + captionPad.Right;
        // Every caption box takes part (CSS Tables 3 §3.4, consistent with §17.4's wrapper): the
        // top captions stack above the table box in document order, the bottom ones below it.
        var captions = Captions(table);
        float captionTopH = 0f;
        float captionBottomH = 0f;
        foreach (var top in captions.Where(c => CaptionSide(c) != "bottom"))
            captionTopH += LayoutCaptionBlock(top, captionX, captionY + captionTopH, captionW, viewportW, viewportH);


        var cursorY = contentY + captionTopH + verticalSpacing;

        // ── Pass 1: measure each cell's natural content height ──────────────
        foreach (var p in placements)
        {
            var cell = p.Cell;
            var cellFontSize = cell.GetFontSize();
            var cellW = CellSpanWidth(colWidths, p.Col, p.ColSpan, spacing);
            var cellPad = cell.GetPadding(cellW, viewportH, cellFontSize);
            var cellBord = cell.GetBorderWidth();
            // §17.5: "Internal table elements do not have margins." A cell's declared margin
            // (a UA 8px on BODY, or a test's negative margin) must not inset or shift it:
            // s-11-1-1b-005's body cell was 4px wide (8px margins inside a 20px cell).
            var cellMarg = default(EdgeSizes);

            var cx = CellX(contentX, colWidths, p.Col, spacing) + cellMarg.Left + cellBord.Left + cellPad.Left;
            var cw = Math.Max(0f, cellW
                - cellMarg.Left - cellMarg.Right
                - cellBord.Left - cellBord.Right
                - cellPad.Left - cellPad.Right);
            var cy = 0f; // Temporary, will be set in pass 2

            var contentH = BoxEngine.LayoutChildrenPublic(cell.Children, cx, cy, cw, viewportW, viewportH);

            if (contentH == 0f && !string.IsNullOrEmpty(cell.DisplayText))
            {
                using var font = TextMeasure.CreateFont(cell);
                var lh = cell.GetLineHeight(cell.GetFontSize());
                var lines = TextMeasure.WrapText(cell.RenderedText(), Math.Max(cw, 1f), font, cell.GetWhiteSpace(), lh, node: cell);
                contentH = lines.Sum(l => l.Height);
            }
            // A cell's explicit height acts as a minimum for its content height; the collapsed
            // half-borders are NOT added to it (§17.6.2 puts them in the cell's box, outside
            // its content). Ruling 22 (batch 7) asked for the addition after the maintained
            // official reference of border-collapse-offset-001 (34px for a 30px collapsed
            // cell with 4px borders), but border-applies-to-007 and border-color-applies-to-007
            // (both suites: a collapsed 1in x 1in cell with its own medium border, whose
            // reference is a square) only hold without it, and no reading satisfies both:
            // adding the half-borders to the width as well breaks offset-001's 100px width.
            // Parked for the integrator (Tb-tables.md, Batch 7 'Handed in').
            // §17.5.3: 'middle'/'bottom' align the cell's CONTENT, so the natural content
            // height is kept apart from the specified-height minimum below (data-alignment-001's
            // 'height: 10em; vertical-align: bottom' cell left its text at the top).
            p.NaturalContentH = contentH;
            if (!cell.IsAutoHeight())
            {
                var explicitCellH = cell.GetHeight(0f, 0f, viewportH);
                if (explicitCellH > contentH) contentH = explicitCellH;
            }

            var cellOuterH = cellMarg.Top + cellBord.Top + cellPad.Top
                           + contentH
                           + cellPad.Bottom + cellBord.Bottom + cellMarg.Bottom;

            p.MeasuredOuterH = cellOuterH;
            p.Pad = cellPad;
            p.Bord = cellBord;
            p.Marg = cellMarg;
            p.MeasuredCW = cw;

            // Cells with rowspan=1 contribute to their row's height
            if (p.RowSpan == 1)
                rowHeights[p.Row] = Math.Max(rowHeights[p.Row], cellOuterH);
        }

        // Honour explicit row heights
        for (int r = 0; r < rowCount; r++)
        {
            if (r < rows.Count)
            {
                var explicitH = rows[r].Row.GetHeight(0f, 0f, viewportH);
                if (explicitH > 0f) rowHeights[r] = Math.Max(rowHeights[r], explicitH);
            }
        }

        // Distribute rowspan cells: if their measured height exceeds the sum of spanned rows, grow last row
        foreach (var p in placements)
        {
            if (p.RowSpan <= 1) continue;
            var spannedH = 0f;
            for (int r = p.Row; r < p.Row + p.RowSpan && r < rowCount; r++)
                spannedH += rowHeights[r] + (r > p.Row ? verticalSpacing : 0f);
            if (p.MeasuredOuterH > spannedH)
            {
                var lastRow = Math.Min(p.Row + p.RowSpan - 1, rowCount - 1);
                rowHeights[lastRow] += p.MeasuredOuterH - spannedH;
            }
        }

        // §17.5.3: a specified table height is a minimum; the extra goes to the rows in
        // proportion to their heights (evenly when they are all empty). Ignoring it collapsed a
        // 206px table to its content (background-043-ref's bottom-aligned stripe sat at the top).
        // Like browsers, an HTML TABLE's height covers its border box — the CAPTION is not part of
        // the table box (§17.4 it lives in the wrapper), so it does not consume the height
        // (fixed-table-layout-002a's 100px table under a caption kept 100px of rows).
        // §10.5: a percentage resolves against the containing block's height when that height
        // is specified (the caller passes it as percentHeightBasis); otherwise it computes to
        // 'auto' and is left alone. A 'height: 50%' table in a 400px div kept its 18px content
        // height (table-anonymous-block-015).
        var tableHeightPercent = (table.TryResolveStyle("height", out var tableHeightRaw) ? tableHeightRaw
            : table.Style.GetPropertyValueSafe("height"))?.Contains('%') == true;
        if (rowCount > 0 && !table.IsAutoHeight() && (!tableHeightPercent || percentHeightBasis > 0f))
        {
            var tableBorder = table.GetBorderWidth();
            // §17.6.2: a collapsed table has no padding — the height distributed to the rows
            // must not subtract it (the wrapper already laid out without it).
            var tablePadding = collapse
                ? default
                : table.GetPadding(contentW, viewportH, table.GetFontSize());
            // §10.6 / §17.5.3: 'height' is the content height unless the box is border-box
            // sized. Only the TABLE element is (the UA sheet's box-sizing, the same tag rule
            // the width paths apply); a generic 'display: table' box stays content-box, so its
            // rows fill the full 'height' inside the border (abspos-containing-block-initial-004c:
            // a bordered 'display: table' root with 'height: 100px' was 80px tall inside).
            var borderBoxHeight = table.TagName == "TABLE"
                || table.Style.GetPropertyValueSafe("box-sizing") == "border-box";
            var target = table.GetHeight(tableHeightPercent ? percentHeightBasis : 0f, 0f, viewportH);
            if (borderBoxHeight)
                target -= tableBorder.Top + tableBorder.Bottom + tablePadding.Top + tablePadding.Bottom;
            var used = rowHeights.Sum() + verticalSpacing * (rowCount + 1);
            if (target > used + 0.01f)
            {
                var extra = target - used;
                var total = rowHeights.Sum();
                for (int r = 0; r < rowCount; r++)
                    rowHeights[r] += total > 0f ? extra * rowHeights[r] / total : extra / rowCount;
            }
        }

        // §17.5.5: "If a row ... has 'visibility: collapse', it is removed from the display, and
        // the space normally taken up by the row is made available for other content." The
        // rows are sized first (a spanning cell and the table 'height' still see them), then a
        // collapsed row drops to zero height together with the border-spacing before it —
        // Chromium's geometry: rows 50 / collapsed / 50 with 10px spacing sit at 10, 60 (0
        // tall), 70. A collapsed row kept its full height (row-visibility-001/002's green row
        // sat 100px low, under the collapsed red one's space). 'hidden' rows keep their space.
        var collapsedRows = new HashSet<int>();
        for (int r = 0; r < rowCount && r < rows.Count; r++)
            if (rows[r].Row.GetVisibility() == Visibility.Collapse) collapsedRows.Add(r);
        foreach (var r in collapsedRows) rowHeights[r] = 0f;

        // ── Compute row Y positions ──────────────────────────────────────
        var rowYs = new float[rowCount];
        var ry = cursorY - verticalSpacing;
        for (int r = 0; r < rowCount; r++)
        {
            if (!collapsedRows.Contains(r)) ry += verticalSpacing;
            rowYs[r] = ry;
            ry += rowHeights[r];
        }
        ry += verticalSpacing;

        // §17.5.1 dynamic effects: a cell SPANNING a 'visibility: collapse' row paints only the
        // visible rows' slices — the intersecting slice is clipped (row-visibility-003's red
        // 'F' painted the collapsed row's slice in full). The stored intervals are the VISIBLE
        // rows' y-ranges, relative to the cell's border-box top (the paint origin), mirroring
        // the collapsed-column clip above.
        if (collapsedRows.Count > 0)
            foreach (var p in placements)
            {
                if (p.RowSpan <= 1) continue;
                var spansCollapsed = false;
                for (var r = p.Row; r < p.Row + p.RowSpan && r < rowCount; r++)
                    if (collapsedRows.Contains(r)) { spansCollapsed = true; break; }
                if (!spansCollapsed) continue;
                List<(float Start, float End)>? visible = null;
                var borderTop = rowYs[p.Row];
                for (var r = p.Row; r < p.Row + p.RowSpan && r < rowCount; r++)
                {
                    if (collapsedRows.Contains(r)) continue;
                    visible ??= new List<(float Start, float End)>();
                    visible.Add((rowYs[r] - borderTop, rowYs[r] + rowHeights[r] - borderTop));
                }
                p.Cell.CollapsedRowClip = visible;
            }

        // ── Pass 2: commit final positions to every cell ──────────────────
        void CommitPlacements()
        {
            foreach (var p in placements)
            {
                var cell = p.Cell;
                var cellW = CellSpanWidth(colWidths, p.Col, p.ColSpan, spacing, cols);
                // §17.5.5: a spanned cell's content is not reflowed into the columns that remain —
                // the slice that intersects a collapsed column is clipped instead, so the content
                // is laid out at its full span width and starts that slide's width left of the
                // cell box. Only the collapsed COLUMN's width moves it: 'border-spacing' is grid
                // space, not content space, and the gap on the removed column's trailing side has
                // already taken the following columns with it (column-visibility-004's 'P' sat
                // 2px left of its column when the spacing was counted too).
                p.CollapseShift = 0f;
                if (cols is not null)
                    for (var c = p.Col; c < p.Col + p.ColSpan - 1 && cols.Contains(c); c++)
                        p.CollapseShift += colWidths[c];
                // The span runs from its first row's top to its last row's bottom: the
                // spacing between the rows is inside it, except before a collapsed row (§17.5.5).
                var lastRow = Math.Min(p.Row + p.RowSpan, rowCount) - 1;
                var cellH = rowYs[lastRow] + rowHeights[lastRow] - rowYs[p.Row];

                var cx = CellX(contentX, colWidths, p.Col, spacing, cols) - p.CollapseShift
                         + p.Marg.Left + p.Bord.Left + p.Pad.Left;
                var cy = rowYs[p.Row] + p.Marg.Top + p.Bord.Top + p.Pad.Top;
                var cw = p.MeasuredCW;
                var finalH = Math.Max(0f,
                    cellH - p.Marg.Top - p.Bord.Top - p.Pad.Top
                          - p.Pad.Bottom - p.Bord.Bottom - p.Marg.Bottom);

                // §17.5.2.1: a cell's border box is its column area (the sum of the spanned
                // column widths). A fixed-layout table can hand an auto column 0 width while
                // the cell keeps 50px of padding (fixed-table-layout-025/028/030/031's red
                // cells), and the content box then falls wholly outside the column. Browsers
                // clamp the painted box to the column area — the padding overlaps it instead
                // of widening the cell — while the content still lays out at its padded
                // origin. Shrink the stored padding/border edges to fit so the derived
                // BorderBox is the column area; the layout calls below keep the real edges.
                var cellLeft = CellX(contentX, colWidths, p.Col, spacing, cols) + p.Marg.Left;
                var cellRight = cellLeft + cellW;
                var boxLeft = Math.Min(Math.Max(cx, cellLeft), cellRight);
                var boxRight = Math.Min(Math.Max(cx + cw, cellLeft), cellRight);
                var leftInset = boxLeft - cellLeft;
                var rightInset = cellRight - boxRight;
                var bordL = Math.Min(p.Bord.Left, leftInset);
                var padL = Math.Max(0f, leftInset - bordL);
                var bordR = Math.Min(p.Bord.Right, rightInset);
                var padR = Math.Max(0f, rightInset - bordR);

                // §10.5: a percentage height computes to 'auto' when the containing block's
                // height depends on its content. A cell's height is only a basis when the cell,
                // its row or the table specifies one (as in browsers); the content-derived
                // height of an auto cell resolved blocks-025's 'height: 20%' child to 16px.
                var rowNode = p.Row < rows.Count ? rows[p.Row].Row : null;
                var definiteHeight = !cell.IsAutoHeight() || rowNode is { } rn && !rn.IsAutoHeight()
                    || !table.IsAutoHeight();
                p.HeightBasis = definiteHeight ? finalH : 0f;
                BoxEngine.LayoutChildrenPublic(cell.Children, cx, cy, cw, viewportW, viewportH, p.HeightBasis);

                // §17.5.1 dynamic effects: a cell SPANNING a collapsed column paints only the
                // visible columns' slices — the intersecting slice is clipped. The stored
                // intervals are the COLLAPSED runs (contiguous collapsed columns' x-ranges),
                // relative to the cell's border-box left (the paint origin); the painter
                // clips the border box against them with Difference.
                if (collapsedColumns.Count > 0)
                {
                    // The runs are measured on the content's full-width layout and kept relative
                    // to the cell box's border-left (the paint origin), which the leading
                    // collapsed columns no longer reach.
                    List<(float Start, float End)>? clip = null;
                    var borderLeft = CellX(contentX, colWidths, p.Col, spacing) + p.CollapseShift;
                    var runStart = -1;
                    for (var c = p.Col; c <= p.Col + p.ColSpan; c++)
                    {
                        var isCollapsed = c < p.Col + p.ColSpan && collapsedColumns.Contains(c);
                        if (isCollapsed && runStart < 0) runStart = c;
                        if (!isCollapsed && runStart >= 0)
                        {
                            // The run's edges take the flanking border-spacing too: a glyph
                            // whose advance reaches a fraction into the collapsed column's
                            // gap must clip with it (the bicameral-grade 1px encroach).
                            var runLeft = runStart == p.Col ? -1e6f
                                : CellX(contentX, colWidths, runStart, spacing) - spacing - borderLeft;
                            var runRight = CellX(contentX, colWidths, c, spacing) - spacing - borderLeft;
                            clip ??= new List<(float Start, float End)>();
                            clip.Add((runLeft, runRight));
                            runStart = -1;
                        }
                    }
                    cell.CollapsedColumnClip = clip;
                }

                cell.Box = new BoxDimensions
                {
                    ContentBox = new SKRect(boxLeft, cy, boxRight, cy + finalH),
                    Padding = new EdgeSizes { Top = p.Pad.Top, Right = padR, Bottom = p.Pad.Bottom, Left = padL },
                    Border = new EdgeSizes { Top = p.Bord.Top, Right = bordR, Bottom = p.Bord.Bottom, Left = bordL },
                    Margin = p.Marg,
                };
            }
        }

        CommitPlacements();

        // CSS 2.1 §17.5.3 vertical alignment of cells within their rows: 'baseline' cells share
        // the row baseline (the lowest first-baseline among them, which may grow the row so the
        // shifted content fits); 'middle' centres the content box; 'bottom' pins it to the row
        // bottom. 'top' (and the placement above) is the default geometry already committed.
        AlignCellVerticalAlignment(placements, rowYs, rowHeights, rowCount, viewportW, viewportH, CommitPlacements);

        // CSS 2.1 §17.6.2.1: in the collapsing model each shared edge is painted with the
        // dominant border among all boxes adjoining it; store the winners on the cells for
        // the painter.
        if (collapse)
            ResolveCollapsedBorders(table, placements, colCount);

        // ── Row boxes ──────────────────────────────────────────────────────
        // §17.5.1 / §17.6.1: in the separated model the outer border-spacing belongs to the
        // table's own layer, so a row (and the row group built from its rows) spans the grid
        // from the first column's left edge to the last column's right edge, not the table's
        // content box. A row group's background image was positioned against a box widened by
        // the outer spacing (background-position-applies-to-001a: 'top right' landed 2px right
        // of the cells). Browsers lay rows out over the same grid extent.
        var gridLeft = CellX(contentX, colWidths, 0, spacing, cols);
        var gridRight = Math.Max(gridLeft, CellX(contentX, colWidths, colCount, spacing, cols) - spacing);
        for (int r = 0; r < rows.Count && r < rowCount; r++)
        {
            var rowNode = rows[r].Row;
            var rowFontSize = rowNode.GetFontSize();
            var rowPad = rowNode.GetPadding(contentW, viewportH, rowFontSize);
            var rowBord = rowNode.GetBorderWidth();
            // §17.5: internal table elements (rows, row groups, columns, cells) have no margins.
            var rowMarg = default(EdgeSizes);

            var rowCX = gridLeft + rowMarg.Left + rowBord.Left + rowPad.Left;
            var rowCY = rowYs[r] + rowMarg.Top + rowBord.Top + rowPad.Top;
            var rowCW = Math.Max(0f,
                gridRight - gridLeft - rowMarg.Left - rowMarg.Right
                         - rowBord.Left - rowBord.Right
                         - rowPad.Left - rowPad.Right);

            rowNode.Box = new BoxDimensions
            {
                ContentBox = new SKRect(rowCX, rowCY, rowCX + rowCW, rowCY + rowHeights[r]),
                Padding = rowPad,
                Border = rowBord,
                Margin = rowMarg,
            };
        }

        // ── Column / column-group boxes (§17.5.1 layers 2 and 3) ──────────────
        // A column spans the rows top to bottom; a group spans its columns. The painter draws
        // their backgrounds above the table's and below the rows' (they had no box at all, so a
        // col { background: orange } painted nothing — fixed-table-layout-017).
        var columnExtents = new List<(LayoutNode Node, int First, int Last)>();
        if (rowCount > 0)
        {
            var gridTop = rowYs[0];
            var gridBottom = rowYs[rowCount - 1] + rowHeights[rowCount - 1];
            var col = 0;
            void ColumnBoxes(LayoutNode container)
            {
                foreach (var child in container.Children)
                {
                    var group = IsColumnGroup(child);
                    if (!group && !IsColumn(child)) continue;
                    var first = col;
                    if (group && child.Children.Any(IsColumn)) ColumnBoxes(child);
                    else
                    {
                        var span = 1;
                        if (child.Attributes.TryGetValue("span", out var raw) && int.TryParse(raw, out var n)) span = Math.Clamp(n, 1, 1000);
                        col += span;
                    }
                    var last = Math.Min(col, colCount) - 1;
                    if (last < first) continue;
                    // §17.5: under 'direction: rtl' the logical columns run right to left — the
                    // grid is mirrored (BuildGrid), so the column box covers the mirrored range.
                    if (IsRtl(table)) (first, last) = (colCount - 1 - last, colCount - 1 - first);
                    var left = CellX(contentX, colWidths, first, spacing, cols);
                    var right = Math.Max(left, CellX(contentX, colWidths, last + 1, spacing, cols) - spacing);
                    child.Box = new BoxDimensions { ContentBox = new SKRect(left, gridTop, right, gridBottom) };
                    columnExtents.Add((child, first, last));
                }
            }
            ColumnBoxes(table);
        }

        // ── Row-group boxes (§17.5.1: a group spans its rows) ─────────────────
        // Without a box of its own a row group painted nothing — its outline (§18.4 applies
        // to every element; outline-applies-to-001's blue frame) and its background layer.
        foreach (var group in rows.Take(rowCount).Select(r => r.Row.Parent).OfType<LayoutNode>()
                     .Where(p => !ReferenceEquals(p, table) && p.GetDisplay() == DisplayType.TableRowGroup).Distinct())
        {
            var spanned = rows.Take(rowCount).Where(r => ReferenceEquals(r.Row.Parent, group)).Select(r => r.Row.Box.BorderBox).ToList();
            group.Box = new BoxDimensions
            {
                ContentBox = new SKRect(spanned.Min(b => b.Left), spanned.Min(b => b.Top),
                    spanned.Max(b => b.Right), spanned.Max(b => b.Bottom)),
            };
        }

        foreach (var bottom in captions.Where(c => CaptionSide(c) == "bottom"))
            captionBottomH += LayoutCaptionBlock(bottom, captionX,
                ry + captionBorder.Bottom + captionPad.Bottom + captionBottomH, captionW, viewportW, viewportH);
        ry += captionBottomH;

        // §17.5.1, separated borders model: the background of a row, row group, column or column
        // group "covers exactly the full area of the cells that originate" in it — even where a
        // cell spans outside — and the 'border-spacing' between the cells belongs to the table's
        // background layer (§17.6.1), so it shows through the gaps. The band boxes the layers
        // otherwise paint cover the spacing, so the painter draws these per-cell rects instead
        // (the table-backgrounds bs row/group/column suites). In the collapsing model the layer
        // edges sit on the grid lines and the full band paints, so no rects are recorded there.
        var cellAreas = new Dictionary<LayoutNode, List<SKRect>>();
        if (!collapse)
        {
            void AddCellRect(LayoutNode layer, SKRect rect)
            {
                if (!cellAreas.TryGetValue(layer, out var list)) cellAreas[layer] = list = new List<SKRect>();
                if (!rect.IsEmpty) list.Add(rect);
            }
            foreach (var p in placements)
            {
                if (p.Row >= rows.Count) continue;
                var rect = Area(p);
                var rowNode = rows[p.Row].Row;
                AddCellRect(rowNode, rect);
                var group = rowNode.Parent;
                if (group is not null && !ReferenceEquals(group, table)
                    && group.GetDisplay() == DisplayType.TableRowGroup)
                    AddCellRect(group, rect);
            }
            foreach (var (node, first, last) in columnExtents)
                foreach (var p in placements)
                    if (OriginColumn(p) >= first && OriginColumn(p) <= last)
                        AddCellRect(node, Area(p));
            // §17.5.1 point 6: a hidden empty cell is "transparent through the cell, row, row
            // group, column and column group backgrounds" (table-layer-transparency-010).
            static SKRect Area(CellPlacement p) => Drawer.IsEmptyCellHidden(p.Cell) ? SKRect.Empty : p.Cell.Box.BorderBox;
        }
        else
        {
            // A cell that spans outside its layer takes the layer's background with it here too:
            // the band, and what each such cell adds beyond it (table-layer-transparency-003/008).
            void AddBeyond(LayoutNode layer, SKRect beyond)
            {
                if (!cellAreas.TryGetValue(layer, out var list)) cellAreas[layer] = list = [layer.Box.BorderBox];
                list.Add(beyond);
            }
            foreach (var p in placements)
            {
                if (p.Row >= rows.Count) continue;
                var cell = p.Cell.Box.BorderBox;
                var row = rows[p.Row].Row;
                if (p.RowSpan > 1 && cell.Bottom > row.Box.BorderBox.Bottom)
                    AddBeyond(row, new SKRect(cell.Left, row.Box.BorderBox.Bottom, cell.Right, cell.Bottom));
                foreach (var (node, first, last) in columnExtents)
                {
                    var origin = OriginColumn(p);
                    if (p.ColSpan <= 1 || origin < first || origin > last) continue;
                    var band = node.Box.BorderBox;
                    if (IsRtl(table) ? p.Col < first : p.Col + p.ColSpan - 1 > last)
                        AddBeyond(node, IsRtl(table) ? new SKRect(cell.Left, cell.Top, band.Left, cell.Bottom)
                            : new SKRect(band.Right, cell.Top, cell.Right, cell.Bottom));
                }
            }
        }
        // The grid is mirrored under 'rtl' (BuildGrid), where a cell starts at its right end.
        int OriginColumn(CellPlacement p) => IsRtl(table) ? p.Col + Math.Max(p.ColSpan, 1) - 1 : p.Col;
        s_cellAreaBackgrounds.AddOrUpdate(table,
            new CellAreaBackgrounds(cellAreas, BoxEngine.Generation));

        s_captionInsets.AddOrUpdate(table,
            new CaptionInsets(captionTopH, captionBottomH, BoxEngine.Generation));

        return ry - contentY;
    }

    /// <summary>§17.4: 'caption-side' is an inherited property, so a caption inherits it from
    /// the table (and the table from its own ancestors). The cascade keeps the table's value in
    /// its StyleOverrides channel, which the caption's style object does not see, so walk up;
    /// reading only the caption's own style left caption-side-applies-to-006/007's caption on
    /// top despite the table's 'bottom'. The initial value is 'top'.</summary>
    private static string CaptionSide(LayoutNode caption)
    {
        for (var n = caption; n is not null; n = n.Parent)
        {
            var raw = n.TryResolveStyle("caption-side", out var ov)
                ? ov : n.Style.GetPropertyValueSafe("caption-side");
            var value = raw?.Trim();
            if (!string.IsNullOrEmpty(value) && value != "inherit") return value;
        }
        return "top";
    }

    /// <summary>Lays out a table CAPTION as a block spanning the table width and returns its
    /// margin-box height. Sets caption.Box so it paints in the normal child pass.</summary>
    private static string? RawDisplay(LayoutNode node) => StyleExtensions.InlineIfReplacedTableInternal(node,
        node.TryResolveStyle("display", out var d) ? d : node.Style.GetPropertyValueSafe("display"));

    /// <summary>§9.7 (dis-pos-flo): an absolutely or fixed positioned box — or a floated one —
    /// computes its 'display' to 'block', so a table-internal box whose specified display is a
    /// column/caption keyword has LEFT the table's structure (§17.2.1: internal boxes only
    /// participate within table parents; the blockified box takes no part in columns, rows or
    /// caption bands). It is an ordinary block: it neither spans columns nor paints the §17.5.1
    /// cell-area band (top-applies-to-005: the abs 'table-column-group' child painted only the
    /// cells' slice of background instead of its own border box).</summary>
    private static bool BlockifiedOutOfTableStructure(LayoutNode node) =>
        node.GetFloat() != FloatType.None
        || node.GetPosition() is PositionType.Absolute or PositionType.Fixed;

    /// <summary>A column: the COL element or any 'display: table-column' box (GetDisplay maps
    /// both column keywords to None since they generate no box of their own).</summary>
    internal static bool IsColumn(LayoutNode node) => !BlockifiedOutOfTableStructure(node) &&
        (node.TagName == "COL" || RawDisplay(node) == "table-column");

    /// <summary>A column group: the COLGROUP element or any 'display: table-column-group' box.</summary>
    internal static bool IsColumnGroup(LayoutNode node) => !BlockifiedOutOfTableStructure(node) &&
        (node.TagName == "COLGROUP" || RawDisplay(node) == "table-column-group");

    /// <summary>The indices of columns removed from the rendering by 'visibility: collapse'
    /// (§17.5.1). visibility is inherited, so a collapsed group's own col children read
    /// collapsed too; a childless group's span is covered by the group itself.</summary>
    private static HashSet<int> CollapsedColumnIndices(LayoutNode table)
    {
        var collapsed = new HashSet<int>();
        var index = 0;
        int SpanOf(LayoutNode node)
        {
            var span = 1;
            if (node.Attributes.TryGetValue("span", out var raw))
                int.TryParse(raw, out span);
            return Math.Clamp(span, 1, 1000);
        }
        void Walk(LayoutNode container)
        {
            foreach (var child in container.Children)
            {
                if (IsColumn(child))
                {
                    var isCollapsed = child.GetVisibility() != Visibility.Visible;
                    if (isCollapsed)
                        for (var s = 0; s < SpanOf(child); s++) collapsed.Add(index + s);
                    index += SpanOf(child);
                }
                else if (IsColumnGroup(child))
                {
                    if (child.Children.Count == 0)
                    {
                        var isCollapsed = child.GetVisibility() != Visibility.Visible;
                        if (isCollapsed)
                            for (var s = 0; s < SpanOf(child); s++) collapsed.Add(index + s);
                        index += SpanOf(child);
                    }
                    else Walk(child);
                }
            }
        }
        Walk(table);
        return collapsed;
    }

    /// <summary>A table with no rows still has its wrapper box, and its caption is an ordinary
    /// block in it (§17.4): lay the caption out (it paints in the normal child pass) and return
    /// its height, instead of dropping the whole wrapper's content.</summary>
    private static float LayoutCaptionsOnly(LayoutNode table, float contentX, float contentY, float contentW,
        float viewportW, float viewportH)
    {
        // A table with no rows is just its captions, stacked in document order (§17.4; CSS
        // Tables 3 §3.4) — only the first was laid out, so border-spacing-applies-to-015's
        // second (orange) caption painted nothing.
        // The table box itself, as tall as its 'height' says, stands between them.
        var captions = Captions(table);
        var top = 0f;
        foreach (var caption in captions.Where(c => CaptionSide(c) != "bottom"))
            top += LayoutCaptionBlock(caption, contentX, contentY + top, contentW, viewportW, viewportH);
        var box = captions.Count == 0 || table.IsAutoHeight() ? 0f : Math.Max(0f, table.GetHeight(0f, 0f, viewportH));
        var bottom = 0f;
        foreach (var caption in captions.Where(c => CaptionSide(c) == "bottom"))
            bottom += LayoutCaptionBlock(caption, contentX, contentY + top + box + bottom, contentW, viewportW, viewportH);
        s_captionInsets.AddOrUpdate(table, new CaptionInsets(top, bottom, BoxEngine.Generation));
        return top + box + bottom;
    }

    /// <summary>The table's rendered caption boxes in document order.</summary>
    private static List<LayoutNode> Captions(LayoutNode table) =>
        table.Children.Where(c => IsCaption(c) && c.GetDisplay() != DisplayType.None).ToList();

    /// <summary>The table's caption: the HTML CAPTION element or any 'display: table-caption' box
    /// that is still part of the table's structure (§9.7 blockifies an abs/fixed/floated
    /// table-caption box to 'block' — it is ordinary out-of-flow content, not a caption band).</summary>
    internal static bool IsCaption(LayoutNode node) => !BlockifiedOutOfTableStructure(node) &&
        (node.TagName == "CAPTION" || RawDisplay(node) == "table-caption");

    private static float LayoutCaptionBlock(LayoutNode caption, float x, float y, float width,
        float viewportW, float viewportH)
    {
        // A caption is a block-level box. The HTML CAPTION element needs that said explicitly
        // (an empty inline caption would otherwise paint nothing); a CSS 'table-caption' box
        // already lays out as a block and must keep its keyword, or the next layout would no
        // longer recognise it as the caption.
        if (caption.TagName == "CAPTION") caption.StyleOverrides["display"] = "block";
        var fs = caption.GetFontSize();
        var pad = caption.GetPadding(width, viewportH, fs);
        var bord = caption.GetBorderWidth();
        var marg = caption.GetMargin(width, viewportH, fs);
        // §10.3.3: with 'width: auto' any 'auto' horizontal margins resolve to 0 and the width
        // fills the containing block — here the table wrapper (§17.4). GetSize solves a constant
        // ('auto') margin as (total - size)/2, a centring heuristic meant for fixed-width boxes;
        // applied to an auto-width caption it shrank root-box-002's html:before caption to its
        // min-content width (92px auto margins each side of a 200px wrapper), so its white
        // background no longer covered the table's red border-top.
        if (caption.IsAutoWidth())
        {
            if (caption.IsAutoMarginLeft()) marg.Left = 0f;
            if (caption.IsAutoMarginRight()) marg.Right = 0f;
        }
        // Its containing block is the table wrapper (§17.4): an explicit width is its own,
        // 'auto' fills the wrapper's width.
        var cw = caption.IsAutoWidth()
            ? Math.Max(0f, width - marg.Left - marg.Right - bord.Left - bord.Right - pad.Left - pad.Right)
            : caption.GetWidth(width, fs);
        // §10.4: min-width and max-width apply to a caption (CSS 2.1 leaves them undefined only
        // for tables, rows, row groups and cells): 'width: 3in; max-width: 1in' is 1in and
        // 'width: 0; min-width: 1in' is 1in (max/min-width-applies-to-015). Under
        // 'box-sizing: border-box' the limits bound the border box.
        var edgesW = caption.Style.GetPropertyValueSafe("box-sizing") == "border-box"
            ? bord.Left + bord.Right + pad.Left + pad.Right
            : 0f;
        var maxW = caption.GetMaxWidth(width, fs);
        if (maxW < float.PositiveInfinity) cw = Math.Min(cw, Math.Max(0f, maxW - edgesW));
        var minW = caption.GetMinWidth(width, fs);
        if (minW > 0f) cw = Math.Max(cw, Math.Max(0f, minW - edgesW));
        var cx = x + marg.Left + bord.Left + pad.Left;
        var cy = y + marg.Top + bord.Top + pad.Top;

        var contentH = BoxEngine.LayoutChildrenPublic(caption.Children, cx, cy, cw, viewportW, viewportH);
        if (contentH == 0f && !string.IsNullOrEmpty(caption.DisplayText))
        {
            using var font = TextMeasure.CreateFont(caption);
            var lh = caption.GetLineHeight(fs);
            var lines = TextMeasure.WrapText(caption.RenderedText(), Math.Max(cw, 1f), font, caption.GetWhiteSpace(), lh, node: caption);
            contentH = lines.Sum(l => l.Height);
        }
        // Honour an explicit height on the caption.
        if (!caption.IsAutoHeight())
        {
            var h = caption.GetHeight(0f, 0f, viewportH);
            if (h > 0f) contentH = h;
        }
        // §10.7: min/max-height apply to a caption (CSS 2.1 leaves them undefined only for
        // tables, rows, row groups and cells) — 'height: 3in; max-height: 1in' is 1in
        // (max-height-applies-to-015, min-height-applies-to-015).
        contentH = BoxEngine.ClampContentHeight(caption, contentH, 0f, bord, pad, fs);

        caption.Box = new BoxDimensions
        {
            ContentBox = new SKRect(cx, cy, cx + cw, cy + contentH),
            Padding = pad,
            Border = bord,
            Margin = marg,
        };
        return marg.Top + bord.Top + pad.Top + contentH + pad.Bottom + bord.Bottom + marg.Bottom;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────────

    private sealed record CollapsedGeometry(int Generation, Dictionary<LayoutNode, EdgeSizes> Cells, EdgeSizes Table);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LayoutNode, CollapsedGeometry> s_collapsed = new();

    /// <summary>§17.6.2 border widths that box geometry uses in the collapsing model, or null
    /// when <paramref name="node"/> is not part of a collapsed table. A cell gets half of each
    /// resolved (dominant) edge — borders are centred on the grid lines; the table gets half of
    /// its first row's outer left/right cells' borders and half of the widest top/bottom outer
    /// border; rows, row groups and columns get none (their borders take part only in the
    /// conflict). Using the cells' own full widths put a row's 3px collapsed bottom border on a
    /// 0px row — painted above the table (the border-*-applies-to-00x row/group family).</summary>
    internal static EdgeSizes? CollapsedBorderWidth(LayoutNode node)
    {
        if (node.TagName.StartsWith('#') && node.TagName is not ("#anon-cell" or "#anon-row" or "#anon-table")) return null;
        var display = node.GetDisplay();
        if (display is DisplayType.Table or DisplayType.InlineTable)
            return IsBorderCollapse(node) ? Collapsed(node).Table : null;
        if (display is not (DisplayType.TableCell or DisplayType.TableRow or DisplayType.TableRowGroup)
            && !IsColumn(node) && !IsColumnGroup(node))
            return null;
        LayoutNode? table = null;
        for (var a = node.Parent; a is not null; a = a.Parent)
            if (a.GetDisplay() is DisplayType.Table or DisplayType.InlineTable) { table = a; break; }
        if (table is null || !IsBorderCollapse(table)) return null;
        if (display != DisplayType.TableCell) return default(EdgeSizes);
        return Collapsed(table).Cells.TryGetValue(node, out var half) ? half : null;
    }

    private static CollapsedGeometry Collapsed(LayoutNode table)
    {
        if (s_collapsed.TryGetValue(table, out var cached) && cached.Generation == BoxEngine.Generation)
            return cached;
        var cells = new Dictionary<LayoutNode, EdgeSizes>(ReferenceEqualityComparer.Instance);
        var tableEdges = default(EdgeSizes);
        var rows = CollectRows(table);
        if (rows.Count > 0)
        {
            var placements = BuildGrid(rows, out var colCount, out var rowCount, IsRtl(table));
            ResolveCollapsedBorders(table, placements, colCount);
            static float W(Dictionary<string, EdgeBorder>? e, string side) =>
                e is not null && e.TryGetValue(side, out var b) && b.Style is not (BorderStyle.None or BorderStyle.Hidden)
                    ? b.Width : 0f;
            foreach (var p in placements)
            {
                var e = p.Cell.CollapsedEdgeBorders;
                cells[p.Cell] = new EdgeSizes
                {
                    Top = W(e, "top") / 2f, Right = W(e, "right") / 2f,
                    Bottom = W(e, "bottom") / 2f, Left = W(e, "left") / 2f,
                };
                if (p.Row == 0) tableEdges.Top = Math.Max(tableEdges.Top, W(e, "top") / 2f);
                if (p.Row + p.RowSpan >= rowCount) tableEdges.Bottom = Math.Max(tableEdges.Bottom, W(e, "bottom") / 2f);
                // §17.6.2.1: the borders are centred on the grid lines, so the table's own left
                // and right edges hold half of the border resolved AT THAT EDGE — the widest one
                // among every cell that meets it, not the first row's (border-collapse-006: a
                // 150px left border on row 1 and a 100px right border on row 2 make the column
                // max(75, 50) = 75 wide between an outer 75 and an outer 50, and the table 200).
                if (p.Col == 0) tableEdges.Left = Math.Max(tableEdges.Left, W(e, "left") / 2f);
                if (p.Col + p.ColSpan >= colCount) tableEdges.Right = Math.Max(tableEdges.Right, W(e, "right") / 2f);
            }
        }
        var geometry = new CollapsedGeometry(BoxEngine.Generation, cells, tableEdges);
        s_collapsed.AddOrUpdate(table, geometry);
        return geometry;
    }

    private class CellPlacement
    {
        public required LayoutNode Cell;
        public int Row, Col, ColSpan, RowSpan;
        public float MeasuredOuterH;
        public float MeasuredCW;
        /// <summary>The content height before a specified cell height floors it (§17.5.3).</summary>
        public float NaturalContentH;
        /// <summary>The percentage-height basis the commit pass laid the content out with (§10.5).</summary>
        public float HeightBasis;
        /// <summary>How far the content lays out left of the cell box: the full width (and
        /// spacing) of the collapsed columns the cell's span starts with (§17.5.5).</summary>
        public float CollapseShift;
        public EdgeSizes Pad, Bord, Marg;
    }

    /// <summary>A grid row, with the row group it belongs to (null for a row that is a direct
    /// table child); a cell's row span ends with its group (§17.2.1).</summary>
    private record RowInfo(LayoutNode Row, List<LayoutNode> Cells, LayoutNode? Group = null);

    // ─────────────────────────────────────────────────────────────────────────
    // Collapsing border conflict resolution (CSS 2.1 §17.6.2.1)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Resolves every cell edge's dominant border among the adjoining cell (when a
    /// shared edge) and the table box (at the outer boundary). Row, row-group, column, and
    /// column-group borders join the candidates in a later pass. Tie-breaking follows the
    /// specification: left over right, top over bottom, and cells over the table.</summary>
    private static void ResolveCollapsedBorders(LayoutNode table, List<CellPlacement> placements, int gridColumns)
    {
        var byPosition = new Dictionary<(int Row, int Col), CellPlacement>(placements.Count);
        foreach (var p in placements)
            byPosition[(p.Row, p.Col)] = p;
        var tableBorders = NodeEdgeBorders(table);

        // Column and column-group borders conflict with the cell edges inside their span
        // (§17.6.2.1: cell > row > row group > column > column group > table). A column's
        // left/right edges run the full table height — they conflict with every cell edge in
        // the column's span — and its top/bottom edges coincide with the table's top/bottom
        // over that column, so a 'border' set on a col beats the table's own border around
        // the whole frame (border-conflict-element-032). A column group's edges do the same
        // over its first/last column (border-conflict-element-039).
        var columnByIndex = new Dictionary<int, Dictionary<string, EdgeBorder>>();
        var groupByIndex = new Dictionary<int, Dictionary<string, EdgeBorder>>();
        var firstInGroup = new HashSet<int>();
        var lastInGroup = new HashSet<int>();
        var columnIndex = 0;
        int SpanOf(LayoutNode node)
        {
            var span = 1;
            if (node.Attributes.TryGetValue("span", out var raw))
                int.TryParse(raw, out span);
            return Math.Clamp(span, 1, 1000);
        }
        void CollectColumns(LayoutNode container)
        {
            foreach (var child in container.Children)
            {
                if (IsColumn(child))
                {
                    var borders = NodeEdgeBorders(child);
                    for (var s = 0; s < SpanOf(child); s++)
                        columnByIndex[columnIndex++] = borders;
                }
                else if (IsColumnGroup(child))
                {
                    var start = columnIndex;
                    if (child.Children.Count == 0)
                    {
                        var borders = NodeEdgeBorders(child);
                        for (var s = 0; s < SpanOf(child); s++)
                            columnByIndex[columnIndex++] = borders;
                    }
                    else CollectColumns(child);
                    // The group's own borders join the conflict at the covered columns' outer
                    // edges; the column wins element ties (column > column group).
                    var gborders = NodeEdgeBorders(child);
                    for (var i = start; i < columnIndex; i++)
                        groupByIndex[i] = gborders;
                    if (columnIndex > start) { firstInGroup.Add(start); lastInGroup.Add(columnIndex - 1); }
                }
            }
        }
        CollectColumns(table);
        if (IsRtl(table))
        {
            // §17.5: the grid is mirrored under 'direction: rtl' (BuildGrid), so the column
            // elements, read in logical order, map onto mirrored physical indices and a group's
            // first logical column becomes its right-most physical one.
            static Dictionary<int, T> Mirror<T>(Dictionary<int, T> map, int n) =>
                map.ToDictionary(kv => n - 1 - kv.Key, kv => kv.Value);
            columnByIndex = Mirror(columnByIndex, gridColumns);
            groupByIndex = Mirror(groupByIndex, gridColumns);
            var mirroredFirst = lastInGroup.Select(c => gridColumns - 1 - c).ToHashSet();
            var mirroredLast = firstInGroup.Select(c => gridColumns - 1 - c).ToHashSet();
            firstInGroup = mirroredFirst;
            lastInGroup = mirroredLast;
        }

        var tableRtl = table.GetDirection() == "rtl";
        foreach (var p in placements)
        {
            var own = NodeEdgeBorders(p.Cell);
            var columnBorders = columnByIndex.GetValueOrDefault(p.Col);
            var colGroupBorders = groupByIndex.GetValueOrDefault(p.Col);
            var westColumn = columnByIndex.GetValueOrDefault(p.Col - 1);
            var westColGroup = groupByIndex.GetValueOrDefault(p.Col - 1);
            var eastColumn = columnByIndex.GetValueOrDefault(p.Col + p.ColSpan);
            var eastColGroup = groupByIndex.GetValueOrDefault(p.Col + p.ColSpan);
            var result = new Dictionary<string, EdgeBorder>(4, StringComparer.Ordinal);
            // §17.6.2.1 element precedence on equal width and style: cell > row > row group >
            // table. The embedded-element tests (border-conflict-element-*) turn exactly on the
            // row and row-group borders joining the conflict at every edge they share.
            var row = RowOf(p.Cell);
            var rowBorders = row is null ? null : NodeEdgeBorders(row);
            if (Environment.GetEnvironmentVariable("LITE_TRACE_BC") == "1")
                Console.WriteLine($"[BC] cell({p.Row},{p.Col}) row={(row is null ? "null" : row.TagName)} rowTop={(rowBorders is null ? "-" : rowBorders["top"].Width + "/" + rowBorders["top"].Style)} tableTop={tableBorders["top"].Width}");
            var rowGroup = row?.Parent?.GetDisplay() == DisplayType.TableRowGroup ? row.Parent : null;
            var groupBorders = rowGroup is null ? null : NodeEdgeBorders(rowGroup);

            var left = own["left"];
            if (byPosition.TryGetValue((p.Row, p.Col - 1), out var west))
            {
                // §17.6.2.1 rule 4: two cells tie → "the one further to the left (if the table's
                // 'direction' is 'ltr'; right, if it is 'rtl')" wins. The cell tie always took
                // the west cell, so under rtl border-conflict-element-002's red right borders
                // beat their right-hand neighbours' black left borders.
                left = tableRtl
                    ? Dominant(left, NodeEdgeBorders(west.Cell)["right"])
                    : Dominant(NodeEdgeBorders(west.Cell)["right"], left);
                // §17.6.2.1: a row's left/right borders run along the row's OUTER edges — the
                // table's left/right boundary over the row's y range — so they join only the
                // first/last cell's edge (the else branches below). An interior vertical edge
                // between two cells of the same row adjoins no row border
                // (border-collapse-dynamic-row-001's yellow frame must not bleed between the
                // middle row's cells).
                // Column borders join every vertical edge they span, the groups' facing edges
                // join at a group boundary — candidates in precedence order (§17.6.2.1 column >
                // column group), and same-type ties go to the left, or to the right under
                // 'direction: rtl' (border-conflict-element-029).
                var rtl = table.GetDirection() == "rtl";
                if (columnBorders is not null)
                    left = Dominant(left, westColumn is not null
                        ? (rtl ? Dominant(columnBorders["left"], westColumn["right"])
                               : Dominant(westColumn["right"], columnBorders["left"]))
                        : columnBorders["left"]);
                if (westColGroup is not null && lastInGroup.Contains(p.Col - 1))
                    left = Dominant(left, rtl
                        ? Dominant(Bd(colGroupBorders, "left"), westColGroup["right"])
                        : Dominant(westColGroup["right"], Bd(colGroupBorders, "left")));
                else if (colGroupBorders is not null && firstInGroup.Contains(p.Col))
                    left = Dominant(left, colGroupBorders["left"]);
            }
            else
            {
                left = Dominant(left, Bd(rowBorders, "left"));
                left = Dominant(left, Bd(groupBorders, "left"));
                left = Dominant(left, Bd(columnBorders, "left"));
                left = Dominant(left, firstInGroup.Contains(p.Col)
                    ? Dominant(Bd(columnBorders, "left"), Bd(colGroupBorders, "left"))
                    : Bd(columnBorders, "left"));
                left = Dominant(left, tableBorders["left"]);                // cell over table
            }
            result["left"] = left;

            var right = own["right"];
            if (byPosition.TryGetValue((p.Row, p.Col + p.ColSpan), out var east))
            {
                right = tableRtl
                    ? Dominant(NodeEdgeBorders(east.Cell)["left"], right)  // rtl: the right cell wins ties
                    : Dominant(right, NodeEdgeBorders(east.Cell)["left"]);
                // Same as the west side: the row's right border only adjoins the row's last
                // cell's edge (the else branch below), never an interior vertical.
                var eastColSpanIndex = p.Col + p.ColSpan;
                var rtl2 = table.GetDirection() == "rtl";
                if (columnBorders is not null)
                    right = Dominant(right, eastColumn is not null
                        ? (rtl2 ? Dominant(eastColumn["left"], columnBorders["right"])
                                : Dominant(columnBorders["right"], eastColumn["left"]))
                        : columnBorders["right"]);
                if (eastColGroup is not null && firstInGroup.Contains(eastColSpanIndex))
                    right = Dominant(right, rtl2
                        ? Dominant(eastColGroup["left"], Bd(colGroupBorders, "right"))
                        : Dominant(Bd(colGroupBorders, "right"), eastColGroup["left"]));
                else if (colGroupBorders is not null && lastInGroup.Contains(p.Col + p.ColSpan - 1))
                    right = Dominant(right, colGroupBorders["right"]);
            }
            else
            {
                right = Dominant(right, Bd(rowBorders, "right"));
                right = Dominant(right, Bd(groupBorders, "right"));
                right = Dominant(right, Bd(columnBorders, "right"));
                right = Dominant(right, lastInGroup.Contains(p.Col + p.ColSpan - 1)
                    ? Dominant(Bd(columnBorders, "right"), Bd(colGroupBorders, "right"))
                    : Bd(columnBorders, "right"));
                right = Dominant(right, tableBorders["right"]);
            }
            result["right"] = right;

            var top = own["top"];
            if (p.Row > 0 && byPosition.TryGetValue((p.Row - 1, p.Col), out var north))
            {
                top = Dominant(NodeEdgeBorders(north.Cell)["bottom"], top); // top over bottom
                var northRow = RowOf(north.Cell);
                if (rowBorders is not null)
                    top = Dominant(top, northRow is not null
                        ? Dominant(NodeEdgeBorders(northRow)["bottom"], rowBorders["top"])
                        : rowBorders["top"]);                               // top over bottom
                // The row groups' facing borders join the shared horizontal edge too: a group's
                // top at its first row, the north group's bottom at its last (§17.6.2.1 —
                // border-conflict-style-105/106's hidden tfoot/thead border suppresses the
                // red cells' edges on BOTH sides of the boundary).
                var northRowGroup = northRow?.Parent?.GetDisplay() == DisplayType.TableRowGroup
                    ? northRow.Parent : null;
                // Two row groups of equal width and style tie at their shared edge: the group
                // furthest to the top wins (§17.6.2.1), so the north group's bottom border
                // must precede the own group's top in the tie-winning order
                // (border-conflict-element-021's red top borders lost to the north group's
                // black ones).
                if (northRowGroup is not null && ReferenceEquals(LastRowOf(northRowGroup), northRow))
                    top = Dominant(top, NodeEdgeBorders(northRowGroup)["bottom"]);
                if (rowGroup is not null && ReferenceEquals(FirstRowOf(rowGroup), row))
                    top = Dominant(top, Bd(groupBorders, "top"));
            }
            else
            {
                top = Dominant(top, Bd(rowBorders, "top"));
                top = Dominant(top, Bd(groupBorders, "top"));
                // A column's top edge coincides with the table's top over its span (§17.6.2.1:
                // column above column group above table on ties) — a border set on a col/colgroup
                // beats the table's own border along the top of its columns (032/039).
                top = Dominant(top, Bd(columnBorders, "top"));
                top = Dominant(top, Bd(colGroupBorders, "top"));
                top = Dominant(top, tableBorders["top"]);
            }
            result["top"] = top;

            var bottom = own["bottom"];
            if (byPosition.TryGetValue((p.Row + p.RowSpan, p.Col), out var south))
            {
                bottom = Dominant(bottom, NodeEdgeBorders(south.Cell)["top"]);
                var southRow = RowOf(south.Cell);
                if (rowBorders is not null)
                    bottom = Dominant(bottom, southRow is not null
                        ? Dominant(rowBorders["bottom"], NodeEdgeBorders(southRow)["top"])
                        : rowBorders["bottom"]);
                // Same at the south boundary: the own group's bottom at its last row, the
                // south group's top at its first row.
                var southRowGroup = southRow?.Parent?.GetDisplay() == DisplayType.TableRowGroup
                    ? southRow.Parent : null;
                if (rowGroup is not null && ReferenceEquals(LastRowOf(rowGroup), row))
                    bottom = Dominant(bottom, Bd(groupBorders, "bottom"));
                if (southRowGroup is not null && ReferenceEquals(FirstRowOf(southRowGroup), southRow))
                    bottom = Dominant(bottom, NodeEdgeBorders(southRowGroup)["top"]);
            }
            else
            {
                bottom = Dominant(bottom, Bd(rowBorders, "bottom"));
                bottom = Dominant(bottom, Bd(groupBorders, "bottom"));
                bottom = Dominant(bottom, Bd(columnBorders, "bottom"));
                bottom = Dominant(bottom, Bd(colGroupBorders, "bottom"));
                bottom = Dominant(bottom, tableBorders["bottom"]);
            }
            result["bottom"] = bottom;

            p.Cell.CollapsedEdgeBorders = result;

            var rowCount = 0;
            var colCount = 0;
            foreach (var q in placements)
            {
                rowCount = Math.Max(rowCount, q.Row + q.RowSpan);
                colCount = Math.Max(colCount, q.Col + q.ColSpan);
            }
            HashSet<string>? outer = null;
            void Mark(string edge)
            {
                (outer ??= new HashSet<string>(StringComparer.Ordinal)).Add(edge);
            }
            if (p.Row == 0) Mark("top");
            if (p.Col == 0) Mark("left");
            if (p.Row + p.RowSpan >= rowCount) Mark("bottom");
            if (p.Col + p.ColSpan >= colCount) Mark("right");
            p.Cell.CollapsedOuterEdges = outer;
        }

        // The vertical edges that come down to a cell's top corners, for the corners' own ties.
        foreach (var p in placements)
        {
            EdgeBorder? Above(int col, string edge) =>
                byPosition.TryGetValue((p.Row - 1, col), out var north) &&
                north.Cell.CollapsedEdgeBorders?.TryGetValue(edge, out var border) == true ? border : null;
            p.Cell.CollapsedEdgesAbove = (Above(p.Col, "left"), Above(p.Col + p.ColSpan - 1, "right"));
        }
    }


    private static EdgeBorder Bd(Dictionary<string, EdgeBorder>? borders, string edge)
        => borders is not null ? borders[edge] : default;

    private static LayoutNode? RowOf(LayoutNode cell)
        => cell.Parent?.GetDisplay() == DisplayType.TableRow ? cell.Parent : null;

    /// <summary>The group's first/last ROW child, skipping the whitespace text nodes the
    /// projection keeps between the row elements (a colgroup/row-group's Children[0] can be
    /// a #text node, so the raw ends misidentify the boundary rows).</summary>
    private static LayoutNode? FirstRowOf(LayoutNode group)
        => group.Children.FirstOrDefault(c => c.GetDisplay() == DisplayType.TableRow);

    private static LayoutNode? LastRowOf(LayoutNode group)
        => group.Children.LastOrDefault(c => c.GetDisplay() == DisplayType.TableRow);

    private static Dictionary<string, EdgeBorder> NodeEdgeBorders(LayoutNode node)
    {
        // The DECLARED widths: the conflict is resolved between the boxes' own borders
        // (GetBorderWidth answers with the collapsed result this resolution produces).
        var widths = node.GetOwnBorderWidth();
        return new Dictionary<string, EdgeBorder>(4, StringComparer.Ordinal)
        {
            ["top"] = new(widths.Top, node.GetBorderStyleTop(), node.GetBorderTopColor()),
            ["right"] = new(widths.Right, node.GetBorderStyleRight(), node.GetBorderRightColor()),
            ["bottom"] = new(widths.Bottom, node.GetBorderStyleBottom(), node.GetBorderBottomColor()),
            ["left"] = new(widths.Left, node.GetBorderStyleLeft(), node.GetBorderLeftColor()),
        };
    }

    /// <summary>§17.6.2.1 dominance: hidden suppresses everything, then the widest border,
    /// then the style order double > solid > dashed > dotted > ridge > outset > groove >
    /// inset > none; 'a' wins exact ties (callers pass candidates in tie-winning order).</summary>
    private static EdgeBorder Dominant(EdgeBorder a, EdgeBorder b)
    {
        if (a.Style == BorderStyle.Hidden) return a;
        if (b.Style == BorderStyle.Hidden) return b;
        if (a.Width != b.Width) return a.Width > b.Width ? a : b;
        if (a.Style != b.Style) return StyleRank(a.Style) >= StyleRank(b.Style) ? a : b;
        return a;
    }

    private static int StyleRank(BorderStyle style) => style switch
    {
        BorderStyle.Double => 9,
        BorderStyle.Solid => 8,
        BorderStyle.Dashed => 7,
        BorderStyle.Dotted => 6,
        BorderStyle.Ridge => 5,
        BorderStyle.Outset => 4,
        BorderStyle.Groove => 3,
        BorderStyle.Inset => 2,
        _ => 1,
    };

    /// <summary>
    /// Builds a 2D grid placement list, handling colspan and rowspan.
    /// </summary>
    private static List<CellPlacement> BuildGrid(List<RowInfo> rows, out int colCount, out int rowCount, bool rtl = false)
    {
        rowCount = rows.Count;
        // First pass: determine column count considering colspan
        var maxCol = 0;
        foreach (var r in rows)
        {
            var cols = 0;
            foreach (var cell in r.Cells)
            {
                cell.Attributes.TryGetValue("colspan", out var csStr);
                int cs = 1;
                if (csStr != null) int.TryParse(csStr, out cs);
                if (cs < 1) cs = 1;
                cols += cs;
            }
            maxCol = Math.Max(maxCol, cols);
        }
        colCount = maxCol;
        if (colCount == 0) return [];

        // 2D occupied grid (grown as rowspan might extend beyond initial row count)
        var occupied = new bool[rowCount + 20, colCount];
        var placements = new List<CellPlacement>();

        for (int r = 0; r < rows.Count; r++)
        {
            int col = 0;
            foreach (var cell in rows[r].Cells)
            {
                // Skip occupied slots (from previous rowspan)
                while (col < colCount && occupied[r, col]) col++;
                if (col >= colCount) break;

                cell.Attributes.TryGetValue("colspan", out var csStr);
                cell.Attributes.TryGetValue("rowspan", out var rsStr);
                int cs = 1, rs = 1;
                if (csStr != null) int.TryParse(csStr, out cs);
                if (rsStr != null) int.TryParse(rsStr, out rs);
                if (cs < 1) cs = 1;
                if (rs < 1) rs = 1;

                // Clamp to available
                if (col + cs > colCount) cs = colCount - col;

                // §17.2.1/§17.5: rows are grouped, and a cell spans rows only inside its own
                // row group (HTML's rowspan clamps at the group's end the same way). A
                // rowspan="2" cell in a tbody's last row reached into the next tbody, over
                // that group's cell (table-visual-layout-016).
                if (rs > 1)
                {
                    var groupEnd = r;
                    while (groupEnd + 1 < rows.Count && ReferenceEquals(rows[groupEnd + 1].Group, rows[r].Group))
                        groupEnd++;
                    rs = Math.Min(rs, groupEnd - r + 1);
                }

                // Extend rowCount if needed
                if (r + rs > rowCount)
                    rowCount = r + rs;

                // Mark occupied
                for (int dr = 0; dr < rs; dr++)
                    for (int dc = 0; dc < cs; dc++)
                    {
                        var gr = r + dr;
                        var gc = col + dc;
                        if (gr < occupied.GetLength(0) && gc < occupied.GetLength(1))
                            occupied[gr, gc] = true;
                    }

                placements.Add(new CellPlacement { Cell = cell, Row = r, Col = col, ColSpan = cs, RowSpan = rs });
                col += cs;
            }
        }

        // §17.5 / §17.6: "the direction of the table's columns is given by the table's
        // 'direction'": under 'rtl' the first logical column is the right-most. Every consumer
        // of the grid works in PHYSICAL columns (x positions, widths, the collapsed-border
        // neighbours and their §17.6.2.1 left/right tie order), so the placements mirror here
        // and the column-element walks map their logical indices the same way
        // (direction-applies-to-013/014, bidi-table-001, border-conflict-element-002/029/038).
        if (rtl)
            foreach (var p in placements)
                p.Col = colCount - p.Col - p.ColSpan;

        return placements;
    }

    private static bool IsRtl(LayoutNode table) => table.GetDirection() == "rtl";

    /// <summary>Computes the X position for a cell starting at column col.</summary>
    /// <param name="collapsed">Columns removed by 'visibility: collapse' (§17.5.5): they and
    /// the spacing after them take no room, so the columns after them move left.</param>
    private static float CellX(float contentX, float[] colWidths, int col, float spacing, HashSet<int>? collapsed = null)
    {
        var x = contentX + spacing;
        for (int c = 0; c < col; c++)
            if (collapsed is null || !collapsed.Contains(c))
                x += colWidths[c] + spacing;
        return x;
    }

    /// <summary>Computes the total width for a cell spanning colSpan columns.</summary>
    private static float CellSpanWidth(float[] colWidths, int startCol, int colSpan, float spacing, HashSet<int>? collapsed = null)
    {
        float w = 0f;
        var visible = 0;
        for (int c = startCol; c < startCol + colSpan && c < colWidths.Length; c++)
        {
            if (collapsed is not null && collapsed.Contains(c)) continue;
            w += colWidths[c];
            if (visible++ > 0) w += spacing;
        }
        return w;
    }

    /// <summary>CSS 2.1 §17.5.3: "the baseline of a table is the baseline of the first row".
    /// Must be called after <see cref="LayoutTable"/> has positioned the table's rows/cells.
    /// Returns null if the table has no rows or the first row has no baseline-contributing
    /// content (e.g. all cells empty) — callers fall back to the table's bottom margin edge.</summary>
    public static float? GetFirstRowBaseline(LayoutNode table)
    {
        var rows = CollectRows(table);
        if (rows.Count == 0) return null;

        // A row's baseline is the lowest baseline among its cells (CSS 2.1 §17.5.3: the cell
        // whose content needs the most room above the shared baseline sets it).
        // "If there is no such line box or table-row, the baseline is the bottom of content edge
        // of the cell box": an inline-table of empty cells fell back to its bottom margin edge,
        // so the strut's descent hung below it and the line grew 3px (margin-collapse-134-ref).
        // "If a row has no cell box aligned to its baseline, the baseline of that row is the bottom
        // content edge of the lowest cell in the row": HTML's cells are 'middle' by default
        // (table-anonymous-block-018/019).
        if (rows[0].Cells.All(c => c.GetVerticalAlign() is VerticalAlignType.Top or VerticalAlignType.Middle or VerticalAlignType.Bottom))
            return rows[0].Cells.Select(c => (float?)c.Box.ContentBox.Bottom).Max();
        float? best = null;
        foreach (var cell in rows[0].Cells)
        {
            float? y = BoxEngine.FindFirstBaselineY(cell) ?? cell.Box.ContentBox.Bottom;
            if (y.HasValue && (!best.HasValue || y.Value > best.Value)) best = y.Value;
        }
        return best;
    }

    /// <summary>CSS 2.1 §17.5.3 vertical alignment of cells within their rows. Baseline-aligned
    /// cells (the initial value) share the row's baseline — the LOWEST first-line baseline among
    /// them; a cell whose baseline sits above it shifts its content down, which may require the
    /// row to grow (the caller re-commits all placements when that happens, because later rows
    /// move). 'middle' centres the content box in the row; 'bottom' pins it to the row bottom.</summary>
    private static void AlignCellVerticalAlignment(List<CellPlacement> placements,
        float[] rowYs, float[] rowHeights, int rowCount, float viewportW, float viewportH, Action recommit)
    {
        // Every row's baseline shifts and growths are found first and the content moves after
        // one re-commit: a re-commit re-lays every cell, so a growth found at a later row used
        // to undo the shifts already applied to the rows above it.
        var growths = new Dictionary<int, float>();
        var shifts = new List<(CellPlacement P, float Delta)>();
        for (var r = 0; r < rowCount; r++)
        {
            // §17.5.3: a cell spanning rows r..n aligns its first-line baseline with ROW r's
            // baseline, and it helps establish that baseline alongside the cells originating
            // in the row (table-height-algorithm-012: a large-text rowspan=2 cell anchored in
            // row 0 set the row's baseline; excluding it left the two filler texts' bottoms
            // 4px apart).
            var baselineCandidates = placements.Where(p => p.Row == r).ToList();
            if (baselineCandidates.Count == 0) continue;

            float? rowBaseline = null;
            var baselineCells = new List<(CellPlacement P, float BaselineY, float ContentH)>();
            foreach (var p in baselineCandidates)
            {
                var va = p.Cell.GetVerticalAlign();
                // §17.5.3: only baseline/top/middle/bottom are defined for cells — sub, super,
                // text-top, text-bottom, <length> and <percentage> all read as 'baseline'
                // (table-height-algorithm-019's 'sub' and -021's 'text-top' align baselines).
                if (va is VerticalAlignType.Sub or VerticalAlignType.Super
                    or VerticalAlignType.TextTop or VerticalAlignType.TextBottom)
                    va = VerticalAlignType.Baseline;
                // The cell's NATURAL content height (pass 1), not its committed content box: the
                // committed box is stretched to the row, so any baseline shift then "overflowed"
                // it and grew the last row by the shift (collapsing-border-model-010b's padded
                // footer cells pushed the table 5px past its 100px). Nor its specified height:
                // that floors the cell, not its content, so a 'height: 100px' cell whose one line
                // moves down 18px still fits its 100px row (§17.5.3; table-valign-001's last
                // table grew to 118px).
                var contentH = p.NaturalContentH;
                switch (va)
                {
                    case VerticalAlignType.Baseline or VerticalAlignType.Length or VerticalAlignType.Percentage:
                        if (BoxEngine.FindFirstBaselineY(p.Cell) is { } b)
                        {
                            // The offset kinds shift the first line within the cell too.
                            b += p.Cell.GetVerticalAlignOffset();
                            baselineCells.Add((p, b, contentH));
                            rowBaseline = rowBaseline is { } cur ? Math.Max(cur, b) : b;
                        }
                        break;
                }
            }
            foreach (var (p, b, contentH) in baselineCells)
            {
                var delta = rowBaseline!.Value - b;
                if (delta > 0f) shifts.Add((p, delta));
                // The shifted content must fit inside the cell's SPAN: content top + shift +
                // height (plus the cell's bottom padding/border) may exceed the committed
                // spanned height, and the excess grows the LAST spanned row (rows at the
                // table's end only, as before — a growing interior row would move everything
                // below it for space the §17.5.3 height pass already distributed).
                var lastSpanned = Math.Min(p.Row + p.RowSpan - 1, rowCount - 1);
                var cellBottomEdge = p.Cell.Box.ContentBox.Top + delta + contentH + p.Pad.Bottom + p.Bord.Bottom;
                var spanBottom = rowYs[lastSpanned] + rowHeights[lastSpanned];
                if (lastSpanned + 1 >= rowCount)
                    growths[lastSpanned] = Math.Max(growths.GetValueOrDefault(lastSpanned), cellBottomEdge - spanBottom);
            }
        }
        var grew = false;
        foreach (var (growRow, g) in growths)
        {
            if (g <= 0.5f) continue;
            rowHeights[growRow] += g;
            // Rows below the grown one move down.
            for (var rr = growRow + 1; rr < rowCount; rr++) rowYs[rr] += g;
            grew = true;
        }
        if (grew) recommit();
        foreach (var (p, delta) in shifts)
        {
            if (delta <= 0f) continue;
            ShiftCellContent(p, delta, viewportW, viewportH);
        }

        // 'middle' / 'bottom' cells, a row-spanning cell included: §17.5.3 aligns the content
        // within the cell box, which for a spanning cell runs over every spanned row (a rowspan
        // cell kept its content at the top, table-height-algorithm-016/018).
        foreach (var p in placements)
        {
            var va = p.Cell.GetVerticalAlign();
            if (va is not (VerticalAlignType.Middle or VerticalAlignType.Bottom)) continue;
            // The content's NATURAL height: the committed content box already fills the row,
            // which made every shift zero (background-043-ref's bottom-aligned stripe), and a
            // specified cell height is a floor on the cell, not content (data-alignment-001).
            var contentH = p.NaturalContentH;
            var lastSpanned = Math.Min(p.Row + p.RowSpan - 1, rowCount - 1);
            var spanH = rowYs[lastSpanned] + rowHeights[lastSpanned] - rowYs[p.Row];
            var rowH = spanH - p.Pad.Top - p.Bord.Top - p.Pad.Bottom - p.Bord.Bottom
                       - p.Marg.Top - p.Marg.Bottom;
            var delta = va == VerticalAlignType.Middle ? (rowH - contentH) / 2f : rowH - contentH;
            if (delta <= 0.5f) continue;
            ShiftCellContent(p, delta, viewportW, viewportH);
        }
    }

    /// <summary>Re-lays a cell's children at a vertically shifted content top and moves the
    /// cell's content box down by the same delta (the cell's outer geometry is unchanged).</summary>
    private static void ShiftCellContent(CellPlacement p, float delta, float viewportW, float viewportH)
    {
        var cy = p.Cell.Box.ContentBox.Top + delta;
        // The content re-lays at the commit pass's own origin, width and height basis: the
        // stored content box is clamped to the column area (CommitPlacements), and a width a
        // rounding step narrower wrapped table-height-algorithm-017's max-content line in two.
        var cx = p.Cell.Box.ContentBox.Left - p.Cell.Box.Padding.Left - p.Cell.Box.Border.Left
                 + p.Pad.Left + p.Bord.Left - p.CollapseShift;
        BoxEngine.LayoutChildrenPublic(p.Cell.Children, cx, cy,
            p.MeasuredCW, viewportW, viewportH, p.HeightBasis);
        // The shift becomes used top padding: the cell box still fills its row and only the
        // content moves (moving the content box alone dragged the cell's border down with it).
        var padding = p.Cell.Box.Padding;
        padding.Top += delta;
        p.Cell.Box = new BoxDimensions
        {
            ContentBox = new SKRect(p.Cell.Box.ContentBox.Left, cy,
                p.Cell.Box.ContentBox.Right, p.Cell.Box.ContentBox.Bottom),
            Padding = padding,
            Border = p.Cell.Box.Border,
            Margin = p.Cell.Box.Margin,
        };
    }

    private static List<RowInfo> CollectRows(LayoutNode table)
    {
        // §17.2.1: a table-header-group presents its rows above all other rows and a
        // table-footer-group below them — the same order an explicit thead/tbody/tfoot table
        // uses — regardless of DOM order. The infer-cells reftests author row-group,
        // header-group and footer-group spans in interleaved order and expect the anonymous
        // table to present header rows first.
        // §17.2: "If a table contains multiple elements with 'display: table-header-group', only
        // the first is rendered as a header; the others are treated as if they had 'display:
        // table-row-group'" — and the same for footer groups. Moving every header group to the
        // top painted table-header-group-005's six rows as 1 3 5 2 4 6.
        var headers = new List<LayoutNode>();
        var body = new List<LayoutNode>();
        var footers = new List<LayoutNode>();
        foreach (var child in table.Children)
        {
            switch (GroupKind(child))
            {
                case RowGroupKind.Header when headers.Count == 0: headers.Add(child); break;
                case RowGroupKind.Footer when footers.Count == 0: footers.Add(child); break;
                default: body.Add(child); break;
            }
        }
        var rows = new List<RowInfo>();
        CollectRowsFrom(headers, rows);
        CollectRowsFrom(body, rows);
        CollectRowsFrom(footers, rows);
        return rows;
    }

    private enum RowGroupKind { Header, Footer, Other }

    /// <summary>Header/footer classification by the RESOLVED display value (all three group
    /// kinds compute to DisplayType.TableRowGroup, so the tag and raw value decide).</summary>
    private static RowGroupKind GroupKind(LayoutNode node)
    {
        if (node.TagName is "THEAD") return RowGroupKind.Header;
        if (node.TagName is "TFOOT") return RowGroupKind.Footer;
        var raw = node.TryResolveStyle(PropertyNames.Display, out var ov)
            ? ov : node.Style.GetPropertyValueSafe(PropertyNames.Display);
        return raw?.Trim() switch
        {
            "table-header-group" => RowGroupKind.Header,
            "table-footer-group" => RowGroupKind.Footer,
            _ => RowGroupKind.Other,
        };
    }

    private static void CollectRowsFrom(IEnumerable<LayoutNode> children, List<RowInfo> rows, LayoutNode? group = null)
    {
        foreach (var child in children)
        {
            if (child.GetDisplay() == DisplayType.TableRow)
            {
                var cells = child.Children
                    .Where(c => c.GetDisplay() == DisplayType.TableCell)
                    .ToList();
                rows.Add(new RowInfo(child, cells, group));
            }
            else if (child.GetDisplay() == DisplayType.TableRowGroup || child.TagName is "TBODY" or "THEAD" or "TFOOT")
            {
                CollectRowsFrom(child.Children, rows, child);
            }
        }
    }

    /// <summary>
    /// Shrink-to-fit content width of a table/inline-table (CSS 2.1 §17.5.2): the sum of the
    /// columns' max-content (preferred) widths plus border-spacing, clamped to
    /// <paramref name="availW"/> but never below the columns' min-content sum. An explicit table
    /// <c>width</c> wins. Used to size an inline-table (which shrink-wraps like inline-block).
    /// </summary>
    /// <summary>The white space CSS collapses and breaks at (§16.6.1); a no-break space is
    /// content and must not split a cell's words (inline-table-zorder-004).</summary>
    private static readonly char[] CssWhiteSpace = [' ', '\t', '\n', '\r', '\f'];

    public static float MeasureTableWidth(LayoutNode table, float availW, float viewportW, float viewportH,
        float containingBlockW = float.NaN)
    {
        // §10.2 / §17.4: a percentage 'width' refers to the table wrapper's containing block,
        // not to the space left once the table's own borders are taken out, and the result is
        // the table's CONTENT width (box-sizing: content-box). The HTML TABLE element is the
        // border-box exception, as in the block path (BoxEngine.Block: "the tag — not the
        // display — decides"). An inline-table with 'width: 100%; border: solid' resolved the
        // percentage against the line minus its border, so its border box came out exactly
        // 100% wide where its display:table siblings are 100% + borders
        // (text-align-applies-to-007; Chromium: 406px in a 400px container for both).
        var percentBase = float.IsNaN(containingBlockW) ? availW : containingBlockW;
        var explicitTableW = table.GetWidth(percentBase);
        if (explicitTableW > 0f && !float.IsNaN(containingBlockW) &&
            (table.TagName == "TABLE" || table.Style.GetPropertyValueSafe("box-sizing") == "border-box"))
        {
            var bord = table.GetBorderWidth();
            var pad = IsBorderCollapse(table) ? default : table.GetPadding(percentBase, viewportH, table.GetFontSize());
            explicitTableW = Math.Max(0f, explicitTableW - bord.Left - bord.Right - pad.Left - pad.Right);
        }
        // §10.4 then §17.5.2.1 / §17.5.2.2: 'max-width' caps a specified width and 'min-width'
        // (which wins) floors it, as on the shrink-wrapped path below (an inline-table's
        // 'width: 3in; max-width: 1in' is 1in, max-width-applies-to-014); a width below what
        // the columns (and captions) need still yields to them. Only a content-box table: the
        // border-box TABLE element's limits would bound its border box.
        if (explicitTableW > 0f && table.TagName != "TABLE" &&
            table.Style.GetPropertyValueSafe("box-sizing") != "border-box")
        {
            var tfs = table.GetFontSize();
            explicitTableW = Math.Max(Math.Min(explicitTableW, table.GetMaxWidth(percentBase, tfs)),
                table.GetMinWidth(percentBase, tfs));
        }
        if (explicitTableW > 0f) return Math.Max(explicitTableW, MinimumContentWidth(table, availW, viewportH));
        var (sumMin, sumMax, colCount) = MeasureTableContentWidths(table, availW, viewportH);
        // §17.2.1: a table whose content is only its own text wraps it in an anonymous row and
        // cell — the text sizes the table. It measured 0 columns and shrank to nothing, so an
        // inline-table holding '&nbsp;x&nbsp;' came out one glyph wide (inline-table-zorder-004).
        if (colCount == 0 && !string.IsNullOrEmpty(table.DisplayText) &&
            !table.Children.Any(c => !c.TagName.StartsWith('#')))
        {
            (sumMin, sumMax) = IntrinsicSizer.LeafTextMinMax(table);
            colCount = 1;
        }
        var width = colCount == 0 ? 0f : Math.Max(sumMin, Math.Min(sumMax, availW));
        // The widest caption's minimum floors the shrink-wrapped grid (see MinimumContentWidth).
        width = Math.Max(width, CaptionContentFloor(table, availW, viewportH));
        // §10.4 on the shrink-wrapped width: max-width caps it, min-width (which wins) floors it
        // (min-width-applies-to-013: an empty-celled table with min-width 1in is 1in wide).
        var fs = table.GetFontSize();
        return Math.Max(Math.Min(width, table.GetMaxWidth(availW, fs)), table.GetMinWidth(availW, fs));
    }

    /// <summary>The narrowest CONTENT width the table box can take: §17.5.2.1 (fixed layout)
    /// "the table width is the greater of the value of the table's 'width' property and the
    /// sum of the column widths (plus cell spacing or borders)", §17.5.2.2 (automatic layout)
    /// "the used width is the greater of W and the minimum width required by all the columns
    /// plus cell spacing or borders". The wrapper's captions sit across the table box (§17.4)
    /// and browsers widen the table to the widest caption's minimum (CSS Tables 3 §3.9.3
    /// CAPMIN). A table 'width' below these was taken as-is, so the cells overflowed a box
    /// too narrow for its own background (separated-border-model-004c's 70px table holds
    /// 100px of columns and spacing; anonymous-table-box-width-001's 100px caption).</summary>
    internal static float MinimumContentWidth(LayoutNode table, float availW, float viewportH)
    {
        var floor = 0f;
        var rows = CollectRows(table);
        if (rows.Count > 0)
        {
            if (IsFixedLayout(table))
            {
                var placements = BuildGrid(rows, out var colCount, out _, IsRtl(table));
                if (colCount > 0)
                {
                    var spacing = IsBorderCollapse(table) ? 0f : GetBorderSpacing(table).Horizontal;
                    floor = ComputeFixedColumnWidths(table, placements, colCount, 0f, viewportH).Sum()
                            + spacing * (colCount + 1);
                }
            }
            else
            {
                var (sumMin, _, colCount) = MeasureTableContentWidths(table, availW, viewportH);
                if (colCount > 0) floor = sumMin;
            }
        }
        return Math.Max(floor, CaptionContentFloor(table, availW, viewportH));
    }

    /// <summary>The content width the table box needs under its widest caption's minimum. A
    /// caption spans the table's BORDER box, so the floor excludes the table's own horizontal
    /// border and (separated model) padding. 0 without a rendered caption.</summary>
    internal static float CaptionContentFloor(LayoutNode table, float availW, float viewportH)
    {
        var captionMin = 0f;
        foreach (var caption in table.Children)
        {
            if (!IsCaption(caption) || caption.GetDisplay() == DisplayType.None) continue;
            captionMin = Math.Max(captionMin, IntrinsicSizer.OuterMinMax(caption, viewportH).Min);
        }
        if (captionMin <= 0f) return 0f;
        var bord = table.GetBorderWidth();
        var pad = IsBorderCollapse(table) ? default : table.GetPadding(availW, viewportH, table.GetFontSize());
        return Math.Max(0f, captionMin - bord.Left - bord.Right - pad.Left - pad.Right);
    }

    /// <summary>The table's intrinsic content width: the PER-COLUMN max across rows, summed
    /// over the columns (§17.5.2.1's preferred-width definition), border-spacing included.
    /// Shared with IntrinsicSizer.TableMinMax so a table's shrink-to-fit measure can never
    /// disagree with the width the layout algorithm actually gives it.</summary>
    internal static (float SumMin, float SumMax, int ColCount) MeasureTableContentWidths(
        LayoutNode table, float availW, float viewportH, bool withCollapsed = false)
    {
        var rows = CollectRows(table);
        if (rows.Count == 0) return (0f, 0f, 0);

        var spacing = IsBorderCollapse(table) ? 0f : GetBorderSpacing(table).Horizontal;
        var placements = BuildGrid(rows, out var colCount, out _, IsRtl(table));
        if (colCount == 0) return (0f, 0f, 0);

        var colMin = new float[colCount];
        var colMax = new float[colCount];
        foreach (var p in placements)
        {
            var explicitCol = CellSpecifiedWidth(p.Cell, availW);
            float cMin, cMax;
            if (explicitCol > 0f)
            {
                var fs = p.Cell.GetFontSize();
                var pad = p.Cell.GetPadding(availW, viewportH, fs);
                var bord = p.Cell.GetBorderWidth();
                cMin = cMax = explicitCol + pad.Left + pad.Right + bord.Left + bord.Right;
                // §17.5.2.2: the cell's minimum content width where that is greater.
                cMin = cMax = Math.Max(cMin, MeasureCellIntrinsic(p.Cell, availW, viewportH).Min);
            }
            else
                (cMin, cMax) = MeasureCellIntrinsic(p.Cell, availW, viewportH);
            // §17.5.2.1: a column-spanning cell's widths spread over the spanned columns —
            // each gets at least its share of the cell's minimum and of its preferred width.
            // Skipping spanning cells left tables whose only content spanned columns with
            // zero-width columns (table-height-algorithm-012's rowspan=2 colspan=2 cell laid
            // its text out at width 0 and painted nothing).
            var spanShare = Math.Max(1, Math.Min(p.ColSpan, colCount - p.Col));
            var shareMin = SpanShare(cMin, spanShare, spacing);
            var shareMax = SpanShare(cMax, spanShare, spacing);
            for (var k = 0; k < spanShare; k++)
            {
                colMin[p.Col + k] = Math.Max(colMin[p.Col + k], shareMin);
                colMax[p.Col + k] = Math.Max(colMax[p.Col + k], shareMax);
            }
        }
        var elementWidths = ColumnElementWidths(table, colCount, availW);
        for (var c = 0; c < colCount; c++)
        {
            if (elementWidths[c] <= 0f) continue;
            // The column 'width' is its preferred width too (see ComputeColumnWidths).
            colMin[c] = Math.Max(colMin[c], elementWidths[c]);
            colMax[c] = colMin[c];
        }

        // §17.5.5: a collapsed column's space "is made available for other content": the table
        // shrinks by its width and spacing (border-collapse-visibility-collapse-001's red table
        // background showed through the removed column).
        var collapsed = withCollapsed ? [] : CollapsedColumnIndices(table);
        if (IsRtl(table)) collapsed = collapsed.Select(c => colCount - 1 - c).ToHashSet();
        var visible = Enumerable.Range(0, colCount).Where(c => !collapsed.Contains(c)).ToList();
        var spacingTotal = spacing * (visible.Count + 1);
        return (visible.Sum(c => colMin[c]) + spacingTotal, visible.Sum(c => colMax[c]) + spacingTotal, colCount);
    }

    /// <summary>
    /// Determines pixel width for each column (CSS 2.1 §17.5.2.2 automatic layout).
    /// Cells with an explicit width (colspan=1) fix their column; the remaining width is
    /// distributed to the auto columns according to their measured content min/max widths
    /// (a column with short content stays narrow; one with long content takes more), falling
    /// back to an even split for columns whose content width can't be measured (e.g. empty cells).
    /// </summary>
    /// <summary>The 'width' each column receives from a column element, or from a column
    /// group with no column children (applied to every column it spans); 0 where none.
    /// §17.5.2.2 makes it the column's minimum in automatic layout (width-applies-to-005's
    /// 1in column group around an empty cell must still produce a 1in square).</summary>
    private static float[] ColumnElementWidths(LayoutNode table, int colCount, float availableW)
    {
        var widths = new float[colCount];
        var index = 0;
        void Walk(LayoutNode container, float inherited)
        {
            foreach (var child in container.Children)
            {
                var group = IsColumnGroup(child);
                if (!group && !IsColumn(child)) continue;
                var own = child.IsAutoWidth() ? 0f : child.GetWidth(availableW);
                // §10.4 applies to columns too: max-width caps the width, min-width floors it.
                var fs = child.GetFontSize();
                own = Math.Max(Math.Min(own, child.GetMaxWidth(availableW, fs)), child.GetMinWidth(availableW, fs));
                if (group && child.Children.Any(IsColumn)) { Walk(child, own); continue; }
                var span = 1;
                if (child.Attributes.TryGetValue("span", out var raw) && int.TryParse(raw, out var n)) span = Math.Clamp(n, 1, 1000);
                var w = own > 0f ? own : inherited;
                for (var k = 0; k < span && index < colCount; k++, index++)
                    widths[index] = Math.Max(widths[index], w);
            }
        }
        Walk(table, 0f);
        // §17.5: logical column order runs right to left under 'rtl' (BuildGrid mirrors the grid).
        if (IsRtl(table)) Array.Reverse(widths);
        return widths;
    }

    /// <summary>§17.5.2.1: 'table-layout: fixed' applies when the table's width is not auto.</summary>
    private static bool IsFixedLayout(LayoutNode table) =>
        !table.IsAutoWidth() &&
        (table.TryResolveStyle("table-layout", out var v) ? v : table.Style.GetPropertyValueSafe("table-layout"))?.Trim() == "fixed";

    private sealed record CaptionInsets(float Top, float Bottom, int Generation);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LayoutNode, CaptionInsets> s_captionInsets = new();

    /// <summary>Per-table cache of the §17.5.1 separated-model background areas: for each row,
    /// row group, column and column-group node, the border boxes of the cells originating in it.
    /// For a collapsed table, only the layers with a cell that spans outside them: the band box and
    /// the parts beyond it (the painter falls back to the band box for the others).</summary>
    private sealed record CellAreaBackgrounds(Dictionary<LayoutNode, List<SKRect>> ByLayer, int Generation);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LayoutNode, CellAreaBackgrounds> s_cellAreaBackgrounds = new();

    /// <summary>The separated-model background rects for <paramref name="layer"/> (a row, row
    /// group, column or column group) under <paramref name="table"/>, or false when the layer's
    /// own box is the area.</summary>
    internal static bool TryGetCellAreaBackgrounds(LayoutNode table, LayoutNode layer, out IReadOnlyList<SKRect> rects)
    {
        if (s_cellAreaBackgrounds.TryGetValue(table, out var cached)
            && cached.Generation == BoxEngine.Generation
            && cached.ByLayer.TryGetValue(layer, out var list))
        {
            rects = list;
            return true;
        }
        rects = Array.Empty<SKRect>();
        return false;
    }

    /// <summary>§17.4: a caption sits in the anonymous table wrapper, OUTSIDE the table box —
    /// the table's own background, borders and outline paint only on the band between the
    /// captions. The layout Box keeps the full wrapper extent (the caption takes part in the
    /// flow height ancestors see), so the painter shrinks its copy by the caption bands this
    /// layout recorded. Without this the table's background covered a top caption and its text
    /// rendered on top of it (caption-side-applies-to-009's "Filler Text" on blue).</summary>
    internal static BoxDimensions ExcludeCaptionBands(LayoutNode table, BoxDimensions box)
    {
        if (!s_captionInsets.TryGetValue(table, out var insets) || insets.Generation != BoxEngine.Generation)
            return box;
        if (insets.Top <= 0f && insets.Bottom <= 0f) return box;
        var content = box.ContentBox;
        var top = Math.Min(content.Top + insets.Top, content.Bottom);
        var bottom = Math.Max(content.Bottom - insets.Bottom, top);
        var adjusted = box;
        adjusted.ContentBox = new SKRect(content.Left, top, content.Right, bottom);
        return adjusted;
    }

    /// <summary>CSS 2.1 §11.1.1 (erratum s.11.1.1b) with §17.4: 'overflow' on a table applies to
    /// the TABLE box, not the table wrapper box, so a clipping table clips its rows and cells to
    /// the table box's padding box (the band between the captions); the captions sit outside
    /// the table box and are not clipped by it, so their own boxes join the clip region. The
    /// clip used to be the wrapper's padding box, so cell content overflowing into a caption's
    /// margin band stayed visible (s-11-1-1b-001's red border above the square). Returns null
    /// for a box that is not a table.</summary>
    internal static SKPath? OverflowClipPath(LayoutNode table)
    {
        if (table.GetDisplay() is not (DisplayType.Table or DisplayType.InlineTable)) return null;
        var path = new SKPath();
        path.AddRect(ExcludeCaptionBands(table, table.Box).PaddingBox);
        foreach (var child in table.Children)
            if (IsCaption(child) && child.Box.BorderBox is { Width: > 0, Height: > 0 } captionBox)
                path.AddRect(captionBox);
        return path;
    }

    /// <summary>§17.5.2.1 fixed table layout: a column element's width sets its column; otherwise
    /// a first-row cell's width does (a spanning cell's is shared over its columns); the columns
    /// left over divide the remaining space equally whatever their content, and space the
    /// columns do not use is spread over all of them. Only auto layout existed, so content
    /// minimums sized fixed tables (fixed-table-layout-003*: a 120px-padded empty cell took
    /// 120px instead of its equal share).</summary>
    private static float[] ComputeFixedColumnWidths(LayoutNode table, List<CellPlacement> placements, int colCount,
        float availableW, float viewportH)
    {
        var widths = new float[colCount];
        var known = new bool[colCount];

        var columnIndex = 0;
        void Columns(LayoutNode container)
        {
            foreach (var child in container.Children)
            {
                if (IsColumnGroup(child) && child.Children.Count > 0) { Columns(child); continue; }
                if (!IsColumn(child) && !IsColumnGroup(child)) continue;
                var span = 1;
                if (child.Attributes.TryGetValue("span", out var raw) && int.TryParse(raw, out var n)) span = Math.Clamp(n, 1, 1000);
                var w = child.IsAutoWidth() ? 0f : child.GetWidth(availableW);
                for (var k = 0; k < span && columnIndex < colCount; k++, columnIndex++)
                    if (w > 0f) { widths[columnIndex] = w; known[columnIndex] = true; }
            }
        }
        Columns(table);
        // §17.5: the grid is mirrored under 'rtl' (BuildGrid); the column elements follow it.
        if (IsRtl(table)) { Array.Reverse(widths); Array.Reverse(known); }

        foreach (var p in placements.Where(p => p.Row == 0))
        {
            if (p.Cell.IsAutoWidth()) continue;
            var cols = Enumerable.Range(p.Col, Math.Min(p.ColSpan, colCount - p.Col)).Where(c => !known[c]).ToList();
            if (cols.Count == 0) continue;
            var pad = p.Cell.GetPadding(availableW, viewportH, p.Cell.GetFontSize());
            var bord = p.Cell.GetBorderWidth();
            var total = CellSpecifiedWidth(p.Cell, availableW) + pad.Left + pad.Right + bord.Left + bord.Right;
            foreach (var c in cols) { widths[c] = total / cols.Count; known[c] = true; }
        }

        var rest = Enumerable.Range(0, colCount).Where(c => !known[c]).ToList();
        var remaining = Math.Max(0f, availableW - widths.Sum());
        if (rest.Count > 0)
            foreach (var c in rest) widths[c] = remaining / rest.Count;
        else if (remaining > 0f && colCount > 0)
            for (var c = 0; c < colCount; c++) widths[c] += remaining / colCount;
        return widths;
    }

    private static float[] ComputeColumnWidths(
        LayoutNode table,
        List<CellPlacement> placements,
        int colCount,
        float availableW,
        float viewportW, float viewportH)
    {
        var widths = new float[colCount];
        var spacing = IsBorderCollapse(table) ? 0f : GetBorderSpacing(table).Horizontal;

        // Gather explicit widths from cells with colspan=1 (these columns are fixed).
        // §17.5.2.2 step 1: the column's minimum is the LARGEST minimum cell width among its
        // single-column cells, "or the column 'width', whichever is larger" — a 0.5in cell
        // under a 1in column element sits in a 1in column (column-width-001/002), and a
        // second, wider fixed cell further down the column widens it too.
        foreach (var p in placements)
        {
            if (p.ColSpan != 1) continue;
            // A cell's 'width' is its content width: the column also holds the cell's
            // padding and borders (§17.5.2.2) — a td { width: 200px; border: 3px } is 206px.
            var w = CellSpecifiedWidth(p.Cell, availableW);
            if (w > 0f)
            {
                var pad = p.Cell.GetPadding(availableW, viewportH, p.Cell.GetFontSize());
                var bord = p.Cell.GetBorderWidth();
                widths[p.Col] = Math.Max(widths[p.Col], w + pad.Left + pad.Right + bord.Left + bord.Right);
                // The minimum content width where that is greater: a 10px cell holding a word is
                // as wide as the word.
                widths[p.Col] = Math.Max(widths[p.Col], MeasureCellIntrinsic(p.Cell, availableW, viewportH).Min);
            }
        }
        var columnElementWidths = ColumnElementWidths(table, colCount, availableW);
        for (var c = 0; c < colCount; c++)
            if (widths[c] > 0f) widths[c] = Math.Max(widths[c], columnElementWidths[c]);

        var autoCols = Enumerable.Range(0, colCount).Where(c => widths[c] == 0f).ToList();
        if (autoCols.Count == 0)
        {
            // §17.5.2.2: a table wider than its columns gives them the rest, here in proportion to
            // their own widths (separated-border-model-004: one 50px cell in a 100px row).
            var total = widths.Sum();
            if (availableW > total + 0.5f && total > 0f)
                for (var c = 0; c < colCount; c++) widths[c] *= availableW / total;
            return widths;
        }

        // Measure intrinsic content min/max for each auto column from its colspan=1 cells.
        var colMin = new float[colCount];
        var colMax = new float[colCount];
        var hasContent = new bool[colCount];
        foreach (var p in placements)
        {
            if (widths[p.Col] != 0f) continue;
            var (cMin, cMax) = MeasureCellIntrinsic(p.Cell, availableW, viewportH);
            // §17.5.2.1: a column-spanning cell's widths spread over the spanned columns —
            // each gets at least its share of the cell's minimum and of its preferred width.
            // Skipping spanning cells left tables whose only content spanned columns with
            // zero-width columns (table-height-algorithm-012's rowspan=2 colspan=2 cell laid
            // its text out at width 0 and painted nothing).
            var spanShare = Math.Max(1, Math.Min(p.ColSpan, colCount - p.Col));
            var shareMin = SpanShare(cMin, spanShare, spacing);
            var shareMax = SpanShare(cMax, spanShare, spacing);
            for (var k = 0; k < spanShare; k++)
            {
                colMin[p.Col + k] = Math.Max(colMin[p.Col + k], shareMin);
                colMax[p.Col + k] = Math.Max(colMax[p.Col + k], shareMax);
                hasContent[p.Col + k] = true;
            }
        }
        // §17.5.2.2: a column (group) 'width' is a minimum for its column in automatic layout,
        // and it is also the column's preferred width: the content's wider max-content does
        // not widen it (CSS Tables 3 §3.9.3, as browsers lay it out). A 'col { width: 80px }'
        // over a long line wraps the line inside 80px (vertical-align-baseline-003's reference).
        var elementWidths = columnElementWidths;
        foreach (var c in autoCols)
            if (elementWidths[c] > 0f)
            {
                colMin[c] = Math.Max(colMin[c], elementWidths[c]);
                colMax[c] = colMin[c];
                hasContent[c] = true;
            }

        var remaining = Math.Max(0f, availableW - widths.Sum());

        // No measurable content (e.g. all-empty cells) → preserve the legacy even split.
        if (!autoCols.Any(c => hasContent[c] && colMax[c] > 0f))
        {
            var even = remaining / autoCols.Count;
            foreach (var c in autoCols) widths[c] = even;
            return widths;
        }

        var sumMin = autoCols.Sum(c => colMin[c]);
        var sumMax = autoCols.Sum(c => colMax[c]);

        if (sumMax <= remaining)
        {
            // Room for every preferred width; give each its max and share the leftover equally.
            var extra = (remaining - sumMax) / autoCols.Count;
            foreach (var c in autoCols) widths[c] = colMax[c] + extra;
        }
        else if (sumMin >= remaining || sumMax <= sumMin)
        {
            // Not even room for the minimums (table overflows) — use minimums.
            foreach (var c in autoCols) widths[c] = colMin[c];
        }
        else
        {
            // Distribute the slack between min and max proportionally to each column's flexibility.
            var slack = (remaining - sumMin) / (sumMax - sumMin);
            foreach (var c in autoCols) widths[c] = colMin[c] + (colMax[c] - colMin[c]) * slack;
        }

        return widths;
    }

    /// <summary>§17.5.2.2 (with §17.6.1): a cell spanning <paramref name="span"/> columns covers
    /// those columns AND the border-spacing gutters between them, so each column's share of the
    /// cell's width is what is left after the span-1 inner gutters, divided evenly. Dividing the
    /// whole width left a colspan=3 cell with 'width: 100px' and 20px spacing 140px wide
    /// (border-spacing-095).</summary>
    private static float SpanShare(float cellWidth, int span, float spacing) =>
        span <= 1 ? cellWidth : Math.Max(0f, cellWidth - spacing * (span - 1)) / span;

    /// <summary>Measures a table cell's intrinsic min (longest unbreakable unit) and max
    /// (preferred, no-wrap) content widths, including the cell's own padding+border.</summary>
    private static (float Min, float Max) MeasureCellIntrinsic(LayoutNode cell, float availableW, float viewportH)
    {
        var fs = cell.GetFontSize();
        var pad = cell.GetPadding(availableW, viewportH, fs);
        var bord = cell.GetBorderWidth();
        var extra = pad.Left + pad.Right + bord.Left + bord.Right;
        var (min, max) = MeasureIntrinsic(cell, viewportH);
        // CSS 2.1 §10.4 leaves min/max-width on cells undefined; CSS Tables 3 §3.10 (cell
        // inline-size contributions) floors both widths at 'min-width' and caps the
        // max-content at 'max-width', never below the minimum. An empty cell with 'min-width:
        // 1in' laid out 0px wide (min-width-applies-to-007).
        var minW = cell.GetMinWidth(availableW, fs);
        var maxW = cell.GetMaxWidth(availableW, fs);
        if (maxW < float.PositiveInfinity) max = Math.Max(min, Math.Min(max, maxW));
        // §17.5.2.2: a specified width smaller than the content's minimum gives way to that
        // minimum, and 'width: 0' is specified: the column is as narrow as its content allows
        // (html-attribute-011), not as wide as it would like.
        if (cell.HasZeroWidth()) max = min;
        if (minW > 0f) { min = Math.Max(min, minW); max = Math.Max(max, minW); }
        return (min + extra, max + extra);
    }

    /// <summary>A cell's specified content width clamped by 'max-width', then 'min-width'
    /// (CSS Tables 3 §3.10; CSS 2.1 §10.4 leaves it undefined for cells): 'width: 3in;
    /// max-width: 1in' sizes a 1in column (max-width-applies-to-007). 0 for 'auto'.</summary>
    private static float CellSpecifiedWidth(LayoutNode cell, float availableW)
    {
        if (cell.IsAutoWidth()) return 0f;
        var w = cell.GetWidth(availableW);
        if (w <= 0f) return w;
        var fs = cell.GetFontSize();
        return Math.Max(Math.Min(w, cell.GetMaxWidth(availableW, fs)), cell.GetMinWidth(availableW, fs));
    }

    /// <summary>Recursively measures intrinsic content widths (excluding the node's own box model).
    /// Block children stack, so the column needs the widest child; consecutive INLINE-level children
    /// share one line box (§10.3.5 max-content), so a run of them sums its members' widths — the
    /// old per-child max measured "b" + "c" as 9px instead of 17px and wrapped every multi-run
    /// anonymous cell. A run's min-content stays the widest member (breaks may occur between
    /// inline boxes); a BR ends the run.</summary>
    private static (float Min, float Max) MeasureIntrinsic(LayoutNode node, float viewportH)
    {
        var m = MeasureInlineIntrinsic(node, viewportH);
        return (m.Min, m.Max);
    }

    /// <summary>A box's intrinsic widths plus whether its inline content begins or ends with
    /// collapsible white space. §16.6.1 collapses a space at an inline box's edge with its
    /// neighbours' but does not remove it inside a line, so the parent's run counts it once as a
    /// boundary space: re-joining a leaf's words dropped the spaces of <c>&lt;span&gt; X
    /// &lt;/span&gt;É</c> and white-space-normal-004's last line measured 3em short, wrapping
    /// its final word onto a red line.</summary>
    /// <para><c>FirstLine</c>/<c>LastLine</c> are set when the box's own content holds a forced
    /// break (a preserved newline, §16.6): its first line joins the text before it on one line
    /// box and its last line the text after it, so a run does not add the box's widest line to
    /// its neighbours' (content-173's pre ::before and ::after shared one line, and their two
    /// widest lines summed made the cell twice as wide).</para>
    /// <para><c>FirstWord</c>/<c>LastWord</c> are a text leaf's edge words (null for any other
    /// box) and <c>SingleWord</c> says it holds no break opportunity: a run glues the last word of
    /// one leaf to the first word of the next when no white space separates them (§16.6, as
    /// one word; before-after-table-parts-001's generated <c>open-quote "Before "</c> measured
    /// its quote and its word apart, a min-content one quote narrower than the same text).</para>
    private readonly record struct InlineIntrinsic(float Min, float Max, bool LeadingSpace, bool TrailingSpace,
        float? FirstLine = null, float? LastLine = null,
        float? FirstWord = null, float? LastWord = null, bool SingleWord = false);

    private static InlineIntrinsic MeasureInlineIntrinsic(LayoutNode node, float viewportH)
    {
        if (FormLayout.IntrinsicWidth(node) is { } controlWidth)
        {
            var width = node.IsAutoWidth() ? controlWidth : node.GetWidth(0);
            return new InlineIntrinsic(width, width, false, false);
        }
        float min = 0f, max = 0f;
        float? ownFirst = null, ownLast = null;
        float? firstWord = null, lastWord = null;
        var singleWord = false;
        bool? leadingSpace = null;
        // A whitespace-only text leaf arms the run's boundary flag instead of measuring: the
        // space between two rendered atoms counts exactly once (by the atom that follows, when
        // it has a rendered predecessor). Measuring each whitespace leaf at its raw or even
        // collapsed length double-counted every interior boundary — with the spaces restored
        // to cell content, the infer-cells columns came out one to two characters too wide.
        var pendingBoundarySpace = false;
        if (!string.IsNullOrEmpty(node.DisplayText))
        {
            using var font = TextMeasure.CreateFont(node);
            var ws = node.GetWhiteSpace();
            var preserves = ws is WhiteSpace.Pre or WhiteSpace.PreWrap;
            // UAX #9 X9 / §5.2: explicit bidi embedding controls (RLE/LRE/RLO/LRO/PDF) reserve
            // zero width in table cell intrinsic sizing (bidi-008/008a/008b, bidi-009/009a/009b).
            var raw = Bidi.WithoutExplicitFormatting(node.RenderedText());
            if (string.IsNullOrWhiteSpace(raw) && !preserves)
            {
                pendingBoundarySpace = true;
            }
            else
            {
                if (!preserves && raw.Length > 0)
                {
                    leadingSpace = Array.IndexOf(CssWhiteSpace, raw[0]) >= 0;
                    pendingBoundarySpace = Array.IndexOf(CssWhiteSpace, raw[^1]) >= 0;
                }
                // Under pre / pre-wrap the newlines are the only forced breaks (§16.6): the
                // intrinsic max-content is the widest HARD line. Measuring the whole raw text
                // as one unbroken string measured every line's total (white-space-pre-001's
                // cell grew to the full container width against a 21-char widest line).
                if (preserves)
                {
                    var hardLines = raw.Split('\n');
                    if (hardLines.Length > 1)
                    {
                        ownFirst = IntrinsicSizer.Advance(hardLines[0], font, node);
                        ownLast = IntrinsicSizer.Advance(hardLines[^1], font, node);
                    }
                    foreach (var line in hardLines)
                    {
                        var w = IntrinsicSizer.Advance(line, font, node);
                        max = Math.Max(max, w);
                        if (ws == WhiteSpace.PreWrap)
                            foreach (var word in line.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries))
                                min = Math.Max(min, IntrinsicSizer.Advance(word, font, node));
                    }
                    if (ws == WhiteSpace.Pre) min = max; // pre never wraps: min = max
                }
                else
                {
                    var text = string.Join(' ', raw.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries));
                    max = IntrinsicSizer.Advance(text, font, node);
                    var words = text.Split(CssWhiteSpace, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var word in words)
                        min = Math.Max(min, IntrinsicSizer.Advance(word, font, node));
                    if (words.Length > 0)
                    {
                        firstWord = IntrinsicSizer.Advance(words[0], font, node);
                        lastWord = words.Length == 1 ? firstWord : IntrinsicSizer.Advance(words[^1], font, node);
                        singleWord = words.Length == 1;
                    }
                }
            }
        }
        float runMin = 0f, runMax = 0f;
        var runHasContent = false;
        // An inline box whose children hold a forced break passes its own first and last
        // line widths up the same way (content-173's ::before holds its text in a #text).
        float? runFirst = null;
        var blockChild = false;
        // The width of the word the run ends in when no break opportunity follows it yet (0 when
        // the run ends at a space, a box edge or an atomic inline, which all allow a break).
        var gluedTail = 0f;

        void FlushInlineRun()
        {
            if (runMax <= 0f && runMin <= 0f) { runHasContent = false; return; }
            max = Math.Max(max, runMax);
            min = Math.Max(min, runMin);
            runMin = runMax = 0f;
            runHasContent = false;
        }

        foreach (var ch in node.Children)
        {
            var d = ch.GetDisplay();
            if (d == DisplayType.None) continue;
            // §9.6: an absolutely positioned box is out of the flow and gives the cell no width.
            if (ch.TagName != "#text" && ch.GetPosition() is PositionType.Absolute or PositionType.Fixed) continue;
            if (ch.TagName == "BR") { FlushInlineRun(); pendingBoundarySpace = false; gluedTail = 0f; continue; }
            // A whitespace-only child arms the run boundary (its space renders only when the
            // run already has content, exactly once); under pre/pre-wrap it measures as text.
            if (ch.TagName == "#text" && string.IsNullOrWhiteSpace(ch.DisplayText))
            {
                var chWs = ch.GetWhiteSpace();
                if (chWs is not (WhiteSpace.Pre or WhiteSpace.PreWrap))
                { pendingBoundarySpace = true; continue; }
            }
            // A table child (block-level or inline) is sized by the table model — the sum of its
            // columns, whose widths carry the cells' padding/borders, plus the border-spacing.
            // Plain recursion measured only the cells' text and dropped the inner boxes, so the
            // shrink-wrap clamp starved the nested table: its cell then wrapped text the table
            // was sized from (table-height-algorithm-031's nested "Filler Text" cell).
            var measured = d is DisplayType.Table or DisplayType.InlineTable
                ? default
                : MeasureInlineIntrinsic(ch, viewportH);
            var (cMin, cMax) = d is DisplayType.Table or DisplayType.InlineTable
                ? IntrinsicSizer.ContentMinMax(ch, viewportH)
                : (measured.Min, measured.Max);
            // Anonymous nodes (#text, generated content, anonymous table parts) resolve their
            // style from the element they came from, so they have no box edges of their own —
            // exactly as InlineBoxEdges lays them out. Reading the host's border/padding here
            // widened every cell holding text or ::before content by its own edges again
            // (content-037/080: cell 2-4 border widths too wide). A #text never takes the host's
            // display either: it is inline content.
            var anonymous = ch.TagName.StartsWith('#');
            var fs = ch.GetFontSize();
            var boxExtra = 0f;
            if (!anonymous)
            {
                var pad = ch.GetPadding(0f, viewportH, fs);
                var bord = ch.GetBorderWidth();
                var marg = ch.GetMargin(0f, viewportH, fs);
                boxExtra = pad.Left + pad.Right + bord.Left + bord.Right + marg.Left + marg.Right;
            }
            // §10.3.2 / §17.5.2.2: a replaced element contributes its used width (intrinsic,
            // or scaled from a specified height); a non-replaced box with a fixed 'width'
            // contributes exactly that width, whatever its content (CSS Sizing 3 §5.2: a
            // definite size is its min- and max-content contribution). The leaf walk measured
            // an <img> as 0 — line-height-123's lime cell painted 0px wide — and let a
            // 'width: 200px' block's unwrapped text widen the column (c42-ibx-pad-000's
            // 580px cell pushed the control column off-screen).
            // A table's specified width stays a floor: its columns can widen it (§17.5.2). A
            // generated image ('content: url()') is replaced content too (§12.2), so the test
            // and its <img> reference measure alike (before-after-display-types-001).
            var isTable = d is DisplayType.Table or DisplayType.InlineTable;
            if (!isTable && (BoxEngine.IsReplacedImage(ch) || (!anonymous && ch.GetWidth(0f) > 0f)))
                (cMin, cMax) = IntrinsicSizer.ContentMinMax(ch, viewportH);
            var w = !isTable || anonymous ? 0f : ch.GetWidth(0f);
            if (w > 0f) { cMin = Math.Max(cMin, w); cMax = Math.Max(cMax, w); }
            var inline = ch.TagName == "#text" || d is DisplayType.Inline or DisplayType.InlineBlock
                or DisplayType.InlineTable or DisplayType.InlineFlex;
            if (inline)
            {
                // A box of nothing but collapsible white space only arms the boundary; one
                // with content brings its own edge spaces into the run's single boundary space.
                var plainInline = ch.TagName == "#text" || d is DisplayType.Inline;
                // An empty one (its white space already dropped) is transparent to it.
                if (plainInline && cMax <= 0f && cMin <= 0f && boxExtra <= 0f && !BoxEngine.IsReplacedImage(ch))
                {
                    if (measured.LeadingSpace || measured.TrailingSpace)
                    {
                        leadingSpace ??= !runHasContent;
                        pendingBoundarySpace = true;
                    }
                    continue;
                }
                if (plainInline && measured.LeadingSpace) pendingBoundarySpace = true;
                if (ch.TagName == "#text" && measured.FirstWord is { } fw && !pendingBoundarySpace && gluedTail > 0f)
                    runMin = Math.Max(runMin, gluedTail + fw);
                var tailBefore = pendingBoundarySpace ? 0f : gluedTail;
                gluedTail = ch.TagName == "#text" && measured.LastWord is { } lw && !measured.TrailingSpace
                    ? (measured.SingleWord ? tailBefore + lw : lw)
                    : 0f;
                leadingSpace ??= pendingBoundarySpace;
                if (pendingBoundarySpace && runHasContent)
                {
                    using var spaceFont = TextMeasure.CreateFont(ch);
                    runMax += IntrinsicSizer.Advance(" ", spaceFont, ch);
                }
                pendingBoundarySpace = plainInline && measured.TrailingSpace;
                runMin = Math.Max(runMin, cMin + boxExtra);
                if (plainInline && measured is { FirstLine: { } first, LastLine: { } last })
                {
                    // §16.6: the child's forced breaks end the current line inside it; only its
                    // first line continues the run and its last line starts the next one.
                    runMax += first + boxExtra;
                    runFirst ??= runMax;
                    max = Math.Max(max, Math.Max(runMax, cMax));
                    runMax = last;
                }
                else runMax += cMax + boxExtra;
                runHasContent = true;
                continue;
            }
            FlushInlineRun();
            blockChild = true;
            gluedTail = 0f;
            pendingBoundarySpace = false;
            min = Math.Max(min, cMin + boxExtra);
            max = Math.Max(max, cMax + boxExtra);
        }
        var runLast = runMax;
        FlushInlineRun();
        if (node.Children.Count > 0)
        {
            ownFirst = blockChild ? null : runFirst;
            ownLast = blockChild || runFirst is null ? null : runLast;
        }
        return new InlineIntrinsic(min, max, leadingSpace ?? pendingBoundarySpace, pendingBoundarySpace,
            ownFirst, ownLast, firstWord, lastWord, singleWord);
    }
}
