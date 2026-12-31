// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>The combinators of the subset (spec 14 section 6.9.2): descendant and child, and the P2 sibling combinators.</summary>
internal enum CssCombinator : byte
{
    /// <summary>Whitespace: an ancestor.</summary>
    Descendant,

    /// <summary><c>&gt;</c>: the parent.</summary>
    Child,

    /// <summary><c>+</c>: the previous element sibling.</summary>
    NextSibling,

    /// <summary><c>~</c>: any previous element sibling.</summary>
    LaterSibling,
}

/// <summary>The attribute selector operators (Selectors Level 4 section 6).</summary>
internal enum CssAttributeOperator : byte
{
    /// <summary><c>[a]</c>.</summary>
    Exists,

    /// <summary><c>[a=v]</c>.</summary>
    Equals,

    /// <summary><c>[a~=v]</c>: one of the whitespace-separated words.</summary>
    Includes,

    /// <summary><c>[a|=v]</c>: <c>v</c> or <c>v-</c> followed by anything.</summary>
    DashMatch,

    /// <summary><c>[a^=v]</c>.</summary>
    Prefix,

    /// <summary><c>[a$=v]</c>.</summary>
    Suffix,

    /// <summary><c>[a*=v]</c>.</summary>
    Substring,
}

/// <summary>An attribute selector.</summary>
/// <param name="Name">The attribute name as the element tree stores it (case-sensitive, as XML names are).</param>
/// <param name="Operator">The operator.</param>
/// <param name="Value">The value to compare; empty for <see cref="CssAttributeOperator.Exists"/>.</param>
/// <param name="IgnoreCase">Whether the <c>i</c> flag asks for an ASCII case-insensitive comparison.</param>
internal sealed record CssAttributeSelector(string Name, CssAttributeOperator Operator, string Value, bool IgnoreCase);

/// <summary>The pseudo-classes that a picture can answer (Selectors Level 4 sections 6, 9 and 13).</summary>
internal enum CssPseudoClassKind : byte
{
    /// <summary><c>:first-child</c>.</summary>
    FirstChild,

    /// <summary><c>:last-child</c>.</summary>
    LastChild,

    /// <summary><c>:only-child</c>.</summary>
    OnlyChild,

    /// <summary><c>:root</c>.</summary>
    Root,

    /// <summary><c>:link</c> and <c>:any-link</c>: an <c>a</c> element with a target. Nobody has visited it.</summary>
    Link,

    /// <summary><c>:lang(…)</c>.</summary>
    Language,
}

/// <summary>A pseudo-class of a compound selector.</summary>
/// <param name="Kind">The pseudo-class.</param>
/// <param name="Languages">The language ranges of <see cref="CssPseudoClassKind.Language"/>, otherwise empty.</param>
internal readonly record struct CssPseudoClass(CssPseudoClassKind Kind, string[] Languages);

/// <summary>A compound selector: a type or universal selector and the simple selectors that follow it without a combinator.</summary>
/// <param name="Type">The element name, or <see langword="null"/> for the universal selector or none.</param>
/// <param name="Ids">The ID selectors.</param>
/// <param name="Classes">The class selectors.</param>
/// <param name="Attributes">The attribute selectors.</param>
/// <param name="PseudoClasses">The pseudo-classes.</param>
/// <param name="MatchesNothing">Whether the compound has a valid part that is outside the subset, or that no element of a picture matches.</param>
internal sealed record CssCompoundSelector(string? Type, string[] Ids, string[] Classes, CssAttributeSelector[] Attributes, CssPseudoClass[] PseudoClasses, bool MatchesNothing);

/// <summary>
/// A complex selector: compound selectors joined by combinators, read left to right, with its specificity (CSS 2.1 section 6.4.3).
/// </summary>
internal sealed class CssSelector
{
    private const int SpecificityFieldMax = 1023;

    /// <summary>Initializes a selector.</summary>
    /// <param name="compounds">The compounds from left to right; the last is the subject.</param>
    /// <param name="combinators">The combinator between compound <c>i</c> and compound <c>i + 1</c>; one fewer than the compounds.</param>
    internal CssSelector(CssCompoundSelector[] compounds, CssCombinator[] combinators)
    {
        Compounds = compounds;
        Combinators = combinators;
        int ids = 0;
        int classes = 0;
        int types = 0;
        foreach (CssCompoundSelector compound in compounds)
        {
            ids += compound.Ids.Length;
            classes += compound.Classes.Length + compound.Attributes.Length + compound.PseudoClasses.Length;
            types += compound.Type is null ? 0 : 1;
        }

        Specificity = (Math.Min(ids, SpecificityFieldMax) << 20) | (Math.Min(classes, SpecificityFieldMax) << 10) | Math.Min(types, SpecificityFieldMax);
    }

