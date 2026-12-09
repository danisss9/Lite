using Lite;
using Lite.Extensions;
using Lite.Layout;
using Lite.Models;
using Lite.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>The UA 'vertical-align' rows for table parts (CSS 2.1 Appendix D; HTML rendering
/// §10.3.8 / §15.3.8): <c>thead, tbody, tfoot, table &gt; tr { vertical-align: middle }</c> and
/// <c>tr, td, th { vertical-align: inherit }</c>. The UA declarations rank below every author
/// declaration, presentational hints included (§6.4.1, §6.4.4), and the cells' 'inherit' reads
/// the row's and row group's resolved value on the first layout (§6.2.1).</summary>
public static class TableRowVerticalAlignTests
{
    private const string Css =
        "<style>body{margin:0} table{border-spacing:0} td{padding:0}" +
        " .tall{height:100px;width:10px} .s{height:10px;width:10px}</style>";

    private static LayoutNode Layout(string body)
    {
        var page = Parser.ParseChildPage("<!DOCTYPE html>" + Css + body, isSrcdoc: true, "http://test/", 800, 600);
        BoxEngine.Layout(page.Root, 800, 600);
        return page.Root;
    }

    private static LayoutNode? Find(LayoutNode node, string id)
    {
        if (node.Id == id) return node;
        foreach (var c in node.Children)
            if (Find(c, id) is { } found) return found;
        return null;
    }

    /// <summary>The small box's top offset inside its 100px row.</summary>
    private static float Offset(LayoutNode root, string table, string box) =>
        Find(root, box)!.Box.BorderBox.Top - Find(root, table)!.Box.BorderBox.Top;

    private static string Row(string trAttrs = "", string tdAttrs = "") =>
        $"<tr{trAttrs}><td><div class='tall'></div></td><td{tdAttrs}><div class='s' id='s'></div></td></tr>";

    [Test]
    public static void UaRows_CentreACellInItsRowByDefault()
    {
        var root = Layout("<table id='t'>" + Row() + "</table>");
        var off = Offset(root, "t", "s");
        True(Math.Abs(off - 45f) < 0.5f, $"a cell with no author 'vertical-align' is middle-aligned (45px), got {off}");
    }

    [Test]
    public static void UaRows_LoseToTheStyleAttribute()
    {
        var root = Layout("<table id='t'>" + Row(tdAttrs: " style='vertical-align: bottom'") + "</table>");
        var off = Offset(root, "t", "s");
        True(Math.Abs(off - 90f) < 0.5f, $"style='vertical-align: bottom' beats the UA rows (90px), got {off}");
    }

    [Test]
    public static void UaRows_LoseToAnAuthorRule()
    {
        var root = Layout("<style>td.top{vertical-align:top}</style><table id='t'>" + Row(tdAttrs: " class='top'") + "</table>");
        var off = Offset(root, "t", "s");
        True(Math.Abs(off) < 0.5f, $"an author rule beats the UA rows (0px), got {off}");
    }

    [Test]
    public static void UaRows_LoseToTheValignHintOnTheCellRowAndRowGroup()
    {
        // §6.4.4: a presentational hint is an author declaration of specificity zero, so it
        // outranks the UA sheet; the cell's UA 'inherit' then carries the row's or row group's
        // hinted value down (§6.2.1).
        var cell = Layout("<table id='t'>" + Row(tdAttrs: " valign='top'") + "</table>");
        True(Math.Abs(Offset(cell, "t", "s")) < 0.5f, $"td valign=top (0px), got {Offset(cell, "t", "s")}");
        var row = Layout("<table id='t'>" + Row(trAttrs: " valign='bottom'") + "</table>");
        True(Math.Abs(Offset(row, "t", "s") - 90f) < 0.5f, $"tr valign=bottom (90px), got {Offset(row, "t", "s")}");
        var group = Layout("<table id='t'><tbody valign='top'>" + Row() + "</tbody></table>");
        True(Math.Abs(Offset(group, "t", "s")) < 0.5f, $"tbody valign=top (0px), got {Offset(group, "t", "s")}");
    }

    [Test]
    public static void UaRows_AuthorRuleOnTheRowGroupReachesTheCellsThroughInherit()
    {
        var root = Layout("<style>tbody{vertical-align:bottom}</style><table id='t'>" + Row() + "</table>");
        var off = Offset(root, "t", "s");
        True(Math.Abs(off - 90f) < 0.5f, $"tbody {{ vertical-align: bottom }} reaches the cell (90px), got {off}");
    }

    [Test]
    public static void UaRows_XhtmlDirectTableRowWithoutTbody_IsMiddleAligned()
    {
        // In XHTML there is no implicit <tbody>: 'table > tr { vertical-align: middle }' (0,0,2)
        // must outrank 'tr, td, th { vertical-align: inherit }' (0,0,1) (§6.4.3), and the cell's
        // 'inherit' must resolve to 'middle' on the first layout (c42-ibx-pad-000).
        var xhtml =
            "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.1//EN\" \"http://www.w3.org/TR/xhtml11/DTD/xhtml11.dtd\">" +
            "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head>" + Css + "</head><body>" +
            "<table id='t'>" + Row() + "</table></body></html>";
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapGet("/page.xht", async ctx =>
        {
            ctx.Response.ContentType = "application/xhtml+xml; charset=utf-8";
            await ctx.Response.WriteAsync(xhtml);
        });
        app.Start();
        try
        {
            using var session = new BrowserSession();
            var url = app.Urls.First().TrimEnd('/') + "/page.xht";
            var page = Parser.TraversePage(new NavigationRequest(url), 800, 600, session);
            BoxEngine.Layout(page.Root, 800, 600);
            var off = Offset(page.Root, "t", "s");
            True(Math.Abs(off - 45f) < 0.5f, $"XHTML table > tr without tbody is middle-aligned (45px), got {off}");
        }
        finally
        {
            app.StopAsync().Wait();
        }
    }
}
