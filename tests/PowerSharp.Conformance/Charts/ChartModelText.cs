// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using PowerSharp.Charts;

namespace PowerSharp.Conformance.Charts;

/// <summary>Lists all public values below an object of the model, each with the names of the properties that lead to it, so that two readings can be compared.</summary>
internal static class ChartModelText
{
    private const int MaxDepth = 14;

    // What leads out of the chart, or makes something new when it is read.
    private static readonly HashSet<string> s_left = new(StringComparer.Ordinal) { "Parent", "Presentation", "Slide", "Owner", "Frame", "Chart", "SyncRoot", "Extensions", "Theme" };
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> s_properties = new();

    /// <summary>Lists the values.</summary>
    /// <param name="root">The object.</param>
    public static HashSet<string> Of(object root)
    {
        var lines = new HashSet<string>(StringComparer.Ordinal);
        Add(root, string.Empty, 0, new HashSet<object>(ReferenceEqualityComparer.Instance), lines);
        return lines;
    }

    private static void Add(object? value, string path, int depth, HashSet<object> above, HashSet<string> lines)
    {
        Type? type = value?.GetType();
        if (value is null || type!.IsPrimitive || type.IsEnum || value is string || (type.Namespace?.StartsWith("PowerSharp", StringComparison.Ordinal) != true && value is not IEnumerable))
        {
            _ = lines.Add(path + "=" + (value is null ? "-" : Convert.ToString(value, CultureInfo.InvariantCulture)));
            return;
        }

        if (depth > MaxDepth || (!type.IsValueType && !above.Add(value)))
        {
            return;
        }

        object node = value;
        PropertyInfo[] properties = s_properties.GetOrAdd(type, static type => [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.GetIndexParameters().Length == 0 && !s_left.Contains(property.Name))]);
        if (type.IsValueType || properties.Length == 0)
        {
            _ = lines.Add(path + "=" + Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        foreach (PropertyInfo property in type.Namespace?.StartsWith("PowerSharp", StringComparison.Ordinal) == true ? properties : [])
        {
            object? inner;
            try
            {
                inner = property.GetValue(value);
            }
            catch (TargetInvocationException)
            {
                continue;
            }

            Add(inner, path + "/" + property.Name, depth + 1, above, lines);
        }

        // Points have an enumerator of their own.
        if (value is ChartValues points)
        {
            value = Enumerable.Range(0, points.PointCount).Select(index => (object)points[index]).ToArray();
        }

        if (value is IEnumerable items)
        {
            int index = 0;
            foreach (object? item in items.Cast<object?>().ToArray())
            {
                Add(item, path + "[" + index++.ToString(CultureInfo.InvariantCulture) + "]", depth + 1, above, lines);
            }

            _ = lines.Add(path + "/Count=" + index.ToString(CultureInfo.InvariantCulture));
        }

        _ = above.Remove(node);
    }
}