    /// <summary>Gets the compounds from left to right.</summary>
    internal CssCompoundSelector[] Compounds { get; }

    /// <summary>Gets the combinators; <c>Combinators[i]</c> joins <c>Compounds[i]</c> and <c>Compounds[i + 1]</c>.</summary>
    internal CssCombinator[] Combinators { get; }

    /// <summary>Gets the subject compound, the rightmost one.</summary>
    internal CssCompoundSelector Subject => Compounds[^1];

    /// <summary>
    /// Gets the specificity packed so that integer comparison orders it: IDs in bits 20 to 29, classes, attributes and pseudo-classes in
    /// bits 10 to 19, type selectors in bits 0 to 9 (each count saturates at 1023).
    /// </summary>
    internal int Specificity { get; }

    /// <summary>Gets the specificity as its three counts.</summary>
    internal (int Ids, int Classes, int Types) SpecificityCounts => (Specificity >> 20, (Specificity >> 10) & SpecificityFieldMax, Specificity & SpecificityFieldMax);
}

/// <summary>
/// Reads selector lists of the subset of spec 14 section 6.9.2 (Selectors Level 4 syntax): type, universal, class, ID, attribute
/// presence and <c>=</c>, <c>~=</c>, <c>|=</c>, <c>^=</c>, <c>$=</c>, <c>*=</c> (with the <c>i</c> and <c>s</c> flags), the descendant,
/// child, next-sibling and subsequent-sibling combinators, the pseudo-classes of <see cref="CssPseudoClassKind"/>, and grouping.
/// </summary>
/// <remarks>
/// A selector list with a syntax error, an unknown pseudo-class or a namespace prefix is invalid as a whole, so its rule is skipped, as CSS requires for an invalid
/// selector in a group. A selector that is valid and only outside the subset (<c>:not()</c>, <c>:nth-child()</c>), or that no element of a picture matches (<c>:hover</c>,
/// <c>:visited</c>, <c>::before</c>), is left out alone: in <c>.a, .a:hover</c> the first selector applies. A selector of more than
/// <see cref="MaxCompounds"/> compounds is invalid too; that bounds the recursion of <see cref="SelectorMatcher"/>.
/// </remarks>
internal static class CssSelectorReader
{
    /// <summary>The most compound selectors in one complex selector.</summary>
    internal const int MaxCompounds = 256;

    /// <summary>Reads a selector list from the prelude of a qualified rule.</summary>
    /// <param name="tokens">The tokens of the prelude.</param>
    /// <param name="leftOut">Whether a valid selector was left out, because it is outside the subset or matches nothing in a picture.</param>
    /// <returns>The selectors, or <see langword="null"/> when the list is invalid or no selector of it is left.</returns>
    internal static CssSelector[]? ReadSelectorList(List<CssToken> tokens, out bool leftOut)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        leftOut = false;
        List<CssSelector> selectors = [];
        int start = 0;
        int depth = 0;
        for (int i = 0; i <= tokens.Count; i++)
        {
            if (i < tokens.Count)
            {
                CssTokenType type = tokens[i].Type;
                if (type is CssTokenType.LeftBracket or CssTokenType.LeftParen or CssTokenType.Function)
                {
                    depth++;
                }
                else if (type is CssTokenType.RightBracket or CssTokenType.RightParen)
                {
                    depth = Math.Max(0, depth - 1);
                }

                if (type != CssTokenType.Comma || depth > 0)
                {
                    continue;
                }
            }

            CssSelector? selector = ReadComplex(tokens, start, i);
            if (selector is null)
            {
                return null;
            }

            if (Array.Exists(selector.Compounds, static compound => compound.MatchesNothing))
            {
                leftOut = true;
            }
            else
            {
                selectors.Add(selector);
            }

            start = i + 1;
        }

