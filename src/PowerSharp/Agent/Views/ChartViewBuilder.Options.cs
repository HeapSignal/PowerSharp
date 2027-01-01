// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// <c>options</c>: what setChartOptions, setChartLines, setDataTable and setView3D change, with the names of their members, so that an agent sees a
/// value before it changes it (AI1, AI4). A value is there only when it is not the usual one; the gaps and the overlap of bars always are.
/// </summary>
internal sealed partial class ChartViewBuilder
{
    private static void AddOptions(Members members, Chart chart)
    {
        Members options = [];
        if (chart.EmptyCellsAs != BlanksDisplay.Gap)
        {
            options.Add(new("emptyCellsAs", Token(chart.EmptyCellsAs)));
        }

        if (!chart.PlotVisibleOnly)
        {
            options.Add(new("plotVisibleOnly", DeckViewValue.FromBoolean(false)));
        }

        Flag(options, "roundedCorners", chart.RoundedCorners);
        Flag(options, "showDataLabelsOverMax", chart.ShowLabelsAboveMaximum);
        Flag(options, "notAvailableAsBlank", chart.DisplayNotAvailableAsBlank == true);
        Flag(options, "date1904", chart.Date1904);
        if (chart.EditingLanguage is { } language)
        {
            options.Add(new("editingLanguage", DeckViewValue.FromText(language)));
        }

        if (chart.Protection is { } locks)
        {
            Members locked = [];
            Flag(locked, "chartObject", locks.ChartObject);
            Flag(locked, "data", locks.Data);
            Flag(locked, "formatting", locks.Formatting);
            Flag(locked, "selection", locks.Selection);
            Flag(locked, "userInterface", locks.UserInterface);
            options.Add(new("protection", Object(locked)));
        }

        List<DeckViewValue> groups = [];
        for (int i = 0; i < chart.PlotArea.Groups.Count; i++)
        {
            Members group = [];
            AddGroup(group, chart.PlotArea.Groups[i], chart.Traits.Is3D);
            if (group.Count > 0)
            {
                groups.Add(Object([new("group", DeckViewValue.FromInteger(i)), .. group]));
            }
        }

        AddList(options, "groups", groups);
        if (chart.Title is { } title)
        {
            AddFont(options, "titleFont", chart, title.TextFormat);
        }

        if (chart.Legend is { } legend)
        {
            AddFont(options, "legendFont", chart, legend.TextFormat);
            AddList(options, "hiddenEntries", [.. legend.Overrides.Where(static entry => entry.IsDeleted).Select(static entry => DeckViewValue.FromInteger(entry.Index))]);
        }

        if (chart.PlotArea.DataTable is { } table)
        {
            options.Add(new("dataTable", Object(
            [
                new("horizontalBorder", DeckViewValue.FromBoolean(table.ShowHorizontalBorder)),
                new("verticalBorder", DeckViewValue.FromBoolean(table.ShowVerticalBorder)),
                new("outline", DeckViewValue.FromBoolean(table.ShowOutline)),
                new("legendKeys", DeckViewValue.FromBoolean(table.ShowLegendKeys)),
            ])));
        }

        if (chart.Traits.Is3D)
        {
            View3D view = chart.View3D;
            Members angles = [];
            Add(angles, "rotX", view.RotationX);
            Add(angles, "rotY", view.RotationY);
            Add(angles, "perspective", view.Perspective);
            Add(angles, "depthPercent", view.DepthPercent);
            Add(angles, "heightPercent", view.HeightPercent);
            Flag(angles, "rightAngleAxes", view.RightAngleAxes == true);
            AddSurface(angles, "floor", chart, chart.Floor);
            AddSurface(angles, "sideWall", chart, chart.SideWall);
            AddSurface(angles, "backWall", chart, chart.BackWall);
            if (angles.Count > 0)
            {
                options.Add(new("view3D", Object(angles)));
            }
        }

        if (options.Count > 0)
        {
            members.Add(new("options", Object(options)));
        }
    }

