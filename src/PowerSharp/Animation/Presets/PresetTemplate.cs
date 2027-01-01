// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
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

// A behavior of a template. Only the values that its kind takes are set; the compiler of the sources checks that.
internal sealed class TemplateBehavior(TemplateBehaviorKind kind)
{
    public TemplateBehaviorKind Kind { get; } = kind;

    // The options that have the behavior; without a list every one does.
    public int[]? When { get; init; }

    public string[] Attributes { get; init; } = [];

    // The place of the variable that the name of the attribute starts with, when each option has another one, and what follows it.
    public int? AttributeVariable { get; init; }

    public string? AttributeSuffix { get; init; }

    // 1 or -1: the way that the option turns. When the effect has an angle, the values of the keyframes, or the whole rotation, are parts of it.
    public TemplateValue Turn { get; init; }

    // The amount in percent that has the behavior, when each amount has curves of its own; without it every amount does.
    public double? Amount { get; init; }

    // The keyframes of an animation; without them it goes from From at the start to To at the end, or has the attributes.
    public TemplateFrame[] Frames { get; init; } = [];

    public TemplateValue From { get; init; }

    public TemplateValue To { get; init; }

    public TemplateValue By { get; init; }

    // What a color behavior adds to hue, saturation and luminance.
    public HslOffset? ByColor { get; init; }

    // What a command behavior calls, and whether it is a media command or an OLE verb.
    public CommandKind? Command { get; init; }

    public string? CommandText { get; init; }

    // The attributes from, to and by of an animation, in place of keyframes.
    public string? FromText { get; init; }

    public string? ToText { get; init; }

    public string? ByText { get; init; }

    // The width and the height that a scale starts and ends with, in percent.
    public (double X, double Y)? FromScale { get; init; }

    public (double X, double Y)? ToScale { get; init; }

    public AnimateCalcMode CalcMode { get; init; } = AnimateCalcMode.Linear;

    public AnimateValueType ValueType { get; init; } = AnimateValueType.Number;

    public FilterTransition? Transition { get; init; }

    public TemplateValue Filter { get; init; }

    public TemplateValue Properties { get; init; }

    public TemplateValue Path { get; init; }

    public double? Accelerate { get; init; }

    public double? Decelerate { get; init; }

    public TemplateValue Duration { get; init; }

    public TemplateValue Delay { get; init; }

    public TimeNodeFill? Fill { get; init; }

    public bool AutoReverse { get; init; }

    public string? TimeFilter { get; init; }

    public BehaviorAdditive? Additive { get; init; }

    public bool OverridesChildStyle { get; init; }

    public string? RuntimeContext { get; init; }
}

// A keyframe of a template: the time in thousandths of a percent, the value and the formula.
internal readonly struct TemplateFrame(int time, TemplateValue value, string? formula = null)
{
    public int Time { get; } = time;

    public TemplateValue Value { get; } = value;

    public string? Formula { get; } = formula;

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

    public static TemplateValue OfColor(ThemeColorName color)
    {
        return new TemplateValue(TemplateValueKind.ThemeColorName, null, 0, (int)color);
    }

    public static TemplateValue OfParameter(TemplateValueKind kind, string prefix = "")
    {
        return new TemplateValue(kind, prefix, 0, 0);
    }
}
