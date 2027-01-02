// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

// A behavior of a template. Only the values that its kind takes are set; the compiler of the sources checks that.
internal sealed class TemplateBehavior
{
    private TemplateBehavior(TemplateBehaviorKind kind)
    {
        Kind = kind;
    }

    public TemplateBehaviorKind Kind { get; }

    // The options that have the behavior; without a list every one does.
    public int[]? When { get; private set; }

    public string[] Attributes { get; private set; } = [];

    // The place of the variable that the name of the attribute starts with, when each option has another one, and what follows it.
    public int? AttributeVariable { get; private set; }

    public string? AttributeSuffix { get; private set; }

    // 1 or -1: the way that the option turns. When the effect has an angle, the values of the keyframes, or the whole rotation, are parts of it.
    public TemplateValue Turn { get; private set; }

    // The amount in percent that has the behavior, when each amount has curves of its own; without it every amount does.
    public double? Amount { get; private set; }

    // The keyframes of an animation; without them it goes from From at the start to To at the end, or has the attributes.
    public TemplateFrame[] Frames { get; private set; } = [];

    public TemplateValue From { get; private set; }

    public TemplateValue To { get; private set; }

    public TemplateValue By { get; private set; }

    // What a color behavior adds to hue, saturation and luminance.
    public HslOffset? ByColor { get; private set; }

    // What a command behavior calls, and whether it is a media command or an OLE verb.
    public CommandKind? Command { get; private set; }

    public string? CommandText { get; private set; }

    // The attributes from, to and by of an animation, in place of keyframes.
    public string? FromText { get; private set; }

    public string? ToText { get; private set; }

    public string? ByText { get; private set; }

    // The width and the height that a scale starts and ends with, in percent.
    public (double X, double Y)? FromScale { get; private set; }

    public (double X, double Y)? ToScale { get; private set; }

    public AnimateCalcMode CalcMode { get; private set; } = AnimateCalcMode.Linear;

    public AnimateValueType ValueType { get; private set; } = AnimateValueType.Number;

    public FilterTransition? Transition { get; private set; }

    public TemplateValue Filter { get; private set; }

    public TemplateValue Properties { get; private set; }

    public TemplateValue Path { get; private set; }

    public double? Accelerate { get; private set; }

    public double? Decelerate { get; private set; }

    public TemplateValue Duration { get; private set; }

    public TemplateValue Delay { get; private set; }

    public TimeNodeFill? Fill { get; private set; }

    public bool AutoReverse { get; private set; }

    public string? TimeFilter { get; private set; }

    public BehaviorAdditive? Additive { get; private set; }

    public bool OverridesChildStyle { get; private set; }

    public string? RuntimeContext { get; private set; }

    // Reads the behaviors that tools/PresetCompiler wrote, one on a line: the kind and the values that are set, as Name=value, with " | " between them. As code that makes the objects they take
    // six times the space in every app that loads a deck (NFR-PLT-004). docs/animation/preset-format.md describes the form.
    internal static TemplateBehavior[] Read(ReadOnlySpan<byte> text)
    {
        string[] lines = Encoding.UTF8.GetString(text).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var behaviors = new TemplateBehavior[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            string[] parts = lines[i].Split(" | ");
            var behavior = new TemplateBehavior(KindOf(parts[0]));
            foreach (string part in parts.AsSpan(1))
            {
                int equals = part.IndexOf('=', StringComparison.Ordinal);
                behavior.Set(part[..equals], string.Intern(part[(equals + 1)..]));
            }

            behaviors[i] = behavior;
        }

        return behaviors;
    }