    // What the floor or a wall declares.
    private static void AddSurface(Members members, string name, Chart chart, ChartSurface surface)
    {
        Members value = [];
        Add(value, "thickness", surface.Thickness);
        if (ThemeOf(chart) is { } theme)
        {
            if (surface.Format.Fill is not null)
            {
                value.Add(new("fill", Object(StyleContributor.FillMembers(surface.Format.GetEffective().Fill.Value, theme, chart.Presentation))));
            }

            if (surface.Format.Line is not null && surface.Format.GetEffective().Line is var line)
            {
                value.Add(new("line", LineOrNone(line, theme)));
            }
        }

        AddPictureOptions(value, surface.PictureOptions);
        if (value.Count > 0)
        {
            members.Add(new(name, Object(value)));
        }
    }

    // How a picture fill is applied, with the members of setSeriesFormat; the usual faces are left out.
    private static void AddPictureOptions(Members members, PictureOptions? pictures)
    {
        if (pictures is null)
        {
            return;
        }

        Members value = [new("format", Token(pictures.Format))];
        if (pictures.Format == PictureFormat.StackScale)
        {
            Add(value, "stackUnit", pictures.StackUnit);
        }

        foreach ((string name, bool applies) in new[] { ("applyToFront", pictures.ApplyToFront), ("applyToSides", pictures.ApplyToSides), ("applyToEnd", pictures.ApplyToEnd) })
        {
            if (!applies)
            {
                Add(value, name, false);
            }
        }

        members.Add(new("pictureOptions", Object(value)));
    }

    private static void AddGroup(Members members, ChartGroup group, bool is3D)
    {
        Flag(members, "varyColors", group.VaryColors == true);

        switch (group)
        {
            case ExtendedChartGroup:
                Add(members, "gapWidth", group.Chart.PlotArea.GetAxis(AxisRole.PrimaryCategory)?.CategoryGapWidth);
                break;
            case BarChartGroup bar:
                Add(members, "gapWidth", bar.GapWidth);
                if (is3D)
                {
                    Add(members, "gapDepth", bar.GapDepth);
                }
                else
                {
                    Add(members, "overlap", bar.Overlap);
                }

                Flag(members, "seriesLines", bar.SeriesLines is not null);
                break;
            case LineChartGroup line:
                if (is3D)
                {
                    Add(members, "gapDepth", line.GapDepth);
                }

                AddLines(members, line.DropLines, line.HighLowLines, line.UpDownBars);
                break;
            case StockChartGroup stock:
                AddLines(members, stock.DropLines, stock.HighLowLines, stock.UpDownBars);
                break;
            case AreaChartGroup area:
                if (is3D)
                {
                    Add(members, "gapDepth", area.GapDepth);
                }

                Flag(members, "dropLines", area.DropLines is not null);
                break;
            case PieChartGroup pie:
                Add(members, "firstSliceAngle", pie.FirstSliceAngle);
                break;
            case DoughnutChartGroup ring:
                Add(members, "firstSliceAngle", ring.FirstSliceAngle);
                Add(members, "holeSize", ring.HoleSize);
                break;
            case OfPieChartGroup ofPie:
                Add(members, "gapWidth", ofPie.GapWidth);
                Members split = [new("type", Token(ofPie.OfPieType)), new("splitType", Token(ofPie.SplitType))];
                Add(split, "splitPosition", ofPie.SplitPosition);
                Add(split, "secondPieSize", ofPie.SecondPieSize);
                members.Add(new("ofPie", Object(split)));
                Flag(members, "seriesLines", ofPie.SeriesLines is not null);
                break;
            case BubbleChartGroup bubble:
                Add(members, "bubbleScale", bubble.BubbleScale);
                members.Add(new("sizeRepresents", Token(bubble.SizeRepresents)));
                Flag(members, "showNegativeBubbles", bubble.ShowNegativeBubbles);
                break;
            case RadarChartGroup radar:
                members.Add(new("radarStyle", Token(radar.Style)));
                break;
            case ScatterChartGroup scatter:
                members.Add(new("scatterStyle", Token(scatter.Style)));
                break;
            case SurfaceChartGroup surface:
                Flag(members, "wireframe", surface.Wireframe);
                break;
        }
    }

