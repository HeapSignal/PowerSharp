// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Formatting;
using PowerSharp.Import.Markdown;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.Themes;
using PowerSharp.Transitions;

namespace PowerSharp.DocsPlayground;

/// <summary>
/// Makes slides from an input in the current folder. The playground runs it in the browser, and tools/DocsSite runs it with every example while the site is built, so an example that no longer works
/// fails the build.
/// </summary>
internal sealed class Workbench(IReadOnlyList<ReadOnlyMemory<byte>> fonts) : IDisposable
{
    /// <summary>The deck that the operations and the Markdown document make.</summary>
    public const string DeckName = "deck.pptx";

    /// <summary>The folder with the fonts, for code that draws.</summary>
    public const string FontFolder = "fonts";

    private const int LongestOutput = 20_000;

    private readonly FontOptions _fonts = new()
    {
        Sources = new FontSourceSet { MemoryFonts = [.. fonts], IncludeSystemFonts = false },
        DefaultRegularFont = "Archivo",
        DefaultEastAsianFont = "Archivo",
        DefaultSymbolFont = "Archivo",
    };

    private Presentation? _deck;

    /// <summary>The deck that is shown: the last one that was saved, or none.</summary>
    public Presentation? Deck => _deck;

    private static readonly Guid s_seed = new(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);

    /// <summary>Runs C# code. What it writes to the console is the output, and the deck that it saves is shown.</summary>
    public async Task<Outcome> RunCodeAsync(string code, Compiler compiler)
    {
        WriteFonts();
        HashSet<string> before = [.. Files()];
        TextWriter console = Console.Out;
        using var written = new ShortWriter(LongestOutput);
        IReadOnlyList<Problem> problems;
        Console.SetOut(written);
        try
        {
            problems = await compiler.RunAsync(code);
        }
        finally
        {
            Console.SetOut(console);
        }

        return Show([.. Files().Where(file => !before.Contains(file))], problems, written.ToString());
    }

