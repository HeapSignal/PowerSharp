// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Conversion;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Operations;
using PowerSharp.Import.Pdf.Operations;
using PowerSharp.Media;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Spreadsheets;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Decks that the operations of the agent interface make, with ordinary and with unusual arguments that the schemas allow: <c>OperationDecks.json</c> has for each deck its steps. A step is an
/// operation, a list of operations that are applied together, or a command: <c>slide name [type]</c> adds a slide, <c>save</c> saves and loads the deck, <c>legacyDiagram</c> starts anew with a deck that has a diagram of PowerPoint 2003, <c>masters</c> names the masters m1, m2 and so on, <c>undo</c> and <c>redo</c>.
/// What <c>as</c> names can be used in every later step. <see cref="OperationDeckTests"/> fails for an operation that has no case here.
/// </summary>
internal static partial class OperationDecks
{
    /// <summary>The prefix of decks that stay out of PowerPoint, because it asks a question about what they hold: passwords, macros, controls and files outside of the deck.</summary>
    public const string LocalPrefix = "local-";

    private const string Secret = "Only-For-Tests-7";

    private static readonly Lazy<OperationEngine> s_engine = new(static () => new OperationEngine(new OperationRegistryBuilder().AddCore().Add(HtmlImportOperationModule.Instance).Add(PdfImportOperationModule.Instance).Build()));

    private static readonly Lazy<JsonObject> s_steps = new(static () => JsonNode.Parse(FeatureDecks.Resource("OperationDecks.json"))!.AsObject());

    private static readonly Lazy<string> s_font = new(static () => "data:font/ttf;base64," + Convert.ToBase64String(MetricTestFont.Create("Odd Font")));

    private static readonly Lazy<Dictionary<string, byte[]>> s_files = new(Files);

    /// <summary>Gets the names of the decks.</summary>
    public static IEnumerable<string> Names => s_steps.Value.Select(static pair => pair.Key);

    /// <summary>Gets the registry with all operations.</summary>
    public static OperationRegistry Registry => s_engine.Value.Registry;

    /// <summary>Counts the steps of each operation in all decks.</summary>
    public static Dictionary<string, int> CountOperations()
    {
        return s_steps.Value.SelectMany(static pair => pair.Value!.AsArray()).SelectMany(static step => step is JsonArray batch ? batch.AsEnumerable() : [step])
            .Where(static step => step is JsonObject).CountBy(static step => (string)step!["op"]!, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);
    }

    /// <summary>Makes a deck.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="undoes">Whether each step is undone and done again.</param>
    /// <returns>The package, the same deck after further edits, and the steps that were refused.</returns>
    public static OperationDeck Build(string name, bool undoes)
    {
        using var run = new Run(name, undoes);
        foreach (JsonNode? step in s_steps.Value[name]!.AsArray())
        {
            run.Do(step!);
        }

        return new OperationDeck(run.Save(), [.. run.Refused]);
    }

    /// <summary>Edits a deck as a person does after an agent: each slide is duplicated, the shapes of the copy are grouped, it gets another layout, a shape is deleted, and the theme and the size change.</summary>
    /// <param name="content">The deck.</param>
    /// <returns>The package.</returns>
    public static byte[] EditFurther(byte[] content)
    {
        using var run = new Run(content);
        string[] slides = [.. run.Slides()];
        foreach (string slide in slides)
        {
            string? copy = run.Try($$$"""{"op":"duplicateSlide","slide":"{{{slide}}}"}""");
            if (copy is null)
            {
                continue;
            }

            string[] shapes = [.. run.Shapes(copy)];
            foreach (string shape in shapes)
            {
                _ = run.Try($$$"""{"op":"duplicateShape","target":"{{{shape}}}"}""");
            }

            string? group = shapes.Length < 2 ? null : run.Try(new JsonObject { ["op"] = "group", ["targets"] = new JsonArray([.. shapes.Select(static shape => (JsonNode)shape)]) }.ToJsonString());
            _ = group is null ? null : run.Try($$$"""{"op":"duplicateShape","target":"{{{group}}}"}""");
            _ = run.Try($$$"""{"op":"applyLayout","slides":["{{{copy}}}"],"layout":{"type":"titleOnly"}}""");
            _ = shapes.Length == 0 ? null : run.Try($$$"""{"op":"deleteElement","targets":["{{{shapes[0]}}}"]}""");
            _ = group is null ? null : run.Try($$$"""{"op":"ungroup","target":"{{{group}}}"}""");
        }

        _ = run.Try("""{"op":"applyTheme","theme":{"builtIn":"Office"}}""");
        _ = run.Try("""{"op":"setSlideSize","preset":"a4","orientation":"portrait","scaling":"ensureFit"}""");
        run.Do("save");
        foreach (string slide in slides.Where(static (_, index) => index % 2 == 1))
        {
            _ = run.Try($$$"""{"op":"deleteSlide","slides":["{{{slide}}}"]}""");
            run.Do("undo");
            run.Do("redo");
        }

        _ = run.Try($$$"""{"op":"moveSlide","slides":["{{{slides[0]}}}"],"position":1}""");
        return run.Save();
    }

