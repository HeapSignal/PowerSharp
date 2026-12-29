// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>
/// What the elements and properties of HTML become, as an agent sees it: <c>DeckView</c> at the level <c>Style</c> of the paragraphs of a text box (T31.29.06). A golden file has one part for each
/// sample; <see cref="Properties_AllHaveASample"/> fails when the importer supports a property without one.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-012")]
public sealed class HtmlStyleSnapshotTests
{
    private static readonly (string Name, string Html)[] s_blocks =
    [
        .. new[] { "p", "div", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote", "pre", "address", "center", "section", "article", "header", "footer", "main", "nav", "aside", "figure", "figcaption", "summary" }
            .Select(static name => (name, $"<{name}>one  two</{name}>after")),
        ("details", "<details open><summary>Head</summary>Body</details>"),
        ("dl, dt, dd", "<dl><dt>Term<dd>Meaning</dl>"),
        ("hr", "above<hr>below"),
        ("br, wbr", "one<br>two<wbr>three"),
        ("ul", "<ul><li>one<ul><li>two<ul><li>three</ul></ul></ul>"),
        ("ol", "<ol start=3><li>three<li value=7>seven<ol type=a><li>a<li>b</ol></ol>"),
        ("ol types", "<ol type=A><li>x</ol><ol type=i><li>x</ol><ol type=I><li>x</ol><ol reversed><li>x<li>y</ol>"),
        ("dir, menu", "<dir><li>one</dir><menu><li>two</menu>"),
    ];

    private static readonly (string Name, string Html)[] s_inlines =
    [
        .. new[] { "b", "strong", "i", "em", "cite", "var", "dfn", "u", "ins", "s", "strike", "del", "sup", "sub", "small", "big", "mark", "code", "kbd", "samp", "tt", "q", "abbr", "span", "bdi" }
            .Select(static name => (name, $"a <{name}>word</{name}> b")),
        ("a", "<a href=\"https://example.org/x\" title=\"Tip\">link</a> <a name=x>none</a>"),
        ("font", "<font color=red size=5 face=Georgia>word</font>"),
        ("lang, dir", "<p dir=rtl lang=he>\u05E9\u05DC\u05D5\u05DD <span lang=en>word</span></p>"),
        ("nested", "<b>one <i>two <u>three</b> four</i> five</u>"),
        ("hidden", "a<span hidden>b</span><script>c</script><template>d</template>e"),
    ];

    private static readonly (string Name, string Html)[] s_properties =
    [
        .. Inline("color", "#204060", "rgb(10 20 30 / 50%)", "transparent", "currentcolor", "hsl(120 100% 25%)"),
        .. Inline("background-color", "yellow", "transparent"),
        .. Inline("font-family", "Georgia, serif", "sans-serif", "monospace"),
        .. Inline("font-size", "20px", "1.5em", "150%", "x-large", "smaller"),
        .. Inline("font-style", "italic", "oblique"),
        .. Inline("font-weight", "bold", "300", "700"),
        .. Inline("font-variant", "small-caps"),
        .. Inline("font-variant-caps", "all-small-caps"),
        .. Inline("letter-spacing", "2px", "-0.1em"),
        .. Inline("text-decoration", "underline", "line-through double", "none"),
        .. Inline("text-decoration-line", "underline line-through"),
        .. Inline("text-decoration-style", "wavy; text-decoration-line: underline", "dotted; text-decoration-line: underline"),
        .. Inline("text-decoration-thickness", "3px; text-decoration-line: underline"),
        .. Inline("text-transform", "uppercase", "lowercase", "capitalize"),
        .. Inline("vertical-align", "super", "sub", "20%", "3px"),
        .. Inline("visibility", "hidden"),
        .. Inline("display", "none", "block"),
        .. Inline("white-space", "pre", "nowrap", "pre-line"),
        .. Block("direction", "rtl"),
        .. Block("line-height", "1.5", "150%", "24px", "normal"),
        .. Block("margin", "10px 20px"),
        .. Block("margin-top", "12px"),
        .. Block("margin-bottom", "12px"),
        .. Block("margin-left", "40px"),
        .. Block("margin-right", "40px"),
        .. Block("padding", "10px 20px"),
        .. Block("padding-top", "12px"),
        .. Block("padding-bottom", "12px"),
        .. Block("padding-left", "40px"),
        .. Block("padding-right", "40px"),
        .. Block("text-align", "center", "right", "justify", "end"),
        .. Block("text-indent", "20px", "-20px"),
        .. List("disc", "circle", "square", "none", "decimal", "lower-alpha", "upper-alpha", "lower-roman", "upper-roman"),
        .. Cell("border", "2px solid red"),
        .. Cell("border-top", "1px dashed #123456"),
        .. Cell("border-right", "1px dotted blue"),
        .. Cell("border-bottom", "3px double black"),
        .. Cell("border-left", "none"),
        .. Cell("border-color", "red blue; border-style: solid"),
        .. Cell("border-style", "solid dashed"),
        .. Cell("border-width", "4px; border-style: solid"),
        .. Cell("background-color", "#DDEBF7"),
        .. Cell("vertical-align", "bottom", "middle"),
        .. Cell("padding", "8px"),
        .. Cell("width", "120px"),
        .. Cell("height", "50px"),
    ];

    /// <summary>Gets what a page of a browser puts on the clipboard: a fragment between its marks, with the computed styles of the page in the attributes. Written by hand.</summary>
    private static readonly (string Name, string Html)[] s_fragments =
    [
        ("paragraphs", Fragment("<p style=\"margin: 0px 0px 16px; color: rgb(36, 41, 47); font-family: system-ui, sans-serif; font-size: 16px; font-weight: 400; letter-spacing: normal; white-space: normal\">One <strong style=\"font-weight: 600\">bold</strong> word.</p>")),
        ("list", Fragment("<ul style=\"padding-left: 2em; margin-top: 0px\"><li>First</li><li style=\"margin-top: 0.25em\"><a href=\"https://example.org/\" style=\"color: rgb(9, 105, 218); text-decoration: none\">Second</a></li></ul>")),
        ("table", Fragment("<table style=\"border-collapse: collapse\"><tbody><tr><th style=\"border: 1px solid rgb(208, 215, 222); padding: 6px 13px\">Key</th></tr><tr><td style=\"border: 1px solid rgb(208, 215, 222); padding: 6px 13px\">Value</td></tr></tbody></table>")),
    ];

    [TestMethod]
    public void Blocks()
    {
        Snapshot.Match(Describe(s_blocks), extension: ".json");
    }

    [TestMethod]
    public void Inlines()
    {
        Snapshot.Match(Describe(s_inlines), extension: ".json");
    }

    [TestMethod]
    public void Properties()
    {
        Snapshot.Match(Describe(s_properties), extension: ".json");
    }

    [TestMethod]
    public void ClipboardFragments()
    {
        Snapshot.Match(Describe(s_fragments), extension: ".json");
    }

    [TestMethod]
    public void Properties_AllHaveASample()
    {
        string[] missing = [.. DeclarationParser.DefaultSupportedProperties.Except(s_properties.Select(static sample => sample.Name.Split(':')[0])).Order(StringComparer.Ordinal)];

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    private static (string Name, string Html)[] Inline(string property, params string[] values)
    {
        return [.. values.Select(value => ($"{property}: {value}", $"a <span style=\"{property}: {value}\">two  Words</span> b"))];
    }

    private static (string Name, string Html)[] Block(string property, params string[] values)
    {
        return [.. values.Select(value => ($"{property}: {value}", $"<p>before</p><p style=\"{property}: {value}\">text</p>"))];
    }

    private static (string Name, string Html)[] List(params string[] values)
    {
        return [.. values.Select(static value => ($"list-style-type: {value}", $"<ul style=\"list-style-type: {value}\"><li>item</ul>"))];
    }

    private static (string Name, string Html)[] Cell(string property, params string[] values)
    {
        return [.. values.Select(value => ($"{property}: {value} (cell)", $"<table><tr><td style=\"{property}: {value}\">a<td>b<tr><td>c<td>d</table>"))];
    }

    private static string Fragment(string html)
    {
        return "<html><body><!--StartFragment-->" + html + "<!--EndFragment--></body></html>";
    }

    // The slide with a shape for each table and a text box with the paragraphs, without what every slide has.
    private static string Describe((string Name, string Html)[] samples)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach ((string name, string html) in samples)
            {
                using var deck = new HtmlDeck();
                _ = html.Contains("<table", StringComparison.Ordinal)
                    ? HtmlImporter.ImportSlides(deck.Presentation, html).Slides.Count
                    : deck.Import(html).Count;
                Slide slide = deck.Presentation.Slides[^1];
                using var view = JsonDocument.Parse(deck.Presentation.Describe(new DescribeOptions(DetailLevel.Style)).Deck.ToString());
                writer.WriteStartObject(name);
                writer.WriteString("html", html);
                writer.WriteStartArray("shapes");
                foreach (JsonElement shape in view.RootElement.GetProperty("slides")[slide.Index].GetProperty("shapes").EnumerateArray().Where(static shape => !IsEmptyPlaceholder(shape)))
                {
                    shape.WriteTo(writer);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }

    private static bool IsEmptyPlaceholder(JsonElement shape)
    {
        return shape.TryGetProperty("placeholder", out _)
            && (!shape.TryGetProperty("text", out JsonElement text) || text.GetProperty("paragraphs").EnumerateArray().All(static paragraph => paragraph.GetProperty("text").GetString() is null or ""));
    }
}
