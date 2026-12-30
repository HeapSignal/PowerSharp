// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.DocsSite.Tests;

/// <summary>What of docs/accessibility/site-audit.md is checked each time (T35.13.06): the markup of a page and the colors of the style sheet.</summary>
[TestClass]
[TestCategory("NFR-NFR-216")]
public sealed partial class AccessibilityTests
{
    private const string Good = """
        <!DOCTYPE html><html lang="en"><head><title>A page</title></head><body><nav><a href="#c">Skip</a></nav><main id="c"><h1>A page</h1>
        <img src="a.png" alt="A ship"><button aria-label="Search"><svg aria-hidden="true"><path d="M0 0"/></svg></button><a href="b.html"><img src="b.png" alt="Next"></a>
        <h2 id="part">Part<a class="anchor" href="#part" aria-label="Link to Part"></a></h2><h3>More</h3><h2>Last</h2>
        <div class="table" tabindex="0" role="region" aria-label="Table: Name"><table><tr><th scope="col">Name</th></tr></table></div></main><script>const text = "<h5></h5>";</script></body></html>
        """;

    [TestMethod]
    public void AGoodPage_HasNoFinding()
    {
        CollectionAssert.AreEqual(Array.Empty<string>(), AccessibilityChecker.CheckPage(Good).ToArray());
    }

    [TestMethod]
    [DataRow(" lang=\"en\"", "", "3.1.1")]
    [DataRow("<title>A page</title>", "", "2.4.2")]
    [DataRow(" alt=\"A ship\"", "", "1.1.1")]
    [DataRow(" alt=\"Next\"", " alt=\"\"", "4.1.2 a has no name")]
    [DataRow(" aria-label=\"Search\"", "", "4.1.2 button has no name")]
    [DataRow("<h3>More</h3>", "<h4>More</h4>", "1.3.1 the heading More")]
    [DataRow("<h2>Last</h2>", "<h2></h2>", "2.4.6")]
    [DataRow("<h1>A page</h1>", "", "1.3.1 the first heading")]
    [DataRow("<h3>More</h3>", "<h3 id=\"part\">More</h3>", "4.1.2 the identifier part")]
    [DataRow(" tabindex=\"0\" role=\"region\"", "", "2.1.1")]
    [DataRow(" tabindex=\"0\" role=\"region\"", " tabindex=\"3\" role=\"region\"", "2.4.3")]
    [DataRow(" scope=\"col\"", "", "1.3.1 the header Name")]
    [DataRow("\">Name</th>", "\"></th>", "1.3.1 a header")]
    [DataRow("<main id=\"c\">", "<div id=\"c\">", "1.3.1 the page has not exactly one main part")]
    public void AFault_IsFound(string text, string fault, string expected)
    {
        Assert.Contains(text, Good);

        IReadOnlyList<string> problems = AccessibilityChecker.CheckPage(Good.Replace(text, fault, StringComparison.Ordinal));

        Assert.IsTrue(problems.Any(problem => problem.StartsWith(expected, StringComparison.Ordinal)), string.Join("; ", problems));
    }