    /// <summary>A new presentation. The keys of the nodes of its diagrams are the same each time, so that a batch can name them.</summary>
    public static Presentation NewDeck()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    /// <summary>Applies a batch of JSON operations to a deck, or to a new one, and saves it.</summary>
    public Outcome Apply(string operations, string? deckFile)
    {
        using Presentation deck = deckFile is null ? NewDeck() : Presentation.Load(deckFile);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, operations, new RequestLimits { MaxOperations = 5_000 });
        deck.Save(DeckName);
        return Show([DeckName], [.. result.Errors.Select(static e => new Problem("error", e.Code, e.Message, Operation: (e.OperationIndex ?? -1) + 1))], result.ToJson(OperationRegistry.Core));
    }

    /// <summary>Makes a deck from a Markdown document.</summary>
    public Outcome Import(string markdown)
    {
        using Presentation template = NewTemplate();
        MarkdownImportResult result = MarkdownImporter.Import(markdown, template, options: new MarkdownImportOptions { Layout = RenderingLayoutServices.Default });
        using Presentation deck = result.Presentation ?? throw new InvalidOperationException("The document makes no deck.");
        AddMotion(deck);
        deck.Save(DeckName);
        return Show([DeckName], [.. result.Report.Notes.Select(static n => new Problem("warning", "", n.Message, n.Line))], "");
    }

    // A document says nothing about motion, so each slide pushes the last one away and its parts come in one after the other.
    private static void AddMotion(Presentation deck)
    {
        foreach (Slide slide in deck.Slides)
        {
            SlideTransition transition = slide.GetOrCreateTransition();
            transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Left));
            transition.Duration = TimeSpan.FromMilliseconds(700);
            transition.AdvanceAfter = TimeSpan.FromSeconds(4);
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(AnimationPreset.FloatUp, effectClass: EffectClass.Entrance), EffectTrigger.AfterPrevious, new EffectOptions { Duration = TimeSpan.FromMilliseconds(500) });
                effect.TextBuild?.ShowByLevel();
            }

            foreach (AnimationEffect effect in slide.Timing?.MainSequence.Effects ?? [])
            {
                effect.Trigger = EffectTrigger.AfterPrevious;
            }
        }
    }

    /// <summary>Draws a slide of the deck that is shown, the first being 0, with outlines for its text.</summary>
    public string Draw(int slide)
    {
        Presentation deck = _deck ?? throw new InvalidOperationException("There is no deck.");
        return deck.Slides[slide].ToSvgString(SvgExportOptions.Wysiwyg with { CoordinateDecimals = 2, Rendering = new RenderOptions { Fonts = _fonts } });
    }

    /// <summary>Writes the deck that is shown as a page that plays it, with its animations and transitions. It starts by itself and begins again after the last slide.</summary>
    public void Play(Stream page)
    {
        Presentation deck = _deck ?? throw new InvalidOperationException("There is no deck.");
        _ = deck.SaveAsHtml5(page, new Html5ExportOptions
        {
            Player = new Html5PlayerOptions { AutoPlay = true, Loop = true, HashNavigation = false },
            Rendering = new RenderOptions { Fonts = _fonts },
        });
    }

    public void Dispose()
    {
        _deck?.Dispose();
        _deck = null;
    }

    // The look of the decks that come from Markdown: light text on dark violet, with a warm light in a corner.
    private static Presentation NewTemplate()
    {
        var template = Presentation.Create();
        Theme theme = template.Masters[0].Theme;
        ThemeColors colors = theme.Colors;
        colors.Dark1 = ColorSpec.FromHex("1B1036");
        colors.Dark2 = ColorSpec.FromHex("3A1F5C");
        colors.Light1 = ColorSpec.FromHex("FFF8F0");
        colors.Light2 = ColorSpec.FromHex("FFD9A0");
        colors.Accent1 = ColorSpec.FromHex("FF8A5C");
        colors.Accent2 = ColorSpec.FromHex("FFD23D");
        // The slides are dark because the master says so. The dark colors of the theme stay the dark ones, so what brings light cells, such as a table, has dark text on them.
        ColorMap map = template.Masters[0].ColorMap;
        (map.Background1, map.Text1, map.Background2, map.Text2) = (ThemeColorSlot.Dark1, ThemeColorSlot.Light1, ThemeColorSlot.Dark2, ThemeColorSlot.Light2);
        theme.Fonts.Major.Latin = theme.Fonts.Major.Latin with { Typeface = "Archivo" };
        theme.Fonts.Minor.Latin = theme.Fonts.Minor.Latin with { Typeface = "Archivo" };
        template.Masters[0].Background.SetFill(Fill.LinearGradient(
            Angle.FromDegrees(50),
            new GradientStop(Ratio.Zero, ColorSpec.FromHex("1B1036")),
            new GradientStop(Ratio.FromPercent(62), ColorSpec.FromHex("4A1D63")),
            new GradientStop(Ratio.One, ColorSpec.FromHex("D9573F"))));
        return template;
    }

    // Code that draws needs font files, and a browser has none.
    private void WriteFonts()
    {
        _ = Directory.CreateDirectory(FontFolder);
        for (int i = 0; i < fonts.Count; i++)
        {
            File.WriteAllBytes(Path.Combine(FontFolder, $"{i}.ttf"), fonts[i].ToArray());
        }
    }

    private static IEnumerable<string> Files()
    {
        return Directory.EnumerateFiles(".").Select(static file => Path.GetFileName(file)).Order(StringComparer.Ordinal);
    }

    private Outcome Show(IReadOnlyList<string> files, IReadOnlyList<Problem> problems, string output)
    {
        Dispose();
        // The last one that was saved, when there are more.
        string? shown = files.Where(static f => Path.GetExtension(f).ToLowerInvariant() is ".pptx" or ".ppt" or ".odp").OrderBy(File.GetLastWriteTimeUtc).LastOrDefault();
        try
        {
            // From the memory, because an open deck keeps its file open, and the folder is emptied before the next run.
            _deck = shown is null ? null : Presentation.Load(new MemoryStream(File.ReadAllBytes(shown)), new LoadOptions { Fonts = _fonts });
        }
        catch (PowerSharpException error)
        {
            problems = [.. problems, new Problem("error", "", $"{shown} cannot be opened: {error.Message}")];
            shown = null;
        }

        return new Outcome { Problems = problems, Output = output, Files = files, Deck = shown, Slides = [.. _deck?.Slides.Select(static s => (s.GetTitle() ?? "").ReplaceLineEndings(" ")) ?? []], IsShow = _deck is not null && (_deck.Slides.Count > 1 || _deck.Slides.Any(static s => s.Timing is not null)) };
    }

    /// <summary>Keeps the beginning of what is written, so a loop that writes without an end does not fill the memory.</summary>
    private sealed class ShortWriter(int longest) : StringWriter(System.Globalization.CultureInfo.InvariantCulture)
    {
        public override void Write(char value)
        {
            StringBuilder text = GetStringBuilder();
            if (text.Length < longest)
            {
                base.Write(value);
            }
            else if (text.Length == longest)
            {
                base.Write("…");
            }
        }

        public override void Write(char[] buffer, int index, int count)
        {
            Write(buffer.AsSpan(index, count));
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            foreach (char c in buffer)
            {
                Write(c);
            }
        }

        public override void Write(string? value)
        {
            int room = longest - GetStringBuilder().Length;
            if (value is null || value.Length <= room)
            {
                base.Write(value);
            }
            else if (room >= 0)
            {
                base.Write(string.Concat(value.AsSpan(0, room), "…"));
            }
        }
    }
}
