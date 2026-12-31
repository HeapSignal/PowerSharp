// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <content>The same codes for the encoder.</content>
internal sealed partial class JpegXrBlockCodes
{
    /// <summary>DECODE_ABS_LEVEL( ) of table 50, undone.</summary>
    internal static void WriteLevel(JpegXrBitWriter writer, JpegXrAdaptiveCode code, int level)
    {
        ReadOnlySpan<byte> starts = [2, 3, 4, 6, 10, 14, 18];
        ReadOnlySpan<byte> bits = [0, 0, 1, 2, 2, 2];
        int index = starts.Length - 1;
        while (level < starts[index])
        {
            index--;
        }

        code.Write(writer, index);
        if (index < bits.Length)
        {
            writer.Write((uint)(level - starts[index]), bits[index]);
            return;
        }

        int count = BitOperations.Log2((uint)level - 2);
        writer.Write((uint)Math.Min(count - 4, 15), 4);
        if (count >= 19)
        {
            writer.Write((uint)Math.Min(count - 19, 3), 2);
            if (count >= 22)
            {
                writer.Write((uint)count - 22, 3);
            }
        }

        writer.Write((uint)level - 2 - (1u << count), count);
    }

    /// <summary>DECODE_BLOCK( ) of table 72, undone, for a block that starts at place 1.</summary>
    /// <param name="writer">Takes the codes.</param>
    /// <param name="chroma">0 for the first component, 1 for the others.</param>
    /// <param name="places">The places of the coefficients that are not zero, 1 to 15 in rising order.</param>
    /// <param name="levels">The coefficients.</param>
    internal void WriteBlock(JpegXrBitWriter writer, int chroma, ReadOnlySpan<int> places, ReadOnlySpan<int> levels)
    {
        int context = 0;
        for (int k = 0; k < places.Length; k++)
        {
            int place = places[k];
            int run = place - (k == 0 ? 1 : places[k - 1] + 1);
            int next = k + 1 == places.Length ? 0 : places[k + 1] == place + 1 ? 1 : 2;
            int level = Math.Abs(levels[k]);
            int large = level > 1 ? 1 : 0;
            if (k == 0)
            {
                int adjacent = run == 0 ? 1 : 0;
                _first[chroma].Write(writer, adjacent | (large << 1) | (next << 2));
                context = adjacent & next;
            }
            else
            {
                WriteRun(writer, run, 15 - places[k - 1] - 1);
                switch (place)
                {
                    case < 14:
                        _next[(chroma * 2) + context].Write(writer, large | (next << 1));
                        break;
                    case 14:
                        codes.IndexAtEnd.Write(writer, large | (next << 1));
                        break;
                    default:
                        writer.Write((uint)large, 1);
                        break;
                }

                context &= next;
            }

            writer.Write(levels[k] < 0);
            if (large != 0)
            {
                WriteLevel(writer, _levels[context], level);
            }

            if (k == 0)
            {
                WriteRun(writer, run, 14);
            }
        }
    }

    // DECODE_RUN( ) of table 73, undone; the code before it tells whether there is a run.
    private void WriteRun(JpegXrBitWriter writer, int run, int longest)
    {
        ReadOnlySpan<byte> starts = [1, 2, 3, 5, 7, 1, 2, 3, 5, 7, 1, 2, 3, 4, 5];
        ReadOnlySpan<byte> bits = [0, 0, 1, 1, 3, 0, 0, 1, 1, 2, 0, 0, 0, 0, 1];
        if (run == 0 || longest < 2)
        {
            return;
        }

        if (longest < 5)
        {
            codes.ShortRun[longest - 2].Write(writer, run - 1);
            return;
        }

        int offset = longest switch { < 7 => 10, < 11 => 5, _ => 0 };
        int index = 4;
        while (run < starts[offset + index])
        {
            index--;
        }

        codes.RunIndex.Write(writer, index);
        writer.Write((uint)(run - starts[offset + index]), bits[offset + index]);
    }
}