    private void Set(string name, string value)
    {
        switch (name)
        {
            case "When":
                When = Array.ConvertAll(value.Split(' '), static id => int.Parse(id, CultureInfo.InvariantCulture));
                break;
            case "Attributes":
                Attributes = Array.ConvertAll(value.Split(' '), string.Intern);
                break;
            case "AttributeVariable":
                AttributeVariable = int.Parse(value, CultureInfo.InvariantCulture);
                break;
            case "AttributeSuffix":
                AttributeSuffix = value;
                break;
            case "Turn":
                Turn = TemplateValue.Parse(value);
                break;
            case "Amount":
                Amount = Number(value);
                break;
            case "Frames":
                Frames = Array.ConvertAll(value.Split(" ^ "), TemplateFrame.Parse);
                break;
            case "Steps":
                Frames = TemplateFrame.OfNumbers(Array.ConvertAll(value.Split(' '), Number));
                break;
            case "From":
                From = TemplateValue.Parse(value);
                break;
            case "To":
                To = TemplateValue.Parse(value);
                break;
            case "By":
                By = TemplateValue.Parse(value);
                break;
            case "ByColor":
                double[] offsets = Array.ConvertAll(value.Split(' '), Number);
                ByColor = new HslOffset(Angle.FromDegrees(offsets[0]), Ratio.FromPercent(offsets[1]), Ratio.FromPercent(offsets[2]));
                break;
            case "Command":
                Command = value == "Verb" ? CommandKind.Verb : CommandKind.Call;
                break;
            case "CommandText":
                CommandText = value;
                break;
            case "FromText":
                FromText = value;
                break;
            case "ToText":
                ToText = value;
                break;
            case "ByText":
                ByText = value;
                break;
            case "FromScale":
                FromScale = Scale(value);
                break;
            case "ToScale":
                ToScale = Scale(value);
                break;
            case "CalcMode":
                CalcMode = AnimateCalcMode.Discrete;
                break;
            case "ValueType":
                ValueType = value == "Color" ? AnimateValueType.Color : AnimateValueType.String;
                break;
            case "Transition":
                Transition = value == "In" ? FilterTransition.In : FilterTransition.Out;
                break;
            case "Filter":
                Filter = TemplateValue.Parse(value);
                break;
            case "Properties":
                Properties = TemplateValue.Parse(value);
                break;
            case "Path":
                Path = TemplateValue.Parse(value);
                break;
            case "Accelerate":
                Accelerate = Number(value);
                break;
            case "Decelerate":
                Decelerate = Number(value);
                break;
            case "Duration":
                Duration = TemplateValue.Parse(value);
                break;
            case "Delay":
                Delay = TemplateValue.Parse(value);
                break;
            case "Fill":
                Fill = value == "Hold" ? TimeNodeFill.Hold : TimeNodeFill.Remove;
                break;
            case "AutoReverse":
                AutoReverse = true;
                break;
            case "TimeFilter":
                TimeFilter = value;
                break;
            case "Additive":
                Additive = value switch { "Sum" => BehaviorAdditive.Sum, "Multiply" => BehaviorAdditive.Multiply, _ => BehaviorAdditive.Base };
                break;
            case "OverridesChildStyle":
                OverridesChildStyle = true;
                break;
            case "RuntimeContext":
                RuntimeContext = value;
                break;
            default:
                throw new InvalidOperationException("Behaviors of templates have no value " + name + ".");
        }
    }

    private static TemplateBehaviorKind KindOf(string name)
    {
        return name switch
        {
            "Set" => TemplateBehaviorKind.Set,
            "Animate" => TemplateBehaviorKind.Animate,
            "Effect" => TemplateBehaviorKind.Effect,
            "Color" => TemplateBehaviorKind.Color,
            "Rotation" => TemplateBehaviorKind.Rotation,
            "Scale" => TemplateBehaviorKind.Scale,
            "Motion" => TemplateBehaviorKind.Motion,
            "Command" => TemplateBehaviorKind.Command,
            _ => throw new InvalidOperationException("There is no kind of behavior " + name + "."),
        };
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }

    private static (double X, double Y) Scale(string text)
    {
        int space = text.IndexOf(' ', StringComparison.Ordinal);
        return (Number(text[..space]), Number(text[(space + 1)..]));
    }
}
