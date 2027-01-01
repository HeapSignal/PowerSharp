// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Sizes are points and the baseline is a percent, as the agent writes them (spec 11 section 12.3).

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Collections;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Serialization;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Run formatting to declare (spec 11 section 12.3, <c>RunFormat</c>): a member that is left out keeps what is declared, and <see cref="Clear"/> removes it.</summary>
public sealed record RunFormatJson
{
    /// <summary>Gets the font size in points, 1 to 4000.</summary>
    public double? Size { get; init; }

    /// <summary>Gets whether the text is bold.</summary>
    public bool? Bold { get; init; }

    /// <summary>Gets whether the text is italic.</summary>
    public bool? Italic { get; init; }

    /// <summary>Gets the underline; <c>none</c> removes an inherited one.</summary>
    [JsonConverter(typeof(TextUnderlineConverter))]
    public TextUnderline? Underline { get; init; }

    /// <summary>Gets the strikethrough.</summary>
    [JsonConverter(typeof(TextStrikeConverter))]
    public TextStrike? Strike { get; init; }

    /// <summary>Gets the capitals.</summary>
    [JsonConverter(typeof(TextCapsConverter))]
    public TextCaps? Caps { get; init; }

    /// <summary>Gets the space between characters in points, -4000 to 4000.</summary>
    public double? Spacing { get; init; }

    /// <summary>Gets the smallest font size in points that is kerned, 0 to 4000; 0 switches kerning off.</summary>
    public double? Kerning { get; init; }

    /// <summary>Gets the shift of the baseline in percent of the font size, -100 to 100: positive is superscript.</summary>
    public double? Baseline { get; init; }

    /// <summary>Gets a value indicating whether the text is raised as superscript (baseline 30 %); false puts it back on the line.</summary>
    public bool? Superscript { get; init; }

    /// <summary>Gets a value indicating whether the text is lowered as subscript (baseline -25 %); false puts it back on the line.</summary>
    public bool? Subscript { get; init; }

    /// <summary>Gets the Latin typeface: a name, or a theme font such as <c>+mj-lt</c>.</summary>
    public string? Font { get; init; }

    /// <summary>Gets the East Asian typeface.</summary>
    public string? EastAsianFont { get; init; }

    /// <summary>Gets the complex script typeface.</summary>
    public string? ComplexScriptFont { get; init; }

    /// <summary>Gets the symbol typeface.</summary>
    public string? SymbolFont { get; init; }

    /// <summary>Gets the color of the text. It is the short form of a solid <see cref="Fill"/>, so only one of the two is given.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets the fill of the letters: what <c>setFill</c> takes, without <c>group</c> and <c>background</c>. <c>none</c> leaves only the outline, and <c>inherit</c> removes the declared fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the outline of the letters: what <c>setLine</c> takes. Its members change the declared outline.</summary>
    public LineSpecJson? Outline { get; init; }

    /// <summary>Gets the effects of the text: what <c>setEffects</c> takes. Effects that are not named stay.</summary>
    public EffectsSpecJson? Effects { get; init; }

    /// <summary>Gets the highlight color.</summary>
    public ColorValueJson? Highlight { get; init; }

    /// <summary>Gets the language, a BCP 47 tag.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the names of the members whose declared value is removed, so that the inherited value shows.</summary>
    public IReadOnlyList<string>? Clear { get; init; }

    internal static readonly NameTable<RunProperty> Clearable = new(StringComparer.Ordinal)
    {
        ["size"] = RunProperty.Size,
        ["bold"] = RunProperty.Bold,
        ["italic"] = RunProperty.Italic,
        ["underline"] = RunProperty.Underline,
        ["strike"] = RunProperty.Strike,
        ["caps"] = RunProperty.Caps,
        ["spacing"] = RunProperty.Spacing,
        ["kerning"] = RunProperty.KerningMinSize,
        ["baseline"] = RunProperty.Baseline,
        ["font"] = RunProperty.Latin,
        ["eastAsianFont"] = RunProperty.EastAsian,
        ["complexScriptFont"] = RunProperty.ComplexScript,
        ["symbolFont"] = RunProperty.Symbol,
        ["color"] = RunProperty.Fill,
        ["fill"] = RunProperty.Fill,
        ["highlight"] = RunProperty.Highlight,
        ["language"] = RunProperty.Language,
        ["outline"] = RunProperty.Outline,
        ["effects"] = RunProperty.Effects,
        ["link"] = RunProperty.ClickHyperlink,
    };

    // The fills, outlines and effects of the checked formats, so that applying does not read them again.
    private static readonly ConditionalWeakTable<RunFormatJson, RunPaintRequest> s_paints = [];

    internal bool IsEmpty => this == new RunFormatJson { Clear = Clear } && Clear is null or { Count: 0 };

