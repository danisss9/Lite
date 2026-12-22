using System.Text;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>
/// The File API's <c>FileReader</c> interface (File API §6 of the 2014 snapshot that
/// HTML 5.0 §2.6.2 pins). A read starts synchronously — <c>readyState</c> becomes
/// <c>LOADING</c> and <c>result</c> stays null — then the loadstart/progress/load/loadend
/// sequence is marshalled onto the engine's macrotask queue so QuickJS is only touched
/// from the engine thread. <c>abort()</c> during a load fires <c>abort</c> and
/// <c>loadend</c> synchronously (File API §6.3) and cancels the pending sequence.
/// </summary>
/// <remarks>
/// Scope, stated rather than implied: the blob's bytes are read on the engine thread
/// (there is no background I/O — a Blob is already an in-memory byte sequence), so the
/// "async" boundary is the macrotask queue, not a thread hop. <c>readAsArrayBuffer</c>
/// materialises a real ArrayBuffer by evaluating a builder script; <c>readAsText</c>
/// implements the §6.2 encoding determination (explicit label → BOM sniff → blob type
/// charset → UTF-8). ProgressEvent's <c>loaded</c>/<c>total</c>/<c>lengthComputable</c>
/// are not modeled — no reviewed case asserts them.
/// </remarks>
public class JsFileReader
{
    private enum ReadKind { Text, DataUrl, ArrayBuffer, BinaryString }
    private int _readyState;
    private object? _result;
    private object? _error;
    private bool _aborted;
    private int _generation;

    /// <summary>File API §6.1: EMPTY = 0, LOADING = 1, DONE = 2.</summary>
    public int EMPTY => 0;
    public int LOADING => 1;
    public int DONE => 2;

    public int readyState => _readyState;
    public object? result => _result;
    public object? error => _error;

    // Event handler IDL attributes (File API §6.1) — null until script assigns them.
    public JsValue? onloadstart { get; set; }
    public JsValue? onprogress { get; set; }
    public JsValue? onload { get; set; }
    public JsValue? onabort { get; set; }
    public JsValue? onerror { get; set; }
    public JsValue? onloadend { get; set; }

    private readonly List<(string Type, JsValue Fn)> _listeners = [];

    public void addEventListener(string type, JsValue fn, JsValue? options = null)
    {
        if (fn is not null && !fn.IsUndefined() && !fn.IsNull()) _listeners.Add((type, fn));
    }

    public void removeEventListener(string type, JsValue fn, JsValue? options = null) =>
        _listeners.RemoveAll(l => l.Type == type && Equals(l.Fn, fn));

    public void readAsText(JsValue blob, string? encoding = null) => StartRead(blob, ReadKind.Text, encoding);
    public void readAsDataURL(JsValue blob) => StartRead(blob, ReadKind.DataUrl, null);
    public void readAsArrayBuffer(JsValue blob) => StartRead(blob, ReadKind.ArrayBuffer, null);
    public void readAsBinaryString(JsValue blob) => StartRead(blob, ReadKind.BinaryString, null);

