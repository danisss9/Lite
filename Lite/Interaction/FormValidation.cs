using System.Text.RegularExpressions;
using Lite.Models;

namespace Lite.Interaction;

/// <summary>ValidityState (HTML §4.10.21.3): the ten constraint-validation flags.
/// Public properties auto-project to JS via QuickJsInterop reflection binding.</summary>
public class ValidityState
{
    public bool valueMissing { get; internal set; }
    public bool typeMismatch { get; internal set; }
    public bool patternMismatch { get; internal set; }
    public bool tooLong { get; internal set; }
    public bool tooShort { get; internal set; }
    public bool rangeUnderflow { get; internal set; }
    public bool rangeOverflow { get; internal set; }
    public bool stepMismatch { get; internal set; }
    public bool badInput { get; internal set; }
    public bool customError { get; internal set; }
    public bool valid => !(valueMissing || typeMismatch || patternMismatch || tooLong || tooShort ||
        rangeUnderflow || rangeOverflow || stepMismatch || badInput || customError);
}

internal static class FormValidation
{
    // ---- 2014 REC §4.10.5.1.5 email grammar ----
    // atext (RFC 5322 §3.2.3) plus dot, for the local part; ldh-str (RFC 5890 §2.3.1)
    // labels for the domain. The 2014 REC ABNF: 1*(atext / ".") "@" ldh-str 1*("." ldh-str)
    // — the domain requires at least one dot (1*(…) means one or more "." ldh-str groups).
    private const string Atext = @"a-zA-Z0-9!#$%&'*+/=?^_`{|}~\-";
    private static readonly Regex EmailRegex = new(
        @"^[" + Atext + @".]+@" + @"[a-zA-Z0-9]([a-zA-Z0-9\-]*[a-zA-Z0-9])?" +
        @"(\.[a-zA-Z0-9]([a-zA-Z0-9\-]*[a-zA-Z0-9])?)+$",
        RegexOptions.Compiled);

    /// <summary>Whether the element is barred from constraint validation by its own state
    /// (disabled, readonly, barred input type). Does NOT include the datalist-ancestor bar —
    /// a control inside a datalist still computes its validity flags (the WPT constraints
    /// cluster asserts valueMissing=true for a required empty textarea inside a datalist).</summary>
    internal static bool IsHardBarred(LayoutNode node)
    {
        var tag = node.TagName;
        if (tag is not ("INPUT" or "SELECT" or "TEXTAREA" or "BUTTON")) return true;
        if (node.Attributes.ContainsKey("disabled")) return true;
        var type = node.Attributes.GetValueOrDefault("type",
            tag == "BUTTON" ? "submit" : "text").Trim().ToLowerInvariant();
        if (tag == "INPUT" && type is "hidden" or "reset" or "button") return true;
        if (tag == "BUTTON" && type is "reset" or "button") return true;
        if (tag == "INPUT" && node.Attributes.ContainsKey("readonly")) return true;
        if (tag == "TEXTAREA" && node.Attributes.ContainsKey("readonly")) return true;
        return false;
    }

    /// <summary>Whether the element is a candidate for constraint validation (willValidate).
    /// §4.10.21.2: submittable elements not barred. Barred: hidden/reset/button inputs,
    /// reset/button buttons, disabled, readonly, datalist ancestor, and non-submittable
    /// elements (fieldset, output, object, div, …).</summary>
    internal static bool IsCandidate(LayoutNode node)
    {
        if (IsHardBarred(node)) return false;

        // Datalist ancestor bars from constraint validation (§4.10.21.2).
        for (var p = node.Parent; p is not null; p = p.Parent)
            if (p.TagName == "DATALIST") return false;

        return true;
    }

    /// <summary>The author-set custom validity message (setCustomValidity); empty/absent = none.</summary>
    internal static string CustomMessage(LayoutNode node) =>
        node.Attributes.GetValueOrDefault("_customValidity", string.Empty);