    private static void AddAxisOptions(Members members, Chart chart, ChartAxis axis)
    {
        if (axis.DisplayUnits is { ShowLabel: false })
        {
            members.Add(new("showDisplayUnitsLabel", DeckViewValue.FromBoolean(false)));
        }

        members.Add(new("position", Token(axis.Position)));
        AddFont(members, "font", chart, axis.TextFormat);
        if (axis.TickLabelPosition != TickLabelPosition.NextTo)
        {
            members.Add(new("tickLabelPosition", Token(axis.TickLabelPosition)));
        }

        if (axis.MajorTickMark != TickMark.None)
        {
            members.Add(new("majorTickMark", Token(axis.MajorTickMark)));
        }

        if (axis.MinorTickMark != TickMark.None)
        {
            members.Add(new("minorTickMark", Token(axis.MinorTickMark)));
        }

        Add(members, "tickMarkSkip", axis.TickMarkSkip);
        foreach ((string name, TimeUnit? given) in new[] { ("baseTimeUnit", axis.BaseTimeUnit), ("majorTimeUnit", axis.MajorTimeUnit), ("minorTimeUnit", axis.MinorTimeUnit) })
        {
            if (axis.Kind == AxisKind.Date && given is { } unit)
            {
                members.Add(new(name, Token(unit)));
            }
        }

        if (axis is { Kind: AxisKind.Value, CrossBetween: { } between } && chart.PlotArea.Groups.FirstOrDefault(group => group.Axes.Contains(axis)) is { } user && between != ChartPresets.GetCrossBetween(user.Kind))
        {
            members.Add(new("crossBetween", Token(between)));
        }

        if (axis.Kind == AxisKind.Category && chart.Kind == ChartKind.Classic)
        {
            Flag(members, "noMultiLevelLabels", axis.NoMultiLevelLabels);
            if (axis.LabelAlignment != LabelAlignment.Center)
            {
                members.Add(new("labelAlignment", Token(axis.LabelAlignment)));
            }
        }

        if (axis.Kind is AxisKind.Category or AxisKind.Date && axis.LabelOffset != 100)
        {
            Add(members, "labelOffset", axis.LabelOffset);
        }
    }

    private static void AddSeriesOptions(Members members, Chart chart, DataSeries series)
    {
        Flag(members, "smooth", series.Smooth);
        Flag(members, "invertIfNegative", series.InvertIfNegative);
        if (series.InvertedFillColor is { } inverted && ThemeOf(chart) is { } theme)
        {
            members.Add(new("invertedFill", ValueRendering.ColorOf(inverted, theme)));
        }

        if (series.Explosion != 0)
        {
            Add(members, "explosion", series.Explosion);
        }

        if (series.Group is BarChartGroup { Is3D: true } bars && (series.Shape ?? bars.Shape) is var shape and not BarShape.Box)
        {
            members.Add(new("shape", Token(shape)));
        }

        AddPictureOptions(members, series.PictureOptions);
        Flag(members, "bubble3D", series.Bubble3D);
    }

    private static void AddLines(Members members, ChartLines? drop, ChartLines? highLow, UpDownBars? bars)
    {
        Flag(members, "dropLines", drop is not null);
        Flag(members, "highLowLines", highLow is not null);
        if (bars is not null)
        {
            members.Add(new("upDownBars", Object([new("gapWidth", DeckViewValue.FromInteger(bars.GapWidth))])));
        }
    }

    // The font of a part of the chart, when it is not the one of the chart.
    private static void AddFont(Members members, string name, Chart chart, ChartTextAppearance text)
    {
        DeckViewValue font = FontOf(chart, text);
        if (!font.Equals(FontOf(chart, chart.TextFormat)))
        {
            members.Add(new(name, font));
        }
    }

    private static DeckViewValue FontOf(Chart chart, ChartTextAppearance text)
    {
        PowerSharp.RichText.EffectiveRunProperties run = text.GetEffective();
        Members font =
        [
            new("family", DeckViewValue.FromText(run.Latin.Typeface)),
            new("size", DeckViewValue.FromNumber(run.Size.ToPoints())),
        ];
        Flag(font, "bold", run.Bold);
        Flag(font, "italic", run.Italic);
        if (run.Fill is Formatting.SolidFill solid && ThemeOf(chart) is { } colors)
        {
            font.Add(new("color", ValueRendering.ColorOf(solid.Color, colors)));
        }

        return Object(font);
    }

    private static void Flag(Members members, string name, bool value)
    {
        if (value)
        {
            Add(members, name, true);
        }
    }
}