        return selectors.Count == 0 ? null : [.. selectors];
    }

    private static int SkipWhitespace(List<CssToken> tokens, int index, int end)
    {
        while (index < end && tokens[index].Type == CssTokenType.Whitespace)
        {
            index++;
        }

        return index;
    }

    private static CssSelector? ReadComplex(List<CssToken> tokens, int start, int end)
    {
        List<CssCompoundSelector> compounds = [];
        List<CssCombinator> combinators = [];
        int i = SkipWhitespace(tokens, start, end);
        while (true)
        {
            CssCompoundSelector? compound = ReadCompound(tokens, ref i, end);
            if (compound is null || compounds.Count == MaxCompounds)
            {
                return null;
            }

            compounds.Add(compound);
            int afterWhitespace = SkipWhitespace(tokens, i, end);
            if (afterWhitespace == end)
            {
                return new CssSelector([.. compounds], [.. combinators]);
            }

            CssToken token = tokens[afterWhitespace];
            CssCombinator? combinator = token.Type == CssTokenType.Delim
                ? token.Delim switch
                {
                    '>' => CssCombinator.Child,
                    '+' => CssCombinator.NextSibling,
                    '~' => CssCombinator.LaterSibling,
                    _ => null,
                }
                : null;
            if (combinator is { } explicitCombinator)
            {
                combinators.Add(explicitCombinator);
                i = SkipWhitespace(tokens, afterWhitespace + 1, end);
            }
            else if (afterWhitespace > i)
            {
                combinators.Add(CssCombinator.Descendant);
                i = afterWhitespace;
            }
            else
            {
                return null;
            }
        }
    }

    private static CssCompoundSelector? ReadCompound(List<CssToken> tokens, ref int i, int end)
    {
        string? type = null;
        bool any = false;
        if (i < end && (tokens[i].Type == CssTokenType.Ident || tokens[i].IsDelim('*')))
        {
            type = tokens[i].Type == CssTokenType.Ident ? tokens[i].Value : null;
            any = true;
            i++;
        }

        if (i < end && tokens[i].IsDelim('|'))
        {
            // A namespace prefix is outside the subset.
            return null;
        }

        List<string>? ids = null;
        List<string>? classes = null;
        List<CssAttributeSelector>? attributes = null;
        List<CssPseudoClass>? pseudoClasses = null;
        bool matchesNothing = false;
        while (i < end)
        {
            CssToken token = tokens[i];
            if (token.Type == CssTokenType.Hash)
            {
                if (!token.Flag)
                {
                    return null;
                }

                (ids ??= []).Add(token.Value);
                i++;
            }
            else if (token.IsDelim('.'))
            {
                if (i + 1 >= end || tokens[i + 1].Type != CssTokenType.Ident)
                {
                    return null;
                }

                (classes ??= []).Add(tokens[i + 1].Value);
                i += 2;
            }
            else if (token.Type == CssTokenType.LeftBracket)
            {
                CssAttributeSelector? attribute = ReadAttribute(tokens, ref i, end);
                if (attribute is null)
                {
                    return null;
                }

                (attributes ??= []).Add(attribute);
            }
            else if (token.Type == CssTokenType.Colon)
            {
                if (!ReadPseudo(tokens, ref i, end, ref pseudoClasses, ref matchesNothing))
                {
                    return null;
                }
            }
            else
            {
                break;
            }

            any = true;
        }

        return any ? new CssCompoundSelector(type, ids?.ToArray() ?? [], classes?.ToArray() ?? [], attributes?.ToArray() ?? [], pseudoClasses?.ToArray() ?? [], matchesNothing) : null;
    }

    // Reads a pseudo-class or a pseudo-element; false for one that CSS does not know, which makes the whole list invalid.
    private static bool ReadPseudo(List<CssToken> tokens, ref int i, int end, ref List<CssPseudoClass>? pseudoClasses, ref bool matchesNothing)
    {
        bool isElement = i + 1 < end && tokens[i + 1].Type == CssTokenType.Colon;
        int at = isElement ? i + 2 : i + 1;
        if (at >= end || tokens[at].Type is not (CssTokenType.Ident or CssTokenType.Function))
        {
            return false;
        }

        string name = tokens[at].Value.ToLowerInvariant();
        bool isFunction = tokens[at].Type == CssTokenType.Function;
        int next = at + 1;
        for (int depth = isFunction ? 1 : 0; depth > 0; next++)
        {
            if (next >= end)
            {
                return false;
            }

            depth += tokens[next].Type switch { CssTokenType.Function or CssTokenType.LeftParen => 1, CssTokenType.RightParen => -1, _ => 0 };
        }

        i = next;
        CssPseudoClassKind? kind = (name, isElement, isFunction) switch
        {
            ("first-child", false, false) => CssPseudoClassKind.FirstChild,
            ("last-child", false, false) => CssPseudoClassKind.LastChild,
            ("only-child", false, false) => CssPseudoClassKind.OnlyChild,
            ("root", false, false) => CssPseudoClassKind.Root,
            ("link" or "any-link", false, false) => CssPseudoClassKind.Link,
            ("lang", false, true) => CssPseudoClassKind.Language,
            _ => null,
        };
        if (kind is { } known)
        {
            string[] languages = known == CssPseudoClassKind.Language ? ReadLanguages(tokens, at + 1, next - 1) : [];
            (pseudoClasses ??= []).Add(new CssPseudoClass(known, languages));
            return known != CssPseudoClassKind.Language || languages.Length > 0;
        }

        // SVG has no generated content, a picture has no pointer, focus or form, and the structure beyond the first and the last child is outside the subset.
        matchesNothing = true;
        return (isElement, isFunction) switch
        {
            (true, false) => name is "before" or "after" or "first-line" or "first-letter" or "marker" or "placeholder" or "selection" or "backdrop" || name.StartsWith('-'),
            (true, true) => name is "part" or "slotted" or "highlight",
            (false, true) => name is "not" or "is" or "where" or "has" or "dir" or "nth-child" or "nth-last-child" or "nth-of-type" or "nth-last-of-type",
            _ => name is "hover" or "active" or "focus" or "focus-visible" or "focus-within" or "visited" or "target" or "enabled" or "disabled" or "checked"
                or "empty" or "first-of-type" or "last-of-type" or "only-of-type" or "before" or "after" or "first-line" or "first-letter",
        };
    }

    // The comma-separated language ranges of :lang(), empty when something else stands between the parentheses.
    private static string[] ReadLanguages(List<CssToken> tokens, int start, int end)
    {
        List<string> languages = [];
        for (int i = SkipWhitespace(tokens, start, end); i < end; i = SkipWhitespace(tokens, i + 1, end))
        {
            if (tokens[i].Type is not (CssTokenType.Ident or CssTokenType.String))
            {
                return [];
            }

            languages.Add(tokens[i].Value);
            i = SkipWhitespace(tokens, i + 1, end);
            if (i < end && tokens[i].Type != CssTokenType.Comma)
            {
                return [];
            }
        }

        return [.. languages];
    }

    private static CssAttributeSelector? ReadAttribute(List<CssToken> tokens, ref int i, int end)
    {
        // '[' ws* name ws* [ operator ws* value ws* [ flag ws* ] ]? ']'
        int j = SkipWhitespace(tokens, i + 1, end);
        if (j >= end || tokens[j].Type != CssTokenType.Ident)
        {
            return null;
        }

        string name = tokens[j].Value;
        j = SkipWhitespace(tokens, j + 1, end);
        if (j >= end)
        {
            return null;
        }

        if (tokens[j].Type == CssTokenType.RightBracket)
        {
            i = j + 1;
            return new CssAttributeSelector(name, CssAttributeOperator.Exists, string.Empty, false);
        }

        CssAttributeOperator op;
        if (tokens[j].IsDelim('='))
        {
            op = CssAttributeOperator.Equals;
            j++;
        }
        else if (tokens[j].Type == CssTokenType.Delim && j + 1 < end && tokens[j + 1].IsDelim('='))
        {
            CssAttributeOperator? prefixed = tokens[j].Delim switch
            {
                '~' => CssAttributeOperator.Includes,
                '|' => CssAttributeOperator.DashMatch,
                '^' => CssAttributeOperator.Prefix,
                '$' => CssAttributeOperator.Suffix,
                '*' => CssAttributeOperator.Substring,
                _ => null,
            };
            if (prefixed is not { } known)
            {
                return null;
            }

            op = known;
            j += 2;
        }
        else
        {
            return null;
        }

        j = SkipWhitespace(tokens, j, end);
        if (j >= end || tokens[j].Type is not (CssTokenType.Ident or CssTokenType.String))
        {
            return null;
        }

        string value = tokens[j].Value;
        j = SkipWhitespace(tokens, j + 1, end);
        bool ignoreCase = false;
        if (j < end && tokens[j].Type == CssTokenType.Ident)
        {
            if (tokens[j].IsIdent("i"))
            {
                ignoreCase = true;
            }
            else if (!tokens[j].IsIdent("s"))
            {
                return null;
            }

            j = SkipWhitespace(tokens, j + 1, end);
        }

        if (j >= end || tokens[j].Type != CssTokenType.RightBracket)
        {
            return null;
        }

        i = j + 1;
        return new CssAttributeSelector(name, op, value, ignoreCase);
    }
}

