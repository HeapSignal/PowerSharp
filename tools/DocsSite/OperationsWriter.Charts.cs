// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.DocsSite;

// Charts: the numbers first, then what differs from a new chart of the same type.
internal static partial class OperationsWriter
{
    private sealed partial class Batch
    {
        private JsonObject MakerOf(ChartShape frame)
        {
            Chart chart = frame.Chart;
            ChartSpecData data = chart.ToSpec().Data!;
            ChartVariant main = chart.Type == ChartVariant.Combination ? chart.Series[0].Type : chart.Type;
            JsonObject values = Obj(
                ("categories", CategoriesOf(data)),
                ("series", data.Series.Select((s, i) => (JsonNode?)Obj(
                    ("name", s.Name), ("type", i < chart.Series.Count && chart.Series[i].Type != main && chart.Type == ChartVariant.Combination ? Camel(chart.Series[i].Type) : null),
                    ("axisGroup", i < chart.Series.Count && chart.Series[i].Group.AxisGroup == AxisGroup.Secondary ? "secondary" : null),
                    ("values", Numbers(s.Values)), ("xValues", Numbers(s.XValues)), ("bubbleSizes", Numbers(s.BubbleSizes)), ("sizes", Numbers(s.Sizes))))));
            JsonObject op = Common(frame, ("op", "addChart"), ("slide", ""), ("type", Camel(main)), ("as", ""));
            // The operation takes no name, so AddLook gives it.
            _ = op.Remove("name");
            op["data"] = values;
            string? title = chart.Title is null ? null : chart.Title.Text is null ? ChartSpec.AutomaticTitle : chart.Title.GetEffectiveText();
            string legend = chart.Legend is null ? "none" : Camel(chart.Legend.Position);

            // A new chart has the title and the legend that its type has as a rule.
            using var fresh = Presentation.Create();
            _ = fresh.Slides.Add(fresh.Layouts[0]);
            JsonObject trial = op.DeepClone().AsObject();
            trial["slide"] = "slide:0";
            trial["as"] = "chart";
            ChartShape? usual = _engine.ApplyJson(fresh, new JsonObject { ["ops"] = new JsonArray(trial) }.ToJsonString()).Succeeded ? fresh.Slides[0].Shapes.Shapes.OfType<ChartShape>().First() : null;
            if (usual is null || (usual.Chart.Title is null) != (chart.Title is null) || (chart.Title is not null && usual.Chart.Title!.GetEffectiveText() != chart.Title.GetEffectiveText()) || (chart.Title is null && usual.Chart.GetEffectiveTitle() != chart.GetEffectiveTitle()))
            {
                // Null is a chart without a title.
                op["title"] = title;
            }

            if (usual is null || (usual.Chart.Legend is null ? "none" : Camel(usual.Chart.Legend.Position)) != legend)
            {
                op["legend"] = legend;
            }

            return op;

            static JsonArray? Numbers(IReadOnlyList<double?>? numbers)
            {
                return numbers is null ? null : [.. numbers.Select(static n => n is { } own ? (JsonNode?)JsonValue.Create(Math.Round(own, 10)) : null)];
            }

            static JsonNode? CategoriesOf(ChartSpecData data)
            {
                return data.Levels is { Count: > 1 } levels ? new JsonArray([.. levels.Select(static level => (JsonNode?)new JsonArray([.. level.Select(static t => (JsonNode?)t)]))])
                    : (data.Levels is [var only] ? only : data.Categories) is not { } texts ? null
                    : data.CategoryNumberFormat is not null && texts.All(static t => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out _))
                        ? new JsonArray([.. texts.Select(static t => (JsonNode?)double.Parse(t!, System.Globalization.CultureInfo.InvariantCulture))])
                    : new JsonArray([.. texts.Select(static t => (JsonNode?)t)]);
            }
        }