    /// <summary>The control's validation message: the custom message if set, else a built-in
    /// message for the first failing constraint (suffering-from order), else empty when valid
    /// or barred. A barred control (willValidate=false) always has an empty validationMessage.</summary>
    internal static string GetValidationMessage(LayoutNode node)
    {
        if (!IsCandidate(node)) return string.Empty;
        var custom = CustomMessage(node);
        if (!string.IsNullOrEmpty(custom)) return custom;
        var v = GetValidity(node);
        if (v.valid) return string.Empty;
        if (v.valueMissing) return "Please fill out this field.";
        if (v.typeMismatch) return "Please enter a valid value.";
        if (v.patternMismatch) return "Please match the requested format.";
        if (v.tooLong) return "Please shorten this text.";
        if (v.tooShort) return "Please lengthen this text.";
        if (v.rangeUnderflow) return "Value must be greater than or equal to the minimum.";
        if (v.rangeOverflow) return "Value must be less than or equal to the maximum.";
        if (v.stepMismatch) return "Please enter a valid value.";
        if (v.badInput) return "Please enter a valid value.";
        return string.Empty;
    }

    internal static ValidityState GetValidity(LayoutNode node)
    {
        var state = new ValidityState();

        // customError reflects setCustomValidity regardless of barred status (§4.10.21.3:
        // the flag records that the author set a message, not that validation ran).
        state.customError = !string.IsNullOrEmpty(CustomMessage(node));

        // valueMissing gating on barred status is TYPE-SPECIFIC per the WPT test data:
        // text-type inputs carry expectedImmutable: false (suppressed when disabled/
        // readonly); checkbox/radio/select carry no override (valueMissing computed
        // regardless — radio valueMissing is a GROUP-level property, and the WPT
        // radio-valueMissing.html asserts valueMissing=true for a disabled required
        // radio whose group has no checked member). The datalist-ancestor bar never
        // suppresses valueMissing (asserted for textarea inside datalist).
        bool barred = IsHardBarred(node);
        var tag = node.TagName;
        var type = node.Attributes.GetValueOrDefault("type",
            tag == "BUTTON" ? "submit" : "text").Trim().ToLowerInvariant();
        bool required = node.Attributes.ContainsKey("required");

        // Text-type inputs suppress valueMissing when barred; checkable/selectable
        // controls compute it from their state regardless.
        bool suppressForBarred = tag == "INPUT" && type is not ("checkbox" or "radio")
            || tag == "TEXTAREA";
        bool vmBarred = barred && suppressForBarred;

        // ---- valueMissing ----
        if (tag == "INPUT" && type is "checkbox" or "radio")
        {
            // Radio group: valueMissing if any member of the group is required and none checked.
            if (type == "radio")
            {
                state.valueMissing = RadioGroupValueMissing(node);
            }
            else
            {
                state.valueMissing = required && !FormState.IsChecked(node.NodeKey, node.Attributes.ContainsKey("checked"));
            }
            return state;
        }

        if (tag == "SELECT")
        {
            state.valueMissing = required && SelectValue(node).Length == 0;
            return state;
        }

        var value = FormState.GetTextValue(node.NodeKey, DefaultValue(node)) ?? "";
        value = SanitizeForType(value, type, node);
        state.valueMissing = !vmBarred && required && value.Length == 0;

        if (value.Length > 0)
        {
            // ---- typeMismatch ----
            if (type == "email")
                state.typeMismatch = !IsValidEmailList(value, node.Attributes.ContainsKey("multiple"));
            else if (type == "url")
                state.typeMismatch = !Uri.TryCreate(value, UriKind.Absolute, out _);

            // ---- patternMismatch ----
            if (node.Attributes.TryGetValue("pattern", out var pattern) && !string.IsNullOrEmpty(pattern))
            {
                try
                {
                    // 2014 REC compiles the pattern with the JavaScript regex semantics of the
                    // day (no 'v' flag); the whole value must match (^(?:…)$).
                    state.patternMismatch = !Regex.IsMatch(value, "^(?:" + pattern + ")$");
                }
                catch { /* invalid author pattern — treated as no constraint */ }
            }

            // ---- rangeUnderflow / rangeOverflow ----
            ComputeRangeFlags(node, type, value, state);

            // ---- stepMismatch ----
            ComputeStepMismatch(node, type, value, state);
        }

        // ---- tooLong / tooShort (only when the value was changed by the user — dirty flag) ----
        if (FormState.IsDirty(node.NodeKey))
        {
            if (node.Attributes.TryGetValue("maxlength", out var mlRaw) &&
                int.TryParse(mlRaw, out var maxLen) && maxLen >= 0 && value.Length > maxLen)
                state.tooLong = true;
            if (node.Attributes.TryGetValue("minlength", out var mnRaw) &&
                int.TryParse(mnRaw, out var minLen) && minLen >= 0 && value.Length > 0 && value.Length < minLen)
                state.tooShort = true;
        }

        return state;
    }

