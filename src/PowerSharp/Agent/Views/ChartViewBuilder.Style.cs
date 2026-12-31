// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Themes;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What the detail level Style adds: the effective formatting (FR-CHM-423).</summary>
internal sealed partial class ChartViewBuilder
{
    private static EffectiveTheme? ThemeOf(Chart chart)
    {
        return LayoutContributor.PageOf(chart.Frame)?.GetEffectiveTheme();
    }

    private static void AddStyle(Members style, Chart chart)
    {
        style.Add(new("style", DeckViewValue.FromInteger(chart.Style.Number)));
        List<DeckViewValue> points = [];
        if (ThemeOf(chart) is { } theme)
        {
            foreach (DataSeries series in chart.Series)
            {
                foreach (DataPointFormat point in series.PointFormats)
                {
                    Members members =
                    [
                        new("ref", DeckViewValue.FromText(series.Ref.ToString() + "/point:" + point.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                        new("fill", Object(StyleContributor.FillMembers(point.Format.GetEffective().Fill.Value, theme))),
                    ];
                    if (point.Format.Effects is { } effects)
                    {
                        members.Add(new("effects", DeckViewValue.FromArray(FormattingDescriber.EffectSummaries(effects, theme))));
                    }

                    points.Add(Object(members));
                }
            }
        }

        if (points.Count > 0)
        {
            style.Add(new("points", DeckViewValue.FromArray(points)));
        }

        PowerSharp.RichText.EffectiveRunProperties run = chart.TextFormat.GetEffective();
        Members font =
        [
            new("family", DeckViewValue.FromText(run.Latin.Typeface)),
            new("size", DeckViewValue.FromNumber(run.Size.ToPoints())),
        ];
        if (run.Fill is SolidFill solid && ThemeOf(chart) is { } colors)
        {
            font.Add(new("color", ValueRendering.ColorOf(solid.Color, colors)));
        }

        style.Add(new("font", Object(font)));
    }

    private static void AddSeriesStyle(Members members, Chart chart, DataSeries series)
    {
        if (ThemeOf(chart) is not { } theme)
        {
            return;
        }

        EffectiveShapeFormat format = series.Format.GetEffective();
        members.Add(new("fill", Object(StyleContributor.FillMembers(format.Fill.Value, theme))));
        if (format.Line.IsVisible)
        {
            members.Add(new("line", LineOf(format.Line, theme)));
        }

        List<DeckViewValue> effects = FormattingDescriber.EffectSummaries(format.Effects.Value, theme);
        if (effects.Count > 0)
        {
            members.Add(new("effects", DeckViewValue.FromArray(effects)));
        }

        if (series.Marker is { } marker)
        {
            Members value = [new("symbol", Token(marker.Symbol))];
            Add(value, "size", marker.Size);
            members.Add(new("marker", Object(value)));
        }
    }

    // The lines that the chart declares; those of its style are in most charts and say nothing.
    private static void AddAxisStyle(Members members, Chart chart, ChartAxis axis)
    {
        if (ThemeOf(chart) is not { } theme)
        {
            return;
        }

        foreach ((string name, ChartElementFormat? format) in new[] { ("line", axis.Format), ("majorGridlines", axis.MajorGridlines?.Format), ("minorGridlines", axis.MinorGridlines?.Format) })
        {
            if (format?.Line is not null)
            {
                EffectiveLine line = format.GetEffective().Line;
                members.Add(new(name, line.IsVisible ? LineOf(line, theme) : Object([new("type", DeckViewValue.FromToken("none"))])));
            }
        }
    }

    private static DeckViewValue LineOf(EffectiveLine line, EffectiveTheme theme)
    {
        Members members = StyleContributor.FillMembers(line.Fill.Value, theme);
        members.Add(new("width", DeckViewValue.FromNumber(line.Width.Value.ToPoints())));
        return Object(members);
    }
}
