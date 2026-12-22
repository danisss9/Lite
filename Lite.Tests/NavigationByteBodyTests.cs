using System.Net;
using System.Net.Sockets;
using System.Text;
using Lite.Network;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// S1 batch 12 (rulings-batch-12.md §1.2): the navigation byte body. REC §4.10.22.5–§4.10.22.7
/// put the *selected submission encoding's bytes* on the wire, so a <see cref="NavigationRequest"/>
/// that carries pre-encoded bytes must send them verbatim; the string case falls back to UTF-8.
/// Each test runs a loopback <see cref="HttpListener"/> that captures the raw request body, so
/// the assertion is on the wire bytes, not on an intermediate string. The byte fixtures use
/// sequences that are invalid UTF-8 (0x80, 0xC3 0x28, 0xFF): any sender that round-trips the
/// body through a string re-encodes and corrupts them, which is exactly the defect this batch
/// removes — the fixtures fail on that wrong engine by construction.
/// </summary>
public static class NavigationByteBodyTests
{
    [Test]
    public static void ByteBody_SendsCarriedBytesVerbatim()
    {
        var payload = new byte[] { 0x80, 0x41, 0xC3, 0x28, 0xFF, 0x00 };
        using var server = new CaptureServer();
        Parser.TraversePage(new NavigationRequest(server.Url, "POST",
            ContentType: "application/x-www-form-urlencoded", BodyBytes: payload));
        var captured = server.LastRequest ?? throw new Exception("no request reached the listener");
        Equal(Convert.ToHexString(payload), Convert.ToHexString(captured.Body));
        Equal("application/x-www-form-urlencoded", captured.ContentType);
    }

    [Test]
    public static void ByteBody_LegacyEncoderBytesSurviveTheWire()
    {
        // The gbk encoding of U+20AC is the single byte 0x80 (the WPT gbk-encoder contract);
        // a UTF-8 sender would put E2 82 AC on the wire instead.
        var payload = new byte[] { 0x80 };
        using var server = new CaptureServer();
        Parser.TraversePage(new NavigationRequest(server.Url, "POST",
            ContentType: "text/plain;charset=gbk", BodyBytes: payload));
        var captured = server.LastRequest ?? throw new Exception("no request reached the listener");
        Equal("80", Convert.ToHexString(captured.Body));
        True(captured.ContentType?.StartsWith("text/plain") == true,
            $"content type preserved, got {captured.ContentType}");
    }

    [Test]
    public static void StringBody_FallsBackToUtf8()
    {
        // Preservation case: the string path keeps its historical UTF-8 encoding.
        const string body = "q=\u20AC&x=1";
        using var server = new CaptureServer();
        Parser.TraversePage(new NavigationRequest(server.Url, "POST", Body: body,
            ContentType: "application/x-www-form-urlencoded"));
        var captured = server.LastRequest ?? throw new Exception("no request reached the listener");
        Equal(Convert.ToHexString(Encoding.UTF8.GetBytes(body)), Convert.ToHexString(captured.Body));
    }

    [Test]
    public static void BytesWinWhenBothBodyFormsAreCarried()
    {
        var payload = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        using var server = new CaptureServer();
        Parser.TraversePage(new NavigationRequest(server.Url, "POST", Body: "ignored-string",
            ContentType: "application/octet-stream", BodyBytes: payload));
        var captured = server.LastRequest ?? throw new Exception("no request reached the listener");
        Equal(Convert.ToHexString(payload), Convert.ToHexString(captured.Body));
    }

    [Test]
    public static void GetWithoutBody_SendsNoContent()
    {
        // Preservation case: a plain GET still carries no request body.
        using var server = new CaptureServer();
        Parser.TraversePage(new NavigationRequest(server.Url));
        var captured = server.LastRequest ?? throw new Exception("no request reached the listener");
        Equal(0, captured.Body.Length);
    }

    /// <summary>A one-shot loopback server that records the raw request body and answers a
    /// minimal HTML document so <see cref="Parser.TraversePage"/> completes its parse.</summary>
    private sealed class CaptureServer : IDisposable
    {
        private readonly HttpListener _listener;
        private readonly Task _loop;

        internal CaptureServer()
        {
            var port = FreePort();
            Url = $"http://127.0.0.1:{port}/capture";
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _loop = Task.Run(ServeLoop);
        }

        internal string Url { get; }
        internal CapturedRequest? LastRequest { get; private set; }

        private async Task ServeLoop()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch (HttpListenerException) { return; }
                catch (ObjectDisposedException) { return; }
                byte[] body;
                using (var ms = new MemoryStream())
                {
                    await ctx.Request.InputStream.CopyToAsync(ms);
                    body = ms.ToArray();
                }
                LastRequest = new CapturedRequest(body, ctx.Request.ContentType);
                var response = Encoding.UTF8.GetBytes(
                    "<!doctype html><html><head><title>t</title></head><body><p>ok</p></body></html>");
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = response.Length;
                await ctx.Response.OutputStream.WriteAsync(response);
                ctx.Response.Close();
            }
        }

        public void Dispose()
        {
            _listener.Stop();
            _listener.Close();
            try { _loop.Wait(TimeSpan.FromSeconds(5)); } catch { /* listener already gone */ }
        }

        private static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }

    private sealed record CapturedRequest(byte[] Body, string? ContentType);
}
