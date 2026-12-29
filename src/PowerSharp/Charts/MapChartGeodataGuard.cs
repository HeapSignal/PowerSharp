// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx.Charts.ChartEx;
using PowerSharp.OutOfScope;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Charts;

/// <summary>
/// Refuses edits of a map that need outlines the chart does not have (FR-CMP-008). The application that saved the map got them from its map service, which PowerSharp does not ask. A map without outlines is not guarded: the
/// application that opens it gets all of them.
/// </summary>
internal static class MapChartGeodataGuard
{
    /// <summary>Checks that the outlines of a map are of the regions that another part of the world shows.</summary>
    /// <param name="map">The settings of the map.</param>
    /// <param name="area">The other part.</param>
    /// <exception cref="FeatureNotSupportedException">The map has outlines, and they are of other regions or cannot be read.</exception>
    public static void RequireLevel(RegionMapSettings map, RegionMapArea area)
    {
        // The regions with data are always there, and the application chooses among those that it has.
        if (area == map.Area || area is RegionMapArea.Automatic or RegionMapArea.DataOnly || GeographyCacheMapper.GetOutlines(map) is not { } outlines || outlines.EntityTypes.Contains(GetEntityType(area)))
        {
            return;
        }

        Refuse(map.ChartOrNull, "The map has no outlines for the area " + area);
    }

    /// <summary>Remembers the regions of the maps of a chart before an edit of its data.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The regions of each series with outlines, or <see langword="null"/> when there is no such series.</returns>
    public static Dictionary<DataSeries, HashSet<string>>? Remember(Chart chart)
    {
        Dictionary<DataSeries, HashSet<string>>? known = null;
        if (chart.Kind == ChartKind.Extended)
        {
            foreach (DataSeries series in chart.Series)
            {
                if (series.Extended is RegionMapSettings map && GeographyCacheMapper.HasCache(map))
                {
                    (known ??= [])[series] = [.. GetRegions(series).Select(static region => region.Key)];
                }
            }
        }

        return known;
    }

    /// <summary>Checks that an edit of the data has added no region without an outline.</summary>
    /// <param name="chart">The chart after the edit.</param>
    /// <param name="known">What <see cref="Remember"/> returned before it.</param>
    /// <exception cref="FeatureNotSupportedException">There is such a region.</exception>
    public static void RequireRegions(Chart chart, Dictionary<DataSeries, HashSet<string>>? known)
    {
        if (known is null)
        {
            return;
        }

        foreach ((DataSeries series, HashSet<string> before) in known)
        {
            if (series.Extended is not RegionMapSettings map || GeographyCacheMapper.GetOutlines(map) is not { } outlines)
            {
                continue;
            }

            foreach ((string key, string name, string? id) in GetRegions(series))
            {
                if (!before.Contains(key) && !outlines.Names.Contains(name) && (id is null || !outlines.Ids.Contains(id)))
                {
                    Refuse(chart, "The map has no outline of the region \"" + MessageText.Sanitize(name) + "\"");
                }
            }
        }
    }

    /// <summary>Gets the kind of the regions that an area shows (<c>ST_EntityType</c>).</summary>
    /// <param name="area">The area.</param>
    /// <returns>The token.</returns>
    public static string GetEntityType(RegionMapArea area)
    {
        return area switch
        {
            RegionMapArea.PostalCode => "PostalCode",
            RegionMapArea.County => "AdminDistrict2",
            RegionMapArea.State => "AdminDistrict",
            RegionMapArea.CountryRegion or RegionMapArea.CountryRegionList or RegionMapArea.World => "CountryRegion",
            _ => "Region",
        };
    }

    // The names from the inside to the outside tell a region from others with the same name. An outer name is only at the first of its regions.
    private static IEnumerable<(string Key, string Name, string? Id)> GetRegions(DataSeries series)
    {
        ChartValues names = series.Categories;
        string[] path = new string[names.LevelCount];
        Array.Fill(path, string.Empty);
        for (int index = 0; index < names.PointCount && path.Length > 0; index++)
        {
            for (int level = 0; level < path.Length; level++)
            {
                ChartValue label = names.GetValue(index, level);
                path[level] = label.Kind != ChartValueKind.Blank ? label.ToString() : level == 0 ? string.Empty : path[level];
            }

            if (path[0].Length > 0)
            {
                ChartValue id = series.EntityIds?.GetOrBlank(index) ?? ChartValue.Blank;
                yield return (string.Join('\n', path), path[0], id.Kind == ChartValueKind.Blank ? null : id.ToString());
            }
        }
    }

    private static void Refuse(Chart? chart, string head)
    {
        OutOfScopeItem item = OutOfScopeRegister.Get(OutOfScopeKeys.MapChartGeodata);
        DiagnosticCode code = item.ExceptionCode(FormatErrorCodes.Write);
        string message = item.RefusalMessage(head + ", and PowerSharp gets none from a map service");
        var exception = new FeatureNotSupportedException(code, message);
        if (chart is null)
        {
            throw exception;
        }

        chart.Data.Reporter.ReportAndThrow(new Diagnostic { Code = code, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = message }, exception);
    }
}
