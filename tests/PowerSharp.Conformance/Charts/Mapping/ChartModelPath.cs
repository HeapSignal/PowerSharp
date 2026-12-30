// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>
/// Reads and sets a member of a chart by its path, such as <c>PlotArea.Axes[1].Scaling.Maximum</c>. An index in brackets is a position, a level behind a comma, or the value of a member, as in <c>[Element=Title]</c>.
/// <c>!</c> at the end gives the name of the type. The anchors of user shapes are <c>UserShapes.Anchors</c>.
/// </summary>
internal static class ChartModelPath
{
    /// <summary>The text of null.</summary>
    public const string Null = "-";

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>Gets a member as text; lengths are in EMU.</summary>
    public static string Get(Chart chart, string path)
    {
        object? value = chart;
        foreach (string step in path.TrimEnd('!').Split('.'))
        {
            value = value is null ? null : Follow(value, step);
        }

        return value is null ? Null : path.EndsWith('!') ? value.GetType().Name : value is Length length ? length.Emu.ToString(CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture)!;
    }

    /// <summary>Sets a member.</summary>
    /// <returns>False when it has no public setter, or a value of a type that a text does not stand for.</returns>
    public static bool Set(Chart chart, string path, string value)
    {
        return !path.EndsWith('!') && Set(chart, path.Split('.'), value) is not null;
    }

    // Gives what the owner has to be afterwards: itself, or a copy when it cannot be changed.
    private static object? Set(object owner, ReadOnlySpan<string> path, string value)
    {
        if (path.Length == 1 && owner.GetType().GetProperty(path[0], BindingFlags.Public | BindingFlags.Instance) is { } last)
        {
            return TryParse(last.PropertyType, value, out object? parsed) ? Store(owner, last, parsed) : null;
        }

        if (owner is ChartUserShapes drawing && path[0].StartsWith("Anchors[", StringComparison.Ordinal))
        {
            Shape shape = drawing.Shapes[int.Parse(path[0]["Anchors[".Length..^1], CultureInfo.InvariantCulture)];
            if (Set(drawing.GetAnchor(shape), path[1..], value) is not ChartShapeAnchor anchor)
            {
                return null;
            }

            drawing.SetAnchor(shape, anchor);
            return owner;
        }

        // The entries of a style part are read, and only its number is written; what is not public has no setter for anybody.
        if (path.Length == 1 || owner is ChartStyleEntry || owner.GetType().GetProperty(path[0].Split('[')[0], BindingFlags.Public | BindingFlags.Instance) is null || Follow(owner, path[0]) is not { } next || Set(next, path[1..], value) is not { } changed)
        {
            return null;
        }

        return ReferenceEquals(changed, next) && !next.GetType().IsValueType ? owner : owner.GetType().GetProperty(path[0]) is { } property ? Store(owner, property, changed) : null;
    }

    private static object? Store(object owner, PropertyInfo property, object? value)
    {
        if (property.SetMethod is not { IsPublic: true } setter)
        {
            return null;
        }

        if (setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)))
        {
            owner = typeof(object).GetMethod(nameof(MemberwiseClone), Any)!.Invoke(owner, null)!;
        }

        property.SetValue(owner, value);
        return owner;
    }

    private static object? Follow(object owner, string step)
    {
        string[] parts = step.TrimEnd(']').Split('[');
        object? value = owner is ChartUserShapes drawing && parts[0] == "Anchors"
            ? drawing.Shapes.Select(drawing.GetAnchor).ToArray()
            : (owner.GetType().GetProperty(parts[0], Any) ?? throw new ArgumentException($"{owner.GetType().Name} has no {parts[0]}.", nameof(step))).GetValue(owner);
        if (parts.Length == 1 || value is null)
        {
            return value;
        }

        if (parts[1].Split('=') is [string name, string wanted])
        {
            return ((IEnumerable)value).Cast<object>().SingleOrDefault(item => item.GetType().GetProperty(name, Any)!.GetValue(item)?.ToString() == wanted);
        }

        int[] at = [.. parts[1].Split(',').Select(static number => int.Parse(number, CultureInfo.InvariantCulture))];
        return value is ChartValues values
            ? at[0] >= values.PointCount ? null : at.Length > 1 ? values.GetValue(at[0], at[1]) : values[at[0]]
            : ((IEnumerable)value).Cast<object>().ElementAtOrDefault(at[0]);
    }

    private static bool TryParse(Type type, string text, out object? value)
    {
        value = null;
        Type inner = Nullable.GetUnderlyingType(type) ?? type;
        if (text == Null)
        {
            return inner != type || !type.IsValueType;
        }

        value = inner.IsEnum ? Enum.Parse(inner, text)
            : inner == typeof(Length) ? new Length(long.Parse(text, CultureInfo.InvariantCulture))
            : inner == typeof(string) || inner.IsPrimitive ? Convert.ChangeType(text, inner, CultureInfo.InvariantCulture)
            : null;
        return value is not null;
    }
}
