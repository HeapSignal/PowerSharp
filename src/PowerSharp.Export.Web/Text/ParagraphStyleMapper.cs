// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Export.Web.Text;

// What a paragraph shows of its properties at a scope. A property that the scope does not declare is null.
internal sealed record ParagraphValues
{
    public ParagraphAlignment? Alignment { get; init; }

    public double? MarginLeft { get; init; }

    public double? MarginRight { get; init; }

    public double? Indent { get; init; }

    public TextSpacing? SpaceBefore { get; init; }

    public TextSpacing? SpaceAfter { get; init; }

    public TextSpacing? LineSpacing { get; init; }

    public bool? RightToLeft { get; init; }
}

// FR-WEB-133.
internal static class ParagraphStyleMapper
{
    // A line of 100 % in font sizes. CSS counts line heights in font sizes, DrawingML in lines.
    private const double LineOfText = 1.2;

    public static ParagraphValues Effective(EffectiveParagraphProperties values)
    {
        return new ParagraphValues
        {
            Alignment = values.Alignment,
            MarginLeft = values.MarginLeft.ToPoints(),
            MarginRight = values.MarginRight.ToPoints(),
            Indent = values.Indent.ToPoints(),
            SpaceBefore = values.SpaceBefore,
            SpaceAfter = values.SpaceAfter,
            LineSpacing = values.LineSpacing,
            RightToLeft = values.RightToLeft,
        };
    }

    public static ParagraphValues Declared(IReadOnlyList<ParagraphProperties> chain)
    {
        var values = new ParagraphValues();
        foreach (ParagraphProperties properties in chain)
        {
            values = values with
            {
                Alignment = values.Alignment ?? properties.Alignment,
                MarginLeft = values.MarginLeft ?? properties.MarginLeft?.ToPoints(),
                MarginRight = values.MarginRight ?? properties.MarginRight?.ToPoints(),
                Indent = values.Indent ?? properties.Indent?.ToPoints(),
                SpaceBefore = values.SpaceBefore ?? properties.SpaceBefore,
                SpaceAfter = values.SpaceAfter ?? properties.SpaceAfter,
                LineSpacing = values.LineSpacing ?? properties.LineSpacing,
                RightToLeft = values.RightToLeft ?? properties.RightToLeft,
            };
        }

        return values;
    }

    // In a list the list indents its items, so the margin and the indent of the paragraph would add to it.
    // The spans of the text have its size, not the block: percentages of a space need the size of the text, null when the scope does not declare it.
    public static string Map(ParagraphValues values, bool isItem, double? textSize)
    {
        var style = new StringBuilder();
        bool isRightToLeft = values.RightToLeft == true;
        if (values.Alignment is { } alignment)
        {
            string? name = alignment switch
            {
                ParagraphAlignment.Left => "left",
                ParagraphAlignment.Center => "center",
                ParagraphAlignment.Right => "right",
                ParagraphAlignment.Justify or ParagraphAlignment.JustifyLow or ParagraphAlignment.Distributed or ParagraphAlignment.ThaiDistributed => "justify",
                _ => null,
            };
            if (name is not null)
            {
                RunStyleMapper.Add(style, "text-align", name);
            }

            if (alignment is ParagraphAlignment.Distributed or ParagraphAlignment.ThaiDistributed)
            {
                RunStyleMapper.Add(style, "text-align-last", "justify");
            }
        }

        if (!isItem)
        {
            // The margins of DrawingML are of the side where the text starts.
            AddPoints(style, isRightToLeft ? "margin-right" : "margin-left", values.MarginLeft);
            AddPoints(style, isRightToLeft ? "margin-left" : "margin-right", values.MarginRight);
            AddPoints(style, "text-indent", values.Indent);
        }

        AddSpacing(style, "margin-top", values.SpaceBefore, textSize);
        AddSpacing(style, "margin-bottom", values.SpaceAfter, textSize);
        if (values.LineSpacing is { } line)
        {
            if (line.Unit == TextSpacingUnit.Points)
            {
                RunStyleMapper.Add(style, "line-height", RunStyleMapper.Number(line.Points.ToPoints()) + "pt");
            }
            else if (line.Percent.ToFraction() != 1d)
            {
                // A number: the spans would inherit the length that a percentage gives for the size of the block.
                RunStyleMapper.Add(style, "line-height", RunStyleMapper.Number(line.Percent.ToFraction() * LineOfText));
            }
        }

        return style.ToString();
    }

    private static void AddPoints(StringBuilder style, string name, double? points)
    {
        if (points is { } value && value != 0d)
        {
            RunStyleMapper.Add(style, name, RunStyleMapper.Number(value) + "pt");
        }
    }

    // A percentage of a space is of one line of the text.
    private static void AddSpacing(StringBuilder style, string name, TextSpacing? spacing, double? textSize)
    {
        if (spacing is { } value)
        {
            RunStyleMapper.Add(style, name, value.Unit == TextSpacingUnit.Points
                ? RunStyleMapper.Number(value.Points.ToPoints()) + "pt"
                : RunStyleMapper.Number(value.Percent.ToFraction() * LineOfText * (textSize ?? 1d)) + (textSize is null ? "em" : "pt"));
        }
    }
}