        private void AddChartLook(Chart chart, Chart own, string target, Entry entry)
        {
            string at = target + "/chart";
            if (chart.Style.Number != own.Style.Number)
            {
                JsonObject style = Obj(("op", "setChartStyle"), ("target", at), ("style", chart.Style.Number));
                _ = Run(style);
                entry.Own.Add(style);
            }

            // The text of the chart comes first, because its parts take it.
            AddChartText(chart.TextFormat, own.TextFormat, at, entry);
            AddOwn(entry, Obj(("op", "setChartOptions"), ("target", at)), OptionsOf(chart, own));
            for (int i = 0; i < Math.Min(chart.PlotArea.Groups.Count, own.PlotArea.Groups.Count); i++)
            {
                AddOwn(entry, Obj(("op", "setChartOptions"), ("target", at), ("group", i == 0 ? null : i)), OptionsOf(chart.PlotArea.Groups[i], own.PlotArea.Groups[i]));
                AddGroupLines(chart.PlotArea.Groups[i], own.PlotArea.Groups[i], i, at, entry);
            }

            if (chart.Traits.Is3D)
            {
                AddOwn(entry, Obj(("op", "setView3D"), ("target", at)), Obj(
                    ("rotX", chart.View3D.RotationX == own.View3D.RotationX ? null : chart.View3D.RotationX), ("rotY", chart.View3D.RotationY == own.View3D.RotationY ? null : chart.View3D.RotationY),
                    ("perspective", chart.View3D.Perspective == own.View3D.Perspective ? null : chart.View3D.Perspective), ("depthPercent", chart.View3D.DepthPercent == own.View3D.DepthPercent ? null : chart.View3D.DepthPercent),
                    ("heightPercent", chart.View3D.HeightPercent == own.View3D.HeightPercent ? null : chart.View3D.HeightPercent),
                    ("rightAngleAxes", chart.View3D.RightAngleAxes == own.View3D.RightAngleAxes ? null : chart.View3D.RightAngleAxes)));
            }

            if (chart.Title is { } title && own.Title is { } usual)
            {
                if (title.Overlay != usual.Overlay)
                {
                    entry.Own.Add(Obj(("op", "setChartTitle"), ("target", at), ("text", title.GetEffectiveText()), ("overlay", title.Overlay)));
                }

                AddChartText(title.TextFormat, usual.TextFormat, at + "/title", entry);
                AddLayout(title.Layout, usual.Layout, false, at + "/title", entry);
                MissFormat(title.Format, usual.Format, "the title of the chart");
            }

            if (chart.Legend is { } legend && own.Legend is { } usualLegend)
            {
                int[] hidden = [.. legend.Overrides.Where(static o => o.IsDeleted).Select(static o => o.Index)];
                AddOwn(entry, Obj(("op", "setLegend"), ("target", at)), Obj(("overlay", legend.Overlay == usualLegend.Overlay ? null : legend.Overlay), ("hiddenEntries", hidden.Length == 0 ? null : hidden)));
                AddChartText(legend.TextFormat, usualLegend.TextFormat, at + "/legend", entry);
                AddLayout(legend.Layout, usualLegend.Layout, false, at + "/legend", entry);
                MissFormat(legend.Format, usualLegend.Format, "the legend");
            }

            AddLayout(chart.PlotArea.Layout, own.PlotArea.Layout, true, at + "/plotArea", entry);
            MissFormat(chart.Format, own.Format, "the background of the chart");
            MissFormat(chart.PlotArea.Format, own.PlotArea.Format, "the plot area");
            AddAxes(chart, own, at, entry);
            for (int i = 0; i < Math.Min(chart.Series.Count, own.Series.Count); i++)
            {
                AddSeries(chart.Series[i], own.Series[i], Say($"{at}/series:{i}"), entry);
            }

            if (chart.PlotArea.DataTable is { } table)
            {
                ChartDataTable? before = own.PlotArea.DataTable;
                entry.Own.Add(Obj(
                    ("op", "setDataTable"), ("target", at), ("visible", true), ("horizontalBorder", table.ShowHorizontalBorder == (before?.ShowHorizontalBorder ?? true) ? null : table.ShowHorizontalBorder),
                    ("verticalBorder", table.ShowVerticalBorder == (before?.ShowVerticalBorder ?? true) ? null : table.ShowVerticalBorder), ("outline", table.ShowOutline == (before?.ShowOutline ?? true) ? null : table.ShowOutline),
                    ("legendKeys", table.ShowLegendKeys == (before?.ShowLegendKeys ?? true) ? null : table.ShowLegendKeys)));
            }
        }

