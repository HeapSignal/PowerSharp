// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>What the feature plan of an item depends on besides the face.</summary>
/// <param name="Script">The script, which also chooses the script shaper.</param>
/// <param name="Language">The language.</param>
/// <param name="Direction">The direction.</param>
/// <param name="Vertical">Whether the text is vertical.</param>
/// <param name="Ligatures">Whether the optional ligatures are on.</param>
/// <param name="Kerning">Whether kerning is on at the size of the item.</param>
/// <param name="SmallCaps">Whether small capitals are on.</param>
/// <param name="Coordinates">The variation instance.</param>
internal readonly record struct FeaturePlanKey(
    ScriptTag Script,
    LanguageSystemTag Language,
    TextDirection Direction,
    bool Vertical,
    bool Ligatures,
    bool Kerning,
    bool SmallCaps,
    VariationCoordinates Coordinates);

/// <summary>
/// The feature plans of a face. Making a plan reads the feature lists of the font, which took longer than shaping a short text with it; a document needs a few plans of a
/// face. Any thread may ask.
/// </summary>
internal sealed class FeaturePlanCache
{
    /// <summary>The most plans that are kept. When there is one more, the cache starts anew.</summary>
    public const int Capacity = 32;

    private Entry[] _entries = [];

    /// <summary>Gets a plan.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The plan, or <see langword="null"/> when it is not kept.</returns>
    public FeaturePlan? Find(in FeaturePlanKey key)
    {
        foreach (Entry entry in Volatile.Read(ref _entries))
        {
            if (entry.Key.Equals(key))
            {
                return entry.Plan;
            }
        }

        return null;
    }

    /// <summary>Keeps a plan. Of two threads that add at the same time, the plan of one may be lost, which only costs time.</summary>
    /// <param name="key">The key.</param>
    /// <param name="plan">The plan.</param>
    public void Add(in FeaturePlanKey key, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        Entry[] entries = Volatile.Read(ref _entries);
        var added = new Entry(key, plan);
        Volatile.Write(ref _entries, entries.Length >= Capacity ? [added] : [.. entries, added]);
    }

    private sealed record Entry(FeaturePlanKey Key, FeaturePlan Plan);
}
