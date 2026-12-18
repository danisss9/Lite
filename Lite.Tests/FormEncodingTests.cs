using System.Text;
using Lite;
using Lite.Interaction;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Form-submission encoding: the selection algorithm of REC §4.10.22.5 and the serialisers of
/// §4.10.22.6 (URL-encoded) and §4.10.22.7 (multipart), which is where a generic URI escaper goes
/// wrong for forms — space is <c>+</c>, <c>*</c> stays literal, <c>~</c> is <c>%7E</c>, a non-ASCII
/// character is encoded in the *form's* encoding, and the encoding itself is chosen by best fit
/// over the data, never as UTF-16.
/// </summary>
public static class FormEncodingTests
{
    /// <summary>A stand-in for the WHATWG encoder Lane C is building: a single-byte encoding that
    /// encodes the Latin-1 range and reports anything else through the html error mode.</summary>
    private sealed class SingleByteStub : IFormEncoding
    {
        private readonly string _name;

        internal SingleByteStub(string name) => _name = name;

        public string CanonicalName => _name;

        public byte[] GetBytes(string value)
        {
            var bytes = new List<byte>(value.Length);
            foreach (var c in value)
            {
                if (c <= 0xFF) bytes.Add((byte)c);
                else foreach (var b in Encoding.ASCII.GetBytes("&#" + (int)c + ";")) bytes.Add(b);
            }
            return bytes.ToArray();
        }
    }

    private static IFormEncoding Utf8 => FormEncoding.ForCanonicalName("UTF-8")!;

    /// <summary>Installs a resolver that answers for the given labels, runs the body, restores.</summary>
    private static void WithResolver(Action body, params string[] labels)
    {
        var previous = FormEncoding.LabelResolver;
        try
        {
            FormEncoding.LabelResolver = label =>
                labels.Any(l => l.Equals(label.Trim(), StringComparison.OrdinalIgnoreCase))
                    ? new SingleByteStub(label.Trim().ToLowerInvariant()) : null;
            body();
        }
        finally { FormEncoding.LabelResolver = previous; }
    }

    private static string Serialize(string value) => FormEncoding.SerializeUrlEncoded(value, Utf8);

    // ---- the URL-encoded byte rules (§4.10.22.6) ----

    [Test]
    public static void Serialize_LeavesTheSerializerSafeSetAlone()
    {
        // The REC's list, verbatim: 0x2A, 0x2D, 0x2E, 0x30-0x39, 0x41-0x5A, 0x5F, 0x61-0x7A.
        Equal("*-._", Serialize("*-._"));
        Equal("aZ09", Serialize("aZ09"));
    }

    [Test]
    public static void Serialize_EncodesStarSafeAndTildeUnsafe()
    {
        // The two characters a generic URI escaper gets wrong: '*' must stay literal (a generic
        // escaper writes %2A) and '~' must be encoded (a generic escaper leaves it raw).
        Equal("*", Serialize("*"));
        Equal("%7E", Serialize("~"));
    }

    [Test]
    public static void Serialize_SpaceBecomesPlus()
    {
        Equal("hello+world", Serialize("hello world"));
    }

    [Test]
    public static void Serialize_PercentEncodesUtf8Bytes()
    {
        Equal("%C3%A9", Serialize("é"));
        Equal("%E2%82%AC", Serialize("€"));
        Equal("%0D%0A", Serialize("\r\n"));
    }

    [Test]
    public static void Serialize_UsesTheSelectedEncoding()
    {
        Equal("%E9", FormEncoding.SerializeUrlEncoded("é", new SingleByteStub("windows-1252")));
        Equal("%C3%A9", FormEncoding.SerializeUrlEncoded("é", Utf8));
    }

    // ---- selection (§4.10.22.5) ----

