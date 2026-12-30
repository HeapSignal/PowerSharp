// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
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

    public string Write()
    {
        _ = Directory.CreateDirectory(Path.Combine(output, "slides"));
        _ = Directory.CreateDirectory(Path.Combine(output, "files"));
        using Presentation deck = HeroSlide.Build();
        Draw(deck.Slides[0], "harbor");
        string shapes = Picks(deck);
        string files = Files(deck);
        string agent = Agent(deck);
        return $"""
            <main id="content">
            <section class="hero">
            <div class="say"><h1>Make PowerPoint decks in C#</h1>
            <p>PowerSharp creates, reads, edits and draws presentations on Windows, macOS and Linux. It needs no Office, and it is free under the MIT license.</p>
            <p class="actions"><a class="button" href="guides/getting-started.html">Get started</a> <a class="plain" href="api/index.html">Look up a type</a></p></div>
            <div class="editor">
            <figure class="canvas"><div class="slide"><img src="slides/harbor.svg" width="1280" height="720" alt="A slide with the title The harbor is busiest before seven, a column chart of boats by hour, a note and an arrow, on blue.">{shapes}</div><figcaption>Drawn by PowerSharp when this page was built. Choose a shape to find its code.</figcaption></figure>
            <div class="script" tabindex="0" role="group" aria-label="The code that makes the slide">{Code()}</div>
            </div>
            </section>
            <section class="formats"><h2>One deck, every format</h2>
            <p>The slide above, saved by the same library. Open the files and see for yourself.</p>
            {files}
            </section>
            <section class="sorter"><h2>What fits on a slide</h2>
            <p>Nine slides, written in C# and drawn by PowerSharp. There is no picture on any of them: the mountains are shapes, the glow is an effect, the chart keeps its workbook. Take them apart in PowerPoint.</p>
            <ol>{Sheet()}</ol>
            <p class="actions"><a class="button" href="files/gallery.pptx" download>Download the nine slides</a> <span>PPTX, set in the free font Archivo</span></p>
            </section>
            {agent}
            <section class="doors"><h2>Pick up where your work is</h2>
            <ul>
            <li><a href="{guide("docs/guides/cli.md")}">Convert files from a shell</a><span>The <code>powersharp</code> tool converts, checks and compares decks without a line of code.</span></li>
            <li><a href="{guide("docs/guides/template-binding.md")}">Fill a template with data</a><span>Keep the design in PowerPoint and bind text, tables and charts to JSON.</span></li>
            <li><a href="{guide("docs/guides/markdown-to-deck.md")}">Turn Markdown into slides</a><span>Headings become slides, lists and tables find their placeholders.</span></li>
            <li><a href="{guide("docs/guides/deployment-profiles.md")}">Run it on a server</a><span>Trimming, NativeAOT, containers, and limits for files that you do not trust.</span></li>
            </ul></section>
            </main>
            """;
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
    private static string Code()
    {
        var html = new StringBuilder();
        string[] parts = Region("HeroSlide.cs", "hero").Split("//@");
        _ = html.Append(CultureInfo.InvariantCulture, $"<pre><code>{MarkdownHtml.Code(parts[0].Trim(), "csharp")}</code></pre>");
        foreach (string part in parts.Skip(1))
        {
            int end = part.IndexOf('\n', StringComparison.Ordinal);
            _ = html.Append(CultureInfo.InvariantCulture, $"<pre data-shape=\"{part[..end]}\"><code>{MarkdownHtml.Code(part[end..].Trim('\n').TrimEnd(), "csharp")}</code></pre>");
        }

        return html.Append(CultureInfo.InvariantCulture, $"<pre><code>{MarkdownHtml.Code(Region("HeroSlide.cs", "box"), "csharp")}</code></pre>").ToString();
    }

    // A button over each shape, in parts of the slide, so it works at every size and from the keyboard.
    private static string Picks(Presentation deck)
    {
        double width = deck.DeckSize.Width.Emu;
        double height = deck.DeckSize.Height.Emu;
        var html = new StringBuilder();
        foreach (Shape shape in deck.Slides[0].Shapes.Shapes)
        {
            Rect2D box = shape.GetSlideBounds();
            _ = html.Append(CultureInfo.InvariantCulture, $"<button type=\"button\" class=\"pick\" data-shape=\"{shape.Name}\" aria-pressed=\"{(shape.Name == "Chart" ? "true" : "false")}\" aria-label=\"Show the code of: {shape.Name}\" style=\"left:{box.X.Emu / width * 100:0.##}%;top:{box.Y.Emu / height * 100:0.##}%;width:{box.Width.Emu / width * 100:0.##}%;height:{box.Height.Emu / height * 100:0.##}%\"><i></i><i></i><i></i><i></i><i></i><i></i><i></i><i></i></button>");
        }

        return html.ToString();
    }

    private string Files(Presentation deck)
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
        var text = new StringBuilder("<ul>");
        foreach ((string extension, string meaning, string call) in rows)
        {
            long size = new FileInfo(Path.Combine(folder, "harbor." + extension)).Length;
            _ = text.Append(CultureInfo.InvariantCulture, $"<li><a href=\"files/harbor.{extension}\" download><b>.{extension}</b><span>{meaning}</span><code>{MarkdownHtml.Escape(call)}</code><em>{Math.Max(1, (size + 512) / 1024)} KB</em></a></li>");
        }

        return text.Append("</ul>").ToString();
    }

    private string Sheet()
    {
        var html = new StringBuilder();
        using Presentation deck = SlideGallery.NewDeck();
        for (int i = 0; i < GallerySlides.All.Count; i++)
        {
            GallerySlide item = GallerySlides.All[i];
            Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Blank));
            item.Build(slide);
            string name = MarkdownHtml.Slug(item.Name);
            Draw(slide, name);
            _ = html.Append(CultureInfo.InvariantCulture, $"<li><a href=\"{guide(item.Guide)}\"><img src=\"slides/{name}.svg\" width=\"1280\" height=\"720\" alt=\"{MarkdownHtml.Escape(item.Picture)}\" loading=\"lazy\"><b>{MarkdownHtml.Escape(item.Name)}</b></a><code>{MarkdownHtml.Escape(item.Code)}</code></li>");
        }

        deck.Save(Path.Combine(output, "files", "gallery.pptx"));
        return html.ToString();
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
                { "op": "setFill", "targets": ["{{Target("Note")}}"],
                  "fill": "accent5" }
              ]
            }
            """;
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, request);
        if (result.Status != ApplyStatus.Applied)
        {
            throw new InvalidOperationException("The operations of the first page were refused: " + string.Join("; ", result.Errors.Select(static e => e.Message)));
        }

        Draw(slide, "harbor-changed");
        return $"""
            <section class="agents"><div class="say"><h2>A model edits the deck, the library checks the edit</h2>
            <p>An agent reads a deck as compact JSON, sends a batch of operations, and gets a picture back to look at. A batch is applied completely or not at all, and it is refused when the deck has changed since the agent read it.</p>
            <p>The slide on the right is the slide from the top of this page after this request.</p>
            <p><a href="{guide("docs/guides/agents.md")}">Let an agent edit a deck</a></p></div>
            {MarkdownHtml.CodeBlock(request, "json")}
            <figure class="canvas"><img src="slides/harbor-changed.svg" width="1280" height="720" alt="The same slide with a new title and a new color behind the note." loading="lazy"></figure>
            </section>
            """;
    }

    private void Draw(Slide slide, string name)
    {
        File.WriteAllText(Path.Combine(output, "slides", name + ".svg"), SlideGallery.Draw(slide, _fonts));
    }
}
