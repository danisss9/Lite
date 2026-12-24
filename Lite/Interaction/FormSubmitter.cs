using System.Text;
using Lite.Models;
using Lite.Network;
using Lite.Scripting;
using Lite.Scripting.Dom;

namespace Lite.Interaction;

/// <summary>A fully-resolved form submission: where to send it, the HTTP method, and the encoded
/// request body (null for GET, which carries its data in the URL query).</summary>
internal readonly record struct FormSubmission(string Url, string Method, string? Body, string? ContentType)
{
    internal NavigationRequest ToNavigationRequest() => new(Url, Method, Body, ContentType);
}

/// <summary>
/// Serializes a &lt;form&gt;'s successful controls (HTML5 §form submission) and builds the
/// target URL/body. GET data is appended to the URL; POST is encoded as
/// application/x-www-form-urlencoded or multipart/form-data per the form's enctype.
/// </summary>
internal static class FormSubmitter
{
    /// <summary>Submits a form: prepares the navigation, then sends it to the browsing context the
    /// submitter's <c>formtarget</c> or the form's <c>target</c> names, or to
    /// <paramref name="navigateSelf"/> when that is the form's own page.</summary>
    internal static void Submit(LayoutNode form, JsEngine engine, bool fireSubmitEvent, LayoutNode? submitter,
        Action<NavigationRequest> navigateSelf)
    {
        if (PrepareNavigation(form, engine, fireSubmitEvent, submitter) is { } request)
            BrowsingContextNavigation.SubmitForm(form, submitter, engine, request, navigateSelf);
    }

    /// <summary>Runs the form submission event, if requested, and returns the navigation that
    /// both native interaction and DOM form methods must send. Interactive validation
    /// (§4.10.22.3 step 4): unless the form or submitter has novalidate, invalid candidate
    /// controls fire invalid and abort the submission.</summary>
    internal static NavigationRequest? PrepareNavigation(LayoutNode form, JsEngine engine,
        bool fireSubmitEvent, LayoutNode? submitter = null)
    {
        // Interactive validation: form novalidate or submitter formnovalidate skips it.
        var noValidate = form.Attributes.ContainsKey("novalidate") ||
            (submitter is not null && submitter.Attributes.ContainsKey("formnovalidate"));
        if (!noValidate)
        {
            bool allValid = true;
            foreach (var ctrl in Descendants(form))
            {
                if (ctrl.TagName is not ("INPUT" or "SELECT" or "TEXTAREA" or "BUTTON")) continue;
                if (!FormValidation.IsCandidate(ctrl)) continue;
                var v = FormValidation.GetValidity(ctrl);
                if (v.valid) continue;
                allValid = false;
                var invalid = new JsEvent();
                invalid.Init("invalid", false, true);
                invalid.target = JsElement.For(engine.RawEngine, ctrl);
                EventDispatcher.DispatchEvent(ctrl, invalid, engine);
            }
            if (!allValid) return null;
        }

        if (fireSubmitEvent)
        {
            var evt = new JsEvent();
            evt.Init("submit", true, true);
            evt.target = JsElement.For(engine.RawEngine, form);
            EventDispatcher.DispatchEvent(form, evt, engine);
            if (evt.defaultPrevented) return null;
        }
        return BuildSubmission(form, form.DocumentState?.BaseUrl ?? engine.DocumentBaseUrl, submitter)
            .ToNavigationRequest();
    }

    /// <summary>Resolves a form submission end-to-end: URL, method, and (for POST) an encoded body.</summary>
    internal static FormSubmission BuildSubmission(LayoutNode form, string? baseUrl, LayoutNode? submitter = null)
    {
        var method = form.Attributes.GetValueOrDefault("method", "get").ToLowerInvariant();
        var resolved = Resolve(form.Attributes.GetValueOrDefault("action", ""), baseUrl);

        if (method != "post")
        {
            var query = BuildQuery(form, submitter);
            var url = query.Length > 0 ? resolved + (resolved.Contains('?') ? "&" : "?") + query : resolved;
            return new FormSubmission(url, "GET", null, null);
        }

        var enctype = form.Attributes.GetValueOrDefault("enctype", "application/x-www-form-urlencoded").ToLowerInvariant();
        if (enctype.StartsWith("multipart/form-data"))
        {
            var boundary = "----LiteFormBoundary" + Guid.NewGuid().ToString("N");
            return new FormSubmission(resolved, "POST", BuildMultipartBody(form, boundary),
                "multipart/form-data; boundary=" + boundary);
        }

        return new FormSubmission(resolved, "POST", BuildQuery(form, submitter), "application/x-www-form-urlencoded");
    }