    // ---- value helpers ----

    /// <summary>The control's default value: the value content attribute for INPUT,
    /// the text content for TEXTAREA (§4.10.11.3 — a textarea's default value is its
    /// child text content, not a value attribute). Reads from the DOM node (AngleSharp)
    /// rather than the LayoutNode render tree, which may not mirror #text children.</summary>
    private static string DefaultValue(LayoutNode node)
    {
        if (node.TagName == "TEXTAREA")
            return node.DomNode?.TextContent ?? CollectText(node);
        return node.Attributes.GetValueOrDefault("value", "");
    }

    private static string CollectText(LayoutNode node)
    {
        var sb = new System.Text.StringBuilder();
        CollectTextInto(node, sb);
        return sb.ToString();
    }

    private static void CollectTextInto(LayoutNode node, System.Text.StringBuilder sb)
    {
        if (node.TagName == "#text")
        {
            sb.Append(node.Text);
            return;
        }
        foreach (var child in node.Children)
            CollectTextInto(child, sb);
    }

    private static string SanitizeForType(string value, string type, LayoutNode node)
    {
        // Mirror of JsElement.SanitizeInputValue for the states validation reads.
        switch (type)
        {
            case "text": case "search": case "tel": case "password":
                return value.Replace("\r", "").Replace("\n", "");
            case "url":
                return value.Replace("\r", "").Replace("\n", "").Trim();
            case "email":
                var cleaned = value.Replace("\r", "").Replace("\n", "");
                if (node.Attributes.ContainsKey("multiple")) return cleaned;
                return cleaned.Trim();
            case "number": case "range":
                var n = value.Replace("\r", "").Replace("\n", "").Trim();
                return double.TryParse(n, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var d) &&
                    !double.IsNaN(d) && !double.IsInfinity(d) ? n : "";
            case "date":
                return IsValidDateStr(value) ? value : "";
            case "month":
                return IsValidMonthStr(value) ? value : "";
            case "week":
                return IsValidWeekStr(value) ? value : "";
            case "time":
                return IsValidTimeStr(value) ? value : "";
            case "datetime-local":
                return IsValidDateTimeLocalStr(value) ? value : "";
            default:
                return value;
        }
    }

    private static string SelectValue(LayoutNode node)
    {
        if (FormState.TextInputValues.TryGetValue(node.NodeKey, out var explicitVal))
            return explicitVal;
        foreach (var child in Descendants(node))
        {
            if (child.TagName != "OPTION") continue;
            if (child.Attributes.ContainsKey("selected"))
                return child.Attributes.GetValueOrDefault("value", "");
        }
        foreach (var child in Descendants(node))
        {
            if (child.TagName != "OPTION") continue;
            if (!child.Attributes.ContainsKey("disabled"))
                return child.Attributes.GetValueOrDefault("value", "");
        }
        return "";
    }

