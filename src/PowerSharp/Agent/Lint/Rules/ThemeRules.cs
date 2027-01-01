// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.AgentInterface.Operations.Themes;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The theme rules PSL0801 to PSL0806 (spec 08 section 12.3): contrast of the theme pairs, accents that look alike, scripts without a
/// theme font, literal colors near a theme color, several themes in one deck and theme overrides.
/// </summary>
internal static class ThemeRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new ContrastRule(), new AccentRule(), new ScriptFontRule(), new LiteralColorRule(), new MultipleThemesRule(), new OverrideRule(),
    ]);

    private static string Hex(ColorF color)
    {
        static int Channel(float value)
        {
            return (int)Math.Round(Math.Clamp(value, 0f, 1f) * 255f, MidpointRounding.AwayFromZero);
        }

        return string.Create(CultureInfo.InvariantCulture, $"#{Channel(color.R):X2}{Channel(color.G):X2}{Channel(color.B):X2}");
    }

    private static string SlotName(ThemeColorSlot slot)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(slot.ToString());
    }

    // The colors object of setThemeColors; the values are hex colors, which need no escaping.
    private static ThemeColorsJson ColorsJson(IEnumerable<(ThemeColorSlot Slot, string Hex)> colors)
    {
        var json = new StringBuilder("{");
        foreach ((ThemeColorSlot slot, string hex) in colors)
        {
            _ = json.Append(json.Length > 1 ? "," : string.Empty).Append('"').Append(SlotName(slot)).Append("\":\"").Append(hex).Append('"');
        }

        return new ThemeColorsJson(JsonElement.Parse(json.Append('}').ToString()));
    }

    private static string RefOf(SlideBase page)
    {
        return ElementRef.Of(page).ToString();
    }

    private sealed class ContrastRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL0801", LintRuleTarget.Deck, [new LintThreshold("minRatio", 4.5, 1, 21, "The smallest contrast ratio of a text color of the theme to its background color.")]);

        public void Check(LintContext context)
        {
            double minimum = context.GetThreshold("minRatio");
            foreach (SlideMaster master in context.Presentation.Masters)
            {
                EffectiveTheme theme = master.GetEffectiveTheme();
                // The theme's copy: the getter of the master would create its map, and a lint rule must not change the model.
                ColorMap map = theme.ColorMap;
                Check("tx1/bg1", map.Text1, map.Background1);
                Check("tx2/bg2", map.Text2, map.Background2);

                void Check(string pair, ThemeColorSlot textSlot, ThemeColorSlot backgroundSlot)
                {
                    ColorF text = theme.Resolve(theme.Colors[textSlot]);
                    ColorF background = theme.Resolve(theme.Colors[backgroundSlot]);
                    double ratio = ColorMetrics.ContrastRatio(text, background);
                    if (ratio >= minimum)
                    {
                        return;
                    }

                    // A little above the limit, so that the rounding to whole color steps does not fall below it.
                    ColorF adjusted = ColorMetrics.AdjustForContrast(text, background, Math.Min(minimum + 0.1, 21));
                    DeckOperation[] fix = ColorMetrics.ContrastRatio(adjusted, background) >= minimum
                        ? [new SetThemeColorsOperation { Master = RefOf(master), Colors = ColorsJson([(textSlot, Hex(adjusted))]) }]
                        : [];
                    context.Report(
                        ElementRef.Of(master), "The pair {pair} has a contrast of {ratio}:1.", [new LintValue("pair", pair), new LintValue("ratio", Math.Round(ratio, 2))], fix);
                }
            }
        }
    }

    private sealed class AccentRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL0802", LintRuleTarget.Deck, [new LintThreshold("minDeltaE", 10, 0, 100, "The smallest CIEDE2000 distance between two accent colors.")]);

        public void Check(LintContext context)
        {
            double minimum = context.GetThreshold("minDeltaE");
            foreach (SlideMaster master in context.Presentation.Masters)
            {
                EffectiveTheme theme = master.GetEffectiveTheme();
                ColorF[] accents = [.. Enumerable.Range((int)ThemeColorSlot.Accent1, 6).Select(slot => theme.Resolve(theme.Colors[(ThemeColorSlot)slot]))];
                for (int i = 0; i < accents.Length; i++)
                {
                    for (int j = i + 1; j < accents.Length; j++)
                    {
                        double distance = ColorMetrics.DeltaE2000(accents[i], accents[j]);
                        if (distance < minimum)
                        {
                            context.Report(
                                ElementRef.Of(master), "accent{first} and accent{second} differ by {distance}.",
                                [new LintValue("first", i + 1), new LintValue("second", j + 1), new LintValue("distance", Math.Round(distance, 2))]);
                        }
                    }
                }
            }
        }
    }

    private sealed class ScriptFontRule : ILintRule
    {
        // The first character of the block Hebrew. Every script that ScriptOf knows lies behind it.
        private const char FirstWithScript = '\u0590';

        public LintRuleDescriptor Descriptor { get; } = new("PSL0803", LintRuleTarget.Slide);

        private static bool HasScript(Shape shape)
        {
            foreach (TextBody body in ContentRules.Bodies(shape))
            {
                foreach (Paragraph paragraph in body.ParagraphNodes)
                {
                    foreach (InlineItem item in paragraph.ItemNodes)
                    {
                        string? text = (item as Run)?.Text ?? (item as TextField)?.CachedText;
                        if (text.AsSpan().IndexOfAnyInRange(FirstWithScript, char.MaxValue) >= 0)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (slide.Layout?.Master is not { } master || !ElementRef.TryOf(slide, out ElementRef? slideRef))
            {
                return;
            }

            EffectiveTheme theme = slide.GetEffectiveTheme();
            var reported = new HashSet<(bool Major, string Script)>();
            foreach (Shape shape in BrandContent.Shapes(context, slide))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (!HasScript(shape))
                {
                    continue;
                }

                ElementRef shapeRef = shape.Id == 0 ? slideRef : slideRef.Append(RefStep.Shape(shape.Id));
                foreach ((string text, InlineItem item) in BrandContent.Items(shape))
                {
                    if (text.AsSpan().IndexOfAnyInRange(FirstWithScript, char.MaxValue) < 0)
                    {
                        continue;
                    }

                    EffectiveRunProperties run = BrandContent.EffectiveOf(item);
                    foreach (Rune rune in text.EnumerateRunes())
                    {
                        if (ScriptOf(rune.Value, run.Language, run.AlternateLanguage) is not { } script)
                        {
                            continue;
                        }

                        ThemeFontRef? reference = (script.EastAsian ? run.EastAsian : run.ComplexScript)?.ThemeReference;
                        if (reference is not { } themed || theme.ResolveTypeface(themed, script.Code) is not null)
                        {
                            continue;
                        }

                        bool major = themed is ThemeFontRef.MajorEastAsian or ThemeFontRef.MajorComplexScript;
                        if (!reported.Add((major, script.Code)))
                        {
                            continue;
                        }

                        var set = new ThemeFontSetJson
                        {
                            Scripts = new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                [script.Code] = script.EastAsian ? FontOptions.Default.DefaultEastAsianFont : FontOptions.Default.DefaultLatinFont,
                            },
                        };
                        // An override of the fonts on the way to the slide would hide a change of the master.
                        DeckOperation[] fix = slide.ThemeOverride?.Fonts is null && slide.Layout.ThemeOverride?.Fonts is null
                            ? [new SetThemeFontsOperation { Master = RefOf(master), Major = major ? set : null, Minor = major ? null : set }]
                            : [];
                        context.Report(
                            BrandContent.RefOf(item, shapeRef), "The theme has no {collection} font for the script {script}.",
                            [new LintValue("collection", major ? "major" : "minor"), new LintValue("script", script.Code)], fix);
                    }
                }
            }
        }

        private static (string Code, bool EastAsian)? ScriptOf(int codePoint, string? language, string? alternateLanguage)
        {
            UnicodeScript script = CoreUnicode.GetScript(codePoint);
            switch (script)
            {
                case UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Hangul or UnicodeScript.Han:
                    return (ThemeScripts.CodeOf(FontSlot.EastAsian, script, language, alternateLanguage)!, true);
                case UnicodeScript.Arabic:
                    return ("Arab", false);
                case UnicodeScript.Hebrew:
                    return ("Hebr", false);
                case UnicodeScript.Thai:
                    return ("Thai", false);
                case UnicodeScript.Devanagari:
                    return ("Deva", false);
                case UnicodeScript.Bengali:
                    return ("Beng", false);
                case UnicodeScript.Tamil:
                    return ("Taml", false);
                case UnicodeScript.Khmer:
                    return ("Khmr", false);
                case UnicodeScript.Lao:
                    return ("Laoo", false);
                default:
                    return null;
            }
        }
    }

    private sealed class LiteralColorRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL0804", LintRuleTarget.Slide,
            [new LintThreshold("maxDeltaE", ConvertColorsOps.DefaultMaxDeltaE, 0, 10, "The largest CIEDE2000 distance at which a literal color counts as a color of the theme.")]);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            if (!ElementRef.TryOf(slide, out ElementRef? slideRef))
            {
                return;
            }

            double limit = context.GetThreshold("maxDeltaE");
            var converter = new ThemeColorConverter(slide.GetEffectiveTheme(), limit);
            foreach (Shape shape in BrandContent.Shapes(context, slide))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (shape.Id != 0 && HasLiteral(converter, shape, slideRef))
                {
                    ElementRef reference = slideRef.Append(RefStep.Shape(shape.Id));
                    context.Report(
                        reference, "The shape has literal colors that are theme colors.", null,
                        [
                            new ConvertColorsToThemeOperation
                            {
                                Scope = new PreservedContentScopeJson { Refs = [reference.ToString()] },
                                MaxDeltaE = limit == ConvertColorsOps.DefaultMaxDeltaE ? null : limit,
                            },
                        ]);
                }
            }
        }

        private static bool HasLiteral(ThemeColorConverter converter, Shape shape, ElementRef slideRef)
        {
            (Fill? fill, LineProperties? line) = shape switch
            {
                VectorShape auto => (auto.FormatOrNull?.Fill, auto.FormatOrNull?.Line),
                Connector connector => (connector.FormatOrNull?.Fill, connector.FormatOrNull?.Line),
                PictureShape picture => (picture.FormatOrNull?.Fill, picture.FormatOrNull?.Line),
                _ => (null, null),
            };
            return converter.Convert(fill) is not null
                || converter.Convert(line?.Fill) is not null
                || (shape is Table table && table.Rows.Any(row => row.Cells.Any(cell => converter.Convert(cell.FormatOrNull?.Fill) is not null)))
                || HasLiteralText(converter, shape);
        }

        private static bool HasLiteralText(ThemeColorConverter converter, Shape shape)
        {
            foreach (TextBody body in ContentRules.Bodies(shape))
            {
                foreach (Paragraph paragraph in body.ParagraphNodes)
                {
                    foreach (InlineItem item in paragraph.ItemNodes)
                    {
                        // An item without text shows no color.
                        (string? text, Fill? fill) = item switch
                        {
                            Run run => (run.Text, run.Properties.Fill),
                            TextField field => (field.CachedText, field.Properties.Fill),
                            _ => (null, null),
                        };
                        if (fill is not null && !string.IsNullOrEmpty(text) && converter.Convert(fill) is not null)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }

    private sealed record ThemeLook(string Key, (ThemeColorSlot Slot, string Hex)[] Colors, ThemeFontSetJson Major, ThemeFontSetJson Minor);

    private sealed class MultipleThemesRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0805", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            Presentation presentation = context.Presentation;
            var used = presentation.Masters
                .Select(master => (Master: master, Slides: master.Layouts.Sum(static layout => layout.DependentSlides.Count), Look: LookOf(master)))
                .Where(static item => item.Slides > 0)
                .ToList();
            List<IGrouping<string, (SlideMaster Master, int Slides, ThemeLook Look)>> groups = [.. used.GroupBy(static item => item.Look.Key, StringComparer.Ordinal)];
            if (groups.Count < 2)
            {
                return;
            }

            // The theme of most slides wins; of equals, the one of the first master.
            (SlideMaster Master, int Slides, ThemeLook Look) common = groups.OrderByDescending(static group => group.Sum(static item => item.Slides)).First().First();
            var fix = new List<DeckOperation>();
            foreach ((SlideMaster Master, int Slides, ThemeLook Look) item in used.Where(item => item.Look.Key != common.Look.Key))
            {
                string master = RefOf(item.Master);
                fix.Add(new SetThemeColorsOperation { Master = master, Colors = ColorsJson(common.Look.Colors) });
                fix.Add(new SetThemeFontsOperation { Master = master, Major = common.Look.Major, Minor = common.Look.Minor });
            }

            context.Report(ElementRef.Deck, "The slides use {count} themes.", [new LintValue("count", groups.Count)], fix);
        }

        // What of a theme a reader sees: its colors and fonts.
        private static ThemeLook LookOf(SlideMaster master)
        {
            EffectiveTheme theme = master.GetEffectiveTheme();
            (ThemeColorSlot Slot, string Hex)[] colors = [.. Enum.GetValues<ThemeColorSlot>().Select(slot => (slot, Hex(theme.Resolve(theme.Colors[slot]))))];
            static ThemeFontSetJson Set(ThemeFontList fonts)
            {
                return new ThemeFontSetJson { Latin = fonts.Latin.Typeface ?? string.Empty, EastAsian = fonts.EastAsian.Typeface ?? string.Empty, ComplexScript = fonts.ComplexScript.Typeface ?? string.Empty };
            }

            ThemeFontSetJson major = Set(theme.Fonts.Major);
            ThemeFontSetJson minor = Set(theme.Fonts.Minor);
            string key = string.Join('|', colors.Select(static color => color.Hex)) + "|" + major.Latin + "|" + major.EastAsian + "|" + major.ComplexScript
                + "|" + minor.Latin + "|" + minor.EastAsian + "|" + minor.ComplexScript;
            return new ThemeLook(key, colors, major, minor);
        }
    }

    private sealed class OverrideRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0806", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            Presentation presentation = context.Presentation;
            foreach (SlideLayout layout in presentation.Masters.SelectMany(static master => master.Layouts))
            {
                Report(layout, layout.ThemeOverride);
            }

            foreach (Slide slide in presentation.Slides)
            {
                Report(slide, slide.ThemeOverride);
            }

            void Report(SlideBase page, ThemeOverride? themeOverride)
            {
                if (themeOverride is { IsEmpty: false })
                {
                    context.Report(ElementRef.Of(page), "The page overrides its theme.", null, [new ClearThemeOverrideOperation { Target = RefOf(page) }]);
                }
            }
        }
    }
}