    /// <summary>
    /// Encodes a form's successful controls as a multipart/form-data body (REC §4.10.22.7 over
    /// RFC 2388), including file parts (filename + content-type) for &lt;input type=file&gt;.
    /// </summary>
    internal static string BuildMultipartBody(LayoutNode form, string boundary)
    {
        var collected = CollectEntries(form);
        var encoding = FormEncoding.PickEncoding(form, collected);
        IReadOnlyList<FormEntry> entries = FormEncoding.ApplyCharsetSubstitution(collected, encoding);

        var sb = new StringBuilder();
        foreach (var entry in entries)
        {
            if (entry.IsFile)
            {
                sb.Append("--").Append(boundary).Append("\r\n")
                  .Append("Content-Disposition: form-data; name=\"").Append(FormEncoding.EscapeMultipartName(entry.Name))
                  .Append("\"; filename=\"").Append(FormEncoding.EscapeMultipartName(entry.Value)).Append("\"\r\n")
                  .Append("Content-Type: ").Append(string.IsNullOrEmpty(entry.FileType) ? "application/octet-stream" : entry.FileType)
                  .Append("\r\n\r\n")
                  .Append(entry.FileContent ?? string.Empty).Append("\r\n");
                continue;
            }
            // A non-file field must not carry a Content-Type header (§4.10.22.7).
            sb.Append("--").Append(boundary).Append("\r\n")
              .Append("Content-Disposition: form-data; name=\"").Append(FormEncoding.EscapeMultipartName(entry.Name))
              .Append("\"\r\n\r\n")
              .Append(FormEncoding.NormalizeMultipartValue(entry.Value)).Append("\r\n");
        }
        sb.Append("--").Append(boundary).Append("--\r\n");
        return sb.ToString();
    }

    /// <summary>
    /// Builds an application/x-www-form-urlencoded string from a form's controls (§4.10.22.6),
    /// converting each name and value to the form's submission encoding (§4.10.22.5) before the
    /// percent-encoding step. The encoding is resolved once per submission, so a form with
    /// <c>accept-charset</c> cannot half-encode its controls.
    /// </summary>
    internal static string BuildQuery(LayoutNode form, LayoutNode? submitter = null)
    {
        var entries = CollectEntries(form, submitter);
        var encoding = FormEncoding.PickEncoding(form, entries);
        return SerializeUrlEncoded(FormEncoding.ApplyCharsetSubstitution(entries, encoding), encoding);
    }

