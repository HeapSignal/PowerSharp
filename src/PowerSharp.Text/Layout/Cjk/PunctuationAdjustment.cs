// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).
#pragma warning disable PSEXP004 // The library reads its own experimental option.

/// <summary>
/// The spacing of the W3C requirements for Japanese, Chinese and Korean text (FR-LYT-213): what is added to or taken from the space between two
/// clusters, and the blank halves of punctuation at the ends of a line. The glyphs and the advances of the clusters stay as they are.
/// </summary>
/// <remarks>
/// A full-width bracket, comma or full stop is a mark of half an em with a blank of half an em on one side; a middle dot has a quarter on both sides. Between two marks
/// only the wider blank stays, and none between two brackets of one direction or after a mark before a closing one. A line starts with the mark itself, and at
/// its end the blank stays only when it fits.
/// </remarks>
internal sealed class PunctuationAdjustment
{
    /// <summary>The space between an East Asian letter and a Western letter or digit, in em of the East Asian letter.</summary>
    internal const float InterScriptEm = 0.25f;

    private const float HalfEm = 0.5f;
    private const float QuarterEm = 0.25f;

    // Glyphs that differ more from an em are proportional, and what is blank in them is not known. Synthetic bold widens a glyph by 1/24 em.
    private const float FullWidthTolerance = 0.05f;

    private readonly ItemizedParagraph _paragraph;
    private readonly CjkTypography _mode;
    private readonly float _fontScale;
    private readonly CharacterClass[] _classes;

    private PunctuationAdjustment(ItemizedParagraph paragraph, CjkTypography mode, float fontScale, CharacterClass[] classes)
    {
        _paragraph = paragraph;
        _mode = mode;
        _fontScale = fontScale;
        _classes = classes;
    }

    /// <summary>What a character is for the spacing. The classes of the W3C notes with the same spacing are one here.</summary>
    private enum CharacterClass : byte
    {
        /// <summary>No rule: spaces, symbols, Western punctuation, ideographs of a mode that does not name them.</summary>
        Other = 0,

        /// <summary>A bracket or quotation mark that opens; its blank is before it.</summary>
        Opening = 1,

        /// <summary>A bracket or quotation mark that closes; its blank is behind it.</summary>
        Closing = 2,

        /// <summary>A comma or full stop, and in Simplified Chinese the other marks at the end of a clause; the blank is behind it.</summary>
        Stop = 3,

        /// <summary>A mark in the middle of its em, with a blank on both sides.</summary>
        Middle = 4,

        /// <summary>An ideograph, kana, Bopomofo or, for Korean, Hangul.</summary>
        EastAsian = 5,

        /// <summary>A letter of Latin, Greek or Cyrillic, or a digit.</summary>
        Western = 6,

        /// <summary>A mark in the middle or at the side of its em that CLREQ does not let narrow: it stands beside marks like one in the middle.</summary>
        Fixed = 7,
    }

    /// <summary>Creates the spacing of a paragraph.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="fontScale">The font scale of the autofit.</param>
    /// <returns>The spacing, or <see langword="null"/> when nothing in the paragraph changes.</returns>
    internal static PunctuationAdjustment? Create(ItemizedParagraph paragraph, CjkTypography mode, float fontScale)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (mode == CjkTypography.PowerPointCompatible || paragraph.Source.Style.RightToLeft)
        {
            return null;
        }

        CharacterClass[]? classes = null;
        foreach (LayoutItem item in paragraph.Items)
        {
            if (item.Kind != LayoutItemKind.Text || item.IsRightToLeft || item.Orientation is LayoutItemOrientation.Stacked or LayoutItemOrientation.HorizontalInVertical)
            {
                continue;
            }

            bool isCentered = mode == CjkTypography.Clreq && ThemeScriptMap.CodeOfEastAsianLanguage(item.Style.Language) == "Hant";
            bool isVertical = item.Orientation != LayoutItemOrientation.Horizontal;
            for (int i = item.Start; i < item.End;)
            {
                int codePoint = GraphemeEnumerator.Decode(paragraph.Text, i, out int length);
                CharacterClass value = mode == CjkTypography.Clreq && IsFixedInChinese(codePoint, isVertical, isCentered) ? CharacterClass.Fixed : Classify(codePoint, mode, isCentered);
                if (value != CharacterClass.Other)
                {
                    classes ??= new CharacterClass[paragraph.Text.Length];
                    classes[i] = value;
                }

                i += length;
            }
        }

