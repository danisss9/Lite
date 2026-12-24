using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Lite.Conformance.Harness;

/// <summary>
/// Stands in for http://software.hixie.ch/utilities/cgi/test-tools/delayed-file, which returns the text
/// in its own URL after a pause. css/CSS2 cascade-import-003 and -004 load all their style sheets from
/// it, so a run that could not reach that site in time failed both. The pauses stay: sheets that
/// arrive out of order are what the two cases are about.
/// </summary>
internal static class DelayedFile
{
    /// <summary>The cases ask for at most 8 seconds.</summary>
    private const double LongestPause = 30;

    internal static bool IsSite(string host) => host.Equals("software.hixie.ch", StringComparison.OrdinalIgnoreCase);

    internal static async Task<bool> TryHandleAsync(HttpContext ctx)
    {
        if (!IsSite(ctx.Request.Host.Host)) return false;
        var query = ctx.Request.Query;
        if (ctx.Request.Path != "/utilities/cgi/test-tools/delayed-file" ||
            !double.TryParse(query["pause"], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var pause) ||
            pause > LongestPause)
        {
            // Nothing else of the site is known here, so a page that asks for it fails visibly.
            ctx.Response.StatusCode = StatusCodes.Status404NotFound;
            return true;
        }
        await Task.Delay(TimeSpan.FromSeconds(pause), ctx.RequestAborted);
        ctx.Response.ContentType = query["mime"].ToString();
        ctx.Response.Headers.CacheControl = "no-cache";
        await ctx.Response.WriteAsync(query["text"].ToString(), ctx.RequestAborted);
        return true;
    }
}
