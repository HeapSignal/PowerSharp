// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Text.Layout;

/// <summary>
/// How wide East Asian punctuation is and how much space stands between East Asian and Western characters (chapter 12, FR-LYT-213).
/// </summary>
/// <remarks>
/// The three modes of the W3C group notes do the same things, each for its own language: full-width punctuation gives its blank half away beside other
/// punctuation, at the start of a line and, when the line is full, at its end; and a quarter of an em stands between East Asian letters and Western letters
/// or digits that touch each other. Some hyphens, dots and slashes that PowerPoint lets start a line do not start one behind an East Asian character. Characters whose glyph is not one em wide keep their width. Text then breaks and stands at other places than in
/// PowerPoint: use a mode for output that is not opened there again, such as PDF. Right-to-left paragraphs and stacked text stay as they are.
/// </remarks>
[Experimental("PSEXP004")]
public enum CjkTypography
{
    /// <summary>Every character has the advance of its glyph, as in PowerPoint.</summary>
    PowerPointCompatible = 0,

    /// <summary>The spacing of "Requirements for Japanese Text Layout" (JLREQ).</summary>
    Jlreq = 1,

    /// <summary>
    /// The spacing of "Requirements for Chinese Text Layout" (CLREQ). Commas, full stops, colons, semicolons, question and exclamation marks have their blank behind them
    /// in Simplified Chinese; in text whose language is Traditional Chinese they stand in the middle of their em and have a blank on both sides.
    /// Question and exclamation marks of Traditional Chinese, and in vertical text these, colons and semicolons, keep their em.
    /// </summary>
    Clreq = 2,

    /// <summary>
    /// The spacing of "Requirements for Hangul Text Layout and Typography" (KLREQ): Hangul counts as an East Asian letter too, but Hangul that follows a Western letter or digit
    /// directly, such as a particle or a counter, stays beside it. Korean text mostly has narrow Western
    /// punctuation, which keeps its width.
    /// </summary>
    Klreq = 3,
}
