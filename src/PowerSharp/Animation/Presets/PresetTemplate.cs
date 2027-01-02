// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>What the effects of a preset consist of (FR-ANI-176, FR-ANI-281).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PresetTemplate
{
    internal PresetTemplate()
    {
    }

    /// <summary>Gets whether the effect has a color to choose.</summary>
    public bool HasColor => Color is not null;

    /// <summary>Gets whether the effect has an angle to choose.</summary>
    public bool HasAngle => Angle is not null;

    /// <summary>Gets whether the effect has a size or a transparency to choose.</summary>
    public bool HasAmount => Amount is not null;

    /// <summary>Gets whether the effect has a path to choose.</summary>
    public bool HasPath => Path is not null;

    internal IReadOnlyList<TemplateBehavior> Behaviors { get; init; } = [];

    internal TimeNodeFill? Fill { get; init; }

    internal double? Accelerate { get; init; }

    internal double? Decelerate { get; init; }

    // The iteration over the text that the preset has of itself.
    internal TextIteration? Iteration { get; init; }

    // Whether PowerPoint gives the effect a group and an entry of the build list.
    internal bool HasGroup { get; init; } = true;

    internal ThemeColorName? Color { get; init; }

    /// <summary>Gets whether the effect has a font to choose.</summary>
    public bool HasFontName => FontName is not null;

    internal string? FontName { get; init; }

    internal double? Angle { get; init; }

    internal double? Amount { get; init; }

    // The amounts that can be chosen, when each has curves of its own.
    internal double[] AmountSteps => [.. Behaviors.Select(static behavior => behavior.Amount).OfType<double>().Distinct().Order()];

    internal string? Path { get; init; }

    /// <summary>Creates the nodes of an effect. They get their IDs, in document order, when they are added to a timing.</summary>
    /// <param name="preset">The preset that has this template.</param>
    /// <param name="subtype">The number of the option.</param>
    /// <param name="target">What the effect animates.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect, without a place, a node type and a group.</returns>
    /// <exception cref="ArgumentException">The template is not that of the preset, the preset cannot be created with the option, or it does not take one of the values.</exception>
    public ParallelTimeNode Expand(EffectPreset preset, int subtype, AnimationTarget target, EffectOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(preset.Template, this))
        {
            throw new ArgumentException("The template belongs to another preset than " + preset.DisplayName + ".", nameof(preset));
        }

        return TemplateExpander.Expand(preset, subtype, target, options ?? new EffectOptions());
    }
}

// The kinds of behaviors that templates have.
internal enum TemplateBehaviorKind
{
    Set,
    Animate,
    Effect,
    Color,
    Rotation,
    Scale,
    Motion,
    Command,
}

// A keyframe of a template: the time in thousandths of a percent, the value and the formula.
internal readonly struct TemplateFrame(int time, TemplateValue value, string? formula = null)
{
    public int Time { get; } = time;

    public TemplateValue Value { get; } = value;

    public string? Formula { get; } = formula;

    // A keyframe as tools/PresetCompiler writes it: the time, the value and perhaps the formula, with " ~ " between them.
    public static TemplateFrame Parse(string text)
    {
        string[] parts = text.Split(" ~ ");
        return new TemplateFrame(int.Parse(parts[0], CultureInfo.InvariantCulture), TemplateValue.Parse(parts[1]), parts.Length > 2 ? string.Intern(parts[2]) : null);
    }

    // The keyframes of a list of numbers: a time and a value for each.
    public static TemplateFrame[] OfNumbers(ReadOnlySpan<double> timesAndValues)
    {
        var frames = new TemplateFrame[timesAndValues.Length / 2];
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = new TemplateFrame((int)timesAndValues[2 * i], TemplateValue.OfNumber(timesAndValues[(2 * i) + 1]));
        }

        return frames;
    }
}

internal enum TemplateValueKind
{
    None,
    Text,
    Number,
    Duration,
    Variable,
    Color,
    ThemeColorName,
    Angle,
    Amount,
    Opacity,
    Path,
    Font,
}

// A value of a template: a literal, or a placeholder with what its source has around it.
internal readonly struct TemplateValue(TemplateValueKind kind, string? text, double number, int offset)
{
    public TemplateValueKind Kind { get; } = kind;

    public string? Text { get; } = text;

    public double Number { get; } = number;

    public int Offset { get; } = offset;

    public static TemplateValue OfText(string text)
    {
        return new TemplateValue(TemplateValueKind.Text, text, 0, 0);
    }

    public static TemplateValue OfNumber(double number)
    {
        return new TemplateValue(TemplateValueKind.Number, null, number, 0);
    }

    // The duration of the effect times a factor, plus milliseconds.
    public static TemplateValue OfDuration(double factor = 1, int offset = 0)
    {
        return new TemplateValue(TemplateValueKind.Duration, null, factor, offset);
    }

    // The value that the option of the preset has in a place of its list.
    public static TemplateValue OfVariable(int index)
    {
        return new TemplateValue(TemplateValueKind.Variable, null, 0, index);
    }

    // A value as tools/PresetCompiler writes it: 'text, a number, {dur}, {dur*0.5} or {dur-1} for the duration, {0} for a variable, {Accent2} for a color of the scheme, or a parameter with what
    // stands before it, as in opacity: {Opacity}.
    public static TemplateValue Parse(string text)
    {
        if (text[0] == '\'')
        {
            return OfText(string.Intern(text[1..]));
        }

        if (text[^1] != '}')
        {
            return OfNumber(double.Parse(text, CultureInfo.InvariantCulture));
        }

        int open = text.IndexOf('{', StringComparison.Ordinal);
        string name = text[(open + 1)..^1];
        if (char.IsAsciiDigit(name[0]))
        {
            return OfVariable(int.Parse(name, CultureInfo.InvariantCulture));
        }

        if (name.StartsWith("dur", StringComparison.Ordinal))
        {
            return name.Length == 3 ? OfDuration()
                : name[3] == '*' ? OfDuration(double.Parse(name.AsSpan(4), CultureInfo.InvariantCulture))
                : OfDuration(1, int.Parse(name.AsSpan(3), CultureInfo.InvariantCulture));
        }

        return name switch
        {
            "Color" => OfParameter(TemplateValueKind.Color, text[..open]),
            "Angle" => OfParameter(TemplateValueKind.Angle, text[..open]),
            "Amount" => OfParameter(TemplateValueKind.Amount, text[..open]),
            "Opacity" => OfParameter(TemplateValueKind.Opacity, text[..open]),
            "Path" => OfParameter(TemplateValueKind.Path, text[..open]),
            "Font" => OfParameter(TemplateValueKind.Font, text[..open]),
            _ => OfColor(Enum.Parse<ThemeColorName>(name)),
        };
    }

    public static TemplateValue OfColor(ThemeColorName color)
    {
        return new TemplateValue(TemplateValueKind.ThemeColorName, null, 0, (int)color);
    }

    public static TemplateValue OfParameter(TemplateValueKind kind, string prefix = "")
    {
        return new TemplateValue(kind, prefix, 0, 0);
    }
}
