// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.DocsSite.Slides;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.DocsSite;

/// <summary>The first page. Every slide, file and size on it is made while the site is built, by the code that the page shows.</summary>
internal sealed class FrontPage(string assets, string output, Func<string, string> guide)
{
    private readonly FontOptions _fonts = SlideGallery.Fonts(assets);

    public FrontData Write()
    {
        _ = Directory.CreateDirectory(Path.Combine(output, "slides"));
        _ = Directory.CreateDirectory(Path.Combine(output, "files"));
        using Presentation deck = HeroSlide.Build();
        Draw(deck.Slides[0], "harbor");
        PickData[] picks = Picks(deck);
        FileData[] files = Files(deck);
        return new FrontData($"slides/{MarkdownHtml.Slug(GallerySlides.All[0].Name)}.svg", GallerySlides.All[0].Picture, picks, Code(), Sheet(), files, Agent(deck));
    }

    /// <summary>The part of a source file between two marks, without its indent.</summary>
    public static string Region(string resource, string mark)
    {
        using var reader = new StreamReader(typeof(FrontPage).Assembly.GetManifestResourceStream(resource)!);
        string source = reader.ReadToEnd().ReplaceLineEndings("\n");
        int start = source.IndexOf("//<" + mark + ">\n", StringComparison.Ordinal) + mark.Length + 5;
        string[] lines = source[start..source.IndexOf("//</" + mark + ">", start, StringComparison.Ordinal)].TrimEnd().Split('\n');
        int indent = lines[0].Length - lines[0].TrimStart().Length;
        return string.Join('\n', lines.Select(line => line.Length > indent ? line[indent..] : ""));
    }

    // Each part of the code that begins with //@Name belongs to the shape of that name.
    private static CodeData[] Code()
    {
        string[] parts = Region("HeroSlide.cs", "hero").Split("//@");
        return
        [
            new CodeData(null, MarkdownHtml.Code(parts[0].Trim(), "csharp")),
            .. parts.Skip(1).Select(static part =>
            {
                int end = part.IndexOf('\n', StringComparison.Ordinal);
                return new CodeData(part[..end], MarkdownHtml.Code(part[end..].Trim('\n').TrimEnd(), "csharp"));
            }),
            new CodeData(null, MarkdownHtml.Code(Region("HeroSlide.cs", "box"), "csharp")),
        ];
    }

    // The place of each shape in parts of the slide, so the buttons over them fit at every size.
    private static PickData[] Picks(Presentation deck)
    {
        double width = deck.DeckSize.Width.Emu;
        double height = deck.DeckSize.Height.Emu;
        return [.. deck.Slides[0].Shapes.Shapes.Select(shape =>
        {
            Rect2D box = shape.GetSlideBounds();
            return new PickData(shape.Name, Percent(box.X.Emu / width), Percent(box.Y.Emu / height), Percent(box.Width.Emu / width), Percent(box.Height.Emu / height));
        })];

        static double Percent(double part)
        {
            return Math.Round(part * 100, 2);
        }
    }

    private FileData[] Files(Presentation deck)
    {
        string folder = Path.Combine(output, "files");
        var render = new RenderOptions { Fonts = _fonts };
        deck.Save(Path.Combine(folder, "harbor.pptx"));
        deck.Save(Path.Combine(folder, "harbor.ppt"));
        deck.Save(Path.Combine(folder, "harbor.odp"));
        _ = deck.SaveAsPdf(Path.Combine(folder, "harbor.pdf"), new PdfExportOptions { Rendering = render });
        _ = deck.SaveAsXps(Path.Combine(folder, "harbor.xps"), new XpsExportOptions { Rendering = render });
        File.Copy(Path.Combine(output, "slides", "harbor.svg"), Path.Combine(folder, "harbor.svg"), overwrite: true);
        using (RenderedImage image = deck.Slides[0].RenderToImage(new RasterOptions { Width = 1920 }, render))
        {
            image.Save(Path.Combine(folder, "harbor.png"));
        }

        using (FileStream html = File.Create(Path.Combine(folder, "harbor.html")))
        {
            _ = deck.SaveAsHtml(html, new HtmlExportOptions { Rendering = render });
        }

        (string Extension, string Meaning, string Call)[] rows =
        [
            ("pptx", "PowerPoint", "deck.Save(\"harbor.pptx\")"), ("ppt", "PowerPoint 97 to 2003", "deck.Save(\"harbor.ppt\")"), ("odp", "OpenDocument", "deck.Save(\"harbor.odp\")"),
            ("pdf", "PDF", "deck.SaveAsPdf(\"harbor.pdf\")"), ("xps", "XPS", "deck.SaveAsXps(\"harbor.xps\")"), ("svg", "SVG", "slide.SaveAsSvg(stream)"),
            ("png", "PNG, 1920 pixels wide", "slide.RenderToImage(options)"), ("html", "One HTML file", "deck.SaveAsHtml(stream)"),
        ];
        return [.. rows.Select(row => new FileData(row.Extension, row.Meaning, row.Call, Math.Max(1, (new FileInfo(Path.Combine(folder, "harbor." + row.Extension)).Length + 512) / 1024)))];
    }

    private SheetData[] Sheet()
    {
        var items = new List<SheetData>();
        using Presentation deck = SlideGallery.NewDeck();
        for (int i = 0; i < GallerySlides.All.Count; i++)
        {
            GallerySlide item = GallerySlides.All[i];
            Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Blank));
            item.Build(slide);
            string name = MarkdownHtml.Slug(item.Name);
            Draw(slide, name);
            items.Add(new SheetData(item.Name, guide(item.Guide), $"slides/{name}.svg", item.Picture, item.Code));
        }

        GalleryMotion.AddTo(deck);
        deck.Save(Path.Combine(output, "files", "gallery.pptx"));
        using FileStream show = File.Create(Path.Combine(output, "files", "gallery.html"));
        _ = deck.SaveAsHtml5(show, new Html5ExportOptions
        {
            Rendering = new RenderOptions { Fonts = _fonts },
            Player = new Html5PlayerOptions { AutoPlay = true, Loop = true },
        });
        // The show at the top of the page begins with the first slide, so the sheet ends with it.
        return [.. items.Skip(1), items[0]];
    }

    private string Agent(Presentation deck)
    {
        Slide slide = deck.Slides[0];
        string Target(string name)
        {
            return string.Create(CultureInfo.InvariantCulture, $"slide:{slide.Id}/shape:{slide.Shapes.Shapes.First(s => s.Name == name).Id}");
        }

        int version = (int)JsonNode.Parse(deck.Describe(new DescribeOptions()).ToJson())!["version"]!;
        string request = $$"""
            {
              "ifMatchVersion": {{version}},
              "ops": [
                { "op": "setText", "target": "{{Target("Title")}}",
                  "text": "By eight, the piers are quiet",
                  "expectText": "The harbor is busiest before seven" },
                { "op": "setBackground", "target": "slide:{{slide.Id}}",
                  "fill": "#3A1A3D" }
              ]
            }
            """;
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, request);
        if (result.Status != ApplyStatus.Applied)
        {
            throw new InvalidOperationException("The operations of the first page were refused: " + string.Join("; ", result.Errors.Select(static e => e.Message)));
        }

        Draw(slide, "harbor-changed");
        return MarkdownHtml.CodeBlock(request, "json");
    }

    private void Draw(Slide slide, string name)
    {
        File.WriteAllText(Path.Combine(output, "slides", name + ".svg"), SlideGallery.Draw(slide, _fonts));
    }
}
