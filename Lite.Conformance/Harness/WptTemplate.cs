using System.Text;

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
///
/// The pass works on <b>bytes</b>, not text. A page is served in its own encoding -- the
/// <c>encoding/legacy-mb-*</c> corpus pages are shift_jis/big5/euc-kr bodies whose bytes a
/// UTF-8 round trip would mangle, and a decoded tuple would also silently drop a BOM. Tokens and
/// their answers are ASCII, so scanning for <c>{{</c> in the byte stream and splicing ASCII bytes
/// back in is both exact and encoding-agnostic.
/// </summary>
internal static class WptTemplate
{
    private const string Host = "127.0.0.1";

    /// <summary>Longest token name considered. Real ones are scheme accessors of the form
    /// <c>ports[http][0]</c>; the bound stops a stray <c>{{</c> in prose or JS from swallowing the
    /// rest of the file as a candidate name.</summary>
    private const int MaxNameLength = 96;

    private const byte Open = (byte)'{';
    private const byte Close = (byte)'}';

    /// <summary>
    /// Substitutes the answerable tokens in <paramref name="source"/>. <paramref name="port"/> is
    /// the port the request arrived on, so a page asking for another port gets this one: the
    /// harness runs a single HTTP origin, and a page that needs two distinct origins is exactly the
    /// kind of case the applicability review has to decide, not something this server can fake.
    /// <paramref name="get"/> answers <c>{{GET[name]}}</c> lookups and may be null.
    /// Returns false when nothing was replaced, leaving <paramref name="result"/> as the input so
    /// the caller can fall through to the ordinary static path untouched.
    /// </summary>
    internal static bool TrySubstitute(byte[] source, int port, Func<string, string?>? get,
        out byte[] result, out int replaced)
    {
        result = source;
        replaced = 0;

        var open = FindOpen(source, 0);
        if (open < 0) return false;

        using var body = new MemoryStream(source.Length + 64);
        var written = 0;
        while (open >= 0)
        {
            var close = -1;
            for (var k = open + 2; k < source.Length && k - open - 2 <= MaxNameLength; k++)
            {
                // '{' inside means this brace run is not a token at all (a nested document, a CSS
                // rule, a JS object literal); only the first '}' can close it.
                if (source[k] == Open) break;
                if (source[k] == Close) { close = k; break; }
            }

            // A token is {{name}} with a non-empty name and no inner braces. Anything else is
            // skipped by advancing one byte past the opening run, so overlapping '{{' keep working.
            if (close <= open + 2 || close + 1 >= source.Length || source[close + 1] != Close)
            {
                open = FindOpen(source, open + 2);
                continue;
            }

            if (!TryDecodeName(source, open + 2, close - open - 2, out var name) ||
                !TryAnswer(name, port, get, out var value))
            {
                open = FindOpen(source, open + 2);
                continue;
            }

            body.Write(source, written, open - written);
            var answer = Encoding.ASCII.GetBytes(value);
            body.Write(answer, 0, answer.Length);
            replaced++;
            written = close + 2;
            open = FindOpen(source, written);
        }

        if (replaced == 0) return false;
        body.Write(source, written, source.Length - written);
        result = body.ToArray();
        return true;
    }

    private static int FindOpen(byte[] source, int from)
    {
        for (var i = from; i + 1 < source.Length; i++)
            if (source[i] == Open && source[i + 1] == Open) return i;
        return -1;
    }

    /// <summary>Token names are ASCII; a name carrying any high byte is not one of ours and is
    /// left exactly as written rather than decoded through a guess.</summary>
    private static bool TryDecodeName(byte[] source, int offset, int count, out string name)
    {
        var chars = new char[count];
        for (var i = 0; i < count; i++)
        {
            var b = source[offset + i];
            if (b is < 0x20 or > 0x7e) { name = ""; return false; }
            chars[i] = (char)b;
        }
        name = new string(chars).Trim();
        return name.Length > 0;
    }

    private static bool TryAnswer(string name, int port, Func<string, string?>? get, out string value)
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
            var key = name["location[".Length..^1];
            var portText = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var answer = key switch
            {
                "host" => Host,
                "hostname" => Host,
                "scheme" => "http",
                "port" => portText,
                "server" => Host + ":" + portText,
                _ => null,
            };
            if (answer is null) return false;
            value = answer;
            return true;
        }

        // {{GET[name]}} is the query value, empty when the parameter is absent -- which is what
        // wptserve does, and what a test's own default then handles. {{GET[name:default]}} takes the
        // default only when the parameter is ABSENT: a present-but-empty parameter is the page's own
        // value and stays empty, matching wptserve's request.GET.first(name, default).
        if (name.StartsWith("GET[", StringComparison.Ordinal) && name.EndsWith(']'))
        {
            var key = name["GET[".Length..^1];
            var separator = key.IndexOf(':');
            var fallback = separator >= 0 ? key[(separator + 1)..] : "";
            if (separator >= 0) key = key[..separator];
            value = get?.Invoke(key) ?? fallback;
            return true;
        }

        return false;
    }
}