    /// <summary>The same serialisation with the encoding already selected by the caller.</summary>
    internal static string SerializeUrlEncoded(IReadOnlyList<FormEntry> entries, IFormEncoding encoding)
    {
        var pairs = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            pairs.Add(FormEncoding.SerializeUrlEncoded(entry.Name, encoding) + "=" +
                      FormEncoding.SerializeUrlEncoded(entry.Value, encoding));
        }
        return string.Join("&", pairs);
    }

    /// <summary>
    /// The form data set (REC §4.10.22.4): the successful controls in tree order, with a file
    /// control contributing one entry per selected file whose value is the file's <i>name</i>
    /// (§4.10.22.6/§4.10.22.7 both say so) and whose part data multipart needs.
    /// </summary>
    internal static List<FormEntry> CollectEntries(LayoutNode form, LayoutNode? submitter = null)
    {
        var entries = new List<FormEntry>();
        foreach (var ctrl in Descendants(form))
        {
            if (ctrl.TagName is not ("INPUT" or "SELECT" or "TEXTAREA" or "BUTTON")) continue;
            if (ctrl.Attributes.ContainsKey("disabled")) continue;
            if (!ctrl.Attributes.TryGetValue("name", out var name) || string.IsNullOrEmpty(name)) continue;

            var type = ctrl.Attributes.GetValueOrDefault("type", ctrl.TagName == "BUTTON" ? "submit" : "text").ToLowerInvariant();
            var hidden = type == "hidden";

            if (ctrl.TagName == "INPUT" && type is "checkbox" or "radio")
            {
                if (!FormState.IsChecked(ctrl.NodeKey, ctrl.Attributes.ContainsKey("checked"))) continue;
                entries.Add(new FormEntry(name, ctrl.Attributes.GetValueOrDefault("value", "on"), hidden));
            }
            else if (type == "file")
            {
                var files = FormState.GetFiles(ctrl.NodeKey);
                if (files.Count == 0)
                {
                    // An empty file control still submits: its value is the empty file name.
                    entries.Add(new FormEntry(name, "", hidden, IsFile: true));
                    continue;
                }
                foreach (var file in files)
                    entries.Add(new FormEntry(name, file.Name, hidden, IsFile: true,
                        string.IsNullOrEmpty(file.Type) ? "application/octet-stream" : file.Type, file.TextContent));
            }
            else if (ctrl.TagName == "BUTTON" || type is "submit" or "reset" or "button" or "image")
            {
                if (ReferenceEquals(ctrl, submitter) && type == "submit")
                    entries.Add(new FormEntry(name, ctrl.Attributes.GetValueOrDefault("value", ""), hidden));
            }
            else
            {
                var value = FormState.GetTextValue(ctrl.NodeKey, ctrl.Attributes.GetValueOrDefault("value"));
                entries.Add(new FormEntry(name, value ?? "", hidden));
            }
        }
        return entries;
    }

    /// <summary>Builds the URL to navigate to when the form is submitted.</summary>
    internal static string BuildActionUrl(LayoutNode form, string? baseUrl)
    {
        var action = form.Attributes.GetValueOrDefault("action", "");
        var method = form.Attributes.GetValueOrDefault("method", "get").ToLowerInvariant();
        var resolved = Resolve(action, baseUrl);
        var query = BuildQuery(form);

        if (method == "get" && query.Length > 0)
        {
            var sep = resolved.Contains('?') ? "&" : "?";
            return resolved + sep + query;
        }
        return resolved;
    }

    /// <summary>Resets a form's controls to their default values/checked state.</summary>
    internal static void Reset(LayoutNode form)
    {
        foreach (var ctrl in Descendants(form))
        {
            switch (ctrl.TagName)
            {
                case "INPUT":
                    var type = ctrl.Attributes.GetValueOrDefault("type", "text").ToLowerInvariant();
                    if (type is "checkbox" or "radio")
                    {
                        if (ctrl.Attributes.ContainsKey("checked")) FormState.CheckedBoxes.Add(ctrl.NodeKey);
                        else FormState.CheckedBoxes.Remove(ctrl.NodeKey);
                    }
                    else
                    {
                        FormState.TextInputValues[ctrl.NodeKey] = ctrl.Attributes.GetValueOrDefault("value", "");
                    }
                    break;
                case "TEXTAREA":
                    FormState.TextInputValues[ctrl.NodeKey] = ctrl.Attributes.GetValueOrDefault("value", "");
                    break;
                case "SELECT":
                    FormState.TextInputValues[ctrl.NodeKey] = ctrl.Attributes.GetValueOrDefault("value", "");
                    break;
            }
        }
    }

    private static string Resolve(string action, string? baseUrl)
    {
        if (string.IsNullOrEmpty(action)) return baseUrl ?? "";
        return Lite.Network.UrlUtils.Resolve(action, baseUrl) ?? action;
    }

    private static IEnumerable<LayoutNode> Descendants(LayoutNode root)
    {
        // Push children in reverse so they pop in document order (form submission order matters).
        var stack = new Stack<LayoutNode>();
        for (int i = root.Children.Count - 1; i >= 0; i--) stack.Push(root.Children[i]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            yield return n;
            for (int i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
        }
    }
}
