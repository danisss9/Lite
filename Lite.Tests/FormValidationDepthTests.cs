using Lite;
using Lite.Interaction;
using Lite.Models;
using Lite.Scripting;
using Lite.Scripting.Dom;
using static Lite.Tests.TestRunner;

namespace Lite.Tests;

/// <summary>S5 batch 1 — constraint validation depth (§4.10.21) and input-element IDL
/// surface (§4.10.5). Pins the ValidityState flags, barred-control rules, range/step
/// checks, email grammar, and the input IDL members added under the one-batch custody
/// grant.</summary>
public static class FormValidationDepthTests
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

    // ---- scripts that run while the page is still parsing ----

    [Test]
    public static void InlineScript_SeesTheRadioGroupAndTableParsedSoFar()
    {
        // Both APIs walk the projection, which holds only the elements a script asked for until
        // parsing ends (radio-valueMissing.html, getElementsByClassName-20.htm).
        var page = Parser.ParseChildPage("""
            <!doctype html><title>t</title>
            <form><input type=radio name=g required id=a><input type=radio name=g id=b></form>
            <table><tr><td>1</td></tr><tr><td>2</td></tr></table>
            <script>
            var table = document.getElementsByTagName('table')[0];
            globalThis.out = [a.validity.valueMissing, b.validity.valueMissing,
                document.forms[0].checkValidity(), table.tBodies.length, table.rows.length,
                table.tBodies[0].rows[1].cells[0].textContent].join('|');
            </script>
            """, isSrcdoc: true, "http://test/", 800, 600);
        Equal("true|true|false|1|2|2", page.Engine!.RawEngine.Evaluate("out").ToString());
    }

    [Test]
    public static void InlineScript_SeesTheDatalistFrameAndRadiosParsedSoFar()
    {
        var page = Parser.ParseChildPage("""
            <!doctype html><title>t</title>
            <input id=i list=l><datalist id=l></datalist>
            <iframe name=f srcdoc="<p>x"></iframe>
            <input type=radio name=g id=a checked><input type=radio name=g id=b>
            <script>
            var before = a.checked;
            b.click();
            globalThis.out = [i.list === document.getElementById('l'), window.f === frames[0],
                before, a.checked, b.checked, document.all['l'] === i.list].join('|');
            </script>
            """, isSrcdoc: true, "http://test/", 800, 600);
        Equal("true|true|true|false|true|true", page.Engine!.RawEngine.Evaluate("out").ToString());
    }

    // ---- ValidityState flags exist and project to JS ----

    [Test]
    public static void ValidityState_AllTenFlagsExist()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            document.body.appendChild(i);
            globalThis.__flags = ['valueMissing','typeMismatch','patternMismatch','tooLong',
                'tooShort','rangeUnderflow','rangeOverflow','stepMismatch','badInput','customError']
                .map(f => f in i.validity);
        ");
        var flags = (object[])Global(e, "__flags")!;
        foreach (var f in flags)
            True((bool)f, "every ValidityState flag must exist on the validity object");
    }

    [Test]
    public static void ValidityState_ValidIsFalseWhenAnyFlagSet()
    {
        var nodes = Parser.ParseFragment("<input required>");
        var v = FormValidation.GetValidity(nodes[0]);
        True(v.valueMissing, "required empty input has valueMissing");
        True(!v.valid, "valid must be false when valueMissing is set");
    }

    // ---- willValidate / barred from constraint validation ----

    [Test]
    public static void WillValidate_SubmitButtonIsCandidate()
    {
        var nodes = Parser.ParseFragment("<input type=\"submit\">");
        True(FormValidation.IsCandidate(nodes[0]), "submit input must be a validation candidate");
    }

    [Test]
    public static void WillValidate_HiddenResetButtonBarred()
    {
        foreach (var type in new[] { "hidden", "reset", "button" })
        {
            var nodes = Parser.ParseFragment($"<input type=\"{type}\">");
            True(!FormValidation.IsCandidate(nodes[0]), $"input type={type} must be barred");
        }
    }

    [Test]
    public static void WillValidate_DisabledBarred()
    {
        var nodes = Parser.ParseFragment("<input disabled>");
        True(!FormValidation.IsCandidate(nodes[0]), "disabled input must be barred");
    }

    [Test]
    public static void WillValidate_ReadonlyBarred()
    {
        var nodes = Parser.ParseFragment("<input readonly>");
        True(!FormValidation.IsCandidate(nodes[0]), "readonly input must be barred");
    }

    [Test]
    public static void WillValidate_NonSubmittableBarred()
    {
        foreach (var tag in new[] { "fieldset", "output", "object", "div" })
        {
            var nodes = Parser.ParseFragment($"<{tag}></{tag}>");
            True(!FormValidation.IsCandidate(nodes[0]), $"{tag} must be barred (not submittable)");
        }
    }

    // ---- valueMissing ----

    [Test]
    public static void ValueMissing_RequiredEmptyText()
    {
        var nodes = Parser.ParseFragment("<input required>");
        True(FormValidation.GetValidity(nodes[0]).valueMissing, "required empty text has valueMissing");
    }

    [Test]
    public static void ValueMissing_NotRequiredEmpty()
    {
        var nodes = Parser.ParseFragment("<input>");
        True(!FormValidation.GetValidity(nodes[0]).valueMissing, "optional empty text has no valueMissing");
    }

    [Test]
    public static void ValueMissing_CheckboxRequiredUnchecked()
    {
        var nodes = Parser.ParseFragment("<input type=\"checkbox\" required>");
        True(FormValidation.GetValidity(nodes[0]).valueMissing, "required unchecked checkbox has valueMissing");
    }

    [Test]
    public static void ValueMissing_BarredControlIsFalse()
    {
        // The WPT constraints cluster asserts valueMissing=false on disabled variants
        // (expectedImmutable: false in the test data).
        var nodes = Parser.ParseFragment("<input required disabled>");
        True(!FormValidation.GetValidity(nodes[0]).valueMissing, "barred control has valueMissing=false");
    }

    // ---- typeMismatch: email grammar (§4.10.5.1.5) ----

    [Test]
    public static void TypeMismatch_EmailValidAddresses()
    {
        foreach (var email in new[] { "a@b.com", "test@example.com", "first.last@sub.domain.org" })
        {
            var nodes = Parser.ParseFragment($"<input type=\"email\" value=\"{email}\">");
            True(!FormValidation.GetValidity(nodes[0]).typeMismatch, $"{email} should be valid");
        }
    }

    [Test]
    public static void TypeMismatch_EmailInvalidAddresses()
    {
        foreach (var email in new[] { "abc", "a@b", "@example.com", "a b@example.com" })
        {
            var nodes = Parser.ParseFragment($"<input type=\"email\" value=\"{email}\">");
            True(FormValidation.GetValidity(nodes[0]).typeMismatch, $"{email} should be invalid");
        }
    }

    [Test]
    public static void TypeMismatch_EmailMultiple()
    {
        var good = Parser.ParseFragment("<input type=\"email\" multiple value=\"a@b.com,c@d.com\">");
        True(!FormValidation.GetValidity(good[0]).typeMismatch, "comma-separated valid emails OK with multiple");
        var bad = Parser.ParseFragment("<input type=\"email\" multiple value=\"a@b.com;bad\">");
        True(FormValidation.GetValidity(bad[0]).typeMismatch, "semicolon separator invalid with multiple");
    }

    [Test]
    public static void TypeMismatch_UrlValid()
    {
        var nodes = Parser.ParseFragment("<input type=\"url\" value=\"http://example.com\">");
        True(!FormValidation.GetValidity(nodes[0]).typeMismatch, "absolute URL should be valid");
    }

    [Test]
    public static void TypeMismatch_UrlInvalid()
    {
        var nodes = Parser.ParseFragment("<input type=\"url\" value=\"not a url\">");
        True(FormValidation.GetValidity(nodes[0]).typeMismatch, "relative/non-URL should mismatch");
    }

    // ---- rangeUnderflow / rangeOverflow ----

    [Test]
    public static void RangeUnderflow_NumberBelowMin()
    {
        var nodes = Parser.ParseFragment("<input type=\"number\" min=\"5\" value=\"3\">");
        True(FormValidation.GetValidity(nodes[0]).rangeUnderflow, "3 < min=5 should underflow");
    }

    [Test]
    public static void RangeOverflow_NumberAboveMax()
    {
        var nodes = Parser.ParseFragment("<input type=\"number\" max=\"10\" value=\"15\">");
        True(FormValidation.GetValidity(nodes[0]).rangeOverflow, "15 > max=10 should overflow");
    }

    [Test]
    public static void RangeUnderflow_DateBeforeMin()
    {
        var nodes = Parser.ParseFragment("<input type=\"date\" min=\"2001-01-01\" value=\"2000-01-01\">");
        True(FormValidation.GetValidity(nodes[0]).rangeUnderflow, "2000-01-01 < min=2001-01-01 should underflow");
    }

    [Test]
    public static void RangeOverflow_DateAfterMax()
    {
        var nodes = Parser.ParseFragment("<input type=\"date\" max=\"2000-01-01\" value=\"2001-01-01\">");
        True(FormValidation.GetValidity(nodes[0]).rangeOverflow, "2001-01-01 > max=2000-01-01 should overflow");
    }

    [Test]
    public static void RangeOverflow_YearAbove9999()
    {
        // .NET DateTime caps at 9999; the HTML date string allows year > 9999.
        var nodes = Parser.ParseFragment("<input type=\"date\" max=\"9999-01-01\" value=\"10000-01-01\">");
        True(FormValidation.GetValidity(nodes[0]).rangeOverflow, "year 10000 > max 9999 should overflow");
    }

    [Test]
    public static void RangeFlags_ReversedRange_BothFlagsInForbiddenZone()
    {
        // min > max: values strictly between max and min suffer BOTH underflow and overflow.
        var nodes = Parser.ParseFragment("<input type=\"time\" min=\"14:00:00\" max=\"12:00:00\" value=\"13:00:00\">");
        var v = FormValidation.GetValidity(nodes[0]);
        True(v.rangeUnderflow, "13:00 between max=12:00 and min=14:00 should underflow");
        True(v.rangeOverflow, "13:00 between max=12:00 and min=14:00 should overflow");
    }

    [Test]
    public static void RangeFlags_ReversedRange_OutsideForbiddenZone()
    {
        var atMax = Parser.ParseFragment("<input type=\"time\" min=\"14:00:00\" max=\"12:00:00\" value=\"12:00:00\">");
        True(!FormValidation.GetValidity(atMax[0]).rangeUnderflow, "value=max in reversed range: no underflow");
        True(!FormValidation.GetValidity(atMax[0]).rangeOverflow, "value=max in reversed range: no overflow");
        var above = Parser.ParseFragment("<input type=\"time\" min=\"14:00:00\" max=\"12:00:00\" value=\"15:00:00\">");
        True(!FormValidation.GetValidity(above[0]).rangeUnderflow, "value>min in reversed range: no underflow");
        True(!FormValidation.GetValidity(above[0]).rangeOverflow, "value>min in reversed range: no overflow");
    }

    // ---- stepMismatch ----

    [Test]
    public static void StepMismatch_NumberAligned()
    {
        var nodes = Parser.ParseFragment("<input type=\"number\" min=\"0\" step=\"2\" value=\"4\">");
        True(!FormValidation.GetValidity(nodes[0]).stepMismatch, "4 is a multiple of step=2 from base 0");
    }

    [Test]
    public static void StepMismatch_NumberMisaligned()
    {
        var nodes = Parser.ParseFragment("<input type=\"number\" min=\"0\" step=\"2\" value=\"3\">");
        True(FormValidation.GetValidity(nodes[0]).stepMismatch, "3 is not a multiple of step=2 from base 0");
    }

    [Test]
    public static void StepMismatch_DateAligned()
    {
        var nodes = Parser.ParseFragment("<input type=\"date\" min=\"1970-01-01\" step=\"2\" value=\"1970-01-03\">");
        True(!FormValidation.GetValidity(nodes[0]).stepMismatch, "1970-01-03 is 2 days from min, step=2 days");
    }

    [Test]
    public static void StepMismatch_DateMisaligned()
    {
        var nodes = Parser.ParseFragment("<input type=\"date\" min=\"1970-01-01\" step=\"2\" value=\"1970-01-02\">");
        True(FormValidation.GetValidity(nodes[0]).stepMismatch, "1970-01-02 is 1 day from min, step=2 days");
    }

    [Test]
    public static void StepMismatch_StepAnyNeverMismatches()
    {
        var nodes = Parser.ParseFragment("<input type=\"number\" step=\"any\" value=\"3.7\">");
        True(!FormValidation.GetValidity(nodes[0]).stepMismatch, "step=any never mismatches");
    }

    // ---- patternMismatch ----

    [Test]
    public static void PatternMismatch_Match()
    {
        var nodes = Parser.ParseFragment("<input pattern=\"[0-9]+\" value=\"123\">");
        True(!FormValidation.GetValidity(nodes[0]).patternMismatch, "123 matches [0-9]+");
    }

    [Test]
    public static void PatternMismatch_NoMatch()
    {
        var nodes = Parser.ParseFragment("<input pattern=\"[0-9]+\" value=\"abc\">");
        True(FormValidation.GetValidity(nodes[0]).patternMismatch, "abc does not match [0-9]+");
    }

    [Test]
    public static void PatternMismatch_WholeValueMustMatch()
    {
        var nodes = Parser.ParseFragment("<input pattern=\"[0-9]+\" value=\"123abc\">");
        True(FormValidation.GetValidity(nodes[0]).patternMismatch, "partial match is still a mismatch");
    }

    // ---- customError ----

    [Test]
    public static void CustomError_SetBySetCustomValidity()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            document.body.appendChild(i);
            i.setCustomValidity('my error');
            globalThis.__ce = i.validity.customError;
            globalThis.__vm = i.validationMessage;
        ");
        True((bool)Global(e, "__ce")!, "customError must be true after setCustomValidity");
        Equal("my error", Global(e, "__vm") as string);
    }

    [Test]
    public static void CustomError_ClearedByEmptyMessage()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            document.body.appendChild(i);
            i.setCustomValidity('my error');
            i.setCustomValidity('');
            globalThis.__ce = i.validity.customError;
        ");
        True(!(bool)Global(e, "__ce")!, "customError must be false after clearing");
    }

    // ---- checkValidity fires invalid event ----

    [Test]
    public static void CheckValidity_FiresInvalidEvent()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.setAttribute('required', '');
            document.body.appendChild(i);
            globalThis.__fired = false;
            i.addEventListener('invalid', function() { globalThis.__fired = true; });
            globalThis.__result = i.checkValidity();
        ");
        True(!(bool)Global(e, "__result")!, "checkValidity must return false for invalid control");
        True((bool)Global(e, "__fired")!, "checkValidity must fire invalid event");
    }

    [Test]
    public static void CheckValidity_NoInvalidEventWhenValid()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            document.body.appendChild(i);
            globalThis.__fired = false;
            i.addEventListener('invalid', function() { globalThis.__fired = true; });
            globalThis.__result = i.checkValidity();
        ");
        True((bool)Global(e, "__result")!, "checkValidity must return true for valid control");
        True(!(bool)Global(e, "__fired")!, "no invalid event for valid control");
    }

    // ---- input IDL surface (one-batch custody grant) ----

    [Test]
    public static void InputIdl_PlaceholderReflects()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.placeholder = 'Search...';
            globalThis.__ph = i.placeholder;
            globalThis.__attr = i.getAttribute('placeholder');
        ");
        Equal("Search...", Global(e, "__ph") as string);
        Equal("Search...", Global(e, "__attr") as string);
    }

    [Test]
    public static void InputIdl_StepReflects()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.step = '5';
            globalThis.__step = i.step;
        ");
        Equal("5", Global(e, "__step") as string);
    }

    [Test]
    public static void InputIdl_ReadOnlyOnlyOnInputTextarea()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.readOnly = true;
            globalThis.__inputRO = i.readOnly;
            var b = document.createElement('button');
            b.readOnly = true;
            globalThis.__buttonRO = b.readOnly;
        ");
        True((bool)Global(e, "__inputRO")!, "input.readOnly must reflect");
        True(!(bool)Global(e, "__buttonRO")!, "button.readOnly must be false (IDL does not exist on button)");
    }

    [Test]
    public static void InputIdl_SelectionStartNullForNonTextStates()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.type = 'checkbox';
            document.body.appendChild(i);
            globalThis.__ss = i.selectionStart;
        ");
        True(Global(e, "__ss") is null, "selectionStart must be null for checkbox");
    }

    [Test]
    public static void InputIdl_SelectSetsSelection()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.type = 'text';
            i.value = 'hello';
            document.body.appendChild(i);
            i.select();
            globalThis.__ss = i.selectionStart;
            globalThis.__se = i.selectionEnd;
        ");
        Equal(0, Convert.ToInt32(Global(e, "__ss")));
        Equal(5, Convert.ToInt32(Global(e, "__se")));
    }

    [Test]
    public static void InputIdl_StepUpDown()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.type = 'number';
            i.value = '5';
            document.body.appendChild(i);
            i.stepUp();
            globalThis.__up = i.value;
            i.stepDown();
            i.stepDown();
            globalThis.__down = i.value;
        ");
        Equal("6", Global(e, "__up") as string);
        Equal("4", Global(e, "__down") as string);
    }

    [Test]
    public static void InputIdl_StepUpThrowsForTextState()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.type = 'text';
            document.body.appendChild(i);
            globalThis.__threw = false;
            try { i.stepUp(); } catch (e) { globalThis.__threw = e.name; }
        ");
        Equal("InvalidStateError", Global(e, "__threw") as string);
    }

    [Test]
    public static void InputIdl_ValueAsDateNullForTextState()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.type = 'text';
            document.body.appendChild(i);
            globalThis.__vad = i.valueAsDate;
        ");
        True(Global(e, "__vad") is null, "valueAsDate must be null for text state");
    }

    // ---- click() activation behavior ----

    [Test]
    public static void Click_CheckboxToggles()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var i = document.createElement('input');
            i.type = 'checkbox';
            document.body.appendChild(i);
            globalThis.__before = i.checked;
            i.click();
            globalThis.__after = i.checked;
        ");
        True(!(bool)Global(e, "__before")!, "checkbox starts unchecked");
        True((bool)Global(e, "__after")!, "click must check the checkbox");
    }

    [Test]
    public static void Click_RadioUnchecksGroupMembers()
    {
        var e = NewEngine(out var body);
        e.Execute(@"
            var r1 = document.createElement('input');
            r1.type = 'radio'; r1.name = 'g';
            var r2 = document.createElement('input');
            r2.type = 'radio'; r2.name = 'g';
            document.body.appendChild(r1);
            document.body.appendChild(r2);
            r1.click();
            globalThis.__r1 = r1.checked;
            r2.click();
            globalThis.__r1after = r1.checked;
            globalThis.__r2 = r2.checked;
        ");
        True((bool)Global(e, "__r1")!, "r1 checked after click");
        True(!(bool)Global(e, "__r1after")!, "r1 unchecked when r2 clicked");
        True((bool)Global(e, "__r2")!, "r2 checked after click");
    }

    /// <summary>Runs a script against controls whose checkedness nothing has read yet: a, b and d are
    /// one radio group with a checked, c is a checked checkbox, u an unchecked one.</summary>
    private static string OnUnreadControls(string script)
    {
        var page = Parser.ParseChildPage("""
            <!doctype html><body><input type=radio name=g id=a checked><input type=radio name=g id=b>
            <input type=radio name=g id=d><input type=checkbox id=c checked><input type=checkbox id=u>
            """, isSrcdoc: true, "http://test/", 800, 600);
        page.Engine!.RawEngine.Execute(script);
        return page.Engine.RawEngine.Evaluate("[a, b, d, c, u].filter(i => i.checked).map(i => i.id).join()").ToString();
    }

    [Test]
    public static void Click_UnchecksADefaultCheckedCheckboxNothingHasRead()
    {
        Equal("a", OnUnreadControls("c.click()"));
        Equal("a,c", OnUnreadControls("c.click(); c.click()"));
    }

    [Test]
    public static void Click_UnchecksADefaultCheckedRadioNothingHasRead()
    {
        Equal("b,c", OnUnreadControls("b.click()"));
        Equal("a,c", OnUnreadControls("a.click()"));
    }

    [Test]
    public static void Click_CanceledRestoresDefaultsNothingHasRead()
    {
        // The listener sees the new state (HTML §4.10.5.3) and the cancel puts the old one back.
        const string cancel = "globalThis.seen = []; [b, c, u].forEach(i => i.onclick = e => { seen.push(i.checked, a.checked); e.preventDefault(); });";
        Equal("a,c", OnUnreadControls(cancel + "b.click(); if (seen.join() !== 'true,false') throw new Error(seen.join());"));
        Equal("a,c", OnUnreadControls(cancel + "c.click(); if (seen.join() !== 'false,true') throw new Error(seen.join());"));
        Equal("a,c", OnUnreadControls(cancel + "u.click(); if (seen.join() !== 'true,true') throw new Error(seen.join());"));
    }

    [Test]
    public static void Checked_SetBeforeAnyReadOverridesTheDefault() =>
        Equal("", OnUnreadControls("a.checked = false; c.checked = false"));

    [Test]
    public static void Checked_DefaultSurvivesAnEarlierValueRead()
    {
        Equal("a,c", OnUnreadControls("a.value; c.value"));
        Equal("b", OnUnreadControls("a.value; c.value; b.click(); c.click()"));
    }

    [Test]
    public static void Click_LeavesUntouchedRadiosFollowingTheirAttribute() =>
        Equal("d,c", OnUnreadControls("b.click(); b.checked = false; d.setAttribute('checked', '')"));
}