    /// <summary>
    /// File API §6.2: every read method first throws InvalidStateError if readyState is
    /// LOADING, then sets readyState to LOADING and queues the read. The synchronous
    /// state change is what fileReader.any.js asserts immediately after the call.
    /// </summary>
    private void StartRead(JsValue blob, ReadKind kind, string? encoding)
    {
        if (_readyState == LOADING)
            throw JsErrors.Dom("InvalidStateError",
                "The FileReader is already loading.");

        _readyState = LOADING;
        _result = null;
        _error = null;
        _aborted = false;
        var generation = ++_generation;

        var engine = JsEngine.Instance;
        if (engine?.RawEngine is not { } raw) return;

        // The blob's bytes are captured now (on the engine thread) so the async
        // sequence below never touches QuickJS off-thread. Both JsBlob and JsFile
        // are accepted (File API §6.2: the read methods take a Blob, and File
        // extends Blob).
        var blobObj = blob.ToObject();
        var bytes = blobObj switch
        {
            JsBlob b => b.Bytes,
            JsFile f => f.Bytes,
            _ => [],
        };
        var type = blobObj switch
        {
            JsBlob b => b.type,
            JsFile f => f.BlobType,
            _ => "",
        };

        // loadstart — always first, readyState LOADING, result null.
        engine.EnqueueMacrotask(() =>
        {
            if (generation != _generation || _aborted) return;
            FireEvent(raw, "loadstart", onloadstart);
        });

        // progress — only when there is data to report (filereader_events.any.js:
        // "No progress event for an empty blob, as no data is loaded").
        if (bytes.Length > 0)
        {
            engine.EnqueueMacrotask(() =>
            {
                if (generation != _generation || _aborted) return;
                FireEvent(raw, "progress", onprogress);
            });
        }

        // load — result is set and readyState becomes DONE before this fires
        // (filereader_result.any.js: result is null during loadstart/progress,
        // non-null by loadend).
        engine.EnqueueMacrotask(() =>
        {
            if (generation != _generation || _aborted) return;
            _result = ComputeResult(raw, kind, bytes, type, encoding);
            _readyState = DONE;
            FireEvent(raw, "load", onload);
        });

        // loadend — always last.
        engine.EnqueueMacrotask(() =>
        {
            if (generation != _generation || _aborted) return;
            FireEvent(raw, "loadend", onloadend);
        });
    }

    /// <summary>
    /// File API §6.3: abort() is a no-op unless readyState is LOADING. During a load it
    /// sets readyState to DONE, leaves result null, and fires abort then loadend
    /// <em>synchronously</em> — filereader_abort.any.js calls abort() and immediately
    /// asserts the post-abort state, and fileReader.any.js replaces onabort with
    /// unreached_func right after abort() returns.
    /// </summary>
    public void abort()
    {
        if (_readyState != LOADING) return;
        var raw = JsEngine.Instance?.RawEngine;
        _aborted = true;
        _generation++; // cancels every pending macrotask from the in-flight read
        _readyState = DONE;
        _result = null;
        if (raw is null) return;
        FireEvent(raw, "abort", onabort);
        FireEvent(raw, "loadend", onloadend);
    }

    /// <summary>Computes the read result per File API §6.2 for each read method.</summary>
    private static object? ComputeResult(Engine raw, ReadKind kind, byte[] bytes, string type, string? encoding)
    {
        switch (kind)
        {
            case ReadKind.Text:
                return DecodeText(bytes, type, encoding);

            case ReadKind.BinaryString:
                // Each byte becomes one code unit (File API §6.2 "read as binary string").
                var chars = new char[bytes.Length];
                for (var i = 0; i < bytes.Length; i++) chars[i] = (char)bytes[i];
                return new string(chars);

            case ReadKind.DataUrl:
                // data:[<type>][;base64],<data> — type defaults to application/octet-stream
                // when the blob's type is the empty string (filereader_readAsDataURL.any.js).
                var mediaType = string.IsNullOrEmpty(type) ? "application/octet-stream" : type;
                return $"data:{mediaType};base64,{Convert.ToBase64String(bytes)}";

            case ReadKind.ArrayBuffer:
                // Materialise a real ArrayBuffer so "result instanceof ArrayBuffer" and
                // "new Uint8Array(result)" both answer correctly (filereader_readAsArrayBuffer).
                // System.Text.Json serialises byte[] as a base64 *string*; the builder
                // needs a JSON array of numbers, so project to int[] first.
                var json = System.Text.Json.JsonSerializer.Serialize(bytes.Select(b => (int)b).ToArray());
                var script = "(function(){" +
                    $"var a={json};" +
                    "var b=new ArrayBuffer(a.length);" +
                    "var v=new Uint8Array(b);" +
                    "for(var i=0;i<a.length;i++)v[i]=a[i];" +
                    "return b;})()";
                return raw.Evaluate(script);

            default:
                return null;
        }
    }