    [Test]
    public static void Pick_DefaultsToTheDocumentEncoding()
    {
        Equal("UTF-8", FormEncoding.PickEncoding(null, "UTF-8").CanonicalName);
        Equal("UTF-8", FormEncoding.PickEncoding("", "UTF-8").CanonicalName);
        WithResolver(() => Equal("windows-1252", FormEncoding.PickEncoding(null, "windows-1252").CanonicalName),
            "windows-1252");
    }

    [Test]
    public static void Pick_RefusesANonAsciiCompatibleEncoding()
    {
        // REC §4.10.22.5 step 5 with the allow-non-ASCII-compatible flag unset, which is what form
        // submission always does: a form must not submit as UTF-16 even when asked outright.
        WithResolver(() =>
        {
            Equal("UTF-8", FormEncoding.PickEncoding("utf-16", "UTF-8").CanonicalName);
            Equal("UTF-8", FormEncoding.PickEncoding("utf-16le utf-16be", "UTF-8").CanonicalName);
            // ISO-2022-JP is the other non-ASCII-compatible family member in the Standard's table.
            Equal("UTF-8", FormEncoding.PickEncoding("iso-2022-jp", "UTF-8").CanonicalName);
            // A non-ASCII-compatible document encoding falls back the same way (§4.10.22.6).
            Equal("UTF-8", FormEncoding.PickEncoding(null, "UTF-16LE").CanonicalName);
            // …and a later compatible token still wins over the refused one.
            Equal("windows-1252", FormEncoding.PickEncoding("utf-16 windows-1252", "UTF-8").CanonicalName);
        }, "utf-16", "utf-16le", "utf-16be", "iso-2022-jp", "windows-1252");
    }

    [Test]
    public static void Pick_SplitsOnSpacesOnly()
    {
        // §4.10.22.5 step 2 splits on spaces; a comma is not a separator, so "utf-8,windows-1252" is
        // one token, fails to resolve, and the form falls back to UTF-8.
        WithResolver(() => Equal("UTF-8", FormEncoding.PickEncoding("utf-8,windows-1252", "UTF-8").CanonicalName),
            "windows-1252");
        Equal("UTF-8", FormEncoding.PickEncoding("utf-8 windows-1252", "UTF-8").CanonicalName);
    }

    [Test]
    public static void Pick_BestFitBeatsAttributeOrder()
    {
        // The REC's whole point: among candidates, the one that can represent the most characters
        // of THIS submission wins, so a form listing windows-1252 first still submits as UTF-8 when
        // its data contains a character windows-1252 cannot represent.
        var ascii = new[] { new FormEntry("q", "plain") };
        var nonLatin = new[] { new FormEntry("q", "日本") };
        WithResolver(() =>
        {
            Equal("windows-1252", FormEncoding.PickEncoding("windows-1252 utf-8", "UTF-8", ascii).CanonicalName);
            Equal("UTF-8", FormEncoding.PickEncoding("windows-1252 utf-8", "UTF-8", nonLatin).CanonicalName);
            // On a tie the first candidate wins.
            Equal("windows-1252", FormEncoding.PickEncoding("windows-1252 utf-8", "UTF-8",
                [new FormEntry("a", "b")]).CanonicalName);
        }, "windows-1252");
    }

    [Test]
    public static void Pick_AllUnsupportedFallsBackToUtf8()
    {
        Equal("UTF-8", FormEncoding.PickEncoding("bogus nonsense", "windows-1252").CanonicalName);
    }

    // ---- through the real form path ----

    [Test]
    public static void BuildQuery_EncodesThroughTheSelectedEncoding()
    {
        WithResolver(() =>
        {
            var form = Parser.ParseFragment(
                "<form accept-charset=\"windows-1252\"><input name=\"q\" value=\"café\"></form>")[0];
            Equal("q=caf%E9", FormSubmitter.BuildQuery(form));

            var plain = Parser.ParseFragment("<form><input name=\"q\" value=\"café\"></form>")[0];
            Equal("q=caf%C3%A9", FormSubmitter.BuildQuery(plain));

            // The best-fit rule through the same path: windows-1252 is listed first but cannot carry
            // the data, so UTF-8 wins.
            var japanese = Parser.ParseFragment(
                "<form accept-charset=\"windows-1252 utf-8\"><input name=\"q\" value=\"日本\"></form>")[0];
            Equal("q=%E6%97%A5%E6%9C%AC", FormSubmitter.BuildQuery(japanese));
        }, "windows-1252");
    }

