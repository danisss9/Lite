using System.Text;
using Lite;
using Lite.Interaction;
using Lite.Models;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// Form-submission encoding: the selection algorithm of HTML §4.10.22.5 and the URL-encoded
/// serialiser of §4.10.22.6, which is where a generic URI escaper goes wrong for forms (space is
/// <c>+</c>, <c>*</c> stays literal, <c>~</c> is <c>%7E</c>, and a non-ASCII character is encoded
/// in the *form's* encoding, not always UTF-8).
/// </summary>
public static class FormEncodingTests
{
    /// <summary>A stand-in for the WHATWG encoder Lane C is building: a single-byte encoding that
    /// encodes the Latin-1 range and reports anything else through the html error mode.</summary>
    private sealed class Latin1Stub : IFormEncoding
    {
        public string CanonicalName => "windows-1252";

        public byte[] GetBytes(string value)
        {
            var bytes = new List<byte>(value.Length);
            foreach (var c in value)
            {
                if (c <= 0xFF) bytes.Add((byte)c);
                else
                {
                    // Encoding Standard "html" error mode: "&#" + decimal code point + ";".
                    foreach (var b in Encoding.ASCII.GetBytes("&#" + (int)c + ";")) bytes.Add(b);
                }
            }
            return bytes.ToArray();
        }
    }

    private static string Serialize(string value) =>
        FormEncoding.SerializeUrlEncoded(value, FormEncoding.ForCanonicalName("UTF-8")!);

    [Test]
    public static void Serialize_LeavesTheSerializerSafeSetAlone()
    {
        // ASCII alphanumerics plus * - . _ are the only bytes the serialiser leaves literal.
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
        // Same character, two encodings: the whole point of the seam. é is one byte in
        // windows-1252 and two in UTF-8.
        var latin1 = new Latin1Stub();
        Equal("%E9", FormEncoding.SerializeUrlEncoded("é", latin1));
        Equal("%C3%A9", FormEncoding.SerializeUrlEncoded("é", FormEncoding.ForCanonicalName("UTF-8")!));
    }

    [Test]
    public static void Select_DefaultsToTheDocumentEncoding()
    {
        Equal("UTF-8", FormEncoding.Select(null, "UTF-8").CanonicalName);
        Equal("UTF-8", FormEncoding.Select("", "UTF-8").CanonicalName);
        // A document decoded as windows-1252 submits as windows-1252 when the encoder is available.
        var previous = FormEncoding.LabelResolver;
        try
        {
            FormEncoding.LabelResolver = label => label.Equals("windows-1252", StringComparison.OrdinalIgnoreCase)
                ? new Latin1Stub() : null;
            Equal("windows-1252", FormEncoding.Select(null, "windows-1252").CanonicalName);
        }
        finally { FormEncoding.LabelResolver = previous; }
    }

    [Test]
    public static void Select_FirstSupportedAcceptCharsetTokenWins()
    {
        var previous = FormEncoding.LabelResolver;
        try
        {
            FormEncoding.LabelResolver = label => label.Equals("windows-1252", StringComparison.OrdinalIgnoreCase)
                ? new Latin1Stub() : null;
            // "unsupported" is not an encoding label, utf-8 is supported by default, windows-1252 by
            // the stub; the first token this build can encode with wins, in attribute order.
            Equal("windows-1252", FormEncoding.Select("unsupported windows-1252 utf-8", "UTF-8").CanonicalName);
            Equal("UTF-8", FormEncoding.Select("utf-8 windows-1252", "UTF-8").CanonicalName);
            // Splitting is on spaces and commas (§4.10.22.5 step 1.1).
            Equal("windows-1252", FormEncoding.Select("bogus,windows-1252", "UTF-8").CanonicalName);
        }
        finally { FormEncoding.LabelResolver = previous; }
    }

    [Test]
    public static void Select_AllTokensUnsupportedFallsBackToUtf8()
    {
        Equal("UTF-8", FormEncoding.Select("bogus nonsense", "windows-1252").CanonicalName);
    }

    [Test]
    public static void BuildQuery_EncodesThroughTheSelectedEncoding()
    {
        var previous = FormEncoding.LabelResolver;
        try
        {
            FormEncoding.LabelResolver = label => label.Equals("windows-1252", StringComparison.OrdinalIgnoreCase)
                ? new Latin1Stub() : null;

            var form = Parser.ParseFragment(
                "<form accept-charset=\"windows-1252\"><input name=\"q\" value=\"café\"></form>")[0];
            Equal("q=caf%E9", FormSubmitter.BuildQuery(form));

            // Without accept-charset the same control encodes as UTF-8.
            var plain = Parser.ParseFragment("<form><input name=\"q\" value=\"café\"></form>")[0];
            Equal("q=caf%C3%A9", FormSubmitter.BuildQuery(plain));
        }
        finally { FormEncoding.LabelResolver = previous; }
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
    }
}
