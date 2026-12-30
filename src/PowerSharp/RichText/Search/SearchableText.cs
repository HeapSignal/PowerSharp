// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// The searchable text of a paragraph (spec 11 section 6.8.1, FR-TXT-294, FR-TXT-295): its agent text in which each field stands for
/// its cached text when fields are included and for U+FFFC otherwise, and each math and preserved item for U+FFFC. A snapshot: it
/// does not follow later edits.
/// </summary>
internal readonly struct SearchableText
{
    // The entries, or for a paragraph of one run, which most are, that run; its entry is made when it is asked for.
    private readonly Entry[]? _entries;
    private readonly Run? _single;

    private SearchableText(string text, Entry[]? entries, Run? single)
    {
        Text = text;
        _entries = entries;
        _single = single;
    }

    internal string Text { get; }

    internal static SearchableText Create(Paragraph paragraph, bool includeFields)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (paragraph.Items is [Run single])
        {
            return new SearchableText(single.Text, null, single);
        }

        if (paragraph.Items.Count == 0)
        {
            return new SearchableText(string.Empty, [], null);
        }

        int length = 0;
        bool onlyRuns = true;
        foreach (InlineItem item in paragraph.Items)
        {
            onlyRuns &= item is Run;
            length += item is Run run ? run.Text.Length : 1;
        }

        var entries = new Entry[paragraph.Items.Count];
        if (onlyRuns)
        {
            return new SearchableText(JoinRuns(paragraph.Items, entries, length), entries, null);
        }

        var builder = new StringBuilder(length);
        int count = 0;
        int agentStart = 0;
        foreach (InlineItem item in paragraph.Items)
        {
            int start = builder.Length;
            bool opaque = item switch
            {
                Run or LineBreak => false,
                TextField => !includeFields,
                _ => true,
            };
            if (opaque)
            {
                builder.Append(TextValidation.ObjectReplacement);
            }
            else
            {
                item.AppendAgentText(builder);
            }

            entries[count++] = new Entry(item, start, builder.Length - start, agentStart, opaque);
            agentStart += item.AgentLength;
        }

        return new SearchableText(builder.ToString(), entries, null);
    }

    // The text of runs is known in full, so that it needs no builder.
    private static string JoinRuns(IReadOnlyList<InlineItem> items, Entry[] entries, int length)
    {
        int start = 0;
        for (int i = 0; i < entries.Length; i++)
        {
            int count = ((Run)items[i]).Text.Length;
            entries[i] = new Entry(items[i], start, count, start, opaque: false);
            start += count;
        }

        return string.Create(length, entries, static (characters, runs) =>
        {
            foreach (Entry entry in runs)
            {
                ((Run)entry.Item).Text.CopyTo(characters[entry.Start..]);
            }
        });
    }

    /// <summary>
    /// Gets the first item standing as U+FFFC that the range covers, which no match may include, or <see langword="null"/>. A U+FFFC
    /// typed in a run is ordinary text.
    /// </summary>
    internal InlineItem? FindBarrier(int start, int length)
    {
        CheckRange(start, length);
        foreach (Entry entry in Entries())
        {
            if (entry.Opaque && entry.Start >= start && entry.Start < start + length)
            {
                return entry.Item;
            }
        }

        return null;
    }

    /// <summary>
    /// Maps an offset of the searchable text to the offset in the agent text of the paragraph. The two differ only behind a field that
    /// stands as U+FFFC.
    /// </summary>
    internal int ToAgentOffset(int offset)
    {
        CheckRange(offset, 0);
        int end = 0;
        foreach (Entry entry in Entries())
        {
            if (offset < entry.Start + entry.Length)
            {
                return entry.AgentStart + (offset - entry.Start);
            }

            end = entry.AgentStart + entry.Item.AgentLength;
        }

        return end;
    }

    private Entry[] Entries()
    {
        return _entries ?? (_single is null ? [] : [new Entry(_single, 0, Text.Length, 0, opaque: false)]);
    }

    private void CheckRange(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Text.Length - start);
    }

    private readonly struct Entry(InlineItem item, int start, int length, int agentStart, bool opaque)
    {
        public InlineItem Item { get; } = item;

        public int Start { get; } = start;

        public int Length { get; } = length;

        public int AgentStart { get; } = agentStart;

        public bool Opaque { get; } = opaque;
    }
}