/// <summary>
/// Matches selectors against elements of the SVG tree (spec 14 section 6.9.2). Names, IDs, classes and attribute values compare
/// case-sensitively, as they do in XML documents, unless an attribute selector has the <c>i</c> flag.
/// </summary>
/// <remarks>
/// <para>
/// Matching runs from the subject leftwards. A failed match reports how far the search must back off, as in the matching of browser
/// engines: a compound that fails below a descendant combinator ends the search for that combinator's ancestors, so the work is linear
/// in the depth of the tree for each combinator instead of exponential in the number of combinators. The recursion is bounded by
/// <see cref="CssSelectorReader.MaxCompounds"/>.
/// </para>
/// <para>
/// The sibling lists that the sibling combinators and <c>:first-child</c> need are built once per parent and cached; an instance belongs
/// to one cascade and is not safe for concurrent use. <c>:first-child</c> matches the root element too, as in Selectors Level 4.
/// </para>
/// </remarks>
internal sealed class SelectorMatcher
{
    private readonly Dictionary<SvgElement, SvgElement[]> _children = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SvgElement, int> _siblingIndex = new(ReferenceEqualityComparer.Instance);

    private enum MatchResult
    {
        Matched,
        RestartFromClosestLaterSibling,
        RestartFromClosestDescendant,
        NotMatchedGlobally,
    }