        // An operation is written when it has more members than its target.
        private static void AddOwn(Entry entry, JsonObject op, JsonObject members)
        {
            if (members.Count > 0)
            {
                Append(op, [.. members.Select(static m => (m.Key, (object?)m.Value))]);
                entry.Own.Add(op);
            }
        }

        private void MissFormat(ChartElementFormat format, ChartElementFormat usual, string part, bool hasLine = false)
        {
            foreach ((string name, bool isOther) in ((string, bool)[])[
                ("fill", !Equals(format.Fill, usual.Fill)), ("line", !hasLine && !Equals(format.Line, usual.Line)), ("effects", !Equals(format.Effects, usual.Effects)), ("3D", !Equals(format.Shape3D, usual.Shape3D))])
            {
                if (isOther)
                {
                    Miss($"the {name} of {part} (no operation of charts sets it)");
                }
            }
        }

        private static void AddChartText(ChartTextAppearance text, ChartTextAppearance usual, string target, Entry entry)
        {
            RunProperties(text, out JsonObject own);
            RunProperties(usual, out JsonObject before);
            foreach ((string name, JsonNode? value) in before)
            {
                if (JsonNode.DeepEquals(own[name], value))
                {
                    _ = own.Remove(name);
                }
            }

            AddOwn(entry, Obj(("op", "setChartText"), ("target", target)), own);

            void RunProperties(ChartTextAppearance format, out JsonObject result)
            {
                RichText.RunProperties run = format.DefaultRun;
                result = Obj(
                    ("fontSize", run.Size is { } size ? Points(size) : null), ("bold", run.Bold), ("italic", run.Italic), ("color", run.Fill is SolidFill solid ? ColorOf(solid.Color) : null),
                    ("fontFamily", run.Latin?.Typeface));
            }
        }

        private static void AddLayout(ManualLayout? layout, ManualLayout? usual, bool isPlotArea, string target, Entry entry)
        {
            if (Equals(layout, usual))
            {
                return;
            }

            if (layout is null)
            {
                entry.Own.Add(Obj(("op", "setChartLayout"), ("target", target), ("layout", "auto")));
                return;
            }

            entry.Own.Add(Obj(("op", "setChartLayout"), ("target", target), ("layout", Obj(
                ("target", isPlotArea && layout.Target == LayoutTarget.Outer ? "outer" : null), ("mode", layout.XMode == LayoutMode.Edge || layout.YMode == LayoutMode.Edge ? "edge" : null),
                ("x", Part(layout.X)), ("y", Part(layout.Y)), ("width", Part(layout.Width)), ("height", Part(layout.Height))))));

            static double? Part(double? value)
            {
                return value is { } own ? Math.Round(own, 5) : null;
            }
        }

        // The file of an extended chart has none of these options, and the operation refuses them.
        private static JsonObject OptionsOf(Chart chart, Chart own)
        {
            return chart.Kind == ChartKind.Extended ? [] : Obj(
                ("emptyCellsAs", chart.EmptyCellsAs == own.EmptyCellsAs ? null : Camel(chart.EmptyCellsAs)), ("plotVisibleOnly", chart.PlotVisibleOnly == own.PlotVisibleOnly ? null : chart.PlotVisibleOnly),
                ("roundedCorners", chart.RoundedCorners == own.RoundedCorners ? null : chart.RoundedCorners));
        }

        private static JsonObject OptionsOf(ChartGroup group, ChartGroup own)
        {
            JsonObject options = Members(group);
            foreach ((string name, JsonNode? value) in Members(own))
            {
                if (JsonNode.DeepEquals(options[name], value))
                {
                    _ = options.Remove(name);
                }
            }

            return options;

            static JsonObject Members(ChartGroup group)
            {
                JsonObject members = Obj(("varyColors", group is ExtendedChartGroup ? null : group.VaryColors));
                Append(members, group switch
                {
                    BarChartGroup bars => [("gapWidth", bars.GapWidth), ("overlap", bars.Overlap), ("gapDepth", bars.Is3D ? bars.GapDepth : null)],
                    LineChartGroup lines => [("gapDepth", lines.Is3D ? lines.GapDepth : null)],
                    AreaChartGroup area => [("gapDepth", area.Is3D ? area.GapDepth : null)],
                    DoughnutChartGroup ring => [("holeSize", ring.HoleSize), ("firstSliceAngle", ring.FirstSliceAngle)],
                    PieChartGroup pie => [("firstSliceAngle", pie.FirstSliceAngle)],
                    BubbleChartGroup bubbles => [("bubbleScale", bubbles.BubbleScale), ("showNegativeBubbles", bubbles.ShowNegativeBubbles), ("sizeRepresents", Camel(bubbles.SizeRepresents))],
                    RadarChartGroup radar => [("radarStyle", Camel(radar.Style))],
                    ScatterChartGroup points => [("scatterStyle", Camel(points.Style))],
                    _ => (ReadOnlySpan<(string, object?)>)[],
                });
                return members;
            }
        }

