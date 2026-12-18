using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace Lite.Conformance.Harness;

/// <summary>
/// The subset of wptserve's template substitution this harness can answer.
///
/// WPT pages are templates: <c>{{host}}</c>, <c>{{ports[http][1]}}</c>, <c>{{domains[www]}}</c>,
/// <c>{{GET[name]}}</c> and a few more are replaced when the file is served. This harness serves
/// the vendored corpus with static-file middleware, so the tokens used to reach the engine raw and
/// the page died on its first line -- the single largest source of false <c>empty</c> outcomes in
/// the reviewed queue (lane B traced 26 of 37 to it).
///
/// The rule is deliberately narrow: a token is replaced only when this harness can answer it
/// truthfully, and every other token is left exactly as written. A page that needs real wptserve
/// (pyscript handlers, TLS origins, multi-port servers) must still fail rather than be served
/// something plausible but wrong.
/// </summary>
internal static class WptTemplate
{
    private static readonly Regex Token = new(@"\{\{(?<name>[^{}]+)\}\}", RegexOptions.Compiled);

    private const string Host = "127.0.0.1";

    /// <summary>
    /// Substitutes the answerable tokens in <paramref name="text"/>. <paramref name="port"/> is the
    /// port the request arrived on, so a page asking for another port gets this one: the harness
    /// runs a single HTTP origin, and a page that needs two distinct origins is exactly the kind of
    /// case the applicability review has to decide, not something this server can fake.
    /// </summary>
    internal static string Substitute(string text, int port, IQueryCollection query, out int replaced)
    {
        var count = 0;
        var result = Token.Replace(text, match =>
        {
            if (!TryAnswer(match.Groups["name"].Value.Trim(), port, query, out var value)) return match.Value;
            count++;
            return value;
        });
        replaced = count;
        return result;
    }

    private static bool TryAnswer(string name, int port, IQueryCollection query, out string value)
    {
        value = "";
        if (name.Equals("host", StringComparison.Ordinal)) { value = Host; return true; }
        if (name.Equals("hostname", StringComparison.Ordinal)) { value = Host; return true; }

        // {{ports[http][0]}}, {{ports[http][1]}}, {{ports[https][0]}} -- one origin here, so every
        // port token answers with the port that served the request.
        if (name.StartsWith("ports[", StringComparison.Ordinal) && name.EndsWith(']'))
        {
            value = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        // {{domains[www]}}, {{domains[www1]}} -- one host here, so every subdomain is the host.
        if (name.StartsWith("domains[", StringComparison.Ordinal) && name.EndsWith(']'))
        {
            value = Host;
            return true;
        }

        if (name.StartsWith("location[", StringComparison.Ordinal) && name.EndsWith(']'))
        {
            value = name["location[".Length..^1] switch
            {
                "host" => Host,
                "hostname" => Host,
                "scheme" => "http",
                "port" => port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "server" => Host + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => null!,
            };
            if (value is null) return false;
            return true;
        }

        // {{GET[name]}} is the query value, empty when the parameter is absent -- which is what
        // wptserve does, and what a test's own default then handles.
        if (name.StartsWith("GET[", StringComparison.Ordinal) && name.EndsWith(']'))
        {
            var key = name["GET[".Length..^1];
            var separator = key.IndexOf(':');
            var fallback = separator >= 0 ? key[(separator + 1)..] : "";
            if (separator >= 0) key = key[..separator];
            value = query.TryGetValue(key, out var given) && given.Count > 0 && given[0] is { } first
                ? first ?? fallback
                : fallback;
            return true;
        }

        return false;
    }
}
