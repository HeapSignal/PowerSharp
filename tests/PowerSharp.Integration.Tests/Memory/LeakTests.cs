// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PowerSharp.Conversion;
using PowerSharp.CorpusGen;
using PowerSharp.Import.Markdown;
using PowerSharp.Import.Pdf;
using PowerSharp.Integration.Tests.Reliability;
using PowerSharp.Mcp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Memory;

/// <summary>
/// After its end nothing holds a presentation, its slides, its blobs or a render session (T35.07.05): not a cache of the process, a pool, an event or a thread. Each scenario runs in a method of its
/// own, which gives weak references to what it used, and a collection has to free all of it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[DoNotParallelize] // It forces collections, and one while others work frees less.
[Requirement("NFR-NFR-109")]
[Requirement("TR-NFR-012")]
public sealed class LeakTests
{
    private static readonly Lazy<byte[]> s_pdf = new(static () =>
    {
        using Presentation deck = ReliabilityDecks.Load(SizeClass.S);
        return ReliabilityDecks.Convert(deck, ExportFormat.Pdf, Options());
    });

    public static IEnumerable<object[]> Exports => Enum.GetValues<ExportFormat>().Where(static format => ExportFormats.GetKind(format) != ExportFormatKind.PerSlide).Select(static format => new object[] { format });

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void Load(DocumentFormat format)
    {
        byte[] file = ReliabilityDecks.File(SizeClass.S, format);
        AssertReleased(Scenario(() => Presentation.Load(file, new LoadOptions { Fonts = ReliabilityDecks.Fonts }), static deck =>
        {
            // The text and the pictures of every slide, so that what is read late is there.
            foreach (Slide slide in deck.Slides)
            {
                Assert.IsGreaterThan(0, slide.Shapes.Shapes.Count);
            }

            deck.Save(Stream.Null, DocumentFormat.Pptx);
        }));
    }

    [TestMethod]
    public void Render()
    {
        AssertReleased(Scenario(static () => ReliabilityDecks.Load(SizeClass.S), static deck =>
        {
            foreach (Slide slide in deck.Slides)
            {
                using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 640 }, ReliabilityDecks.Render());
                Assert.AreEqual(640, image.Width);
            }
        }));
    }

    [TestMethod]
    public void RenderSession_AndItsPages()
    {
        AssertReleased(SessionScenario());
    }

    [TestMethod]
    [DynamicData(nameof(Exports))]
    public void Export(ExportFormat format)
    {
        AssertReleased(Scenario(static () => ReliabilityDecks.Load(SizeClass.S), deck => Assert.IsNotEmpty(ReliabilityDecks.Convert(deck, format, Options()))));
    }

    [TestMethod]
    public void Import()
    {
        byte[] pdf = s_pdf.Value;
        AssertReleased(Scenario(static () => Presentation.Create(), deck => Assert.IsNotNull(PdfImporter.ImportPages(deck, pdf))));
        AssertReleased(Scenario(static () => MarkdownImporter.Import("# One\n\n- first\n- second\n\n---\n\n# Two\n").Presentation!, static deck => Assert.AreEqual(2, deck.Slides.Count)));
    }

    [TestMethod]
    public void EndedMcpSession()
    {
        AssertReleased(McpScenario());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] Scenario(Func<Presentation> open, Action<Presentation> use)
    {
        using Presentation deck = open();
        use(deck);
        return [new WeakReference(deck), new WeakReference(deck.Slides), new WeakReference(deck.Slides[0]), new WeakReference(deck.Masters[0]), new WeakReference(deck.Images)];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] SessionScenario()
    {
        using Presentation deck = ReliabilityDecks.Load(SizeClass.S);
        using var session = RenderSession.Create(deck, ReliabilityDecks.Render());
        ScenePage[] pages = [.. session.BuildPages(Rendering.PageSelection.AllSlides)];
        return [new WeakReference(deck), new WeakReference(session), .. pages.Select(static page => new WeakReference(page)), .. pages.Select(static page => new WeakReference(page.DisplayList))];
    }

    // The presentation of a server is not to be seen from outside, so here it is the server and its options.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] McpScenario()
    {
        using var folder = new TestTempDirectory();
        File.WriteAllBytes(folder.GetPath("deck.pptx"), ReliabilityDecks.File(SizeClass.S));
        var input = new Pipe();
        var output = new Pipe();
        var options = new PowerSharpMcpServerOptions { AllowedRoots = [folder.Path] };
        var server = new PowerSharpMcpServer(options);
        var run = Task.Run(() => server.RunAsync(input.Reader.AsStream(), output.Writer.AsStream()));
        using (var reader = new StreamReader(output.Reader.AsStream(), Encoding.UTF8))
        {
            Stream writer = input.Writer.AsStream();
            _ = Call(writer, reader, 1, "open_presentation", "{\"path\":\"deck.pptx\"}");
            _ = Call(writer, reader, 2, "describe_slide", "{\"slide\":\"slide#1\"}");
            _ = Call(writer, reader, 3, "render_slide", "{\"slide\":\"slide#1\"}");
            input.Writer.Complete();
            run.GetAwaiter().GetResult();
        }

        WeakReference[] references = [new WeakReference(server), new WeakReference(options), new WeakReference(input)];
        server.Dispose();
        return references;
    }

    private static JsonElement Call(Stream writer, StreamReader reader, int id, string tool, string arguments)
    {
        string request = "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"method\":\"tools/call\",\"params\":{\"name\":\"" + tool + "\",\"arguments\":" + arguments
            + ",\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientInfo\":{\"name\":\"test\",\"version\":\"1\"},\"io.modelcontextprotocol/clientCapabilities\":{}}}}\n";
        writer.Write(Encoding.UTF8.GetBytes(request));
        writer.Flush();
        while (reader.ReadLine() is { } line)
        {
            var message = JsonElement.Parse(line);
            if (message.TryGetProperty("id", out JsonElement answered) && answered.ValueKind == JsonValueKind.Number && answered.GetInt32() == id)
            {
                JsonElement result = message.GetProperty("result");
                Assert.IsFalse(result.TryGetProperty("isError", out JsonElement failed) && failed.GetBoolean(), line);
                return result;
            }
        }

        throw new InvalidOperationException("The server ended without an answer.");
    }

    private static ConvertOptions Options()
    {
        return new ConvertOptions { Rendering = ReliabilityDecks.Render() };
    }

    // Finalizers and the timers of pools run between two collections, so one is not always enough.
    private static void AssertReleased(WeakReference[] references)
    {
        for (int round = 0; round < 10 && references.Any(static reference => reference.IsAlive); round++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            Thread.Sleep(20);
        }

        object?[] alive = [.. references.Select(static reference => reference.Target).Where(static target => target is not null)];
        Assert.IsEmpty(alive, "Still held: " + string.Join(", ", alive.Select(static target => target!.GetType().Name).Distinct()));
    }
}
