// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class NamedColorTests
{
    private readonly record struct TableRow(string Token, string Rgb, bool FirstEdition, string Canonical);

    // Aliases written out here independently of the table under test: (alias, full-name member).
    private static readonly (NamedColor Alias, NamedColor Full)[] s_aliases =
    [
        (NamedColor.DkBlue, NamedColor.DarkBlue),
        (NamedColor.DkCyan, NamedColor.DarkCyan),
        (NamedColor.DkGoldenrod, NamedColor.DarkGoldenrod),
        (NamedColor.DkGray, NamedColor.DarkGray),
        (NamedColor.DkGreen, NamedColor.DarkGreen),
        (NamedColor.DkKhaki, NamedColor.DarkKhaki),
        (NamedColor.DkMagenta, NamedColor.DarkMagenta),
        (NamedColor.DkOliveGreen, NamedColor.DarkOliveGreen),
        (NamedColor.DkOrange, NamedColor.DarkOrange),
        (NamedColor.DkOrchid, NamedColor.DarkOrchid),
        (NamedColor.DkRed, NamedColor.DarkRed),
        (NamedColor.DkSalmon, NamedColor.DarkSalmon),
        (NamedColor.DkSeaGreen, NamedColor.DarkSeaGreen),
        (NamedColor.DkSlateBlue, NamedColor.DarkSlateBlue),
        (NamedColor.DkSlateGray, NamedColor.DarkSlateGray),
        (NamedColor.DkTurquoise, NamedColor.DarkTurquoise),
        (NamedColor.DkViolet, NamedColor.DarkViolet),
        (NamedColor.LtBlue, NamedColor.LightBlue),
        (NamedColor.LtCoral, NamedColor.LightCoral),
        (NamedColor.LtCyan, NamedColor.LightCyan),
        (NamedColor.LtGoldenrodYellow, NamedColor.LightGoldenrodYellow),
        (NamedColor.LtGray, NamedColor.LightGray),
        (NamedColor.LtGreen, NamedColor.LightGreen),
        (NamedColor.LtPink, NamedColor.LightPink),
        (NamedColor.LtSalmon, NamedColor.LightSalmon),
        (NamedColor.LtSeaGreen, NamedColor.LightSeaGreen),
        (NamedColor.LtSkyBlue, NamedColor.LightSkyBlue),
        (NamedColor.LtSlateGray, NamedColor.LightSlateGray),
        (NamedColor.LtSteelBlue, NamedColor.LightSteelBlue),
        (NamedColor.LtYellow, NamedColor.LightYellow),
        (NamedColor.MedAquamarine, NamedColor.MediumAquamarine),
        (NamedColor.MedBlue, NamedColor.MediumBlue),
        (NamedColor.MedOrchid, NamedColor.MediumOrchid),
        (NamedColor.MedPurple, NamedColor.MediumPurple),
        (NamedColor.MedSeaGreen, NamedColor.MediumSeaGreen),
        (NamedColor.MedSlateBlue, NamedColor.MediumSlateBlue),
        (NamedColor.MedSpringGreen, NamedColor.MediumSpringGreen),
        (NamedColor.MedTurquoise, NamedColor.MediumTurquoise),
        (NamedColor.MedVioletRed, NamedColor.MediumVioletRed),
        (NamedColor.Grey, NamedColor.Gray),
        (NamedColor.DarkGrey, NamedColor.DarkGray),
        (NamedColor.DkGrey, NamedColor.DarkGray),
        (NamedColor.DimGrey, NamedColor.DimGray),
        (NamedColor.LightGrey, NamedColor.LightGray),
        (NamedColor.LtGrey, NamedColor.LightGray),
        (NamedColor.SlateGrey, NamedColor.SlateGray),
        (NamedColor.DarkSlateGrey, NamedColor.DarkSlateGray),
        (NamedColor.DkSlateGrey, NamedColor.DarkSlateGray),
        (NamedColor.LightSlateGrey, NamedColor.LightSlateGray),
        (NamedColor.LtSlateGrey, NamedColor.LightSlateGray),
    ];

    // Values as ECMA-376-1:2016 and CSS Color 4 list them, written out here independently of the table under test.
    private static readonly (NamedColor Color, string Token, string Hex)[] s_selectedValues =
    [
        (NamedColor.AliceBlue, "aliceBlue", "F0F8FF"),
        (NamedColor.AntiqueWhite, "antiqueWhite", "FAEBD7"),
        (NamedColor.Aqua, "aqua", "00FFFF"),
        (NamedColor.Black, "black", "000000"),
        (NamedColor.Blue, "blue", "0000FF"),
        (NamedColor.Cyan, "cyan", "00FFFF"),
        (NamedColor.DarkBlue, "darkBlue", "00008B"),
        (NamedColor.DkBlue, "dkBlue", "00008B"),
        (NamedColor.DarkSlateGray, "darkSlateGray", "2F4F4F"),
        (NamedColor.Fuchsia, "fuchsia", "FF00FF"),
        (NamedColor.Gray, "gray", "808080"),
        (NamedColor.Grey, "grey", "808080"),
        (NamedColor.Green, "green", "008000"),
        (NamedColor.Lime, "lime", "00FF00"),
        (NamedColor.LightGoldenrodYellow, "lightGoldenrodYellow", "FAFAD2"),
        (NamedColor.LtGray, "ltGray", "D3D3D3"),
        (NamedColor.Magenta, "magenta", "FF00FF"),
        (NamedColor.Maroon, "maroon", "800000"),
        (NamedColor.MedPurple, "medPurple", "9370DB"),
        (NamedColor.MediumVioletRed, "mediumVioletRed", "C71585"),
        (NamedColor.Navy, "navy", "000080"),
        (NamedColor.Olive, "olive", "808000"),
        (NamedColor.Orange, "orange", "FFA500"),
        (NamedColor.Purple, "purple", "800080"),
        (NamedColor.Red, "red", "FF0000"),
        (NamedColor.Silver, "silver", "C0C0C0"),
        (NamedColor.Teal, "teal", "008080"),
        (NamedColor.White, "white", "FFFFFF"),
        (NamedColor.Yellow, "yellow", "FFFF00"),
        (NamedColor.YellowGreen, "yellowGreen", "9ACD32"),
    ];

    private static readonly string[] s_notTokens =
    [
        string.Empty,
        " ",
        "AliceBlue",
        "ALICEBLUE",
        "aliceblue",
        "aliceBlu",
        "aliceBluee",
        "aliceBlue ",
        " aliceBlue",
        "aliceBlue\0",
        "dkblue",
        "DkBlue",
        "darkblue",
        "Grey",
        "gr",
        "rebeccaPurple",
        "transparent",
        "lightGoldenrodYellowX",
        "ａliceBlue",
        "aliceBlué",
        "0",
    ];

    private static List<TableRow> ReadTable()
    {
        List<TableRow> rows = [];
        foreach (string line in RegistryFiles.ReadText("eng/data/st-presetcolorval.tsv").ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            rows.Add(new TableRow(fields[0], fields[1], fields[2] == "1", fields[3]));
        }

        return rows;
    }

    [TestMethod]
    [Requirement("FR-CORE-139")]
    public void PresetColor_Members_AreTheTokensOfTheTableInOrderPlusUnknown()
    {
        List<TableRow> table = ReadTable();
        NamedColor[] members = Enum.GetValues<NamedColor>();

        Assert.AreEqual(190, table.Count);
        Assert.AreEqual(PresetColors.Count, table.Count);
        Assert.HasCount(table.Count + 1, members);
        Assert.AreEqual((int)NamedColor.Unknown, table.Count);
        for (int i = 0; i < table.Count; i++)
        {
            Assert.AreEqual(i, (int)members[i], table[i].Token);
            Assert.AreEqual(table[i].Token, PresetColors.GetToken((NamedColor)i));
            string expectedName = char.ToUpperInvariant(table[i].Token[0]) + table[i].Token[1..];
            Assert.AreEqual(expectedName, members[i].ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-139")]
    public void Table_Tokens_AreDistinctSortedAndOneHundredNinetyInTotal()
    {
        List<TableRow> table = ReadTable();
        string[] tokens = [.. table.Select(row => row.Token)];

        // 140 tokens of the 1st edition plus 50 later spellings: 43 that start with dark, light or medium (39 names and 4 of the
        // 11 grey spellings) and 7 grey spellings of the 1st-edition names.
        Assert.HasCount(190, tokens.Distinct(StringComparer.Ordinal).ToArray());
        Assert.AreEqual(43, tokens.Count(t => t.StartsWith("dark", StringComparison.Ordinal) || t.StartsWith("light", StringComparison.Ordinal) || t.StartsWith("medium", StringComparison.Ordinal)));
        Assert.AreEqual(11, tokens.Count(t => t.Contains("Grey", StringComparison.Ordinal) || t == "grey"));
        for (int i = 1; i < tokens.Length; i++)
        {
            Assert.IsLessThan(0, string.CompareOrdinal(tokens[i - 1], tokens[i]), tokens[i]);
        }

        foreach (string token in tokens)
        {
            Assert.IsTrue(token.All(char.IsAsciiLetter), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-141")]
    public void GetRgb_EveryMember_ReturnsTheTableValue()
    {
        List<TableRow> table = ReadTable();
        for (int i = 0; i < table.Count; i++)
        {
            Rgb24 rgb = PresetColors.GetRgb((NamedColor)i);

            Assert.AreEqual(table[i].Rgb, rgb.ToHex(), table[i].Token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-141")]
    public void GetRgb_SelectedTokens_ReturnTheStandardValues()
    {
        foreach ((NamedColor color, string token, string hex) in s_selectedValues)
        {
            Assert.AreEqual(token, PresetColors.GetToken(color));
            Assert.AreEqual(hex, PresetColors.GetRgb(color).ToHex(), token);
        }

        Assert.AreEqual(new Rgb24(0xF0, 0xF8, 0xFF), PresetColors.GetRgb(NamedColor.AliceBlue));
        Assert.AreEqual(new Rgb24(0, 0, 0), PresetColors.GetRgb(NamedColor.Black));
        Assert.AreEqual(new Rgb24(255, 255, 255), PresetColors.GetRgb(NamedColor.White));
    }

    [TestMethod]
    [Requirement("FR-CORE-141")]
    public void GetRgb_Aliases_HaveTheValueOfTheirFullName()
    {
        foreach ((NamedColor alias, NamedColor full) in s_aliases)
        {
            Assert.AreEqual(PresetColors.GetRgb(full), PresetColors.GetRgb(alias), alias.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-141")]
    public void GetRgb_MatchesTheCssColor4NamedColorsWhenTheStandardIsCached()
    {
        string path = RegistryFiles.Path("docs/standards/cache/w3c-css-color-module-level-4.html");
        if (!File.Exists(path))
        {
            Assert.Inconclusive("docs/standards/cache/w3c-css-color-module-level-4.html is not cached; tools/fetch-standards fetches it.");
        }

        string html = File.ReadAllText(path, Encoding.UTF8);
        int start = html.IndexOf("id=\"named-colors\"", StringComparison.Ordinal);
        int end = html.IndexOf("</table>", start, StringComparison.Ordinal);
        Dictionary<string, string> css = [];
        foreach (Match match in CssRow().Matches(html[start..end]))
        {
            css[match.Groups["name"].Value] = match.Groups["rgb"].Value.ToUpperInvariant();
        }

        Assert.IsGreaterThanOrEqualTo(140, css.Count);
        int compared = 0;
        foreach (NamedColor color in Enum.GetValues<NamedColor>().Where(c => c != NamedColor.Unknown))
        {
            string name = ToCssName(PresetColors.GetToken(color));

            Assert.IsTrue(css.ContainsKey(name), name);
            Assert.AreEqual(css[name], PresetColors.GetRgb(color).ToHex(), name);
            compared++;
        }

        Assert.AreEqual(190, compared);

        // The one CSS color that ECMA-376 does not list; recorded in spec 04 section 6.11.
        Assert.IsTrue(css.ContainsKey("rebeccapurple"));
        Assert.AreEqual(NamedColor.Unknown, PresetColors.FromToken("rebeccaPurple".AsSpan()));
    }

    [TestMethod]
    [Requirement("FR-CORE-139")]
    public void GetCanonical_Aliases_MapToTheFullNameMember()
    {
        Assert.HasCount(50, s_aliases);
        Assert.HasCount(50, s_aliases.Select(entry => entry.Alias).Distinct().ToArray());
        foreach ((NamedColor alias, NamedColor full) in s_aliases)
        {
            Assert.AreEqual(full, PresetColors.GetCanonical(alias), alias.ToString());
            Assert.AreEqual(full, PresetColors.GetCanonical(full), full.ToString());
        }

        Assert.AreEqual(NamedColor.DarkBlue, PresetColors.GetCanonical(NamedColor.DkBlue));
        Assert.AreEqual(NamedColor.Gray, PresetColors.GetCanonical(NamedColor.Grey));
        Assert.AreEqual(NamedColor.LightGray, PresetColors.GetCanonical(NamedColor.LtGrey));
    }

    [TestMethod]
    [Requirement("FR-CORE-139")]
    public void GetCanonical_EveryMember_FollowsTheTableAndIsIdempotent()
    {
        List<TableRow> table = ReadTable();
        HashSet<NamedColor> aliasMembers = [.. s_aliases.Select(entry => entry.Alias)];
        for (int i = 0; i < table.Count; i++)
        {
            var color = (NamedColor)i;
            NamedColor canonical = PresetColors.GetCanonical(color);

            Assert.AreEqual(table[i].Canonical, PresetColors.GetToken(canonical), table[i].Token);
            Assert.AreEqual(canonical, PresetColors.GetCanonical(canonical), table[i].Token);
            Assert.AreEqual(aliasMembers.Contains(color), canonical != color, table[i].Token);
        }

        Assert.AreEqual(NamedColor.Unknown, PresetColors.GetCanonical(NamedColor.Unknown));
        Assert.AreEqual(NamedColor.Unknown, PresetColors.GetCanonical((NamedColor)(-1)));
        Assert.AreEqual(NamedColor.Unknown, PresetColors.GetCanonical((NamedColor)5000));
    }

    [TestMethod]
    [Requirement("FR-CORE-143")]
    public void IsFirstEditionToken_PlainNamesAndAbbreviations_AreTrueAndLaterSpellingsFalse()
    {
        List<TableRow> table = ReadTable();
        int firstEdition = 0;
        for (int i = 0; i < table.Count; i++)
        {
            bool expected = !(table[i].Token.StartsWith("dark", StringComparison.Ordinal)
                || table[i].Token.StartsWith("light", StringComparison.Ordinal)
                || table[i].Token.StartsWith("medium", StringComparison.Ordinal)
                || table[i].Token.EndsWith("Grey", StringComparison.Ordinal)
                || table[i].Token == "grey");

            Assert.AreEqual(expected, PresetColors.IsFirstEditionToken((NamedColor)i), table[i].Token);
            Assert.AreEqual(expected, table[i].FirstEdition, table[i].Token);
            firstEdition += expected ? 1 : 0;
        }

        Assert.AreEqual(140, firstEdition);
        Assert.IsTrue(PresetColors.IsFirstEditionToken(NamedColor.DkBlue));
        Assert.IsTrue(PresetColors.IsFirstEditionToken(NamedColor.LtGray));
        Assert.IsTrue(PresetColors.IsFirstEditionToken(NamedColor.MedPurple));
        Assert.IsTrue(PresetColors.IsFirstEditionToken(NamedColor.Gray));
        Assert.IsTrue(PresetColors.IsFirstEditionToken(NamedColor.YellowGreen));
        Assert.IsFalse(PresetColors.IsFirstEditionToken(NamedColor.DarkBlue));
        Assert.IsFalse(PresetColors.IsFirstEditionToken(NamedColor.LightGray));
        Assert.IsFalse(PresetColors.IsFirstEditionToken(NamedColor.MediumPurple));
        Assert.IsFalse(PresetColors.IsFirstEditionToken(NamedColor.Grey));
        Assert.IsFalse(PresetColors.IsFirstEditionToken(NamedColor.DkGrey));
        Assert.IsFalse(PresetColors.IsFirstEditionToken(NamedColor.Unknown));
        Assert.IsFalse(PresetColors.IsFirstEditionToken((NamedColor)(-1)));
        Assert.IsFalse(PresetColors.IsFirstEditionToken((NamedColor)5000));
    }

    [TestMethod]
    [Requirement("FR-CORE-139")]
    [Requirement("FR-CORE-140")]
    public void FromToken_EveryToken_RoundTripsThroughGetTokenFromUtf16AndUtf8()
    {
        foreach (NamedColor color in Enum.GetValues<NamedColor>().Where(c => c != NamedColor.Unknown))
        {
            string token = PresetColors.GetToken(color);

            Assert.AreSame(token, PresetColors.GetToken(color));
            Assert.AreEqual(color, PresetColors.FromToken(token.AsSpan()), token);
            Assert.AreEqual(color, PresetColors.FromToken(Encoding.UTF8.GetBytes(token)), token);
            Assert.IsTrue(PresetColors.GetTokenUtf8(color).SequenceEqual(Encoding.UTF8.GetBytes(token)), token);

            // The table does not depend on where the token sits in a larger buffer.
            string padded = "xx" + token + "yy";
            Assert.AreEqual(color, PresetColors.FromToken(padded.AsSpan(2, token.Length)), token);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void FromToken_NotATokenOrWrongCase_IsUnknown()
    {
        foreach (string token in s_notTokens)
        {
            Assert.AreEqual(NamedColor.Unknown, PresetColors.FromToken(token.AsSpan()), token);
            Assert.AreEqual(NamedColor.Unknown, PresetColors.FromToken(Encoding.UTF8.GetBytes(token)), token);
        }

        foreach (NamedColor color in Enum.GetValues<NamedColor>().Where(c => c != NamedColor.Unknown))
        {
            string token = PresetColors.GetToken(color);
            string upper = token.ToUpperInvariant();
            string capitalized = char.ToUpperInvariant(token[0]) + token[1..];
            foreach (string variant in new[] { upper, capitalized }.Where(variant => variant != token))
            {
                Assert.AreEqual(NamedColor.Unknown, PresetColors.FromToken(variant.AsSpan()), variant);
                Assert.AreEqual(NamedColor.Unknown, PresetColors.FromToken(Encoding.UTF8.GetBytes(variant)), variant);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-139")]
    public void UnknownAndUndefinedMembers_HaveNoRgbValueOrToken()
    {
        foreach (NamedColor color in new[] { NamedColor.Unknown, (NamedColor)(-1), (NamedColor)191, (NamedColor)int.MaxValue })
        {
            NamedColor captured = color;

            Assert.Throws<ArgumentOutOfRangeException>(() => PresetColors.GetRgb(captured));
            Assert.Throws<ArgumentOutOfRangeException>(() => PresetColors.GetToken(captured));
            Assert.Throws<ArgumentOutOfRangeException>(() => PresetColors.GetTokenUtf8(captured));
            Assert.IsFalse(PresetColors.IsFirstEditionToken(captured));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void ColorSpecFromUnknownToken_PresetKind_RejectsSchemaTokensAndKeepsOthers()
    {
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Preset, "aliceBlue"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Preset, "dkBlue"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Preset, "grey"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Preset, "yellowGreen"));

        // Wrong case, an unlisted CSS name and the empty token are not schema tokens; they are kept raw.
        foreach (string token in new[] { "AliceBlue", "aliceblue", "rebeccaPurple", string.Empty })
        {
            var spec = ColorSpec.FromUnknownToken(ColorKind.Preset, token);

            Assert.AreEqual(ColorKind.Preset, spec.Kind);
            Assert.AreEqual(NamedColor.Unknown, spec.Preset);
            Assert.AreEqual(token, spec.UnknownToken);
        }

        // A spec of kind Unknown keeps any text, including a preset token.
        Assert.AreEqual("aliceBlue", ColorSpec.FromUnknownToken(ColorKind.Unknown, "aliceBlue").UnknownToken);
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    [Requirement("NFR-CORE-007")]
    public void Lookups_DoNotAllocate()
    {
        byte[] utf8Alias = Encoding.UTF8.GetBytes("dkSlateGray");
        byte[] utf8Missing = Encoding.UTF8.GetBytes("rebeccaPurple");

        // Warm up so that JIT and static initialization are not measured.
        int mismatches = Exercise(utf8Alias, utf8Missing);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            mismatches += Exercise(utf8Alias, utf8Missing);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(0, mismatches);
    }

    // Counts wrong results instead of asserting, because assertion helpers may box their arguments.
    private static int Exercise(ReadOnlySpan<byte> utf8Alias, ReadOnlySpan<byte> utf8Missing)
    {
        int mismatches = 0;
        for (int i = 0; i < PresetColors.Count; i++)
        {
            var color = (NamedColor)i;
            mismatches += PresetColors.FromToken(PresetColors.GetToken(color).AsSpan()) == color ? 0 : 1;
            mismatches += PresetColors.FromToken(PresetColors.GetTokenUtf8(color)) == color ? 0 : 1;
            mismatches += PresetColors.GetCanonical(color) != NamedColor.Unknown ? 0 : 1;
            mismatches += PresetColors.GetRgb(color) == default && color != NamedColor.Black ? 1 : 0;
        }

        mismatches += PresetColors.FromToken(utf8Alias) == NamedColor.DkSlateGray ? 0 : 1;
        mismatches += PresetColors.FromToken(utf8Missing) == NamedColor.Unknown ? 0 : 1;
        mismatches += PresetColors.FromToken("zzzz".AsSpan()) == NamedColor.Unknown ? 0 : 1;
        mismatches += PresetColors.IsFirstEditionToken(NamedColor.Grey) ? 1 : 0;
        return mismatches;
    }

    private static string ToCssName(string token)
    {
        string name = token;
        if (name.StartsWith("dk", StringComparison.Ordinal) && char.IsUpper(name[2]))
        {
            name = "dark" + name[2..];
        }
        else if (name.StartsWith("lt", StringComparison.Ordinal) && char.IsUpper(name[2]))
        {
            name = "light" + name[2..];
        }
        else if (name.StartsWith("med", StringComparison.Ordinal) && char.IsUpper(name[3]))
        {
            name = "medium" + name[3..];
        }

        return name.ToLower(CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("""id="valdef-color-(?<name>[a-z]+)"[^>]*>[a-z]+</dfn>\s*<td>#(?<rgb>[0-9a-fA-F]{6})""", RegexOptions.CultureInvariant)]
    private static partial Regex CssRow();
}