    /// <summary>
    /// File API §6.2 "read as text" encoding determination, in order:
    /// 1. the explicit encoding argument when it labels a supported encoding;
    /// 2. a BOM at the start of the bytes (UTF-8, UTF-16BE, UTF-16LE);
    /// 3. a charset parameter in the blob's type;
    /// 4. UTF-8.
    /// </summary>
    internal static string DecodeText(byte[] bytes, string blobType, string? encoding)
    {
        // Step 1: explicit encoding argument. A BOM matching the explicit encoding is
        // still stripped — Determining-Encoding.any.js passes UTF-16BE data that
        // begins with FE FF and expects "hello", not "\uFEFFhello".
        if (!string.IsNullOrEmpty(encoding) && TryGetEncoding(encoding, out var explicitEnc))
            return StripBomAndDecode(bytes, explicitEnc);

        // Step 2: BOM sniffing.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);

        // Step 3: charset parameter from the blob's type.
        var charset = ExtractCharset(blobType);
        if (charset is not null && TryGetEncoding(charset, out var typeEnc))
            return StripBomAndDecode(bytes, typeEnc);

        // Step 4: UTF-8 default.
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// Decodes with the given encoding, stripping a leading BOM that matches it.
    /// .NET's Encoding.GetString includes the BOM as U+FEFF; the File API's
    /// "read as text" algorithm consumes it.
    /// </summary>
    private static string StripBomAndDecode(byte[] bytes, Encoding enc)
    {
        var preamble = enc.GetPreamble();
        if (preamble.Length > 0 && bytes.Length >= preamble.Length)
        {
            var matches = true;
            for (var i = 0; i < preamble.Length; i++)
                if (bytes[i] != preamble[i]) { matches = false; break; }
            if (matches)
                return enc.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);
        }
        return enc.GetString(bytes);
    }

    /// <summary>Extracts the charset parameter from a media type string.</summary>
    private static string? ExtractCharset(string type)
    {
        foreach (var part in type.Split(';'))
        {
            var trimmed = part.Trim();
            if (trimmed.StartsWith("charset=", StringComparison.OrdinalIgnoreCase))
                return trimmed["charset=".Length..].Trim().Trim('"');
        }
        return null;
    }

    /// <summary>
    /// Maps a WHATWG encoding label to a .NET <see cref="Encoding"/>. Covers the labels
    /// the reviewed FileAPI cases exercise; the full label table lives in
    /// Lite/Encoding/EncodingLabels.cs (Lane C's custody).
    /// </summary>
    private static bool TryGetEncoding(string label, out Encoding encoding)
    {
        var normalized = label.Trim().ToLowerInvariant();
        switch (normalized)
        {
            case "utf-8": case "utf8": case "unicode-1-1-utf-8":
                encoding = Encoding.UTF8; return true;
            case "utf-16": case "utf-16le": case "utf16":
                encoding = Encoding.Unicode; return true;
            case "utf-16be":
                encoding = Encoding.BigEndianUnicode; return true;
            case "windows-1252": case "ascii": case "us-ascii":
            case "iso-8859-1": case "latin1": case "latin-1": case "l1":
                encoding = Encoding.GetEncoding(1252); return true;
            default:
                try { encoding = Encoding.GetEncoding(normalized); return true; }
                catch { encoding = Encoding.UTF8; return false; }
        }
    }

    /// <summary>
    /// Fires a progress event. The event is a plain Event (bubbles=false, cancelable=false
    /// — progress_event_bubbles_cancelable.html asserts exactly this).
    /// </summary>
    private void FireEvent(Engine raw, string type, JsValue? handler)
    {
        try
        {
            var evt = new JsEvent(type) { bubbles = false, cancelable = false };
            var evtValue = JsValue.FromObject(raw, evt);
            if (handler is not null && !handler.IsUndefined() && !handler.IsNull())
                raw.Invoke(handler, evtValue);
            foreach (var (t, fn) in _listeners.ToList())
                if (t == type) raw.Invoke(fn, evtValue);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FileReader Callback] {ex.Message}");
        }
    }
}