    [Test]
    public static void BuildQuery_KeepsFormSafeSetAndUnnamedRules()
    {
        var form = Parser.ParseFragment(
            "<form><input name=\"a\" value=\"*~ .\">" +
            "<input value=\"dropped\">" +
            "<input name=\"b\" value=\"x\" disabled></form>")[0];
        Equal("a=*%7E+.", FormSubmitter.BuildQuery(form));
    }

    [Test]
    public static void BuildQuery_SubmitsAFileControlsNameOnly()
    {
        // §4.10.22.6: "If the entry's type is file, replace its value with the file's name only."
        var form = Parser.ParseFragment("<form><input type=\"file\" name=\"doc\"></form>")[0];
        var input = form.Children[0];
        FormState.Files[input.NodeKey] = [new SelectedFile("a.txt", 5, "text/plain", "hello", 0)];
        try
        {
            Equal("doc=a.txt", FormSubmitter.BuildQuery(form));
        }
        finally { FormState.Files.Remove(input.NodeKey); }
    }

    [Test]
    public static void BuildQuery_SubstitutesTheCharsetHiddenControl()
    {
        // §4.10.22.6: a hidden control named _charset_ submits the selected encoding's name.
        WithResolver(() =>
        {
            var form = Parser.ParseFragment(
                "<form accept-charset=\"windows-1252\">" +
                "<input type=\"hidden\" name=\"_charset_\" value=\"\">" +
                "<input name=\"q\" value=\"a\"></form>")[0];
            Equal("_charset_=windows-1252&q=a", FormSubmitter.BuildQuery(form));
        }, "windows-1252");

        var plain = Parser.ParseFragment(
            "<form><input type=\"hidden\" name=\"_charset_\" value=\"x\"><input name=\"q\" value=\"a\"></form>")[0];
        Equal("_charset_=UTF-8&q=a", FormSubmitter.BuildQuery(plain));
    }

    // ---- multipart (§4.10.22.7) ----

    [Test]
    public static void MultipartName_EscapesCrLfAndQuote()
    {
        Equal("a%0D%0Ab", FormEncoding.EscapeMultipartName("a\r\nb"));
        Equal("say%22hi%22", FormEncoding.EscapeMultipartName("say\"hi\""));
        // Spaces and non-ASCII are left alone: only the header-breaking three are escaped.
        Equal("a b é", FormEncoding.EscapeMultipartName("a b é"));
    }

    [Test]
    public static void MultipartValue_NormalizesLineBreaksToCrLf()
    {
        Equal("a\r\nb", FormEncoding.NormalizeMultipartValue("a\r\nb"));
        Equal("a\r\nb", FormEncoding.NormalizeMultipartValue("a\rb"));
        Equal("a\r\nb", FormEncoding.NormalizeMultipartValue("a\nb"));
        Equal("a\r\n\r\nb", FormEncoding.NormalizeMultipartValue("a\n\nb"));
    }

    [Test]
    public static void MultipartBody_UsesTheEscapedNameAndNormalizedValue()
    {
        var form = Parser.ParseFragment(
            "<form method=\"post\" enctype=\"multipart/form-data\">" +
            "<input name=\"ti&#34;tle\" value=\"one\ntwo\"></form>")[0];
        var body = FormSubmitter.BuildMultipartBody(form, "BOUND");
        Contains("name=\"ti%22tle\"", body);
        Contains("one\r\ntwo", body);
        // A non-file field must not carry a Content-Type header (§4.10.22.7).
        True(!body.Contains("Content-Type: text/plain"),
            "a non-file part must not be given a Content-Type header: " + body);
    }
}
