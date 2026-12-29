// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Web.Requests;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Requests;

/// <summary>What a request for a web format cannot bring, and what it sets on single shapes (T30.25.02, FR-WEB-341 to FR-WEB-343).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WebRequestValidatorTests
{
    [TestMethod]
    [Requirement("FR-WEB-341")]
    [DataRow("""{"templates":{"html-foot":"a\n {{"}}""", "PSA3001", "/html/templates/html-foot", "line 2, column")]
    [DataRow("""{"templates":{"a/b":"{{"}}""", "PSA3001", "/html/templates/a~1b", "a/b, line 1, column")]
    public void ATemplateThatDoesNotCompile_HasItsKeyAndItsPlace(string json, string code, string place, string message)
    {
        _ = Map(json, null, out List<OpError> errors);

        Check(errors, code, place);
        Assert.Contains(message, errors[0].Message);
    }

    [TestMethod]
    [Requirement("FR-WEB-342")]
    [DataRow("@import url(https://example.com/a.css);")]
    [DataRow("p { background: url(https://example.com/a.png) }")]
    [DataRow("p { color: red } </style><script>alert(1)</script>")]
    [DataRow("p { width: expression(alert(1)) }")]
    public void AStyleSheetThatIsNotSafe_StaysOutOfThePage(string css)
    {
        using Presentation presentation = HtmlDeck.Create(["Title", "Text"]);
        HtmlExportOptions options = Map("{\"css\":" + JsonSerializer.Serialize(css) + "}", presentation, out List<OpError> errors);
        Assert.IsEmpty(errors);

        string page = HtmlDeck.Export(presentation, options with { Rendering = HtmlDeck.Hermetic() }, out WebExportResult result);

        Assert.AreEqual(1, HtmlDeck.CountOf(result, "PS3003"));
        Assert.DoesNotContain("example.com", page);
        Assert.DoesNotContain("alert(1)", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-342")]
    [DataRow("""[{"ref":"@text","classes":["1a"]}]""", "/html/shapeAttributes/0/classes/0")]
    [DataRow("""[{"ref":"@text","classes":["a b"]}]""", "/html/shapeAttributes/0/classes/0")]
    [DataRow("""[{"ref":"@text","classes":["ok","ps-hidden"]}]""", "/html/shapeAttributes/0/classes/1")]
    [DataRow("""[{"ref":"@text","data":{"onClick":"x"}}]""", "/html/shapeAttributes/0/data")]
    [DataRow("""[{"ref":"@text","data":{"ref":"x"}}]""", "/html/shapeAttributes/0/data")]
    [DataRow("""[{"ref":"@text"},{"ref":"@text"}]""", "/html/shapeAttributes/1/ref")]
    [DataRow("""[{"ref":"slide:256"}]""", "/html/shapeAttributes/0/ref")]
    [DataRow("""[{"ref":"slide:256/shape:999"}]""", "/html/shapeAttributes/0/ref")]
    [DataRow("""[{"ref":"nonsense"}]""", "/html/shapeAttributes/0/ref")]
    public void AnAttributeThatIsNotValid_IsRefusedAtItsPlace(string items, string place)
    {
        using Presentation presentation = HtmlDeck.Create(["Title", "Text"]);

        _ = Map("{\"shapeAttributes\":" + Named(items, presentation) + "}", presentation, out List<OpError> errors);

        Check(errors, "PSA3002", place);
    }

    [TestMethod]
    [Requirement("FR-WEB-342")]
    public void AttributesWithoutElementsOrInGreatNumber_AreRefused()
    {
        using Presentation presentation = HtmlDeck.Create(["Title", "Text"]);
        _ = Map(Named("""{"semanticLayer":"none","shapeAttributes":[{"ref":"@text","classes":["a"]}]}""", presentation), presentation, out List<OpError> errors);
        Check(errors, "PSA3002", "/html/shapeAttributes");

        string many = string.Join(',', Enumerable.Repeat("""{"ref":"slide:256/shape:4"}""", WebRequestValidator.MaxShapeAttributes + 1));
        _ = Map("{\"shapeAttributes\":[" + many + "]}", null, out errors);
        Assert.AreEqual(PsaCodes.ValueOutOfRange, errors[0].Code);
        Assert.AreEqual("/html/shapeAttributes", errors[0].JsonPointer);
    }

    [TestMethod]
    [Requirement("FR-WEB-342")]
    public void Attributes_AreOnTheElementsOfTheirShapes()
    {
        using Presentation presentation = HtmlDeck.Create(["Title", "One\nTwo"]);
        PowerSharp.Tables.Table table = HtmlDeck.AddTable(presentation.Slides[0], [["a", "b"]]);
        string json = Named(
            """{"showSlideTitles":false,"shapeAttributes":[{"ref":"@title","classes":["lead"]},{"ref":"@text","classes":["body","wide"],"data":{"z-last":"<1>","area":"left"}},{"ref":"@table","data":{"kind":"t"}}]}""",
            presentation).Replace("@table", ElementRef.Of(table).ToString(), StringComparison.Ordinal);
        HtmlExportOptions options = Map(json, presentation, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));

        string page = HtmlDeck.Export(presentation, options with { Rendering = HtmlDeck.Hermetic() });

        Assert.Contains("<div class=\"lead\" data-ref=\"" + ElementRef.Of(HtmlDeck.Shape(presentation, 0, 0)) + "\">", page);
        Assert.Contains("<div class=\"body wide\" data-area=\"left\" data-ref=\"" + ElementRef.Of(Text(presentation)) + "\" data-z-last=\"&lt;1&gt;\">", page);
        Assert.Contains("data-kind=\"t\" data-ref=\"" + ElementRef.Of(table) + "\"", page);
    }

    [TestMethod]
    [Requirement("FR-WEB-342")]
    public void Attributes_AreOnTheHeadingOfATitle()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        VectorShape title = slide.Shapes.Shapes.OfType<VectorShape>().First();
        title.TextBody!.SetText("A plan");
        var options = new HtmlExportOptions { Rendering = HtmlDeck.Hermetic(), ShowSlideTitles = false, ShapeAttributes = [new HtmlShapeAttributes(ElementRef.Of(title)) { Classes = ["lead"] }] };

        Assert.Contains("class=\"ps-hidden lead\"", HtmlDeck.Export(presentation, options));
    }

    [TestMethod]
    [Requirement("FR-WEB-342")]
    public void ThePageWithoutAttributes_StaysAsItWas()
    {
        using Presentation presentation = HtmlDeck.Create(["Title", "Text"]);
        var options = new HtmlExportOptions { Rendering = HtmlDeck.Hermetic() };

        Assert.AreEqual(HtmlDeck.Export(presentation, options), HtmlDeck.Export(presentation, options with { ShapeAttributes = [new HtmlShapeAttributes(ElementRef.Parse("slide:999/shape:2"))] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => (options with { ShapeAttributes = [new HtmlShapeAttributes(ElementRef.Parse("slide:256/shape:2")) { Classes = ["a b"] }] }).Validate());
    }

    [TestMethod]
    [Requirement("FR-WEB-343")]
    [DataRow("html", """{"hooks":{"slideStart":"x"}}""", "/html/hooks")]
    [DataRow("html", """{"trustedHtml":"<b>x</b>"}""", "/html/trustedHtml")]
    [DataRow("html", """{"Script":"alert(1)"}""", "/html/Script")]
    [DataRow("html", """{"engine":"razor"}""", "/html/engine")]
    [DataRow("html", """{"media":{"resourcePolicy":"x"}}""", "/html/media/resourcePolicy")]
    [DataRow("html", """{"shapeAttributes":[{"ref":"a","scripts":[]}]}""", "/html/shapeAttributes/0/scripts")]
    [DataRow("html5", """{"player":{"script":"x"}}""", "/html5/player/script")]
    [DataRow("markdown", """{"hooks":[]}""", "/markdown/hooks")]
    [DataRow("xaml", """{"templateEngine":"x"}""", "/xaml/templateEngine")]
    [DataRow("gif", """{"callbacks":{}}""", "/gif/callbacks")]
    [DataRow("frames", """{"hooks":{}}""", "/frames/hooks")]
    public void Code_IsRefusedByItsName(string format, string json, string place)
    {
        var errors = new List<OpError>();
        var options = JsonElement.Parse(json);
        _ = format switch
        {
            "html" => (object)WebRequestMapper.MapHtml(options, new HtmlNotesOptions(), out _, errors),
            "html5" => WebRequestMapper.MapHtml5(options, new HtmlNotesOptions(), out _, errors),
            "markdown" => WebRequestMapper.MapMarkdown(options, errors),
            "xaml" => WebRequestMapper.MapXaml(options, out _, errors),
            "gif" => WebRequestMapper.MapGif(options, errors),
            _ => WebRequestMapper.MapFrames(options, 100, errors),
        };

        Check(errors, "PSA3004", place);
    }

    [TestMethod]
    [Requirement("FR-WEB-343")]
    public void TheNamesOfTemplatesAndDataAttributes_AreFree()
    {
        Assert.IsNull(WebRequestValidator.FindCode(JsonElement.Parse("""{"templates":{"script":"x","hooks":"y"},"shapeAttributes":[{"ref":"a","data":{"script":"x"}}]}"""), "/html"));
    }

    private static HtmlExportOptions Map(string json, Presentation? presentation, out List<OpError> errors)
    {
        errors = [];
        return WebRequestMapper.MapHtml(JsonElement.Parse(json), new HtmlNotesOptions(), out _, errors, presentation);
    }

    private static string Named(string json, Presentation presentation)
    {
        return json.Replace("@title", ElementRef.Of(HtmlDeck.Shape(presentation, 0, 0)).ToString(), StringComparison.Ordinal).Replace("@text", ElementRef.Of(Text(presentation)).ToString(), StringComparison.Ordinal);
    }

    private static VectorShape Text(Presentation presentation)
    {
        return HtmlDeck.Shape(presentation, 0, 1);
    }

    private static void Check(List<OpError> errors, string code, string place)
    {
        Assert.HasCount(1, errors, string.Join('\n', errors));
        Assert.AreEqual(code, errors[0].Code, errors[0].ToString());
        Assert.AreEqual(place, errors[0].JsonPointer);
    }
}