    /// <summary>Loads a deck; the ones with a password have the one of the tests.</summary>
    /// <param name="content">The package.</param>
    public static Presentation Load(byte[] content)
    {
        return Presentation.Load(content, new LoadOptions { EnableHistory = true, TimeProvider = new TestClock() });
    }

    /// <summary>Saves a deck, in the format with macros when it has some.</summary>
    /// <param name="deck">The deck.</param>
    public static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, deck.MacroProject is not null ? DocumentFormat.Pptm : DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });
        return output.ToArray();
    }

    private static Dictionary<string, byte[]> Files()
    {
        return new(StringComparer.Ordinal)
        {
            ["photo.png"] = FeatureDecks.Png(400, 300),
            ["tiny.png"] = FeatureDecks.Png(1, 1),
            ["glass.png"] = FeatureDecks.Png(120, 90, isGlass: true),
            ["drawing.svg"] = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"200\" height=\"100\"><rect width=\"50%\" height=\"100%\" fill=\"#C05000\"/><circle cx=\"150\" cy=\"50\" r=\"40\"/></svg>"u8.ToArray(),
            ["clip.mp4"] = FeatureDecks.Resource("tiny.mp4"),
            ["clip.mp3"] = FeatureDecks.Resource("tiny.mp3"),
            ["clip.wav"] = FeatureDecks.Wave(),
            ["cube.glb"] = FeatureDecks.Cube(),
            ["words.vtt"] = "WEBVTT\n\n00:00.000 --> 00:00.500\nHello & <b>welcome</b>\n"u8.ToArray(),
            ["words.srt"] = "1\n00:00:00,000 --> 00:00:00,500\nHello\n"u8.ToArray(),
            ["notes.txt"] = "Hello from a text file.\r\n"u8.ToArray(),
            ["book.xlsx"] = FeatureDecks.Workbook(),
            ["chart.xlsx"] = DrawingPackages.OneChart(DrawingPackages.BarChart()),
            ["report.pdf"] = Report(),
        };
    }

    // One shape in the middle that the others of the drawing in VML belong to.
    private static byte[] LegacyDiagram()
    {
        const string Frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Team\" descr=\"Who\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"1000000\" y=\"2000000\"/><a:ext cx=\"4000000\" cy=\"2000000\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\"><com:legacyDrawing xmlns:com=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\" spid=\"_x0000_s1026\"/></a:graphicData></a:graphic></p:graphicFrame>";
        string boxes = string.Concat(Enumerable.Range(1028, 3).Select(static id => string.Create(CultureInfo.InvariantCulture,
            $"<v:rect id=\"_s{id}\" o:spid=\"_x0000_s{id}\" o:dgmnodekind=\"0\" style=\"left:{(id - 1028) * 900};top:0;width:500;height:300\"><v:textbox><div>N{id}</div></v:textbox></v:rect>")));
        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\"><v:group id=\"_x0000_s1026\" editas=\"cycle\" coordsize=\"4000,2000\">" + boxes + "</v:group></xml>";
        return ObjectDecks.WithShapes(
            ObjectDecks.Plain(out _, out _),
            Frame,
            ObjectDecks.Relationship("rIdVml", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing", "../drawings/vmlDrawing1.vml"),
            ("ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing)));
    }

    private static byte[] Report()
    {
        using var deck = Presentation.Load(FeatureDecks.Build("text-paragraphs"));
        while (deck.Slides.Count > 2)
        {
            deck.Slides.RemoveAt(2);
        }

        using var output = new MemoryStream();
        _ = Converter.Convert(deck, output, ExportFormat.Pdf);
        return output.ToArray();
    }

    [GeneratedRegex(@"\$([a-z][a-z0-9]*)")]
    private static partial Regex Alias();

    /// <summary>One deck while its steps are applied.</summary>
    private sealed class Run : IDisposable, ISecretProvider, ICertificateProvider, ICaptionGenerator
    {
        private readonly string _name;
        private readonly bool _undoes;
        private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Presentation> _sources = new(StringComparer.Ordinal);
        private readonly ApplyOptions _options;
        private Presentation _deck;

        public Run(string name, bool undoes)
        {
            _name = name;
            _undoes = undoes;
            _deck = Presentation.Create(new CreateOptions { EnableHistory = true, TimeProvider = new TestClock() });
            _sources["other"] = Presentation.Load(FeatureDecks.Build("layouts-dark"));
            _sources["third"] = Presentation.Load(FeatureDecks.Build("shapes-effects"));
            _options = new ApplyOptions
            {
                Lint = false,
                Layout = RenderingLayoutServices.Default,
                Secrets = this,
                Certificates = this,
                SourceDecks = _sources,
                Resources = ResourceResolvers.Callback(static (request, _) => ValueTask.FromResult<ResourceResolution>(
                    s_files.Value.TryGetValue(request.Target, out byte[]? bytes) ? new ResourceResolution.Provided(ResourceContent.FromBytes(bytes, null)) : new ResourceResolution.NotFound())),
            };
            Do("slide first");
            Do(JsonNode.Parse($$$"""{"op":"addShape","parent":"$first","kind":"textBox","bounds":{"x":"3in","y":"3in","width":"7in","height":"1in"},"text":"{{{name}}}"}""")!);
        }

        public Run(byte[] content)
            : this(string.Empty, false)
        {
            _deck.Dispose();
            _deck = Load(content);
        }

        public List<string> Refused { get; } = [];

        public void Dispose()
        {
            _deck.Dispose();
            foreach (Presentation source in _sources.Values)
            {
                source.Dispose();
            }
        }

        public SecretValue? GetSecret(string reference)
        {
            return SecretValue.FromChars(Secret);
        }

        public X509Certificate2? GetCertificate(string reference)
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=PowerSharp test signer", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
            return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        }

        public ValueTask<string> GenerateWebVttAsync(Stream media, string contentType, CaptionGenerationRequest request, CancellationToken ct)
        {
            return ValueTask.FromResult(Encoding.UTF8.GetString(s_files.Value["words.vtt"]));
        }

        public void Do(JsonNode step)
        {
            if (step is not JsonValue command)
            {
                _ = Apply(step, isExpected: true);
                return;
            }

            string[] words = command.GetValue<string>().Split(' ');
            switch (words[0])
            {
                case "slide":
                    _ = Apply(new JsonObject { ["op"] = "addSlide", ["layout"] = new JsonObject { ["type"] = words.Length > 2 ? words[2] : "blank" }, ["as"] = words[1] }, isExpected: true);
                    break;
                case "save":
                    byte[] saved = Save();
                    _deck.Dispose();
                    _deck = Load(saved);
                    break;
                case "legacyDiagram":
                    _deck.Dispose();
                    _deck = Load(LegacyDiagram());
                    break;
                case "masters":
                    for (int i = 0; i < _deck.Masters.Count; i++)
                    {
                        _aliases["m" + (i + 1).ToString(CultureInfo.InvariantCulture)] = ElementRef.Of(_deck.Masters[i]).ToString();
                    }

                    break;
                case "undo":
                    _ = _deck.History!.CanUndo && _deck.History.Undo() is not null;
                    break;
                case "redo":
                    _ = _deck.History!.CanRedo && _deck.History.Redo() is not null;
                    break;
                default:
                    throw new InvalidOperationException("There is no command " + words[0] + ".");
            }
        }

        public string? Try(string operation)
        {
            return Apply(JsonNode.Parse(operation)!, isExpected: false);
        }

        public IEnumerable<string> Slides()
        {
            return View()["slides"]!.AsArray().Select(static slide => (string)slide!["ref"]!);
        }

        public IEnumerable<string> Shapes(string slide)
        {
            return View()["slides"]!.AsArray().Single(one => (string)one!["ref"]! == slide)!["shapes"] is JsonArray shapes ? shapes.Select(static shape => (string)shape!["ref"]!) : [];
        }

        public byte[] Save()
        {
            return OperationDecks.Save(_deck);
        }

        private JsonNode View()
        {
            return JsonNode.Parse(_deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson())!["deck"]!;
        }

        // Gives the ref of what the last operation made.
        private string? Apply(JsonNode step, bool isExpected)
        {
            _deck.CaptionGenerator = this;

            // A font is given as data.
            string json = Alias().Replace(step.ToJsonString(), match => _aliases.GetValueOrDefault(match.Groups[1].Value, match.Value)).Replace("font.ttf", s_font.Value, StringComparison.Ordinal);
            JsonArray operations = JsonNode.Parse(json) is JsonArray batch ? batch : [JsonNode.Parse(json)];
            ApplyResult result;
            try
            {
                RequestReadResult read = RequestReader.Read(new JsonObject { ["ops"] = operations }.ToJsonString(), Registry);
                if (read.Request is not { } request)
                {
                    return Refuse(json, read.Errors.Select(static error => error.ToString()), isExpected);
                }

                result = s_engine.Value.Apply(_deck, request.Operations, _options);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Refused.Add(json + "\n  " + exception);
                return null;
            }

            if (!result.Succeeded)
            {
                return Refuse(json, result.Errors.Select(static error => error.ToString()), isExpected);
            }

            for (int i = 0; i < operations.Count; i++)
            {
                if ((string?)operations[i]!["as"] is { } alias && result.Operations[i].Created is [{ } made, ..])
                {
                    _aliases[alias] = made.ToString();
                }
            }

            if (_undoes && _deck.History!.CanUndo && result.VersionAfter != result.VersionBefore)
            {
                _ = _deck.History.Undo();
                _ = _deck.History.Redo();
            }

            return result.Operations[^1].Created is [{ } last, ..] ? last.ToString() : null;
        }

        private string? Refuse(string json, IEnumerable<string?> errors, bool isExpected)
        {
            if (isExpected)
            {
                Refused.Add(_name + ": " + json + "\n  " + string.Join("\n  ", errors));
            }

            return null;
        }
    }
}

/// <summary>A deck that operations made.</summary>
/// <param name="Content">The package.</param>
/// <param name="Refused">The steps that were refused, with the reasons.</param>
internal sealed record OperationDeck(byte[] Content, IReadOnlyList<string> Refused);
