// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Conformance.Import;

/// <summary>How well text that was rebuilt from a page agrees with the text that the page was made of (T31.29.04, TR-IMP-008).</summary>
/// <param name="Characters">The number of characters of the truth.</param>
/// <param name="Errors">The insertions, deletions and replacements that turn the rebuilt text into the truth.</param>
/// <param name="Paragraphs">The number of paragraphs of the truth.</param>
/// <param name="FoundParagraphs">The number of rebuilt paragraphs.</param>
/// <param name="RightParagraphs">The number of rebuilt paragraphs that are a paragraph of the truth, each used once.</param>
/// <param name="IsOrderRight">Whether the paragraphs that were found again follow each other as in the truth.</param>
internal sealed record TextAccuracy(int Characters, int Errors, int Paragraphs, int FoundParagraphs, int RightParagraphs, bool IsOrderRight)
{
    /// <summary>Gets the character error rate; 0 for a page without text that stays without text.</summary>
    public double CharacterErrorRate => Characters == 0 ? Errors == 0 ? 0 : 1 : (double)Errors / Characters;

    /// <summary>Gets the harmonic mean of the precision and the recall of the paragraphs.</summary>
    public double ParagraphF1 => Paragraphs + FoundParagraphs == 0 ? 1 : 2.0 * RightParagraphs / (Paragraphs + FoundParagraphs);

    /// <summary>Adds up the counts of pages, so that the rates of many pages weigh each character and each paragraph the same.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>The sums; the order is right when it is on every page.</returns>
    public static TextAccuracy Sum(IEnumerable<TextAccuracy> pages)
    {
        return pages.Aggregate(new TextAccuracy(0, 0, 0, 0, 0, true), static (sum, page) => new TextAccuracy(
            sum.Characters + page.Characters,
            sum.Errors + page.Errors,
            sum.Paragraphs + page.Paragraphs,
            sum.FoundParagraphs + page.FoundParagraphs,
            sum.RightParagraphs + page.RightParagraphs,
            sum.IsOrderRight && page.IsOrderRight));
    }

    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"CER {CharacterErrorRate:P2} of {Characters}, paragraph F1 {ParagraphF1:F3} ({RightParagraphs} right of {FoundParagraphs} found and {Paragraphs} true), order {(IsOrderRight ? "right" : "wrong")}");
    }
}

/// <summary>
/// Scores the paragraphs of a page against the ones that it was made of, both in reading order (TR-IMP-008). The three numbers do not count a fault twice. The error rate compares the characters of the page
/// with one space for each run of white space and for each end of a paragraph, so where a paragraph ends is a matter of the F1 only, for which a paragraph is right when all of it is one paragraph. The found
/// paragraphs are put where they belong in the truth before the characters are compared, so the order of the blocks is a matter of the order only.
/// </summary>
internal static class TextAccuracyScorer
{
    // A paragraph that has more mistakes than this share of its characters has no place in the truth.
    private const double MostMistakes = 0.5;

    /// <summary>Scores a page.</summary>
    /// <param name="truth">The paragraphs of the truth.</param>
    /// <param name="actual">The rebuilt paragraphs.</param>
    /// <returns>The score.</returns>
    public static TextAccuracy Score(IEnumerable<string> truth, IEnumerable<string> actual)
    {
        string[] expected = [.. truth.Select(Normalize).Where(static text => text.Length > 0)];
        string[] found = [.. actual.Select(Normalize).Where(static text => text.Length > 0)];
        string page = string.Join(' ', expected);

        // Text without a place stays behind the paragraph before it.
        List<(int Place, string Text)> placed = [];
        bool isOrderRight = true;
        int last = 0;
        foreach (string text in found)
        {
            int? place = Place(page, text, last);
            isOrderRight &= place is null || place >= last;
            last = place ?? last;
            placed.Add((last, text));
        }

        int errors = Math.Min(
            Distance(page, string.Join(' ', found)),
            Distance(page, string.Join(' ', placed.OrderBy(static part => part.Place).Select(static part => part.Text))));
        return new TextAccuracy(page.Length, errors, expected.Length, found.Length, CountCommon(expected, found), isOrderRight);
    }

    /// <summary>Gives the text as the comparison sees it, with one space for each run of white space.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without white space at its ends.</returns>
    public static string Normalize(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Removes the label of a list item. The import makes it a property of the paragraph (FR-IMP-315), and the truth has it as a part of the text.</summary>
    /// <param name="text">The text of a paragraph.</param>
    /// <returns>The text behind the label.</returns>
    public static string WithoutLabel(string text)
    {
        int end = text.IndexOf(' ', StringComparison.Ordinal);
        bool isLabel = end is 1 ? text[0] is '\u2022' or '-' or '\u2013' : end is 2 or 3 && text[end - 1] is '.' or ')' && text.AsSpan(0, end - 1).IndexOfAnyExceptInRange('0', '9') < 0;
        return isLabel ? text[(end + 1)..] : text;
    }

    /// <summary>Counts the insertions, deletions and replacements between two texts (Levenshtein).</summary>
    /// <param name="a">A text.</param>
    /// <param name="b">The other text.</param>
    /// <returns>The distance.</returns>
    public static int Distance(string a, string b)
    {
        return Distances(b, a, isAnywhere: false)[^1];
    }

    // The distances of a text to the parts of a page that end before each of its characters: parts that start at the start of the page, or anywhere (Sellers).
    private static int[] Distances(string page, string text, bool isAnywhere)
    {
        int[] row = [.. Enumerable.Range(0, page.Length + 1).Select(index => isAnywhere ? 0 : index)];
        for (int i = 1; i <= text.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= page.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (text[i - 1] == page[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }

        return row;
    }

    // Where the part of the page ends that is most like a text. Of equal ones it is the first behind the paragraph before, so that a text that is there twice keeps its order.
    private static int? Place(string page, string text, int last)
    {
        int[] distances = Distances(page, text, isAnywhere: true);
        int least = distances.Min();
        if (least > MostMistakes * text.Length)
        {
            return null;
        }

        int next = Array.IndexOf(distances, least, Math.Min(last + 1, distances.Length - 1));
        return next >= 0 ? next : Array.IndexOf(distances, least);
    }

    private static int CountCommon(string[] expected, string[] found)
    {
        List<string> left = [.. found];
        return expected.Count(left.Remove);
    }
}