    /// <summary>Tells whether a selector matches an element.</summary>
    /// <param name="selector">The selector.</param>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when the element is matched.</returns>
    internal bool Matches(CssSelector selector, SvgElement element)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(element);
        return Match(selector, selector.Compounds.Length - 1, element) == MatchResult.Matched;
    }

    /// <summary>Tells whether an element has a class in its <c>class</c> attribute.</summary>
    /// <param name="element">The element.</param>
    /// <param name="name">The class name.</param>
    /// <returns><see langword="true"/> when the whitespace-separated list contains the name.</returns>
    internal static bool HasClass(SvgElement element, string name)
    {
        return element.GetAttribute("class") is { } classes && ContainsWord(classes, name, ignoreCase: false);
    }

    private static bool ContainsWord(string list, string word, bool ignoreCase)
    {
        if (word.Length == 0 || word.AsSpan().IndexOfAny(" \t\n\r\f") >= 0)
        {
            return false;
        }

        StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        ReadOnlySpan<char> rest = list;
        while (true)
        {
            int start = rest.IndexOfAnyExcept(" \t\n\r\f");
            if (start < 0)
            {
                return false;
            }

            rest = rest[start..];
            int length = rest.IndexOfAny(" \t\n\r\f");
            ReadOnlySpan<char> item = length < 0 ? rest : rest[..length];
            if (item.Equals(word, comparison))
            {
                return true;
            }

            if (length < 0)
            {
                return false;
            }

            rest = rest[length..];
        }
    }

    private static bool MatchesAttribute(SvgElement element, CssAttributeSelector selector)
    {
        if (!element.TryGetAttribute(selector.Name, out string? actual))
        {
            return false;
        }

        StringComparison comparison = selector.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string expected = selector.Value;
        return selector.Operator switch
        {
            CssAttributeOperator.Exists => true,
            CssAttributeOperator.Equals => string.Equals(actual, expected, comparison),
            CssAttributeOperator.Includes => ContainsWord(actual, expected, selector.IgnoreCase),
            CssAttributeOperator.DashMatch => string.Equals(actual, expected, comparison)
                || (actual.Length > expected.Length && actual.StartsWith(expected, comparison) && actual[expected.Length] == '-'),
            CssAttributeOperator.Prefix => expected.Length > 0 && actual.StartsWith(expected, comparison),
            CssAttributeOperator.Suffix => expected.Length > 0 && actual.EndsWith(expected, comparison),
            _ => expected.Length > 0 && actual.Contains(expected, comparison),
        };
    }

    private MatchResult Match(CssSelector selector, int index, SvgElement element)
    {
        if (!MatchesCompound(selector.Compounds[index], element))
        {
            return MatchResult.RestartFromClosestLaterSibling;
        }

        if (index == 0)
        {
            return MatchResult.Matched;
        }

        CssCombinator combinator = selector.Combinators[index - 1];
        bool siblings = combinator is CssCombinator.NextSibling or CssCombinator.LaterSibling;
        MatchResult candidateNotFound = siblings ? MatchResult.RestartFromClosestDescendant : MatchResult.NotMatchedGlobally;
        SvgElement? candidate = element;
        while (true)
        {
            candidate = siblings ? PreviousSibling(candidate) : candidate.Parent;
            if (candidate is null)
            {
                return candidateNotFound;
            }

            MatchResult result = Match(selector, index - 1, candidate);
            switch (result, combinator)
            {
                case (MatchResult.Matched, _):
                case (MatchResult.NotMatchedGlobally, _):
                case (_, CssCombinator.NextSibling):
                    return result;
                case (_, CssCombinator.Child):
                    return MatchResult.RestartFromClosestDescendant;
                case (MatchResult.RestartFromClosestDescendant, CssCombinator.LaterSibling):
                    return result;
                default:
                    // A descendant combinator tries the next ancestor; a subsequent-sibling combinator tries the next earlier sibling.
                    continue;
            }
        }
    }

    private bool MatchesCompound(CssCompoundSelector compound, SvgElement element)
    {
        if (compound.Type is { } type && !string.Equals(type, element.Name, StringComparison.Ordinal))
        {
            return false;
        }

        foreach (string id in compound.Ids)
        {
            if (!string.Equals(element.Id, id, StringComparison.Ordinal))
            {
                return false;
            }
        }

        foreach (string name in compound.Classes)
        {
            if (!HasClass(element, name))
            {
                return false;
            }
        }

        foreach (CssAttributeSelector attribute in compound.Attributes)
        {
            if (!MatchesAttribute(element, attribute))
            {
                return false;
            }
        }

        foreach (CssPseudoClass pseudoClass in compound.PseudoClasses)
        {
            if (!MatchesPseudoClass(element, pseudoClass))
            {
                return false;
            }
        }

        return true;
    }

    private bool MatchesPseudoClass(SvgElement element, CssPseudoClass pseudoClass)
    {
        return pseudoClass.Kind switch
        {
            CssPseudoClassKind.FirstChild => element.Parent is null || ReferenceEquals(Siblings(element.Parent)[0], element),
            CssPseudoClassKind.LastChild => element.Parent is null || ReferenceEquals(Siblings(element.Parent)[^1], element),
            CssPseudoClassKind.OnlyChild => element.Parent is null || Siblings(element.Parent).Length == 1,
            CssPseudoClassKind.Root => element.Parent is null,
            CssPseudoClassKind.Link => element.Name == "a" && element.GetAttribute(SvgNames.Href) is not null,
            _ => MatchesLanguage(element, pseudoClass.Languages),
        };
    }

    // The language of an element is that of the nearest attribute; a range matches it and everything below it (RFC 4647 section 3.3.1).
    private static bool MatchesLanguage(SvgElement element, string[] ranges)
    {
        for (SvgElement? current = element; current is not null; current = current.Parent)
        {
            if ((current.GetAttribute(SvgNames.XmlLang) ?? current.GetAttribute("lang")) is { } language)
            {
                return Array.Exists(ranges, range => range.Length > 0
                    && language.StartsWith(range, StringComparison.OrdinalIgnoreCase)
                    && (language.Length == range.Length || language[range.Length] == '-'));
            }
        }

        return false;
    }

    private SvgElement? PreviousSibling(SvgElement element)
    {
        if (element.Parent is not { } parent)
        {
            return null;
        }

        SvgElement[] siblings = Siblings(parent);
        int index = _siblingIndex[element];
        return index > 0 ? siblings[index - 1] : null;
    }

    private SvgElement[] Siblings(SvgElement parent)
    {
        if (!_children.TryGetValue(parent, out SvgElement[]? children))
        {
            children = [.. parent.ChildElements];
            for (int i = 0; i < children.Length; i++)
            {
                _siblingIndex[children[i]] = i;
            }

            _children.Add(parent, children);
        }

        return children;
    }
}
