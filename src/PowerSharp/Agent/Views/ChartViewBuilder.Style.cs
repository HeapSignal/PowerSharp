// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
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
                        new("ref", DeckViewValue.FromText(series.Ref.ToString() + "/point:" + point.Index.ToString(CultureInfo.InvariantCulture))),
                        new("fill", Object(StyleContributor.FillMembers(point.Format.GetEffective().Fill.Value, theme, chart.Presentation))),
                    ];
                    if (point.Format.Effects is { } effects)
                    {
                        members.Add(new("effects", DeckViewValue.FromArray(FormattingDescriber.EffectSummaries(effects, theme))));
                    }

                    AddPictureOptions(members, point.PictureOptions);
                    if (point.Bubble3D is { } sphere)
                    {
                        Add(members, "bubble3D", sphere);
                    }

                    points.Add(Object(members));
                }
            }
        }

        if (points.Count > 0)
        {
            style.Add(new("points", DeckViewValue.FromArray(points)));
        }

        AddParts(style, chart);
        style.Add(new("font", FontOf(chart, chart.TextFormat)));
    }

    // The parts of the chart that setFill, setLine and setEffects format, with what each declares. The chart itself and the labels of a point are there only when they declare something.
    private static void AddParts(Members style, Chart chart)
    {
        if (ThemeOf(chart) is not { } theme)
        {
            return;
        }

        List<DeckViewValue> parts = [];
        string root = chart.Ref.ToString();
        Part(root, chart.Format, always: false);
        Part(root + "/plotArea", chart.PlotArea.Format);
        if (chart.Title is { } title)
        {
            Part(root + "/title", title.Format);
        }

        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            if (axis.Title is { } heading && ReferenceEquals(chart.PlotArea.GetAxis(axis.Role), axis))
            {
                Part(axis.Ref + "/title", heading.Format);
            }
        }

        if (chart.Legend is { } legend)
        {
            Part(root + "/legend", legend.Format);
        }

        if (chart.PlotArea.Groups is [{ DataLabels: { } shared }, ..])
        {
            Part(root + "/dataLabels", shared.Format);
        }

        foreach (DataSeries series in chart.Series)
        {
            if (series.DataLabels is not { } labels)
            {
                continue;
            }

            Part(series.Ref + "/dataLabels", labels.Format);
            foreach (PointLabel label in labels.Labels)
            {
                Part(series.Ref + "/point:" + label.Index.ToString(CultureInfo.InvariantCulture) + "/dataLabels", label.Format, always: false);
            }
        }

        if (chart.PlotArea.DataTable is { } table)
        {
            Part(root + "/dataTable", table.Format);
        }

        if (ChartRefFormatter.FindBars(chart) is { } bars)
        {
            Part(root + "/upBars", bars.UpBars);
            Part(root + "/downBars", bars.DownBars);
        }

        style.Add(new("parts", DeckViewValue.FromArray(parts)));

        void Part(string reference, ChartElementFormat format, bool always = true)
        {
            Members members = [new("ref", DeckViewValue.FromText(reference))];
            AddDeclared(members, chart, format, theme);
            if (always || members.Count > 1)
            {
                parts.Add(Object(members));
            }
        }
    }

    // What a format declares, as setFill, setLine and setEffects take it.
    private static void AddDeclared(Members members, Chart chart, ChartElementFormat format, EffectiveTheme theme)
    {
        if (format.Fill is not null)
        {
            members.Add(new("fill", Object(StyleContributor.FillMembers(format.GetEffective().Fill.Value, theme, chart.Presentation))));
        }

        if (format.Line is not null)
        {
            members.Add(new("line", LineOrNone(format.GetEffective().Line, theme)));
        }

        if (format.Effects is { } effects)
        {
            List<DeckViewValue> list = FormattingDescriber.EffectSummaries(effects, theme);
            members.Add(new("effects", list.Count > 0 ? DeckViewValue.FromArray(list) : DeckViewValue.FromToken("none")));
        }
    }

    private static void AddSeriesStyle(Members members, Chart chart, DataSeries series)
    {
        if (ThemeOf(chart) is not { } theme)
        {
            return;
        }

        EffectiveShapeFormat format = series.Format.GetEffective();
        members.Add(new("fill", Object(StyleContributor.FillMembers(format.Fill.Value, theme, chart.Presentation))));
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
                members.Add(new(name, LineOrNone(line, theme)));
            }
        }
    }

    private static void AddLine(Members members, Chart chart, ChartElementFormat format)
    {
        if (format.Line is not null && ThemeOf(chart) is { } theme)
        {
            members.Add(new("line", LineOrNone(format.GetEffective().Line, theme)));
        }
    }

    private static DeckViewValue LineOrNone(EffectiveLine line, EffectiveTheme theme)
    {
        return line.IsVisible ? LineOf(line, theme) : DeckViewValue.FromToken("none");
    }

    private static DeckViewValue LineOf(EffectiveLine line, EffectiveTheme theme)
    {
        Members members = StyleContributor.FillMembers(line.Fill.Value, theme);
        members.Add(new("width", TextStyleViewBuilder.PointsOf(line.Width.Value)));
        return Object(members);
    }
}