    private static IEnumerable<LayoutNode> Descendants(LayoutNode root)
    {
        var stack = new Stack<LayoutNode>();
        for (int i = root.Children.Count - 1; i >= 0; i--) stack.Push(root.Children[i]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            yield return n;
            for (int i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
        }
    }

    // ---- email ----

    private static bool IsValidEmailList(string value, bool multiple)
    {
        if (!multiple) return EmailRegex.IsMatch(value);
        foreach (var part in value.Split(','))
        {
            var trimmed = part.Trim();
            if (trimmed.Length == 0 || !EmailRegex.IsMatch(trimmed)) return false;
        }
        return true;
    }

    // ---- radio group valueMissing ----

    private static bool RadioGroupValueMissing(LayoutNode node)
    {
        var name = node.Attributes.GetValueOrDefault("name", "");
        if (name.Length == 0)
            return node.Attributes.ContainsKey("required") &&
                !FormState.IsChecked(node.NodeKey, node.Attributes.ContainsKey("checked"));

        // Find the group: all radio inputs with the same name and same form owner.
        var formOwner = FindFormOwner(node);
        bool anyRequired = false, anyChecked = false;
        foreach (var candidate in GroupMembers(node, name, formOwner))
        {
            if (candidate.Attributes.ContainsKey("required")) anyRequired = true;
            if (FormState.IsChecked(candidate.NodeKey, candidate.Attributes.ContainsKey("checked")))
                anyChecked = true;
        }
        return anyRequired && !anyChecked;
    }

    private static IEnumerable<LayoutNode> GroupMembers(LayoutNode node, string name, LayoutNode? formOwner)
    {
        var root = formOwner ?? GetDocumentRoot(node);
        if (root is null) { yield return node; yield break; }
        foreach (var n in Descendants(root))
        {
            if (n.TagName != "INPUT") continue;
            if (!string.Equals(n.Attributes.GetValueOrDefault("type", "text"), "radio",
                    StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.Equals(n.Attributes.GetValueOrDefault("name", ""), name,
                    StringComparison.Ordinal)) continue;
            if (!ReferenceEquals(FindFormOwner(n), formOwner)) continue;
            yield return n;
        }
    }

    internal static LayoutNode? FindFormOwner(LayoutNode node)
    {
        // form attribute overrides ancestor.
        if (node.Attributes.TryGetValue("form", out var formId) && formId.Length > 0)
        {
            var root = GetDocumentRoot(node);
            if (root is not null)
                foreach (var n in Descendants(root))
                    if (n.TagName == "FORM" && n.Attributes.GetValueOrDefault("id", "") == formId)
                        return n;
            return null;
        }
        for (var p = node.Parent; p is not null; p = p.Parent)
            if (p.TagName == "FORM") return p;
        return null;
    }

    private static LayoutNode? GetDocumentRoot(LayoutNode node)
    {
        var root = node;
        while (root.Parent is not null) root = root.Parent;
        return root;
    }

    // ---- range underflow/overflow ----

    private static void ComputeRangeFlags(LayoutNode node, string type, string value, ValidityState state)
    {
        if (value.Length == 0) return;
        var num = ParseStateValue(type, value);
        if (num is null) return;

        var minRaw = node.Attributes.GetValueOrDefault("min", "");
        var maxRaw = node.Attributes.GetValueOrDefault("max", "");

        var min = minRaw.Length > 0 ? ParseStateValue(type, minRaw) : null;
        var max = maxRaw.Length > 0 ? ParseStateValue(type, maxRaw) : null;

        if (min is not null && max is not null && min.Value > max.Value)
        {
            // Reversed range (min > max): the accepted range is value <= max OR value >= min.
            // Values strictly between max and min are outside the accepted range and suffer
            // from BOTH underflow and overflow (WPT constraints cluster asserts this).
            state.rangeUnderflow = num.Value > max.Value && num.Value < min.Value;
            state.rangeOverflow = num.Value > max.Value && num.Value < min.Value;
            return;
        }

        if (min is not null && num.Value < min.Value) state.rangeUnderflow = true;
        if (max is not null && num.Value > max.Value) state.rangeOverflow = true;
    }

    /// <summary>Parses a state value string to a comparable double (ms epoch for date/time
    /// states, raw number for number/range, months/weeks as integers).</summary>
    private static double? ParseStateValue(string type, string raw)
    {
        switch (type)
        {
            case "number":
            case "range":
                return double.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var n) &&
                    !double.IsNaN(n) && !double.IsInfinity(n) ? n : null;
            case "date":
                if (!IsValidDateStr(raw)) return null;
                return DateMs(raw);
            case "month":
                if (!IsValidMonthStr(raw)) return null;
                var dash = raw.IndexOf('-');
                var y = int.Parse(raw[..dash]); var m = int.Parse(raw[(dash + 1)..]);
                return (y * 12 + (m - 1));
            case "week":
                if (!IsValidWeekStr(raw)) return null;
                var w = raw.IndexOf("-W", StringComparison.Ordinal);
                var wy = int.Parse(raw[..w]); var ww = int.Parse(raw[(w + 2)..]);
                return WeekMs(wy, ww);
            case "time":
                if (!IsValidTimeStr(raw)) return null;
                return TimeMs(raw);
            case "datetime-local":
                if (!IsValidDateTimeLocalStr(raw)) return null;
                var t = raw.IndexOf('T');
                return DateMs(raw[..t]) + TimeMs(raw[(t + 1)..]);
            default:
                return null;
        }
    }

    // ---- step mismatch ----

    private static void ComputeStepMismatch(LayoutNode node, string type, string value, ValidityState state)
    {
        if (value.Length == 0) return;
        var num = ParseStateValue(type, value);
        if (num is null) return;

        // Step scale factor and default step per state (§4.10.5.4).
        double scale, defaultStep;
        switch (type)
        {
            case "number": case "range": scale = 1; defaultStep = 1; break;
            case "date": scale = 86400000; defaultStep = 1; break;
            case "month": scale = 1; defaultStep = 1; break;
            case "week": scale = 604800000; defaultStep = 1; break;
            case "time": scale = 1000; defaultStep = 60; break;
            case "datetime-local": scale = 1000; defaultStep = 60; break;
            default: return;
        }

        // Step attribute: "any" means no mismatch; otherwise a positive float.
        var stepRaw = node.Attributes.GetValueOrDefault("step", "");
        double step;
        if (stepRaw.Length == 0)
            step = defaultStep;
        else if (stepRaw.Equals("any", StringComparison.OrdinalIgnoreCase))
            return;
        else if (!double.TryParse(stepRaw, System.Globalization.NumberStyles.Float,
                 System.Globalization.CultureInfo.InvariantCulture, out step) || step <= 0)
            step = defaultStep;

        // Step base: min content attribute, else value content attribute, else state default.
        double? stepBase = null;
        var minRaw = node.Attributes.GetValueOrDefault("min", "");
        if (minRaw.Length > 0) stepBase = ParseStateValue(type, minRaw);
        if (stepBase is null)
        {
            var valAttr = node.Attributes.GetValueOrDefault("value", "");
            if (valAttr.Length > 0) stepBase = ParseStateValue(type, valAttr);
        }
        stepBase ??= type switch
        {
            "number" or "range" => 0,
            "date" => 0, // 1970-01-01
            "month" => 1970 * 12, // 1970-01
            "week" => WeekMs(1970, 1),
            "time" => 0,
            "datetime-local" => 0,
            _ => 0,
        };

        var scaledStep = step * scale;
        var delta = (num.Value - stepBase.Value) / scaledStep;
        // Match when delta is within tolerance of an integer. The tolerance accounts for
        // floating-point error in the division: absolute 1e-8 for small quotients, scaling
        // with the quotient magnitude (machine epsilon) for large ones.
        var nearest = Math.Round(delta);
        var tolerance = Math.Max(1e-8, Math.Abs(delta) * 1e-15);
        if (Math.Abs(delta - nearest) > tolerance)
            state.stepMismatch = true;
    }

    // ---- date/time string validators (shared with JsElement sanitization) ----

    internal static bool IsValidDateStr(string value)
    {
        // YYYY-MM-DD where YYYY is four or more ASCII digits (year > 0),
        // MM and DD are exactly two digits each (§4.10.5.1.4 "valid date string").
        var parts = value.Split('-');
        if (parts.Length != 3 || parts[0].Length < 4) return false;
        if (parts[1].Length != 2 || parts[2].Length != 2) return false;
        if (!int.TryParse(parts[0], out var y) || y <= 0) return false;
        if (!int.TryParse(parts[1], out var m) || m < 1 || m > 12) return false;
        if (!int.TryParse(parts[2], out var d) || d < 1 || d > 31) return false;
        if (y > 9999) return DaysInMonth(y, m) >= d; // DateTime can't represent year > 9999
        try { _ = new DateTime(y, m, d); return true; } catch { return false; }
    }

    private static int DaysInMonth(int year, int month)
    {
        if (month == 2)
            return (year % 4 == 0 && year % 100 != 0) || year % 400 == 0 ? 29 : 28;
        return month is 4 or 6 or 9 or 11 ? 30 : 31;
    }

    internal static bool IsValidMonthStr(string value)
    {
        // YYYY-MM where YYYY is four or more ASCII digits (year > 0), MM is 01-12.
        var dash = value.IndexOf('-');
        if (dash < 4 || dash != value.Length - 3) return false;
        if (!int.TryParse(value[..dash], out var y) || y <= 0) return false;
        return int.TryParse(value[(dash + 1)..], out var m) && m >= 1 && m <= 12;
    }

    internal static bool IsValidWeekStr(string value)
    {
        // YYYY-Www where YYYY is four or more digits (year > 0), ww is 01-53.
        var w = value.IndexOf("-W", StringComparison.Ordinal);
        if (w < 4 || w != value.Length - 4) return false;
        if (!int.TryParse(value[..w], out var year) || year <= 0) return false;
        if (!int.TryParse(value[(w + 2)..], out var week)) return false;
        return week >= 1 && week <= IsoWeeksInYear(year);
    }

    /// <summary>ISO 8601 weeks in a year: 53 when the year starts on Thursday, or on
    /// Wednesday in a leap year; otherwise 52. Works for year > 9999 where
    /// ISOWeek.GetWeeksInYear throws.</summary>
    private static int IsoWeeksInYear(int year)
    {
        // Day of week of Jan 1: 0001-01-01 was a Monday (proleptic Gregorian).
        long y0 = year - 1;
        long days = 365 * y0 + y0 / 4 - y0 / 100 + y0 / 400;
        int jan1Dow = (int)(days % 7); // 0=Mon..6=Sun
        bool leap = (year % 4 == 0 && year % 100 != 0) || year % 400 == 0;
        // 53 weeks when Jan 1 is Thursday (dow=3), or Wednesday (dow=2) in a leap year.
        return jan1Dow == 3 || (jan1Dow == 2 && leap) ? 53 : 52;
    }

    internal static bool IsValidTimeStr(string value) =>
        Regex.IsMatch(value, @"^([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9](\.\d{1,3})?)?$");

    internal static bool IsValidDateTimeLocalStr(string value)
    {
        var t = value.IndexOf('T');
        return t > 0 && IsValidDateStr(value[..t]) && IsValidTimeStr(value[(t + 1)..]);
    }

    private static double DateMs(string raw)
    {
        var parts = raw.Split('-');
        var y = int.Parse(parts[0]); var m = int.Parse(parts[1]); var d = int.Parse(parts[2]);
        // Proleptic Gregorian days from 0001-01-01, then subtract the 1970-01-01 offset.
        // .NET DateTime caps at year 9999; the HTML date string allows year > 9999.
        long DaysFromCivil(int yr, int mo, int da)
        {
            long y0 = yr - 1;
            long days = 365 * y0 + y0 / 4 - y0 / 100 + y0 / 400;
            int[] cumDays = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
            days += cumDays[mo - 1] + da;
            if (mo > 2 && ((yr % 4 == 0 && yr % 100 != 0) || yr % 400 == 0)) days += 1;
            return days;
        }
        const long epochDays = 719163; // DaysFromCivil(1970,1,1) — 1-based day number
        return (DaysFromCivil(y, m, d) - epochDays) * 86400000.0;
    }

    private static double WeekMs(int year, int week)
    {
        // ISO 8601 week date → epoch ms. ISOWeek caps at year 9999; the HTML week string
        // allows year > 9999, so use a proleptic Gregorian calculation.
        // The Monday of ISO week 1 is the Monday on or before January 4.
        long DaysFromCivil(int yr, int mo, int da)
        {
            long y0 = yr - 1;
            long days = 365 * y0 + y0 / 4 - y0 / 100 + y0 / 400;
            int[] cumDays = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
            days += cumDays[mo - 1] + da;
            if (mo > 2 && ((yr % 4 == 0 && yr % 100 != 0) || yr % 400 == 0)) days += 1;
            return days;
        }
        // Day of week: 0001-01-01 was a Monday (proleptic Gregorian). days % 7: 0=Mon.
        var jan4 = DaysFromCivil(year, 1, 4);
        var jan4Dow = (int)((jan4 - 1) % 7); // 0=Mon..6=Sun (days from 0001-01-01, which was Mon)
        var week1Monday = jan4 - jan4Dow;
        const long epochDays = 719163; // DaysFromCivil(1970,1,1) — 1-based day number
        return (week1Monday + (week - 1) * 7 - epochDays) * 86400000.0;
    }

    private static double TimeMs(string raw)
    {
        if (!TimeSpan.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, out var time))
            return 0;
        return time.TotalMilliseconds;
    }
}