    [TestMethod]
    public void TwoPagesWithOneTitle_AreFound()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-titles-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "a.html"), Good);
            File.WriteAllText(Path.Combine(folder, "b.html"), Good);

            string problem = Assert.ContainsSingle(AccessibilityChecker.Check(folder));

            Assert.StartsWith("b.html: 2.4.2", problem);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>A narrow screen hides the words in the header, so its controls need names of their own. The written pages are checked when the site is built.</summary>
    [TestMethod]
    public void TheControlsOfTheHeader_HaveNamesOfTheirOwn()
    {
        string header = Repository.Read("apps/docs/src/app/header.ts");

        Assert.MatchesRegex("<a class=\"brand\"[^>]* \\[attr\\.aria-label\\]=\"site\\.title\"", header);
        Assert.MatchesRegex("<button type=\"button\" class=\"find\"[^>]* aria-label=\"Search\"", header);
    }

    /// <summary>The pages of the app have elements of its own around the known ones, comments, and pictures whose parts have an end.</summary>
    [TestMethod]
    public void WhatAngularWrites_IsReadAsAPage()
    {
        const string Page = """
            <!DOCTYPE html><html lang="en"><head><base href="../"><title>A page</title></head><body ng-version="22"><docs-root ng-server-context="ssg"><docs-header><header><button aria-label="Search"><svg aria-hidden="true"><circle r="1"></circle><path d="M0 0"></path></svg></button></header></docs-header><!---->
            <docs-page><main id="content" tabindex="-1"><h1>A page</h1><h2>Part</h2></main></docs-page></docs-root></body></html>
            """;

        CollectionAssert.AreEqual(Array.Empty<string>(), AccessibilityChecker.CheckPage(Page).ToArray());
    }

    /// <summary>1.4.3 and 1.4.11: words have a contrast of 4.5 with what they stand on, and rings of the focus 3, in both themes.</summary>
    [TestMethod]
    public void TheColors_HaveEnoughContrast()
    {
        string css = Repository.Read("apps/docs/src/styles.css");
        Dictionary<string, string> light = Colors(Between(css, ":root {", "}"));
        Dictionary<string, string> chosen = Colors(Between(css, ":root[data-theme=\"dark\"] {", "}"));
        Dictionary<string, string> system = Colors(Between(css, ":root:not([data-theme=\"light\"]) {", "}"));
        CollectionAssert.AreEquivalent(chosen.ToArray(), system.ToArray(), "The dark colors are there twice and have to be the same.");
        var dark = new Dictionary<string, string>(light);
        foreach ((string name, string color) in chosen)
        {
            dark[name] = color;
        }

        (string Front, string Back, double Least)[] pairs =
        [
            .. from front in (string[])["ink", "soft", "pen", "keyword", "string", "comment", "number", "bad"] from back in (string[])["paper", "panel"] select (front, back, 4.5),
            ("on-act", "act", 4.5), ("on-act", "act-hover", 4.5),
        ];
        foreach (Dictionary<string, string> theme in (Dictionary<string, string>[])[light, dark])
        {
            foreach ((string front, string back, double least) in pairs)
            {
                Assert.IsGreaterThanOrEqualTo(least, Contrast(theme[front], theme[back]), $"{front} {theme[front]} on {back} {theme[back]}");
            }

            // The lights behind the first page and the tint of the present page, where they are strongest.
            foreach ((string color, double part) in ((string, double)[])[("warm", 0.30), ("cool", 0.32), ("marker", 0.26)])
            {
                string back = Mixed(theme[color], theme["paper"], part);
                Assert.IsGreaterThanOrEqualTo(4.5, Contrast(theme["ink"], back), $"ink on {color}");
                Assert.IsGreaterThanOrEqualTo(4.5, Contrast(theme["soft"], back), $"soft on {color}");
            }

            // The words on the marker do not change with the theme.
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast("#1c1210", theme["marker"]));
        }
    }

    private static string Between(string text, string start, string end)
    {
        int at = text.IndexOf(start, StringComparison.Ordinal) + start.Length;
        return text[at..text.IndexOf(end, at, StringComparison.Ordinal)];
    }

    private static Dictionary<string, string> Colors(string block)
    {
        return Color().Matches(block).ToDictionary(static match => match.Groups[1].Value, static match => match.Groups[2].Value, StringComparer.Ordinal);
    }

    private static string Mixed(string color, string with, double part)
    {
        (int[] one, int[] other) = (Channels(color), Channels(with));
        return "#" + string.Concat(one.Zip(other, (a, b) => ((int)Math.Round((a * part) + (b * (1 - part)))).ToString("x2", CultureInfo.InvariantCulture)));
    }

    private static int[] Channels(string color)
    {
        string digits = color.Length == 4 ? string.Concat(color[1..].Select(static c => new string(c, 2))) : color[1..];
        return [.. digits.Chunk(2).Select(static pair => int.Parse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
    }

    private static double Contrast(string front, string back)
    {
        double one = Luminance(front);
        double other = Luminance(back);
        return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
    }

    // The relative luminance of WCAG 2.2.
    private static double Luminance(string color)
    {
        string digits = color.Length == 4 ? string.Concat(color[1..].Select(static digit => new string(digit, 2))) : color[1..];
        double[] parts = [.. Enumerable.Range(0, 3).Select(i => int.Parse(digits.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0).Select(static part => part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4))];
        return (0.2126 * parts[0]) + (0.7152 * parts[1]) + (0.0722 * parts[2]);
    }

    [GeneratedRegex("--([a-z-]+): (#[0-9a-f]{3,6});")]
    private static partial Regex Color();
}
