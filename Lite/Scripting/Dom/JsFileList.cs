using Lite.Interaction;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>
/// The File interface (File API §5.3 — a Blob with name/lastModified) exposed to
/// JavaScript. Two construction paths:
/// <list type="bullet">
/// <item><c>internal JsFile(SelectedFile)</c> — file input elements; the SelectedFile
/// from <c>Lite.Interaction</c> backs the reads.</item>
/// <item><c>public JsFile(JsValue[], string, JsValue?)</c> — the <c>new File(...)</c>
/// constructor (File API §5.3); fileBits are assembled exactly as the Blob constructor
/// assembles them (delegated to <see cref="JsBlob"/>), the name is USVString-converted,
/// and the endings/lastModified options are validated.</item>
/// </list>
/// </summary>
public class JsFile
{
    private readonly SelectedFile? _file;
    private readonly JsBlob? _blob;
    private readonly string _name;
    private readonly double _lastModified;

    /// <summary>File input element path — the SelectedFile backs name/size/type/reads.</summary>
    internal JsFile(SelectedFile file)
    {
        _file = file;
        _name = file.Name;
        _lastModified = file.LastModified;
    }

    /// <summary>
    /// <c>new File(fileBits, fileName, options)</c> (File API §5.3). fileBits is the
    /// same BlobPart sequence the Blob constructor accepts — delegated to
    /// <see cref="JsBlob"/> so USVString conversion, binary parts, and type normalization
    /// are identical. The name is USVString-converted (§5.3 step 3). The endings option
    /// must be "transparent" (default) or "native" — any other value is a TypeError
    /// (§5.3 step 5; File-constructor-endings.any.js).
    /// </summary>
    public JsFile(JsValue[] fileBits, string fileName, JsValue? options = null)
    {
        ValidateEndings(options);
        var normalizedBits = NormalizeEndings(fileBits, options);
        _blob = new JsBlob(normalizedBits, options);
        _name = JsBlob.ToUsvString(fileName);
        _lastModified = ExtractLastModified(options);
    }

    public string name => _name;
    public double size => _file != null ? _file.Size : _blob?.size ?? 0;
    public string type => _file?.Type ?? _blob?.type ?? "";
    public double lastModified => _lastModified;

    /// <summary>Blob.text() — resolves to the file's text content.</summary>
    public string text() => _file?.TextContent ?? _blob?.text() ?? "";

    /// <summary>The file's raw bytes — what FileReader reads and what size reports.</summary>
    internal byte[] Bytes => _file != null
        ? System.Text.Encoding.UTF8.GetBytes(_file.TextContent)
        : _blob?.Bytes ?? [];

    /// <summary>The blob's type — used by blob: URL resolution for Content-Type.</summary>
    internal string BlobType => _file?.Type ?? _blob?.type ?? "";

    /// <summary>
    /// File API §5.3 step 5: the endings option must be "transparent" (the default) or
    /// "native". WebIDL enum conversion: an <em>absent</em> property (undefined) uses
    /// the default; a <em>present</em> null converts to the string "null", which is not
    /// a valid enum value and throws (File-constructor-endings.any.js tests null, "",
    /// case variants, numbers, and objects — all must throw).
    /// </summary>
    private static void ValidateEndings(JsValue? options)
    {
        if (options is null || !options.IsObject()) return;
        var endings = options.AsObject().Get("endings");
        if (endings.IsUndefined()) return; // absent → default "transparent"
        // Present (including null): WebIDL converts to DOMString then validates.
        // null → "null", which is not a valid EndingType.
        var value = endings.IsNull() ? "null" : endings.AsString();
        if (value is not ("transparent" or "native"))
            throw JsErrors.Native("TypeError",
                $"Failed to construct 'File': The provided value '{value}' is not a valid enum value of type EndingType.");
    }

    /// <summary>
    /// File API §5.3: with endings:"native", every CR, LF, and CRLF in string parts is
    /// normalized to the platform's native line ending (Environment.NewLine — CRLF on
    /// Windows). "transparent" (the default) leaves the bits untouched.
    /// </summary>
    private static JsValue[] NormalizeEndings(JsValue[] fileBits, JsValue? options)
    {
        if (options is null || !options.IsObject()) return fileBits;
        var endings = options.AsObject().Get("endings");
        if (endings.IsUndefined() || endings.IsNull()) return fileBits;
        if (endings.AsString() != "native") return fileBits;

        var newline = Environment.NewLine;
        var result = new JsValue[fileBits.Length];
        for (var i = 0; i < fileBits.Length; i++)
        {
            if (fileBits[i].IsString())
            {
                var text = fileBits[i].AsString();
                // Normalize CRLF → LF → native, then lone CR → native.
                var normalized = text
                    .Replace("\r\n", "\n")
                    .Replace("\r", "\n")
                    .Replace("\n", newline);
                result[i] = normalized;
            }
            else
            {
                result[i] = fileBits[i];
            }
        }
        return result;
    }

    /// <summary>
    /// File API §5.3: lastModified defaults to the current time; the options dictionary
    /// can override it with a numeric value.
    /// </summary>
    private static double ExtractLastModified(JsValue? options)
    {
        if (options is not null && options.IsObject())
        {
            var lm = options.AsObject().Get("lastModified");
            if (lm.IsNumber()) return lm.AsNumber();
        }
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}

/// <summary>The FileList returned by HTMLInputElement.files (an ordered, indexable collection).</summary>
public class JsFileList
{
    private readonly IReadOnlyList<SelectedFile> _files;
    internal JsFileList(IReadOnlyList<SelectedFile> files) => _files = files;

    public int length => _files.Count;

    public JsFile? item(int index) =>
        index >= 0 && index < _files.Count ? new JsFile(_files[index]) : null;

    /// <summary>Indexer so files[i] works from JS.</summary>
    public JsFile? this[int index] => item(index);
}
