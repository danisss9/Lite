using Lite.QuickJs;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>HTML §8.3 structured clone: the postMessage/MessagePort data path. The value is
/// serialized to a flat descriptor table in the source realm (primitives, plain objects and
/// arrays with index back-references for cycles, Date, RegExp, Map, Set, the Error types,
/// ArrayBuffer and the typed-array views) and materialized in the target realm. Anything the
/// algorithm cannot clone — functions, symbols, DOM wrappers, instances of page classes —
/// raises DataCloneError instead of silently flattening: the previous JSON route dropped
/// functions and turned cyclic references into source-realm handles that crossed engines.</summary>
internal static class StructuredClone
{
    /// <summary>Clones <paramref name="value"/> from the <paramref name="source"/> realm into the
    /// <paramref name="target"/> realm.</summary>
    internal static JsValue Clone(Engine source, JsValue value, Engine target)
    {
        string json;
        try
        {
            using var serialize = source.Realm.Global().Get("__liteCloneSerialize");
            using var serialized = serialize.Call(arguments: [value.Native.Clone()]);
            json = serialized.AsString();
        }
        catch (QuickJsException)
        {
            // The source walker raises its sentinel exactly for the non-clonable shapes.
            throw JsErrors.Dom(target, "DataCloneError",
                "Failed to execute 'postMessage': the message could not be cloned.");
        }
        // The descriptor table crosses realms as a string, carried by a one-shot host function,
        // and the target realm's materializer rebuilds the value from it.
        using var materialize = target.Realm.Global().Get("__liteCloneMaterialize");
        using var jsonString = target.Realm.String(json);
        using var result = materialize.Call(arguments: [jsonString]);
        return new JsValue(target, result.Clone());
    }

    /// <summary>Copies an object one page reads from another, such as a custom event's detail. Unlike
    /// <see cref="Clone"/> it refuses nothing: elements and other page objects stay themselves,
    /// functions become wrappers that call the original, and a class instance becomes a plain object
    /// with its own properties.</summary>
    internal static QuickJsValue CopyToPage(Engine source, QuickJsValue value, Engine target)
    {
        using var sourceGlobal = source.Realm.Global();
        using var serialize = sourceGlobal.Get("__liteCloneSerialize");
        using var shared = source.Realm.Eval("[]");
        using var serialized = serialize.Call(arguments: [value, shared, source.IsPageObjectFunction]);
        using var count = shared.Get("length");

        using var targetGlobal = target.Realm.Global();
        using var materialize = targetGlobal.Get("__liteCloneMaterialize");
        using var json = target.Realm.String(serialized.AsString());
        using var received = target.Realm.Eval("[]");
        for (var i = 0; i < (int)count.AsNumber(); i++)
        {
            var index = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var item = target.ConvertToNative(new JsValue(source, shared.Get(index)));
            received.Set(index, item);
        }
        return materialize.Call(arguments: [json, received]);
    }
}
