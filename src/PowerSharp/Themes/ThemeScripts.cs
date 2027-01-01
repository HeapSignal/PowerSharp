// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;

namespace PowerSharp.Themes;

/// <summary>
/// The codes under which text looks for its font in the <c>a:font@script</c> entries of a theme (spec 12 section 6.4.3, FR-LYT-061, FR-LYT-062). Layout has the same rules in
/// <c>PowerSharp.Text.Fonts.ThemeScriptMap</c>, which the document core does not reference.
/// </summary>
internal static class ThemeScripts
{
    /// <summary>Gets the typeface that a theme has for text of a script, or <see langword="null"/> when it has none.</summary>
    /// <param name="theme">The theme of the page.</param>
    /// <param name="reference">The theme font that the text refers to.</param>
    /// <param name="slot">The font slot of the text.</param>
    /// <param name="script">The script of the text.</param>
    /// <param name="language">The language of the run.</param>
    /// <param name="alternateLanguage">The alternative language of the run, or <see langword="null"/>.</param>
    public static string? Resolve(EffectiveTheme theme, ThemeFontRef reference, FontSlot slot, UnicodeScript script, string? language, string? alternateLanguage)
    {
        string? code = CodeOf(slot, script, language, alternateLanguage);
        if (slot == FontSlot.Latin && code is not null)
        {
            // An entry for the script comes before the Latin typeface; the other slots have entries only for a typeface that is empty.
            ThemeFonts fonts = theme.FontsForReading;
            ThemeFontList collection = reference is ThemeFontRef.MajorLatin or ThemeFontRef.MajorEastAsian or ThemeFontRef.MajorComplexScript ? fonts.Major : fonts.Minor;
            if (collection.GetScriptFont(code) is { Length: > 0 } own)
            {
                return own;
            }
        }

        return theme.ResolveTypeface(reference, code);
    }

    /// <summary>Gets the code of the entry for text, or <see langword="null"/> when no entry is for it.</summary>
    public static string? CodeOf(FontSlot slot, UnicodeScript script, string? language, string? alternateLanguage)
    {
        return slot switch
        {
            FontSlot.EastAsian => EastAsianLanguage(language) ?? EastAsianLanguage(alternateLanguage) ?? script switch
            {
                UnicodeScript.Hiragana or UnicodeScript.Katakana => "Jpan",
                UnicodeScript.Hangul => "Hang",
                UnicodeScript.Bopomofo => "Hant",
                UnicodeScript.Yi => "Yiii",
                _ => FontOptions.Default.DefaultHanScript,
            },
            FontSlot.ComplexScript => IsLanguage(language, "ug") ? "Uigh" : ScriptCode(script),
            FontSlot.Latin => IsLanguage(language, "vi") ? "Viet" : ScriptCode(script),
            _ => null,
        };
    }

    private static bool IsLanguage(string? tag, string language)
    {
        return tag is not null
            && tag.StartsWith(language, StringComparison.OrdinalIgnoreCase)
            && (tag.Length == language.Length || tag[language.Length] is '-' or '_');
    }

    private static string? EastAsianLanguage(string? tag)
    {
        if (IsLanguage(tag, "ja"))
        {
            return "Jpan";
        }

        if (IsLanguage(tag, "ko"))
        {
            return "Hang";
        }

        if (!IsLanguage(tag, "zh"))
        {
            return null;
        }

        // The script subtag decides, else the region. What follows a singleton is an extension.
        string code = "Hans";
        foreach (string subtag in tag!.Split('-', '_')[1..])
        {
            if (subtag.Length == 1)
            {
                break;
            }

            if (subtag.Equals("Hant", StringComparison.OrdinalIgnoreCase) || subtag.Equals("Hans", StringComparison.OrdinalIgnoreCase))
            {
                return subtag.Equals("Hant", StringComparison.OrdinalIgnoreCase) ? "Hant" : "Hans";
            }

            if (subtag.Equals("TW", StringComparison.OrdinalIgnoreCase) || subtag.Equals("HK", StringComparison.OrdinalIgnoreCase) || subtag.Equals("MO", StringComparison.OrdinalIgnoreCase))
            {
                code = "Hant";
            }
        }

        return code;
    }

    // The ISO 15924 codes of the scripts of section 6.4.2 and of the entries that the themes of Office have.
    private static string? ScriptCode(UnicodeScript script)
    {
        return script switch
        {
            UnicodeScript.Arabic => "Arab",
            UnicodeScript.Hebrew => "Hebr",
            UnicodeScript.Syriac => "Syrc",
            UnicodeScript.Thaana => "Thaa",
            UnicodeScript.Nko => "Nkoo",
            UnicodeScript.Samaritan => "Samr",
            UnicodeScript.Mandaic => "Mand",
            UnicodeScript.Devanagari => "Deva",
            UnicodeScript.Bengali => "Beng",
            UnicodeScript.Gurmukhi => "Guru",
            UnicodeScript.Gujarati => "Gujr",
            UnicodeScript.Oriya => "Orya",
            UnicodeScript.Tamil => "Taml",
            UnicodeScript.Telugu => "Telu",
            UnicodeScript.Kannada => "Knda",
            UnicodeScript.Malayalam => "Mlym",
            UnicodeScript.Sinhala => "Sinh",
            UnicodeScript.Thai => "Thai",
            UnicodeScript.Lao => "Laoo",
            UnicodeScript.Tibetan => "Tibt",
            UnicodeScript.Myanmar => "Mymr",
            UnicodeScript.Khmer => "Khmr",
            UnicodeScript.Latin => "Latn",
            UnicodeScript.Greek => "Grek",
            UnicodeScript.Cyrillic => "Cyrl",
            UnicodeScript.Armenian => "Armn",
            UnicodeScript.Georgian => "Geor",
            UnicodeScript.Ethiopic => "Ethi",
            UnicodeScript.Cherokee => "Cher",
            UnicodeScript.CanadianAboriginal => "Cans",
            UnicodeScript.Mongolian => "Mong",
            UnicodeScript.Buginese => "Bugi",
            UnicodeScript.Javanese => "Java",
            UnicodeScript.Lisu => "Lisu",
            UnicodeScript.OlChiki => "Olck",
            UnicodeScript.Osmanya => "Osma",
            UnicodeScript.PhagsPa => "Phag",
            UnicodeScript.SoraSompeng => "Sora",
            UnicodeScript.TaiLe => "Tale",
            UnicodeScript.NewTaiLue => "Talu",
            UnicodeScript.Tifinagh => "Tfng",
            _ => null,
        };
    }
}
