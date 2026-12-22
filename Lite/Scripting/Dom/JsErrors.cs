using Lite.QuickJs;
using Lite.Scripting.Runtime;

namespace Lite.Scripting.Dom;

/// <summary>
/// Builds JS-catchable error objects (DOMException + native Error subtypes like TypeError) from
/// host code <em>without re-entering the engine</em> — calling Invoke/Evaluate/Construct from inside
/// a host method cannot safely re-enter the engine. The object shape mirrors what testharness.js inspects:
/// own <c>name</c> / <c>message</c> / <c>constructor</c> (+ <c>code</c> for DOMException), which is
/// all <c>assert_throws_dom</c> / <c>assert_throws_js</c> compare (they use <c>constructor ===</c>
/// and <c>name</c>, never <c>instanceof</c>). These propagate intact because
/// <c>CatchClrExceptions</c> skips <see cref="JavaScriptException"/>.
/// </summary>
internal static class JsErrors
{
    // WebIDL error-name → legacy DOMException code (https://webidl.spec.whatwg.org/#dfn-error-names-table).
    // Complete legacy table (codes 1-25); newer error names (EncodingError, NotAllowedError, etc.)
    // correctly default to code 0 via GetValueOrDefault. PR-S3-7: SecurityError (18) and
    // DataCloneError (25) were missing, causing same-realm throws to report code=0.
    private static readonly Dictionary<string, int> DomCodes = new()
    {
        ["IndexSizeError"] = 1, ["DOMStringSizeError"] = 2, ["HierarchyRequestError"] = 3,
        ["WrongDocumentError"] = 4, ["InvalidCharacterError"] = 5, ["NoDataAllowedError"] = 6,
        ["NoModificationAllowedError"] = 7, ["NotFoundError"] = 8, ["NotSupportedError"] = 9,
        ["InUseAttributeError"] = 10, ["InvalidStateError"] = 11, ["SyntaxError"] = 12,
        ["InvalidModificationError"] = 13, ["NamespaceError"] = 14, ["InvalidAccessError"] = 15,
        ["ValidationError"] = 16, ["TypeMismatchError"] = 17, ["SecurityError"] = 18,
        ["NetworkError"] = 19, ["AbortError"] = 20, ["URLMismatchError"] = 21,
        ["QuotaExceededError"] = 22, ["TimeoutError"] = 23, ["InvalidNodeTypeError"] = 24,
        ["DataCloneError"] = 25,
    };

    /// <summary>Builds (does not throw) a DOMException with the given <paramref name="name"/>.</summary>
    internal static JavaScriptException Dom(string name, string message) =>
        JsEngine.Instance?.RawEngine is { } eng ? Dom(eng, name, message)
        : new JavaScriptException((JsValue)message);

    /// <summary>The engine-parameterized form for host objects that hold their page's engine —
    /// the singleton's realm may not be the realm the exception must surface in (unit tests and
    /// nested page engines both build multi-engine processes).</summary>
    internal static JavaScriptException Dom(Engine engine, string name, string message)
    {
        var err = new JsObject(engine);
        Set(err, "name", name);
        Set(err, "message", message);
        Set(err, "code", JsNumber.Create(DomCodes.GetValueOrDefault(name)));
        var ctor = engine.GetValue("DOMException");
        if (ctor.IsObject())
        {
            Set(err, "constructor", ctor);
            // Chain the error object to DOMException.prototype so String(err) reads
            // "Name: message" (real DOMException behavior) instead of "[object Object]"
            // (Object.prototype.toString). S1's unit-failure analysis traced 3 of 5
            // post-merge failures to this projection gap.
            SetPrototypeOf(engine, err, ctor);
        }
        return new JavaScriptException(JsValue.FromObject(engine, err));
    }

    /// <summary>Builds (does not throw) a native error, e.g. <c>Native("TypeError", msg)</c>.
    /// The engine-parameterized form is for host-binding layers that hold the raw engine
    /// directly (nested iframe engines may not own the process-wide singleton).</summary>
    internal static JavaScriptException Native(Engine engine, string ctorName, string message)
    {
        var err = new JsObject(engine);
        Set(err, "name", ctorName);
        Set(err, "message", message);
        var ctor = engine.GetValue(ctorName);
        if (ctor.IsObject())
        {
            Set(err, "constructor", ctor);
            SetPrototypeOf(engine, err, ctor);
        }
        return new JavaScriptException(JsValue.FromObject(engine, err));
    }

    /// <summary>Sets the prototype of a JsObject to the constructor's prototype, so
    /// prototype methods (toString, etc.) resolve through the interface chain.
    /// Uses Object.setPrototypeOf via eval since the interop exposes no direct API.</summary>
    private static void SetPrototypeOf(Engine engine, JsObject obj, JsValue ctor)
    {
        if (ctor.Native is not { } ctorNative) return;
        using var proto = ctorNative.Get("prototype");
        if (proto.Kind != QuickJsKind.Object) return;
        using var setProto = engine.Realm.Eval(
            "(o, p) => { try { Object.setPrototypeOf(o, p); } catch {} return o; }");
        using var native = engine.ConvertToNative(obj);
        setProto.Call(arguments: [native, proto]);
    }

    internal static JavaScriptException Native(string ctorName, string message)
    {
        var eng = JsEngine.Instance?.RawEngine;
        if (eng is null) return new JavaScriptException((JsValue)message);
        return Native(eng, ctorName, message);
    }

    private static void Set(JsObject o, string key, JsValue value) => o.Set(key, value);
}