    internal void Validate(ValidationContext context, string pointer)
    {
        if (IsEmpty)
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "The run format has no member.", null, ["size", "bold", "font", "color", "fill", "clear"], "an empty object", "Give at least one property to set, or leave the format out.");
        }

        Check(Size, 1, 4000, "/size");
        Check(Spacing, -4000, 4000, "/spacing");
        Check(Kerning, 0, 4000, "/kerning");
        Check(Baseline, -100, 100, "/baseline");
        if ((Superscript is not null || Subscript is not null) && (Baseline is not null || (Superscript == true && Subscript == true)))
        {
            context.Report(
                PsaCodes.SchemaViolation, pointer + "/baseline", "superscript, subscript and baseline set the same value.", null, ["one of superscript, subscript and baseline"],
                "several of them", "Give only one of the three.");
        }

        TextFormatChecks.Known(context, Underline is TextUnderline.Unknown, pointer + "/underline", "underline", "single");
        TextFormatChecks.Known(context, Strike is TextStrike.Unknown, pointer + "/strike", "strike", "single");
        TextFormatChecks.Known(context, Caps is TextCaps.Unknown, pointer + "/caps", "caps", "all");
        TextFormatChecks.Typeface(context, Font, pointer + "/font");
        TextFormatChecks.Typeface(context, EastAsianFont, pointer + "/eastAsianFont");
        TextFormatChecks.Typeface(context, ComplexScriptFont, pointer + "/complexScriptFont");
        TextFormatChecks.Typeface(context, SymbolFont, pointer + "/symbolFont");
        _ = TextOperationErrors.CheckLanguage(context, Language, pointer + "/language");
        TextFormatChecks.Names(context, Clear, Clearable.Names, pointer + "/clear");
        if (Fill is not null || Outline is not null || Effects is not null)
        {
            var reader = new SpecReader(context);
            if (Color is not null && Fill is not null)
            {
                reader.Violation(pointer + "/fill", "color and fill both set the paint of the text.", ["one of color and fill"], "both", "Give one of color and fill.");
            }

            s_paints.AddOrUpdate(this, new RunPaintRequest(
                Fill is null ? null : FillRequest.Parse(reader, Fill.Value, pointer + "/fill", FillUse.Text),
                Outline is null ? null : LineRequest.Parse(reader, Outline.Value, pointer + "/outline"),
                Effects is null ? null : EffectsRequest.Parse(reader, Effects.Value, pointer + "/effects")));
        }

        void Check(double? value, double minimum, double maximum, string member)
        {
            if (value is { } number)
            {
                _ = context.CheckRange<double>(number, minimum, maximum, pointer + member);
            }
        }
    }

    /// <summary>Reports text whose effects are a graph, which a change of single effects would replace.</summary>
    internal void CheckEffects(ValidationContext context, IEnumerable<RunProperties?> targets, string pointer, string? target)
    {
        if (Effects is not null && s_paints.TryGetValue(this, out RunPaintRequest? paint) && paint.Effects is { Inherit: false, None: false } && Clear?.Contains("effects", StringComparer.Ordinal) != true
            && targets.Any(static properties => properties?.Effects is EffectDag))
        {
            context.Report(
                "PSA1009", pointer, PsaCodes.Format("PSA1009", "The text has an effect graph, which cannot be edited effect by effect."), target,
                ["effects none or inherit", "effects in clear"], "effectDag", "Add \"effects\" to clear to replace the graph, or remove it with \"none\" or \"inherit\".");
        }
    }

    /// <summary>Changes the runs of a range. An image of the fill is added to the presentation here.</summary>
    internal void ApplyTo(RichText.TextRange range, ApplyContext context)
    {
        if (PaintOf() is not { } paint)
        {
            range.ChangeRunFormat(ApplyTo);
            return;
        }

        Fill? fill = paint.Fill?.Resolve(context, null);

        // A run is tried on a copy first, which is in no text and so has no inherited effects of its own.
        EffectList inherited = paint.Effects is null ? EffectList.Empty : InheritedEffects(range.Body);
        range.ChangeRunFormat(target => ApplyTo(target, paint, fill, inherited));
    }

    /// <summary>Changes the run properties of a level of a style. An image of the fill is added to the presentation here.</summary>
    internal void ApplyTo(RunProperties target, ApplyContext context)
    {
        if (PaintOf() is { } paint)
        {
            ApplyTo(target, paint, paint.Fill?.Resolve(context, null), EffectList.Empty);
        }
        else
        {
            ApplyTo(target);
        }
    }

    private RunPaintRequest? PaintOf()
    {
        return Fill is null && Outline is null && Effects is null ? null
            : s_paints.TryGetValue(this, out RunPaintRequest? paint) ? paint
            : throw new InvalidOperationException("The run format was not checked.");
    }

    private void ApplyTo(RunProperties target, RunPaintRequest paint, Fill? fill, EffectList inherited)
    {
        ApplyTo(target);
        if (paint.Fill is not null)
        {
            target.Fill = fill;
        }

        if (paint.Outline is not null)
        {
            target.Outline = paint.Outline.Change(target.Outline);
        }

        if (paint.Effects is not null)
        {
            target.Effects = paint.Effects.Apply(target.Effects, () => EffectiveEffects(target) ?? inherited, merge: true);
        }
    }

    private static EffectList InheritedEffects(TextBody body)
    {
        return body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Where(static run => run.Properties.Effects is null)
            .Select(static run => run.GetEffective().Effects).OfType<EffectList>().FirstOrDefault(static effects => !effects.IsEmpty) ?? EffectList.Empty;
    }

    private static EffectList? EffectiveEffects(RunProperties target)
    {
        return target.Parent switch
        {
            Run run => run.GetEffective().Effects as EffectList,
            TextField field => field.GetEffective().Effects as EffectList,
            LineBreak line => line.GetEffective().Effects as EffectList,
            Paragraph paragraph => paragraph.GetEffectiveEndProperties().Effects as EffectList,
            _ => null,
        };
    }

    /// <summary>Changes run properties by the members that need no presentation: all but <see cref="Fill"/>, <see cref="Outline"/> and <see cref="Effects"/>.</summary>
    internal void ApplyTo(RunProperties target)
    {
        RichText.TextRange.ApplyPatch(target, ToPatch());
        if (Color is { } color)
        {
            target.Fill = new SolidFill(color.Color);
        }
    }

    internal RunFormatPatch ToPatch()
    {
        return new RunFormatPatch
        {
            Size = Points(Size),
            Bold = Bold,
            Italic = Italic,
            Underline = Underline,
            Strike = Strike,
            Caps = Caps,
            Spacing = Points(Spacing),
            KerningMinSize = Points(Kerning),
            Baseline = Baseline is { } baseline ? Ratio.FromPercent(baseline)
                : Superscript == true ? Ratio.FromPercent(30)
                : Subscript == true ? Ratio.FromPercent(-25)
                : Superscript == false || Subscript == false ? Ratio.FromPercent(0)
                : null,
            Latin = FontOf(Font),
            EastAsian = FontOf(EastAsianFont),
            ComplexScript = FontOf(ComplexScriptFont),
            Symbol = FontOf(SymbolFont),
            Highlight = Highlight?.Color,
            Language = Language,
            Clear = Clear is null ? ImmutableHashSet<RunProperty>.Empty : Clear.Select(static name => Clearable[name]).ToImmutableHashSet(),
        };
    }

    private static Length? Points(double? value)
    {
        return value is { } points ? Length.FromPoints(points) : null;
    }

    private static TextFont? FontOf(string? typeface)
    {
        return typeface is null ? null : new TextFont(typeface);
    }
}

