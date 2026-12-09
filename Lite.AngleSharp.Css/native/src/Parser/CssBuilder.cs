#nullable disable
namespace AngleSharp.Css.Parser
{
    using AngleSharp.Css.Dom;
    using AngleSharp.Css.Parser.Tokens;
    using AngleSharp.Text;
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// See http://dev.w3.org/csswg/css-syntax/#parsing for details.
    /// </summary>
    sealed class CssBuilder
    {
        #region Fields

        private static readonly Dictionary<String, Int32> AtRuleMap = new Dictionary<String, Int32>(StringComparer.OrdinalIgnoreCase)
        {
            { RuleNames.Media, 1 },
            { RuleNames.FontFace, 2 },
            { RuleNames.Keyframes, 3 },
            { RuleNames.Import, 4 },
            { RuleNames.Charset, 5 },
            { RuleNames.Namespace, 6 },
            { RuleNames.Page, 7 },
            { RuleNames.Supports, 8 },
            { RuleNames.ViewPort, 9 },
            { RuleNames.Document, 10 },
            { RuleNames.CounterStyle, 11 },
            { RuleNames.FontFeatureValues, 12 },
            { RuleNames.Container, 13 },
            { RuleNames.Layer, 14 },
            { RuleNames.Scope, 15 },
            { RuleNames.Property, 16 },
            { RuleNames.StartingStyle, 17 },
            { RuleNames.ViewTransition, 18 },
            { RuleNames.PositionTry, 19 },
            { RuleNames.FontPaletteValues, 20 },
            { RuleNames.ColorProfile, 21 },
        };

        private readonly CssTokenizer _tokenizer;
        private readonly CssParserOptions _options;
        private readonly IBrowsingContext _context;
        private CssRuleList _commentRuleTarget;
        // Lite patch 014: how many blocks (group rules, declaration blocks) enclose the
        // statement being parsed, and whether a skip stopped at the '}' closing the innermost
        // one - the skip has already read that '}', so its owner must end without reading on.
        private Int32 _groupDepth;
        private Boolean _closedByBrace;

        #endregion

        #region ctor

        public CssBuilder(CssParserOptions options, CssTokenizer tokenizer, IBrowsingContext context)
        {
            _tokenizer = tokenizer;
            _options = options;
            _context = context;
        }

        #endregion

        #region Create Rules

        public ICssRule CreateRule(ICssStyleSheet sheet, CssToken token)
        {
            switch (token.Type)
            {
                case CssTokenType.AtKeyword:
                    return CreateAtRule(sheet, token);

                case CssTokenType.CurlyBracketOpen:
                    RaiseErrorOccurred(CssParseError.InvalidBlockStart, token.Position);
                    JumpToRuleEnd(ref token);
                    return null;

                case CssTokenType.String:
                case CssTokenType.Url:
                case CssTokenType.CurlyBracketClose:
                case CssTokenType.RoundBracketClose:
                case CssTokenType.SquareBracketClose:
                    RaiseErrorOccurred(CssParseError.InvalidToken, token.Position);
                    JumpToRuleEnd(ref token, semicolonEnds: false);
                    return null;

                default:
                    return CreateStyleRule(sheet, token);
            }
        }

        private ICssRule CreateStyleRule(ICssStyleSheet sheet, CssToken token)
        {
            var rule = new CssStyleRule(sheet);
            return CreateStyle(rule, token);
        }

        private ICssRule CreateAtRule(ICssStyleSheet sheet, CssToken token)
        {
            if (AtRuleMap.TryGetValue(token.Data, out var ruleId))
            {
                switch (ruleId)
                {
                    case 1: return CreateMedia(new CssMediaRule(sheet), token);
                    case 2: return CreateFontFace(new CssFontFaceRule(sheet), token);
                    case 3: return CreateKeyframes(new CssKeyframesRule(sheet), token);
                    case 4: return CreateImport(new CssImportRule(sheet), token);
                    case 5: return CreateCharset(new CssCharsetRule(sheet), token);
                    case 6: return CreateNamespace(new CssNamespaceRule(sheet), token);
                    case 7: return CreatePage(new CssPageRule(sheet), token);
                    case 8: return CreateSupports(new CssSupportsRule(sheet), token);
                    case 9: return CreateViewport(new CssViewportRule(sheet), token);
                    case 10: return CreateDocument(new CssDocumentRule(sheet), token);
                    case 11: return CreateCounterStyle(new CssCounterStyleRule(sheet), token);
                    case 12: return CreateFontFeatureValues(new CssFontFeatureValuesRule(sheet), token);
                    case 13: return CreateContainer(new CssContainerRule(sheet), token);
                    case 14: return CreateLayer(new CssLayerRule(sheet), token);
                    case 15: return CreateScope(new CssScopeRule(sheet), token);
                    case 16: return CreateProperty(new CssPropertyRule(sheet), token);
                    case 17: return CreateStartingStyle(new CssStartingStyleRule(sheet), token);
                    case 18: return CreateViewTransition(new CssViewTransitionRule(sheet), token);
                    case 19: return CreatePositionTry(new CssPositionTryRule(sheet), token);
                    case 20: return CreateFontPaletteValues(new CssFontPaletteValuesRule(sheet), token);
                    case 21: return CreateColorProfile(new CssColorProfileRule(sheet), token);
                }
            }

            if (_options.IsIncludingUnknownRules)
            {
                return CreateUnknownAtRule(sheet, token);
            }

            RaiseErrorOccurred(CssParseError.UnknownAtRule, token.Position);
            JumpToRuleEnd(ref token);
            return null;
        }

