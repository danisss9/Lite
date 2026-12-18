using System.Net;
using System.Net.Sockets;

namespace Lite.Network;

/// <summary>
/// Name resolution for the request paths, with a fail-fast answer.
/// </summary>
/// <remarks>
/// <para>
/// A browsing context that cannot resolve a host must report a network error <em>promptly</em>:
/// <c>XMLHttpRequest</c> fires <c>error</c> (XHR §4.6.6's request-error steps) and <c>fetch</c>
/// rejects its promise. Leaving it to <see cref="HttpClient"/> is wrong on this machine and on CI —
/// a name that does not resolve spends the socket handler's connect budget before failing, which in
/// the WPT suites means a page with a dozen cross-origin subtests never finishes inside its budget
/// and reports nothing at all rather than twenty honest failures.
/// </para>
/// <para>
/// The check is a plain <see cref="Dns.GetHostAddresses(string)"/> in front of the handler, with the
/// answers cached in-process: positive for a while, negative briefly (so a name that starts working
/// mid-run is not poisoned, and a page that asks the same bad host twenty times pays for one lookup).
/// IP literals — which is what the conformance server itself uses — never touch the resolver.
/// </para>
/// </remarks>
internal static class HostResolution
{
    private static readonly TimeSpan PositiveLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan NegativeLifetime = TimeSpan.FromSeconds(2);
    private static readonly Dictionary<string, (bool Resolved, DateTime Expires)> Cache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    /// <summary>Whether the host can be resolved right now. Fast for IP literals.</summary>
    internal static bool CanResolve(string? host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        if (IPAddress.TryParse(host.Trim('[', ']'), out _)) return true;

        lock (Gate)
        {
            if (Cache.TryGetValue(host, out var entry) && entry.Expires > DateTime.UtcNow)
                return entry.Resolved;
        }

        bool resolved;
        try
        {
            resolved = Dns.GetHostAddresses(host).Length > 0;
        }
        catch (SocketException)
        {
            resolved = false;
        }
        catch (ArgumentException)
        {
            resolved = false;
        }

        lock (Gate)
        {
            Cache[host] = (resolved, DateTime.UtcNow + (resolved ? PositiveLifetime : NegativeLifetime));
        }
        return resolved;
    }

    /// <summary>The message a request path reports when the name does not resolve — the failure a
    /// browser surfaces as a network error, named so a reader can tell it from a CORS rejection.</summary>
    internal static string FailureMessage(string host) => $"Name resolution failed: {host}";
}