        private void AddGroupLines(ChartGroup group, ChartGroup own, int index, string at, Entry entry)
        {
            (ChartLines? Drop, ChartLines? HighLow, ChartLines? Series, UpDownBars? Bars) lines = LinesOf(group), before = LinesOf(own);
            JsonObject? bars = null;
            if (lines.Bars is { } upDown)
            {
                bars = Obj(
                    ("gapWidth", upDown.GapWidth == (before.Bars?.GapWidth ?? 150) ? null : upDown.GapWidth), ("upFill", Other(upDown.UpBars.Fill, before.Bars?.UpBars.Fill)), ("downFill", Other(upDown.DownBars.Fill, before.Bars?.DownBars.Fill)));
                if (!Equals(upDown.UpBars.Line, before.Bars?.UpBars.Line) || !Equals(upDown.DownBars.Line, before.Bars?.DownBars.Line))
                {
                    Miss("the outline of the up and down bars (setChartLines.upDownBars has only fills)");
                }

                bars = bars.Count > 0 ? bars : before.Bars is null ? Obj(("visible", true)) : null;
            }
            else if (before.Bars is not null)
            {
                bars = Obj(("visible", false));
            }

            AddOwn(entry, Obj(("op", "setChartLines"), ("target", at), ("group", index == 0 ? null : index)), Obj(
                ("dropLines", LineOrFlag(lines.Drop, before.Drop)), ("highLowLines", LineOrFlag(lines.HighLow, before.HighLow)), ("seriesLines", LineOrFlag(lines.Series, before.Series)), ("upDownBars", bars)));

            JsonNode? LineOrFlag(ChartLines? line, ChartLines? usual)
            {
                return line is null ? usual is null ? null : false
                    : line.Format.Line is { } own && !own.Equals(usual?.Format.Line) ? LineOf(own, null)
                    : usual is null ? true : null;
            }

            JsonNode? Other(Fill? fill, Fill? usual)
            {
                return fill is null || fill.Equals(usual) ? null : FillOf(fill);
            }

            static (ChartLines?, ChartLines?, ChartLines?, UpDownBars?) LinesOf(ChartGroup group)
            {
                return group switch
                {
                    LineChartGroup line => (line.DropLines, line.HighLowLines, null, line.UpDownBars),
                    StockChartGroup stock => (stock.DropLines, stock.HighLowLines, null, stock.UpDownBars),
                    AreaChartGroup area => (area.DropLines, null, null, null),
                    BarChartGroup bars => (null, null, bars.SeriesLines, null),
                    _ => default,
                };
            }
        }

        private void AddAxes(Chart chart, Chart own, string at, Entry entry)
        {
            var axes = new List<(string Target, JsonObject Members)>();
            foreach (ChartAxis axis in chart.PlotArea.Axes)
            {
                if (own.PlotArea.GetAxis(axis.Role) is not { } usual)
                {
                    Miss($"the axis {axis.Role}");
                    continue;
                }

                string name = axis.Role switch
                {
                    AxisRole.PrimaryCategory => "category",
                    AxisRole.PrimaryValue => "value",
                    AxisRole.SecondaryCategory => "secondaryCategory",
                    AxisRole.SecondaryValue => "secondaryValue",
                    _ => "series",
                };
                string target = $"{at}/axis:{name}";
                axes.Add((target, AxisOf(axis, usual)));
                AddChartText(axis.TextFormat, usual.TextFormat, target, entry);
                if (axis.Title is { } title)
                {
                    using var fresh = Presentation.Create();
                    // A title of an axis has no format of its own when it is new.
                    ChartAxis bare = fresh.Slides.Add(fresh.Layouts[0]).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(5), Length.FromInches(5))).Chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
                    AddChartText(title.TextFormat, bare.SetTitle("x").TextFormat, target + "/title", entry);
                }

