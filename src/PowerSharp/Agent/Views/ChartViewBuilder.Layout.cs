// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using Members = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, PowerSharp.AgentInterface.Views.DeckViewValue>>;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What the detail level Layout adds: only what the chart declares (FR-CHM-422).</summary>
internal sealed partial class ChartViewBuilder
{
    private static void AddLayout(Members members, Chart chart)
    {
        Members legend = [];
        Add(legend, "visible", chart.Legend is not null);
        if (chart.Legend is { } shown)
        {
            legend.Add(new("position", Token(shown.Position)));
            Add(legend, "overlay", shown.Overlay);
            if (shown.SideAlignment is { } along)
            {
                legend.Add(new("sideAlignment", Token(along)));
            }

            AddManual(legend, "layout", shown.Layout);
        }

        members.Add(new("legend", Object(legend)));
        if (chart.PlotArea.Layout is { } plot)
        {
            Members area = [];
            AddManual(area, "layout", plot, isPlotArea: true);
            members.Add(new("plotArea", Object(area)));
        }

        AddManual(members, "titleLayout", chart.Title?.Layout);
        Members place = [];
        if (chart.Title?.SidePosition is { } side)
        {
            place.Add(new("sidePosition", Token(side)));
        }

        if (chart.Title?.SideAlignment is { } alignment)
        {
            place.Add(new("sideAlignment", Token(alignment)));
        }

        if (place.Count > 0)
        {
            members.Add(new("titlePlace", Object(place)));
        }
    }

    // The layout that setChartLayout takes. Only the plot area has a target.
    private static void AddManual(Members members, string name, ManualLayout? layout, bool isPlotArea = false)
    {
        if (layout is null)
        {
            return;
        }

        Members value = [new("xMode", Token(layout.XMode)), new("yMode", Token(layout.YMode))];
        if (isPlotArea)
        {
            value.Insert(0, new("target", Token(layout.Target)));
        }

        if (layout.WidthMode != LayoutMode.Factor)
        {
            value.Add(new("widthMode", Token(layout.WidthMode)));
        }

        if (layout.HeightMode != LayoutMode.Factor)
        {
            value.Add(new("heightMode", Token(layout.HeightMode)));
        }

        Add(value, "x", layout.X);
        Add(value, "y", layout.Y);
        Add(value, "width", layout.Width);
        Add(value, "height", layout.Height);
        members.Add(new(name, Object(value)));
    }

    private static void AddAxisLayout(Members members, ChartAxis axis)
    {
        AxisScaling scaling = axis.Scaling;
        Add(members, "min", scaling.Minimum);
        Add(members, "max", scaling.Maximum);
        Add(members, "majorUnit", axis.MajorUnit);
        Add(members, "minorUnit", axis.MinorUnit);
        Add(members, "logBase", scaling.LogBase);
        Add(members, "reversed", scaling.Orientation == AxisOrientation.MaxMin);
        if (axis.NumberFormat is { } format)
        {
            members.Add(new("numberFormat", Object([new("code", DeckViewValue.FromText(format.FormatCode)), new("sourceLinked", DeckViewValue.FromBoolean(format.SourceLinked))])));
        }

        members.Add(new("crosses", axis is { Crosses: AxisCrosses.Value, CrossesAt: { } at } ? DeckViewValue.FromNumber(at) : DeckViewValue.FromToken(SetAxisOperations.CrossesName(axis.Crosses))));
        if (axis.DisplayUnits is { } units)
        {
            if (units.BuiltIn is { } builtIn)
            {
                members.Add(new("displayUnits", Token(builtIn)));
            }
            else
            {
                Add(members, "displayUnits", units.Custom);
            }
        }

        Add(members, "labelRotation", axis.TickLabelRotation?.Degrees);
        Add(members, "tickLabelSkip", axis.TickLabelSkip);
        Add(members, "visible", !(axis.IsDeleted || axis.IsHidden));
    }
}
