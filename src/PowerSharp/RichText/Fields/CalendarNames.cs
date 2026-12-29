// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading;

namespace PowerSharp.RichText;

/// <content>Reads the generated data, which is text and not code that fills 260 lists.</content>
internal static partial class CalendarNames
{
    private const int LinesOfALanguage = 9;

    private static IReadOnlyList<CalendarNameSet>? s_all;

    /// <summary>Gets the names by language, in the order of the spec.</summary>
    internal static IReadOnlyList<CalendarNameSet> All => LazyInitializer.EnsureInitialized(ref s_all, Read);

    private static IReadOnlyList<CalendarNameSet> Read()
    {
        string[] lines = Encoding.UTF8.GetString(Data).Split('\n');
        var all = new CalendarNameSet[lines.Length / LinesOfALanguage];
        for (int i = 0; i < all.Length; i++)
        {
            ReadOnlySpan<string> set = lines.AsSpan(i * LinesOfALanguage, LinesOfALanguage);
            all[i] = new CalendarNameSet(set[0], List(set[1]), List(set[2]), List(set[3]), List(set[4]), List(set[5]), List(set[6]), set[7], set[8]);
        }

        return Array.AsReadOnly(all);
    }

    private static ReadOnlyCollection<string> List(string line)
    {
        return Array.AsReadOnly(line.Split('\t'));
    }
}