        private CssCharsetRule CreateCharset(CssCharsetRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            if (token.Type == CssTokenType.String)
            {
                rule.CharacterSet = token.Data;
            }

            JumpToEnd(ref token);
            return rule;
        }

        private CssDocumentRule CreateDocument(CssDocumentRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            var functions = GetArgument(ref token);
            var result = rule.SetConditionText(functions, throwOnError: false);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
            }
            else if (FillRules(rule) && result)
            {
                return rule;
            }

            return null;
        }

        private CssViewportRule CreateViewport(CssViewportRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDeclarations(rule);
            return rule;
        }

        private CssFontFaceRule CreateFontFace(CssFontFaceRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDeclarations(rule);
            return rule;
        }

        private CssImportRule CreateImport(CssImportRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            if (!token.Is(CssTokenType.String, CssTokenType.Url))
            {
                JumpToEnd(ref token);
                return null;
            }

            rule.Href = token.Data;
            token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            var media = GetArgument(ref token);

            if (!String.IsNullOrEmpty(media))
            {
                rule.Media.SetMediaText(media, throwOnError: false);
            }

            CollectTrivia(rule.Owner, ref token);
            JumpToEnd(ref token);
            return rule;
        }

        private CssKeyframesRule CreateKeyframes(CssKeyframesRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Name = GetRuleName(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillKeyframeRules(rule);
            return rule;
        }

        private CssMediaRule CreateMedia(CssMediaRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            var media = GetArgument(ref token);
            rule.Media.SetMediaText(media, throwOnError: false);
            CollectTrivia(rule.Owner, ref token);

            while (token.IsNot(CssTokenType.EndOfFile, CssTokenType.CurlyBracketOpen))
            {
                if (token.Type == CssTokenType.Semicolon)
                {
                    return null;
                }

                token = NextToken();
            }

            FillRules(rule);
            return rule;
        }

        private CssNamespaceRule CreateNamespace(CssNamespaceRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Prefix = GetRuleName(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type == CssTokenType.Url)
            {
                rule.NamespaceUri = token.Data;
            }

            JumpToEnd(ref token);
            return rule;
        }

        private CssPageRule CreatePage(CssPageRule rule, CssToken current)
        {
            current = NextToken();
            var selectorText = GetArgument(ref current);

            rule.SelectorText = selectorText;

            if (rule.Selector is null && _options.IsToleratingInvalidSelectors)
            {
                rule.SetInvalidSelector(selectorText);
            }

            CollectTrivia(rule.Owner, ref current);

            if (current.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(current);
                return null;
            }

            FillDeclarations(rule.Owner, rule.Style, NextToken());
            return rule;
        }

        private CssSupportsRule CreateSupports(CssSupportsRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            var conditions = GetArgument(ref token);
            var result = rule.SetConditionText(conditions, throwOnError: false);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
            }
            else if (FillRules(rule) && result)
            {
                return rule;
            }

            return null;
        }

        private CssFontFeatureValuesRule CreateFontFeatureValues(CssFontFeatureValuesRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.FamilyName = GetArgument(ref token);

            if (token.Type == CssTokenType.CurlyBracketOpen)
            {
                JumpToRuleEnd(ref token);
                return rule;
            }

            SkipDeclarations(token);
            return null;
        }

        private CssCounterStyleRule CreateCounterStyle(CssCounterStyleRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.StyleName = GetArgument(ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDeclarations(rule);
            return rule;
        }

        private CssContainerRule CreateContainer(CssContainerRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            var condition = GetArgument(ref token);
            var result = rule.SetConditionText(condition, throwOnError: false);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
            }
            else if (FillRules(rule) && result)
            {
                return rule;
            }

            return null;
        }