/// <summary>The parsed fill, outline and effects of a <see cref="RunFormatJson"/>.</summary>
internal sealed record RunPaintRequest(FillRequest? Fill, LineRequest? Outline, EffectsRequest? Effects);

internal sealed class TextUnderlineConverter() : EnumNameConverter<TextUnderline>(JsonNamingPolicy.CamelCase);

internal sealed class TextStrikeConverter() : EnumNameConverter<TextStrike>(JsonNamingPolicy.CamelCase);

internal sealed class TextCapsConverter() : EnumNameConverter<TextCaps>(JsonNamingPolicy.CamelCase);

/// <summary>Checks that the format objects of the text operations share.</summary>
internal static class TextFormatChecks
{
    /// <summary>Reports the value <c>unknown</c>, which stands for a token of a file and cannot be set.</summary>
    public static void Known(ValidationContext context, bool isUnknown, string pointer, string member, string example)
    {
        if (isUnknown)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "unknown stands for a token of a file and cannot be set.", null, ["a " + member + " value of the schema"], "unknown", "Use a value of the schema, such as " + example + ".");
        }
    }

    public static void Typeface(ValidationContext context, string? typeface, string pointer)
    {
        if (typeface is not null && (typeface.Length == 0 || TextValueChecks.FindInvalidXmlCharacter(typeface) >= 0))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "The typeface is empty or holds a character that is not allowed.", null, ["a typeface name"], MessageText.Sanitize(typeface), "Give a typeface name such as Calibri, or +mn-lt for the body font of the theme.");
        }
    }

    public static void Names(ValidationContext context, IReadOnlyList<string>? names, IEnumerable<string> valid, string pointer)
    {
        for (int i = 0; i < (names?.Count ?? 0); i++)
        {
            if (!valid.Contains(names![i], StringComparer.Ordinal))
            {
                context.Report(PsaCodes.ValueOutOfRange, TextOperationErrors.Say($"{pointer}/{i}"), TextOperationErrors.Say($"{pointer[(pointer.LastIndexOf('/') + 1)..]} has a name that does not exist."), null, [.. valid.Order(StringComparer.Ordinal)], MessageText.Sanitize(names[i]), "Use the names that expected lists.");
            }
        }
    }

    public static Length? Length(ValidationContext context, LengthJson? value, long minimum, long maximum, string pointer)
    {
        return value is not null && value.TryResolve(context, pointer, null, out Length length) && context.CheckRange(length, new Length(minimum), new Length(maximum), pointer) ? length : null;
    }
}