                MissFormat(axis.Format, usual.Format, $"the axis {name}", hasLine: true);
            }

            entry.Own.AddRange(axes.Where(static a => a.Members.Count > 0).Select(static a =>
            {
                JsonObject op = Obj(("op", "setAxis"), ("target", a.Target));
                foreach ((string name, JsonNode? value) in a.Members)
                {
                    op[name] = value?.DeepClone();
                }

                return op;
            }));
        }

        private JsonObject AxisOf(ChartAxis axis, ChartAxis usual)
        {
            JsonObject members = Obj(
                ("visible", axis.IsDeleted == usual.IsDeleted ? null : !axis.IsDeleted), ("title", axis.Title is { } title && title.GetEffectiveText() != usual.Title?.GetEffectiveText() ? title.GetEffectiveText() : null),
                ("min", axis.Scaling.Minimum == usual.Scaling.Minimum ? null : axis.Scaling.Minimum ?? (object)"auto"), ("max", axis.Scaling.Maximum == usual.Scaling.Maximum ? null : Near(axis.Scaling.Maximum) ?? (object)"auto"),
                ("majorUnit", axis.MajorUnit == usual.MajorUnit ? null : axis.MajorUnit ?? (object)"auto"), ("minorUnit", axis.MinorUnit == usual.MinorUnit ? null : axis.MinorUnit ?? (object)"auto"),
                ("logBase", axis.Scaling.LogBase == usual.Scaling.LogBase ? null : axis.Scaling.LogBase), ("reversed", axis.Scaling.Orientation == usual.Scaling.Orientation ? null : axis.Scaling.Orientation == AxisOrientation.MaxMin),
                ("numberFormat", NumberFormatOf(axis.NumberFormat, usual.NumberFormat)), ("tickLabelPosition", axis.TickLabelPosition == usual.TickLabelPosition ? null : Camel(axis.TickLabelPosition)),
                ("majorTickMark", axis.MajorTickMark == usual.MajorTickMark ? null : Camel(axis.MajorTickMark)), ("minorTickMark", axis.MinorTickMark == usual.MinorTickMark ? null : Camel(axis.MinorTickMark)),
                ("line", ChangeOf(axis.Format, usual.Format)), ("majorGridlines", Gridlines(axis.MajorGridlines, usual.MajorGridlines)), ("minorGridlines", Gridlines(axis.MinorGridlines, usual.MinorGridlines)),
                ("crosses", axis.Crosses == usual.Crosses && axis.CrossesAt == usual.CrossesAt ? null : axis.Crosses switch { AxisCrosses.Value => axis.CrossesAt, AxisCrosses.Maximum => "max", AxisCrosses.Minimum => "min", _ => "autoZero" }),
                ("displayUnits", axis.DisplayUnits is not { } units || Equals(units, usual.DisplayUnits) ? null : units.Custom ?? (object)Camel(units.BuiltIn!.Value)),
                ("labelRotation", axis.TickLabelRotation is not { } turn || turn == usual.TickLabelRotation ? null : Degrees(turn)), ("tickLabelSkip", axis.TickLabelSkip == usual.TickLabelSkip ? null : axis.TickLabelSkip),
                ("tickMarkSkip", axis.TickMarkSkip == usual.TickMarkSkip ? null : axis.TickMarkSkip), ("position", axis.Position == usual.Position ? null : Camel(axis.Position)));
            if (axis.Title is null && usual.Title is not null)
            {
                members["title"] = null;
            }

            return members;

            JsonNode? Gridlines(ChartLines? lines, ChartLines? before)
            {
                return lines is null ? before is null ? null : false : ChangeOf(lines.Format, before?.Format) ?? (before is null ? true : null);
            }

            static double? Near(double? value)
            {
                return value is { } own ? Math.Round(own, 4) : null;
            }
        }

        // The line of a part of a chart when it is another than that of a new chart, whose members stay unless the operation names them.
        private JsonNode? ChangeOf(ChartElementFormat format, ChartElementFormat? usual)
        {
            if (format.Line is not { } line || line.Equals(usual?.Line))
            {
                return null;
            }

            JsonNode? change = LineOf(line, usual?.GetEffective().Line);
            if (change is JsonObject members && line.Width is null && usual?.Line?.Width is not null)
            {
                members["width"] = Size(format.GetEffective().Line.Width.Value);
            }

            return change;
        }

        private static JsonObject? NumberFormatOf(AxisNumberFormat? format, AxisNumberFormat? usual)
        {
            return format is not { } own || own.Equals(usual) ? null : Obj(("code", own.FormatCode), ("sourceLinked", own.SourceLinked ? true : null));
        }

        private void AddSeries(DataSeries series, DataSeries own, string target, Entry entry)
        {
            JsonObject members = FormatOf(series.Format, own.Format, "the series");
            Append(
                members, ("marker", MarkerOf(series.Marker, own.Marker)), ("smooth", series.Smooth == own.Smooth ? null : series.Smooth), ("invertIfNegative", series.InvertIfNegative == own.InvertIfNegative ? null : series.InvertIfNegative),
                ("invertedFill", series.InvertedFillColor is { } inverted && !inverted.Equals(own.InvertedFillColor) ? ColorOf(inverted) : null), ("explosion", series.Explosion == own.Explosion ? null : series.Explosion),
                ("shape", series.Shape is { } shape && shape != own.Shape ? Camel(shape) : null));
            AddOwn(entry, Obj(("op", "setSeriesFormat"), ("target", target)), members);
            foreach (DataPointFormat point in series.PointFormats)
            {
                DataPointFormat? before = own.PointFormats.FirstOrDefault(p => p.Index == point.Index);
                JsonObject look = FormatOf(point.Format, before?.Format, "a point");
                Append(look, ("marker", MarkerOf(point.Marker, before?.Marker)), ("explosion", point.Explosion == before?.Explosion ? null : point.Explosion), ("invertIfNegative", point.InvertIfNegative == before?.InvertIfNegative ? null : point.InvertIfNegative));
                AddOwn(entry, Obj(("op", "setPointFormat"), ("target", Say($"{target}/point:{point.Index}"))), look);
            }

            if (series.DataLabels is { } labels)
            {
                AddLabels(labels, own.DataLabels, target, entry, Obj(("leaderLines", labels.ShowLeaderLines == own.DataLabels?.ShowLeaderLines ? null : labels.ShowLeaderLines)));
                foreach (PointLabel label in labels.Labels)
                {
                    string at = Say($"{target}/point:{label.Index}");
                    AddLabels(label, labels, at, entry, Obj(("text", label.Text?.PlainText), ("delete", label.IsDeleted ? true : null)));
                    AddLayout(label.Layout, null, false, at + "/dataLabels", entry);
                }
            }

            foreach (Trendline line in series.Trendlines)
            {
                entry.Own.Add(Obj(
                    ("op", "addTrendline"), ("target", target), ("type", Camel(line.Type)), ("order", line.Type == TrendlineKind.Polynomial && line.Order != 2 ? line.Order : null), ("period", line.Type == TrendlineKind.MovingAverage && line.Period != 2 ? line.Period : null),
                    ("forward", line.Forward == 0 ? null : line.Forward), ("backward", line.Backward == 0 ? null : line.Backward), ("intercept", line.Intercept), ("displayEquation", line.DisplayEquation ? true : null),
                    ("displayRSquared", line.DisplayRSquared ? true : null), ("name", line.Name), ("line", line.Format.Line is { } stroke ? LineOf(stroke, null) : null)));
            }

            foreach (ErrorBars bars in series.ErrorBars)
            {
                entry.Own.Add(Obj(
                    ("op", "setErrorBars"), ("target", target), ("direction", bars.Direction == ErrorBarDirection.X ? "x" : null), ("type", bars.Type == ErrorBarSides.Both ? null : Camel(bars.Type)), ("valueType", Camel(bars.ValueType)),
                    ("value", bars.ValueType is ErrorAmountKind.Custom or ErrorAmountKind.StandardError ? null : bars.Value), ("plus", bars.Plus is { } plus ? Values(plus) : null), ("minus", bars.Minus is { } minus ? Values(minus) : null),
                    ("noEndCap", bars.NoEndCap ? true : null), ("line", bars.Format.Line is { } stroke ? LineOf(stroke, null) : null)));
            }

            static double[] Values(ChartValues values)
            {
                return [.. Enumerable.Range(0, values.PointCount).Select(i => values.GetValue(i, 0).Number)];
            }
        }

        private JsonObject FormatOf(ChartElementFormat format, ChartElementFormat? usual, string part)
        {
            if (!Equals(format.Shape3D, usual?.Shape3D))
            {
                Miss($"the bevel of {part} (setSeriesFormat and setPointFormat have no 3D)");
            }

            return Obj(("fill", format.Fill is { } fill && !fill.Equals(usual?.Fill) ? FillOf(fill) : null), ("line", format.Line is { } line && !line.Equals(usual?.Line) ? LineOf(line, null) : null),
                ("effects", format.Effects is { } effects && !effects.Equals(usual?.Effects) && (usual?.Effects is not null || effects is not EffectList { IsEmpty: true }) ? EffectsOf(effects) : null));
        }

        private JsonObject? MarkerOf(Marker? marker, Marker? usual)
        {
            if (marker is null)
            {
                return null;
            }

            JsonObject result = Obj(("symbol", marker.Symbol == usual?.Symbol ? null : Camel(marker.Symbol)), ("size", marker.Size == usual?.Size ? null : marker.Size));
            JsonObject look = FormatOf(marker.Format, usual?.Format, "a marker");
            if (look.Remove("effects"))
            {
                Miss("the effects of a marker (marker has only fill and line)");
            }

            Append(result, [.. look.Select(static m => (m.Key, (object?)m.Value))]);
            return result.Count == 0 ? null : result;
        }

        private void AddLabels(DataLabelProperties labels, DataLabelProperties? usual, string target, Entry entry, JsonObject more)
        {
            JsonObject show = Obj(
                ("value", Other(labels.ShowValue, usual?.ShowValue)), ("categoryName", Other(labels.ShowCategoryName, usual?.ShowCategoryName)), ("seriesName", Other(labels.ShowSeriesName, usual?.ShowSeriesName)),
                ("percentage", Other(labels.ShowPercentage, usual?.ShowPercentage)), ("bubbleSize", Other(labels.ShowBubbleSize, usual?.ShowBubbleSize)), ("legendKey", Other(labels.ShowLegendKey, usual?.ShowLegendKey)));
            RichText.RunProperties run = labels.TextFormat.DefaultRun;
            RichText.RunProperties? before = usual?.TextFormat.DefaultRun;
            JsonObject members = Obj(
                ("show", show.Count == 0 ? null : show), ("position", labels.Position is { } position && position != usual?.Position ? Camel(position) : null), ("numberFormat", NumberFormatOf(labels.NumberFormat, usual?.NumberFormat)),
                ("separator", labels.Separator == usual?.Separator ? null : labels.Separator), ("fontSize", run.Size is { } size && size != before?.Size ? Points(size) : null),
                ("color", run.Fill is SolidFill solid && !solid.Equals(before?.Fill) ? ColorOf(solid.Color) : null));
            Append(members, [.. more.Select(static m => (m.Key, (object?)m.Value))]);
            AddOwn(entry, Obj(("op", "setDataLabels"), ("target", target)), members);
            AddOwn(entry, Obj(("op", "setChartText"), ("target", target)), Obj(
                ("bold", run.Bold == before?.Bold ? null : run.Bold), ("italic", run.Italic == before?.Italic ? null : run.Italic), ("fontFamily", run.Latin is { } font && font.Typeface != before?.Latin?.Typeface ? font.Typeface : null)));
            if (!Equals(labels.Format.Fill, usual?.Format.Fill) || !Equals(labels.Format.Line, usual?.Format.Line))
            {
                Miss("the fill and the line of the data labels (setDataLabels has none)");
            }

            static JsonNode? Other(bool? value, bool? usual)
            {
                // A label that shows nothing yet needs no word about what it does not show.
                return value == usual || (value == false && usual is null) ? null : value;
            }
        }
    }
}