        private CssLayerRule CreateLayer(CssLayerRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Name = GetArgument(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type == CssTokenType.Semicolon)
            {
                rule.IsStatement = true;
                return rule;
            }

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillRules(rule);
            return rule;
        }

        private CssScopeRule CreateScope(CssScopeRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.ScopeText = GetArgument(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillRules(rule);
            return rule;
        }

        private CssPropertyRule CreateProperty(CssPropertyRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Name = GetArgument(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDescriptors(rule);
            return rule;
        }

        private CssStartingStyleRule CreateStartingStyle(CssStartingStyleRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillRules(rule);
            return rule;
        }

        private CssViewTransitionRule CreateViewTransition(CssViewTransitionRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDescriptors(rule);
            return rule;
        }

        private CssPositionTryRule CreatePositionTry(CssPositionTryRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Name = GetArgument(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDeclarations(rule.Owner, rule.Style, NextToken());
            return rule;
        }

        private CssFontPaletteValuesRule CreateFontPaletteValues(CssFontPaletteValuesRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Name = GetArgument(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDescriptors(rule);
            return rule;
        }

        private CssColorProfileRule CreateColorProfile(CssColorProfileRule rule, CssToken current)
        {
            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);
            rule.Name = GetArgument(ref token);
            CollectTrivia(rule.Owner, ref token);

            if (token.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(token);
                return null;
            }

            FillDescriptors(rule);
            return rule;
        }

        public CssStyleRule CreateStyle(CssStyleRule rule, CssToken current)
        {
            CollectTrivia(rule.Owner, ref current);
            // Lite patch 001 / 019: a selector runs to its block - a ';' does not end it, and at
            // top level a stray '}' is an ordinary token of the malformed prelude rather than
            // ending the rule early (font-family-invalid-characters-003). One holding a BAD_STRING
            // or BAD_URI drops the whole rule, block included.
            var preludeMode = _groupDepth == 0 ? CssContentMode.TopLevelRulePrelude : CssContentMode.RulePrelude;
            var selectorText = GetArgument(ref current, preludeMode, out var badPrelude);

            if (badPrelude || !TryNormalizeAndValidateSelector(selectorText, out selectorText))
            {
                RaiseErrorOccurred(CssParseError.InvalidSelector, current.Position);
                JumpToRuleEnd(ref current, semicolonEnds: false);
                return null;
            }

            rule.SelectorText = selectorText;

            if (rule.Selector is null && _options.IsToleratingInvalidSelectors)
            {
                rule.SetInvalidSelector(selectorText);
            }

            if (current.Type != CssTokenType.CurlyBracketOpen)
            {
                SkipDeclarations(current);
                return null;
            }

            FillDeclarations(rule.Owner, rule.Style, NextToken());
            return rule;
        }

        // Lite patch 010: CSS 2.1 §4.1.3 / §4.1.7 / §5.2.1 / §5.10 / §5.12 selector validation and
        // ASCII case-insensitive pseudo-class/pseudo-element normalization:
        //  - reject empty items in comma-separated selector groups (body,,div; bad-selector-001);
        //  - reject any tokens following a pseudo-element (p:first-line[id="p1"], p:first-line+p,
        //    p:first-line.two; pseudo-014, pseudo-016, c25-pseudo-elmnt-000);
        //  - reject class/ID identifiers starting with an unescaped digit, '-' + digit, or two
        //    hyphens (.-1ident, #-1ident; ident-003/020);
        //  - ASCII-lowercase pseudo-class and pseudo-element names so AngleSharp's case-sensitive
        //    selector table matches :fiRsT-cHiLd, :bEfOre, :aFtEr (pseudo-007, pseudo-008).
        private static Boolean TryNormalizeAndValidateSelector(String selectorText, out String normalized)
        {
            normalized = selectorText;
            if (String.IsNullOrEmpty(selectorText))
            {
                return false;
            }

            var sb = new System.Text.StringBuilder(selectorText.Length);
            var len = selectorText.Length;
            var parenDepth = 0;
            var bracketDepth = 0;
            var hasToken = false;
            var seenPseudoElement = false;
            var i = 0;

            while (i < len)
            {
                var c = selectorText[i];

                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (c == '/' && i + 1 < len && selectorText[i + 1] == '*')
                {
                    sb.Append("/*");
                    i += 2;
                    while (i < len)
                    {
                        if (selectorText[i] == '*' && i + 1 < len && selectorText[i + 1] == '/')
                        {
                            sb.Append("*/");
                            i += 2;
                            break;
                        }
                        sb.Append(selectorText[i++]);
                    }
                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    if (seenPseudoElement && parenDepth == 0 && bracketDepth == 0)
                    {
                        return false;
                    }
                    hasToken = true;
                    var quote = c;
                    sb.Append(c);
                    i++;
                    while (i < len)
                    {
                        var sc = selectorText[i++];
                        if (sc == '\\' && i < len)
                        {
                            // Lite patch 012: CSS 2.1 §4.3.7 — a backslash-escaped newline in a
                            // selector string is removed (strings-000).
                            var next = selectorText[i];
                            if (next == '\r')
                            {
                                i++;
                                if (i < len && selectorText[i] == '\n') i++;
                                continue;
                            }
                            if (next == '\n' || next == '\f')
                            {
                                i++;
                                continue;
                            }
                            sb.Append(sc);
                            sb.Append(selectorText[i++]);
                            continue;
                        }
                        sb.Append(sc);
                        if (sc == quote)
                        {
                            break;
                        }
                    }
                    continue;
                }

                if (bracketDepth > 0)
                {
                    if (c == '[') bracketDepth++;
                    else if (c == ']') bracketDepth--;
                    else if (c == '\\' && i + 1 < len)
                    {
                        sb.Append(c);
                        sb.Append(selectorText[++i]);
                        i++;
                        continue;
                    }
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (parenDepth > 0)
                {
                    if (c == '(') parenDepth++;
                    else if (c == ')') parenDepth--;
                    else if (c == '\\' && i + 1 < len)
                    {
                        sb.Append(c);
                        sb.Append(selectorText[++i]);
                        i++;
                        continue;
                    }
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (c == ',')
                {
                    if (!hasToken)
                    {
                        return false;
                    }
                    hasToken = false;
                    seenPseudoElement = false;
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (seenPseudoElement)
                {
                    return false;
                }

                hasToken = true;

                if (c == '[')
                {
                    bracketDepth++;
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (c == '(')
                {
                    parenDepth++;
                    sb.Append(c);
                    i++;
                    continue;
                }

                if (c == '.' || c == '#')
                {
                    sb.Append(c);
                    i++;
                    if (i < len && selectorText[i] >= '0' && selectorText[i] <= '9')
                    {
                        return false;
                    }
                    if (i + 1 < len && selectorText[i] == '-' && selectorText[i + 1] >= '0' && selectorText[i + 1] <= '9')
                    {
                        return false;
                    }
                    // Lite patch 015: CSS 2.1 §4.1.3 — an identifier starts with at most one
                    // hyphen, so `.--ident`/`#--ident` are invalid selectors and the whole
                    // selector list is ignored (§4.1.7; ident-020).
                    if (i + 1 < len && selectorText[i] == '-' && selectorText[i + 1] == '-')
                    {
                        return false;
                    }
                    continue;
                }

                if (c == ':')
                {
                    var isDouble = i + 1 < len && selectorText[i + 1] == ':';
                    sb.Append(':');
                    i++;
                    if (isDouble)
                    {
                        sb.Append(':');
                        i++;
                    }
                    var nameStart = i;
                    while (i < len)
                    {
                        var ic = selectorText[i];
                        if ((ic >= 'a' && ic <= 'z') || (ic >= 'A' && ic <= 'Z') ||
                            (ic >= '0' && ic <= '9') || ic == '-' || ic == '_')
                        {
                            sb.Append(ic >= 'A' && ic <= 'Z' ? (Char)(ic + 32) : ic);
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }
                    var nameLen = i - nameStart;
                    if (isDouble)
                    {
                        seenPseudoElement = true;
                    }
                    else if (nameLen > 0)
                    {
                        var name = selectorText.Substring(nameStart, nameLen);
                        if (name.Equals("before", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("after", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("first-letter", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("first-line", StringComparison.OrdinalIgnoreCase))
                        {
                            seenPseudoElement = true;
                        }
                    }
                    continue;
                }

                if (c == '\\' && i + 1 < len)
                {
                    sb.Append(c);
                    sb.Append(selectorText[++i]);
                    i++;
                    continue;
                }

                sb.Append(c);
                i++;
            }

            if (!hasToken)
            {
                return false;
            }

            normalized = sb.ToString();
            return true;
        }

        public CssKeyframeRule CreateKeyframeRule(CssKeyframeRule rule, CssToken current)
        {
            CollectTrivia(rule.Owner, ref current);
            rule.KeyText = GetArgument(ref current, CssContentMode.RulePrelude, out _);
            FillDeclarations(rule.Owner, rule.Style, NextToken());
            return rule;
        }

        private CssKeyframesRule FillKeyframeRules(CssKeyframesRule parentRule)
        {
            var token = NextToken();
            CollectTrivia(parentRule.Owner, ref token);

            while (token.IsNot(CssTokenType.EndOfFile, CssTokenType.CurlyBracketClose))
            {
                var rule = new CssKeyframeRule(parentRule.Owner);
                CreateKeyframeRule(rule, token);
                token = NextToken();
                CollectTrivia(parentRule.Owner, ref token);
                parentRule.Add(rule);
            }

            return parentRule;
        }

        private CssDeclarationRule FillDeclarations(CssDeclarationRule rule)
        {
            var previousRuleTarget = _commentRuleTarget;

            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            while (token.IsNot(CssTokenType.EndOfFile, CssTokenType.CurlyBracketClose))
            {
                CreateDeclarationWith(rule.Owner, rule, ref token);
                CollectTrivia(rule.Owner, ref token);
            }

            _commentRuleTarget = previousRuleTarget;

            return rule;
        }

        private CssDescriptorRule FillDescriptors(CssDescriptorRule rule)
        {
            var previousRuleTarget = _commentRuleTarget;

            var token = NextToken();
            CollectTrivia(rule.Owner, ref token);

            while (token.IsNot(CssTokenType.EndOfFile, CssTokenType.CurlyBracketClose))
            {
                CreateDeclarationWith(rule.Owner, rule, ref token);
                CollectTrivia(rule.Owner, ref token);
            }

            _commentRuleTarget = previousRuleTarget;

            return rule;
        }

        private CssUnknownRule CreateUnknownAtRule(ICssStyleSheet sheet, CssToken current)
        {
            var token = NextToken();
            var pairs = new Stack<CssTokenType>();

            // Lite patch 001: the prelude observes the matching pairs () and [] (CSS 2.1 4.2);
            // patch 017: each pair closes only with its own closer.
            while (token.Type != CssTokenType.EndOfFile &&
                   (pairs.Count > 0 || token.IsNot(CssTokenType.CurlyBracketOpen, CssTokenType.Semicolon)))
            {
                Nest(pairs, token);
                token = NextToken();
            }

            if (token.Type == CssTokenType.CurlyBracketOpen)
            {
                SkipBlock(ref token, pairs);
            }

            var range = new TextRange(current.Position, token.Position);
            return new CssUnknownRule(sheet, current.Data, new TextView(sheet.Source, range));
        }

        private Boolean FillRules(CssGroupingRule group)
        {
            var previousRuleTarget = _commentRuleTarget;
            _commentRuleTarget = group.Rules as CssRuleList;

            var token = NextToken();
            CollectTrivia(group.Owner, ref token);
            _groupDepth++;

            while (token.IsNot(CssTokenType.EndOfFile, CssTokenType.CurlyBracketClose))
            {
                var rule = CreateRule(group.Owner, token);
                if (rule != null)
                {
                    group.Add(rule);
                }

                // Lite patch 014: the statement stopped at this group's own '}'.
                if (_closedByBrace)
                {
                    _closedByBrace = false;
                    token = new CssToken(CssTokenType.CurlyBracketClose, "}");
                    break;
                }

                token = NextToken();
                CollectTrivia(group.Owner, ref token);
            }

            _groupDepth--;
            _commentRuleTarget = previousRuleTarget;

            return token.Type == CssTokenType.CurlyBracketClose;
        }

        #endregion

        #region API

        /// <summary>
        /// Creates as many rules as possible.
        /// </summary>
        /// <returns>The found rules.</returns>
        public TextPosition CreateRules(CssStyleSheet sheet)
        {
            var previousRuleTarget = _commentRuleTarget;
            _commentRuleTarget = sheet.Rules as CssRuleList;

            var token = NextToken();
            CollectTrivia(sheet, ref token);

            while (token.Type != CssTokenType.EndOfFile)
            {
                var rule = CreateRule(sheet, token);
                if (rule is not null)
                {
                    sheet.Add(rule);
                }

                token = NextToken();
                CollectTrivia(sheet, ref token);
            }

            _commentRuleTarget = previousRuleTarget;

            return token.Position;
        }

        /// <summary>
        /// Fills the given parent style with declarations given by the tokens.
        /// </summary>
        public CssStyleDeclaration FillDeclarations(ICssStyleSheet owner, CssStyleDeclaration style, CssToken token)
        {
            var previousRuleTarget = _commentRuleTarget;

            CollectTrivia(owner, ref token);
            _groupDepth++;

            while (token.IsNot(CssTokenType.EndOfFile, CssTokenType.CurlyBracketClose))
            {
                CreateDeclarationWith(owner, style, ref token);
                CollectTrivia(owner, ref token);
            }

            _groupDepth--;
            _commentRuleTarget = previousRuleTarget;
            return style;
        }

        /// <summary>
        /// Called before the property name has been detected.
        /// </summary>
        public void CreateDeclarationWith(ICssStyleSheet owner, ICssProperties properties, ref CssToken token)
        {
            CollectTrivia(owner, ref token);
            var start = token.Position;

            // Lite patch 012: CSS 2.1 §4.2 — a bare ':' inside a declaration block starts a
            // malformed declaration (':red; color:green;', malformed-decl-008), not a nested rule.
            if (!_options.IsExcludingNesting && token.Type != CssTokenType.Colon &&
                token.IsPotentiallyNested() && properties is ICssStyleDeclaration decl && decl.Parent is CssStyleRule style)
            {
                var factory = _context.GetService<DefaultAttributeSelectorFactory>();
                var rule = new CssStyleRule(style.Owner);
                var previous = factory.Unregister("&");
                factory.Register("&", (_, _, _, _) =>
                {
                    rule.IsNested = true;
                    return new ReferencedNestedSelector(style.Selector);
                });
                var result = CreateStyle(rule, token);
                factory.Unregister("&");

                if (previous is not null)
                {
                    factory.Register("&", previous);
                }

                if (result is not null)
                {
                    style.Add(result);
                    token = NextToken();
                    return;
                }

                // Lite patch 014: the failed nested rule was skipped as a whole (through its
                // block, its ';', or up to the '}' closing this declaration block, which the
                // skip has already read). Resuming from the stale start token re-skipped into
                // the following statements.
                if (_closedByBrace)
                {
                    _closedByBrace = false;
                    token = new CssToken(CssTokenType.CurlyBracketClose, "}");
                }
                else
                {
                    token = NextToken();
                }

                return;
            }

            // Lite patch 012: CSS 2.1 §4.1.1 — a declaration property name must be an IDENT token,
            // never a STRING ("'color': red;", quoted-keywords-001) or NUMBER/ATKEYWORD.
            if (token.Type == CssTokenType.Ident)
            {
                var name = token.Data;

                token = NextToken();
                CollectTrivia(owner, ref token);

                if (token.Type == CssTokenType.Colon)
                {
                    token = NextToken();
                    CollectTrivia(owner, ref token);
                    var value = CreateValue(ref token, out var important, out var bad);

                    if (bad)
                    {
                        // Lite patch 001: CSS 2.1 4.2 - a declaration holding a BAD_STRING or
                        // BAD_URI is dropped, not handed to the value converters.
                        RaiseErrorOccurred(CssParseError.InvalidToken, token.Position);
                    }
                    else if (String.IsNullOrEmpty(value))
                    {
                        RaiseErrorOccurred(CssParseError.ValueMissing, token.Position);
                    }
                    else
                    {
                        properties.SetProperty(name, value, important ? CssKeywords.Important : null);
                    }
                }
                else
                {
                    RaiseErrorOccurred(CssParseError.ColonMissing, token.Position);
                }

                JumpToDeclEnd(ref token);
            }
            else if (token.Type != CssTokenType.EndOfFile)
            {
                RaiseErrorOccurred(CssParseError.IdentExpected, start);
                JumpToBlockItemEnd(ref token);
            }

            if (token.Type == CssTokenType.Semicolon)
            {
                token = NextToken();
            }
        }

        #endregion

        #region Helpers

        // Lite patch 014: an at-rule statement (@charset, @import, @namespace) ends like every
        // other one - at a top-level ';', after its own block, or at the '}' that closes the
        // group it sits in. Running to the next ';' alone ate that '}' and the rule after it
        // (at-rule-013's `@media all { … @import "x" }` swallowed `#eob { color: green }`).
        private void JumpToEnd(ref CssToken current) => JumpToRuleEnd(ref current);

        private void JumpToRuleEnd(ref CssToken current) => JumpToRuleEnd(ref current, semicolonEnds: true);

        /// <summary>
        /// Lite patch 001: skips a malformed statement observing the matching pairs (), [] and {}
        /// (CSS 2.1 4.2). An at-rule may end at a top-level ';'; a rule set ends only with its block.
        /// </summary>
        private void JumpToRuleEnd(ref CssToken current, Boolean semicolonEnds)
        {
            var pairs = new Stack<CssTokenType>();

            while (current.Type != CssTokenType.EndOfFile)
            {
                if (pairs.Count == 0 && current.Type == CssTokenType.CurlyBracketClose)
                {
                    // Lite patch 014 (CSS 2.1 4.2, CSS Syntax 3 5.4): a '}' outside any block
                    // of this statement closes the GROUP the statement sits in - the statement
                    // ends there and the group sees its close - while at the top level it is
                    // an ordinary token of the malformed statement, which runs on to its block
                    // or ';' (matching-brackets-001's `@foo ] } ) …;` ended at the stray '}'
                    // and the rest of its prelude swallowed `#semicolon { color: green }`).
                    if (_groupDepth > 0)
                    {
                        _closedByBrace = true;
                        break;
                    }
                }
                else if (pairs.Count == 0 && semicolonEnds && current.Type == CssTokenType.Semicolon)
                {
                    break;
                }
                else if (pairs.Count == 1 && current.Type == CssTokenType.CurlyBracketClose &&
                         pairs.Peek() == CssTokenType.CurlyBracketClose)
                {
                    // The statement's own block is complete.
                    break;
                }
                else
                {
                    Nest(pairs, current);
                }

                current = NextToken();
            }
        }

        /// <summary>
        /// Lite patch 017 (CSS 2.1 4.2 "observing the rules for matching pairs of (), [], {}",
        /// CSS Syntax 3 5.4.7 "consume a simple block"): an opener pushes its own closer, and only
        /// that closer pops it - inside '(' a ']' or '}' is an ordinary token. Upstream (and patch
        /// 001's first cut) kept one counter for () and [], so `[ ( ] ) }` closed the bracket at
        /// the ']' and the '}' ended the enclosing rule early (blocks-001's #div4).
        /// </summary>
        private static void Nest(Stack<CssTokenType> pairs, CssToken token)
        {
            switch (token.Type)
            {
                case CssTokenType.RoundBracketOpen:
                case CssTokenType.Function:
                    pairs.Push(CssTokenType.RoundBracketClose);
                    break;
                case CssTokenType.SquareBracketOpen:
                    pairs.Push(CssTokenType.SquareBracketClose);
                    break;
                case CssTokenType.CurlyBracketOpen:
                    pairs.Push(CssTokenType.CurlyBracketClose);
                    break;
                case CssTokenType.RoundBracketClose:
                case CssTokenType.SquareBracketClose:
                case CssTokenType.CurlyBracketClose:
                    if (pairs.Count > 0 && pairs.Peek() == token.Type)
                    {
                        pairs.Pop();
                    }
                    break;
            }
        }

        /// <summary>
        /// Lite patch 017: with <paramref name="current"/> on a '{', reads through the matching
        /// '}' observing the nested pairs and leaves <paramref name="current"/> on that '}' (or on
        /// the end of the sheet).
        /// </summary>
        private void SkipBlock(ref CssToken current, Stack<CssTokenType> pairs)
        {
            var depth = pairs.Count;
            Nest(pairs, current);

            while (pairs.Count > depth)
            {
                current = NextToken();

                if (current.Type == CssTokenType.EndOfFile)
                {
                    pairs.Clear();
                    return;
                }

                Nest(pairs, current);
            }
        }

        private void JumpToArgEnd(ref CssToken current)
        {
            var arguments = 0;

            while (current.Type != CssTokenType.EndOfFile)
            {
                if (current.Type == CssTokenType.RoundBracketOpen)
                {
                    arguments++;
                }
                else if (arguments <= 0 && current.Type == CssTokenType.RoundBracketClose)
                {
                    break;
                }
                else if (current.Type == CssTokenType.RoundBracketClose)
                {
                    arguments--;
                }

                current = NextToken();
            }
        }

        private void JumpToDeclEnd(ref CssToken current)
        {
            var pairs = new Stack<CssTokenType>();

            // Lite patch 001: a ';' or '}' inside (), [] or {} does not end the declaration
            // (patch 017: each pair closes only with its own closer).
            while (current.Type != CssTokenType.EndOfFile)
            {
                if (pairs.Count == 0 && current.Is(CssTokenType.CurlyBracketClose, CssTokenType.Semicolon))
                {
                    break;
                }

                Nest(pairs, current);
                current = NextToken();
            }
        }

        /// <summary>
        /// Lite patch 014 (CSS 2.1 §4.2 "Malformed declarations" / "At-rules with unknown
        /// at-keywords", CSS Syntax 3 §5.4.4 "consume a block's contents"): an item of a
        /// declaration block that does not start with an identifier ends at a top-level ';' or
        /// '}' (left for the caller), observing strings and the matching pairs (), [] and {}
        /// (blocks-and-strings-001's `{{}}[]'';` is one malformed declaration), or right after
        /// its own '{}' block when the block belongs to an at-rule (`#p6 { 12 @page {…} color:
        /// green }` keeps the trailing declaration, malformed-decl-block-001).
        /// A <em>known</em> at-rule at the start of the item is a malformed declaration that runs
        /// to the end of the declaration, block included, so `#c { @media {…} color: red }` drops
        /// the trailing declaration (declarations-009); an unknown at-keyword is skipped through
        /// its block and parsing resumes (`#p3 { @foo {…} color: green }`, declarations-009 #e).
        /// </summary>
        private void JumpToBlockItemEnd(ref CssToken current)
        {
            var pairs = new Stack<CssTokenType>();
            var knownAtStart = current.Type == CssTokenType.AtKeyword && AtRuleMap.ContainsKey(current.Data);
            var sawToken = false;

            while (current.Type != CssTokenType.EndOfFile)
            {
                if (pairs.Count == 0)
                {
                    if (current.Is(CssTokenType.Semicolon, CssTokenType.CurlyBracketClose))
                    {
                        return;
                    }

                    if (current.Type == CssTokenType.CurlyBracketOpen)
                    {
                        SkipBlock(ref current, pairs);

                        if (current.Type == CssTokenType.EndOfFile)
                        {
                            return;
                        }

                        current = NextToken();

                        // A known at-rule is a malformed declaration: its block is part of the
                        // declaration, which runs on to its ';' or the block's '}'. A leading
                        // anonymous block is a nested block of the malformed declaration and is
                        // consumed likewise; any later block (an unknown at-rule, or an at-rule
                        // reached inside a malformed declaration) ends the item there.
                        if (knownAtStart || !sawToken)
                        {
                            continue;
                        }

                        return;
                    }
                }

                sawToken = true;
                Nest(pairs, current);
                current = NextToken();
            }
        }

        private CssToken NextToken() => _tokenizer.Get();

        private void CollectTrivia(ICssStyleSheet owner, ref CssToken token)
        {
            while (token.Type == CssTokenType.Whitespace || token.Type == CssTokenType.Comment || token.Type == CssTokenType.Cdc || token.Type == CssTokenType.Cdo)
            {
                if (token.Type == CssTokenType.Comment)
                {
                    _commentRuleTarget?.Add(new CssCommentRule(owner, token.Data));
                }

                token = _tokenizer.Get();
            }
        }

        private void SkipDeclarations(CssToken token)
        {
            RaiseErrorOccurred(CssParseError.InvalidToken, token.Position);
            JumpToRuleEnd(ref token);
        }

        private void RaiseErrorOccurred(CssParseError code, TextPosition position) =>
            _tokenizer.RaiseErrorOccurred(code, position);

        #endregion

        #region Fill Inner

        private String CreateValue(ref CssToken token, out Boolean important, out Boolean bad)
        {
            // CSS 2.1 §4.1.9: the priority is '<!>' followed by optional whitespace and the
            // keyword 'important'. Upstream required the exact string "!important", so the
            // official suite's equally valid '! important' (cascade-012's imported sheet) lost
            // its priority and the declaration cascaded as normal.
            var keyword = CssKeywords.Important;
            var value = _tokenizer.ContentFrom(token.Position.Position, CssContentMode.Value, out bad);
            var end = value.Length;
            while (end > 0 && value[end - 1].IsSpaceCharacter()) end--;
            var keywordStart = end - keyword.Length;
            important = keywordStart >= 0 &&
                String.Compare(value, keywordStart, keyword, 0, keyword.Length, StringComparison.OrdinalIgnoreCase) == 0;
            var bang = keywordStart;
            while (important && bang > 0 && value[bang - 1].IsSpaceCharacter()) bang--;
            important = important && bang > 0 && value[bang - 1] == Symbols.ExclamationMark;
            token = NextToken();

            if (!important)
            {
                return value;
            }

            var valueEnd = bang - 1;

            while (valueEnd > 0 && value[valueEnd - 1].IsSpaceCharacter())
            {
                valueEnd--;
            }

            return value.Substring(0, valueEnd);
        }

        private String GetArgument(ref CssToken token) => GetArgument(ref token, CssContentMode.AtRulePrelude, out _);

        private String GetArgument(ref CssToken token, CssContentMode mode, out Boolean bad)
        {
            var argument = _tokenizer.ContentFrom(token.Position.Position, mode, out bad);
            token = NextToken();
            return argument;
        }

        private String GetRuleName(ref CssToken token)
        {
            var name = String.Empty;

            if (token.Type == CssTokenType.Ident)
            {
                name = token.Data;
                token = NextToken();
            }

            return name;
        }

        #endregion
    }
}
