using Lite;
using Lite.Interaction;
using Lite.Models;
using Lite.Scripting;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>
/// <c>new FormData(form)</c> builds a form's <i>entry list</i> (REC §4.10.22.4), which is a
/// different algorithm from submitting it: no percent-encoding, no <c>accept-charset</c> selection,
/// no <c>_charset_</c> substitution. Building it by serialising a query and decoding it again got
/// all three wrong, and the WPT case that catches it is
/// <c>html/semantics/forms/form-submission-0/newline-normalization.html</c> ("Constructing the
/// entry list shouldn't perform newline normalization").
/// </summary>
public static class FormDataEntryListTests
{
    private static JsEngine NewEngine(out LayoutNode body)
    {
        var sample = Parser.ParseFragment("<span></span>")[0];
        var root = new LayoutNode(null, "HTML", "", sample.Style);
        body = new LayoutNode(null, "BODY", "", sample.Style);
        root.AddChild(body);
        return JsEngine.Create(root);
    }

    private static object? Global(JsEngine e, string name) => e.RawEngine.GetValue(name).ToObject();

    [Test]
    public static void FromForm_KeepsLineBreaksInNamesAndValues()
    {
        // WPT's cases, built the way WPT builds them — through the DOM, because an attribute in the
        // HTML *source* has already had CR and CRLF normalised to LF by the input-stream
        // preprocessing step (REC §8.2.2.2) and could never carry the character under test.
        var e = NewEngine(out _);
        e.Execute(@"
            var form = document.createElement('form');
            function hidden(name, value) {
              var input = document.createElement('input');
              input.type = 'hidden';
              input.name = name;
              input.value = value;
              form.appendChild(input);
            }
            hidden('a', 'b\nc');
            hidden('d\re', 'f');
            hidden('g\rh', 'i');
            hidden('j\r\nk', 'l');
            hidden('m\n\rn', 'o');
            document.body.appendChild(form);
            var fd = new FormData(form);
            globalThis.__nl = fd.get('a');
            globalThis.__cr = fd.get('d\re');
            globalThis.__crlfName = fd.has('j\r\nk');
            globalThis.__lfcrName = fd.has('m\n\rn');");
        Equal("b\nc", (string?)Global(e, "__nl"));
        Equal("f", (string?)Global(e, "__cr"));
        True(Global(e, "__crlfName") is true, "an entry's name keeps its CRLF verbatim");
        True(Global(e, "__lfcrName") is true, "an entry's name keeps its LF-CR verbatim");
    }

    [Test]
    public static void FromForm_DoesNotPercentEncodeOrDecode()
    {
        // A value holding '%' and '+' must come through untouched: the entry list is not a query.
        // (The old encode-then-decode path happened to reproduce these particular strings, so this
        // pins the contract rather than witnessing the regression; the _charset_ test witnesses it.)
        var e = NewEngine(out _);
        e.Execute(@"
            document.body.innerHTML = '<form id=f><input name=""pct"" value=""100%25"">' +
              '<input name=""plus"" value=""a+b""><input name=""amp"" value=""a&b""></form>';
            var fd = new FormData(document.getElementById('f'));
            globalThis.__pct = fd.get('pct');
            globalThis.__plus = fd.get('plus');
            globalThis.__amp = fd.get('amp');");
        Equal("100%25", (string?)Global(e, "__pct"));
        Equal("a+b", (string?)Global(e, "__plus"));
        Equal("a&b", (string?)Global(e, "__amp"));
    }

    [Test]
    public static void FromForm_IsNotAffectedByAcceptCharset()
    {
        // Submission would pick an encoding here; entry-list construction has no encoding at all, so
        // the string the control holds is the string the entry holds even for a legacy charset.
        // Like the test above this pins the contract: whether Uri.UnescapeDataString gives a
        // legacy-written byte back is not a documented .NET behaviour to rely on either way.
        var previous = FormEncoding.LabelResolver;
        try
        {
            FormEncoding.LabelResolver = label =>
                string.Equals(label.Trim(), "windows-1252", StringComparison.OrdinalIgnoreCase)
                    ? new PassThrough(label.Trim()) : null;
            var e = NewEngine(out _);
            e.Execute(@"
                // '€' is the character that makes this observable: windows-1252 writes it as the
                // single byte 0x80, so a decode that assumes UTF-8 cannot give it back.
                document.body.innerHTML =
                  '<form id=f accept-charset=""windows-1252"">' +
                  '<input name=""q"" value=""café €20""></form>';
                globalThis.__q = new FormData(document.getElementById('f')).get('q');");
            Equal("café €20", (string?)Global(e, "__q"));
        }
        finally { FormEncoding.LabelResolver = previous; }
    }

    [Test]
    public static void FromForm_DoesNotSubstituteTheCharsetControl()
    {
        // §4.10.22.6 substitutes _charset_ at submission time; the entry list keeps the value the
        // hidden control actually has.
        var e = NewEngine(out _);
        e.Execute(@"
            document.body.innerHTML = '<form id=f>' +
              '<input type=hidden name=""_charset_"" value=""declared"">' +
              '<input name=""q"" value=""1""></form>';
            globalThis.__charset = new FormData(document.getElementById('f')).get('_charset_');");
        Equal("declared", (string?)Global(e, "__charset"));
    }

    /// <summary>An encoder that answers for the label it was asked about and never escapes — enough
    /// to prove the entry list never reaches a byte encoder at all.</summary>
    private sealed class PassThrough(string name) : IFormEncoding
    {
        public string CanonicalName => name;

        public byte[] GetBytes(string value) => System.Text.Encoding.UTF8.GetBytes(value);
    }
}
