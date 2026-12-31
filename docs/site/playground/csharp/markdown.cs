using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Import.Markdown;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.Themes;
using PowerSharp.Transitions;

// Each ## begins a slide. Write one more, with a list or a table.
const string Text = """
    ---
    title: Bees on the roof
    size: 16:9
    ---

    # Bees on the roof

    What a year with two hives taught us

    ## Before you start

    - Ask the neighbors
    - Find a mentor
      - The local club has a list
    - Order the bees **in winter**

    ## What it costs

    | What | First year | Later |
    |---|--:|--:|
    | Hives and tools | 620 | 40 |
    | Bees | 280 | 0 |
    | Jars | 60 | 60 |

    ## How much honey

    $$
    h = \frac{\text{hives} \times 20}{2}
    $$
    """;

// The look comes from a template: light text on dark violet, with a warm light in a corner.
using var template = Presentation.Create();
SlideMaster master = template.Masters[0];
ThemeColors colors = master.Theme.Colors;
colors.Dark1 = Color("1B1036");
colors.Dark2 = Color("3A1F5C");
colors.Light1 = Color("FFF8F0");
colors.Light2 = Color("FFD9A0");
colors.Accent1 = Color("FF8A5C");
colors.Accent2 = Color("FFD23D");

// A master says which colors of its theme are the text and the background. Here the background is dark.
ColorMap map = master.ColorMap;
(map.Background1, map.Text1) = (ThemeColorSlot.Dark1, ThemeColorSlot.Light1);
(map.Background2, map.Text2) = (ThemeColorSlot.Dark2, ThemeColorSlot.Light2);
master.Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(50), Stop(0, "1B1036"), Stop(62, "4A1D63"), Stop(100, "D9573F")));

ThemeFonts fonts = master.Theme.Fonts;
fonts.Major.Latin = fonts.Major.Latin with { Typeface = "Archivo" };
fonts.Minor.Latin = fonts.Minor.Latin with { Typeface = "Archivo" };

// The layout measures the text, so that a slide with too much of it continues on another one.
MarkdownImportResult result = MarkdownImporter.Import(Text, template, options: new MarkdownImportOptions { Layout = RenderingLayoutServices.Default });
using Presentation deck = result.Presentation!;
foreach (var note in result.Report.Notes)
{
    Console.WriteLine($"Line {note.Line}: {note.Message}");
}

// Markdown says nothing about motion. Each slide pushes the last one away, and its parts float up one after the other.
foreach (Slide slide in deck.Slides)
{
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Left));
    transition.Duration = TimeSpan.FromSeconds(0.7);
    transition.AdvanceAfter = TimeSpan.FromSeconds(4);

    AnimationSequence sequence = slide.GetOrCreateTiming().MainSequence;
    foreach (Shape shape in slide.Shapes.Shapes)
    {
        AnimationEffect effect = sequence.AddEffect(
            shape, EffectPresets.Resolve(AnimationPreset.FloatUp), EffectTrigger.AfterPrevious, new EffectOptions { Duration = TimeSpan.FromSeconds(0.5) });
        // A list comes point by point, and no point waits for a click.
        effect.TextBuild?.ShowByLevel();
    }

    foreach (AnimationEffect effect in sequence.Effects)
    {
        effect.Trigger = EffectTrigger.AfterPrevious;
    }
}

deck.Save("bees.pptx");

static ColorSpec Color(string hex) => ColorSpec.FromHex(hex);

static GradientStop Stop(double percent, string color) => new(Ratio.FromPercent(percent), Color(color));