        return classes is null || !HasEastAsian(classes) ? null : new PunctuationAdjustment(paragraph, mode, fontScale, classes);
    }

    /// <summary>
    /// Whether a mode keeps a character off the start of a line although PowerPoint breaks before it: the hyphens of JLREQ and KLREQ, the middle dot of KLREQ,
    /// and the connector marks, interpuncts and solidi of the basic level of CLREQ.
    /// </summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="mode">The mode.</param>
    internal static bool IsNotAtLineStart(int codePoint, CjkTypography mode)
    {
        return mode switch
        {
            CjkTypography.Jlreq => codePoint is 0x2010 or 0x2013 or 0x301C or 0x30A0,
            CjkTypography.Klreq => codePoint is 0x2010 or 0x2013 or 0x301C or 0x30A0 or 0x00B7,
            CjkTypography.Clreq => codePoint is 0x002F or 0x00B7 or 0x2013 or 0x2027 or 0x301C or 0xFF0F or 0xFF5E,
            _ => false,
        };
    }

    /// <summary>Gets what changes in the space between two clusters that stand beside each other on a line, in points; negative when they move together.</summary>
    /// <param name="before">The first cluster.</param>
    /// <param name="after">The one after it.</param>
    internal float GetSpace(in LayoutCluster before, in LayoutCluster after)
    {
        CharacterClass first = GetClass(before);
        CharacterClass second = GetClass(after);

        // A Latin word or a number and the Korean particle or counter behind it have no space between them (KLREQ 5.2).
        if (first == CharacterClass.Western && second == CharacterClass.EastAsian && _mode == CjkTypography.Klreq && IsHangul(after))
        {
            return 0;
        }

        if (first == CharacterClass.EastAsian && second == CharacterClass.Western)
        {
            return InterScriptEm * GetEmSize(before);
        }

        if (first == CharacterClass.Western && second == CharacterClass.EastAsian)
        {
            return InterScriptEm * GetEmSize(after);
        }

        float removed = GetRemoved(first, second);
        if (removed == 0)
        {
            return 0;
        }

        // Of marks of two sizes, the blank that goes is that of the smaller one.
        return -removed * Math.Min(GetEmSize(before), GetEmSize(after));
    }

    /// <summary>Gets the blank before the mark in a cluster, which a line does not start with, in points.</summary>
    internal float GetBlankBefore(in LayoutCluster cluster)
    {
        return GetClass(cluster) == CharacterClass.Opening ? HalfEm * GetEmSize(cluster) : 0;
    }

    /// <summary>Gets the blank behind the mark in a cluster, which a full line does without at its end, in points.</summary>
    internal float GetBlankAfter(in LayoutCluster cluster)
    {
        return GetClass(cluster) switch
        {
            CharacterClass.Closing or CharacterClass.Stop => HalfEm * GetEmSize(cluster),
            CharacterClass.Middle => QuarterEm * GetEmSize(cluster),
            _ => 0,
        };
    }

    /// <summary>
    /// Whether CLREQ gives a mark its whole em: question and exclamation marks of Traditional Chinese, and in vertical text these, colons and semicolons.
    /// </summary>
    private static bool IsFixedInChinese(int codePoint, bool isVertical, bool isCentered)
    {
        return codePoint switch
        {
            0xFF01 or 0xFF1F => isVertical || isCentered,
            0xFF1A or 0xFF1B => isVertical,
            _ => false,
        };
    }

    private bool IsHangul(in LayoutCluster cluster)
    {
        return CoreUnicode.GetScript(GraphemeEnumerator.Decode(_paragraph.Text, cluster.Start, out _)) == UnicodeScript.Hangul;
    }

    /// <summary>Gets the part of the blanks between two marks that goes, in em.</summary>
    private static float GetRemoved(CharacterClass first, CharacterClass second)
    {
        first = first == CharacterClass.Fixed ? CharacterClass.Middle : first;
        second = second == CharacterClass.Fixed ? CharacterClass.Middle : second;
        return (first, second) switch
        {
            // Solid: the marks of a group follow each other without a blank.
            (CharacterClass.Opening, CharacterClass.Opening) => HalfEm,
            (CharacterClass.Closing or CharacterClass.Stop, CharacterClass.Closing or CharacterClass.Stop) => HalfEm,

            // One blank of half an em is between what ends and what begins.
            (CharacterClass.Closing or CharacterClass.Stop, CharacterClass.Opening) => HalfEm,

            // A middle dot keeps its own quarter beside a bracket.
            (CharacterClass.Closing, CharacterClass.Middle) => HalfEm,
            (CharacterClass.Middle, CharacterClass.Opening) => HalfEm,
            _ => 0,
        };
    }

    private static CharacterClass Classify(int codePoint, CjkTypography mode, bool isCentered)
    {
        switch (codePoint)
        {
            case 0x2018 or 0x201C or 0x3008 or 0x300A or 0x300C or 0x300E or 0x3010 or 0x3014 or 0x3016 or 0x3018 or 0x301A or 0x301D or 0xFF08 or 0xFF3B or 0xFF5B or 0xFF5F:
                return CharacterClass.Opening;
            case 0x2019 or 0x201D or 0x3009 or 0x300B or 0x300D or 0x300F or 0x3011 or 0x3015 or 0x3017 or 0x3019 or 0x301B or 0x301E or 0x301F or 0xFF09 or 0xFF3D or 0xFF5D or 0xFF60:
                return CharacterClass.Closing;
            case 0x3001 or 0x3002 or 0xFF0C or 0xFF0E:
                return isCentered ? CharacterClass.Middle : CharacterClass.Stop;
            case 0x30FB or 0x00B7:
                return CharacterClass.Middle;
            case 0xFF1A or 0xFF1B:
                return mode == CjkTypography.Clreq && !isCentered ? CharacterClass.Stop : CharacterClass.Middle;
            case 0xFF01 or 0xFF1F:
                // Japanese marks fill their em; there is nothing to take.
                return mode != CjkTypography.Clreq ? CharacterClass.Other : isCentered ? CharacterClass.Middle : CharacterClass.Stop;
            case >= '0' and <= '9':
                return CharacterClass.Western;
            case < 'A' or (>= 0xFF00 and <= 0xFFEF):
                // Full-width letters are as wide as ideographs and stand beside them without a space.
                return CharacterClass.Other;
            default:
                break;
        }

        return CoreUnicode.GetScript(codePoint) switch
        {
            UnicodeScript.Han or UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Bopomofo => CharacterClass.EastAsian,
            UnicodeScript.Hangul when mode == CjkTypography.Klreq => CharacterClass.EastAsian,
            UnicodeScript.Latin or UnicodeScript.Greek or UnicodeScript.Cyrillic => CharacterClass.Western,

            // The prolonged sound mark belongs to both kana.
            _ => codePoint == 0x30FC ? CharacterClass.EastAsian : CharacterClass.Other,
        };
    }

    private static bool HasEastAsian(CharacterClass[] classes)
    {
        foreach (CharacterClass value in classes)
        {
            if (value is not (CharacterClass.Other or CharacterClass.Western))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the class of a cluster. A mark whose glyph is not one em wide has none, because its blank is not known.</summary>
    private CharacterClass GetClass(in LayoutCluster cluster)
    {
        CharacterClass value = cluster.Kind == LayoutClusterKind.Text ? _classes[cluster.Start] : CharacterClass.Other;
        if (value is CharacterClass.Other or CharacterClass.EastAsian or CharacterClass.Western)
        {
            return value;
        }

        float em = GetEmSize(cluster);
        return Math.Abs(cluster.AdvancePt - cluster.SpacingPt - em) <= em * FullWidthTolerance ? value : CharacterClass.Other;
    }

    private float GetEmSize(in LayoutCluster cluster)
    {
        return ParagraphShaper.GetEmSize(_paragraph.Items[cluster.ItemIndex], _fontScale);
    }
}

#pragma warning restore PSEXP004
#pragma warning restore PSR003
