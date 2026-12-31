// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.DocsSite;

/// <summary>Writes the path data of SVG the short way: with horizontal and vertical lines, smooth curves, and points relative to the last one where that is shorter.</summary>
internal static partial class PathWriter
{
    // What a hundredth of a pixel would not show.
    private const double Exact = 0.004;

    // So many commands of a kind are a row.
    private const int LongRow = 6;

    [GeneratedRegex(@"[A-Za-z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex Token();

    /// <param name="path">Path data with absolute commands only: M, L, H, V, C, Q, A and Z.</param>
    public static string Shorten(string path)
    {
        List<(char Command, double[] Numbers)> commands = Read(path);
        // The points where a curve begins or ends tell how exact the author was, and not its handles, which may come from an arc.
        int decimals = Enumerable.Range(0, 2).FirstOrDefault(d => commands.All(c => c.Numbers.All(n => Math.Abs(n - Math.Round(n, d)) < Exact)), 2);
        int exact = Enumerable.Range(0, 2).FirstOrDefault(d => commands.All(c => c.Numbers.TakeLast(2).All(n => Math.Abs(n - Math.Round(n, d)) < Exact)), 2);
        List<(char Command, double[] Numbers)> arcs = WithArcs(commands, exact);
        if (arcs.Any(static c => c.Command == 'A'))
        {
            decimals = arcs.Any(static c => c.Command is 'C' or 'Q') ? Math.Max(decimals, exact) : exact;
            commands = arcs;
        }

        var result = new StringBuilder();
        // The letter of the last command, and how many more like it follow: in a long row it is written once.
        char letterBefore = ' ';
        int[] rows = RowsOf(commands);
        int index = -1;
        (double X, double Y) at = default, start = default;
        // The point that the next smooth curve mirrors.
        (double X, double Y)? handle = null;
        foreach ((char command, double[] given) in commands)
        {
            double[] n = [.. given.Select(v => Round(v))];
            (double X, double Y)? next = null;
            string text;
            index++;
            switch (command)
            {
                case 'Z':
                    text = "Z";
                    at = start;
                    break;
                case 'H':
                    text = Shorter("H", [n[0]], "h", [n[0] - at.X]);
                    at.X = n[0];
                    break;
                case 'V':
                    text = Shorter("V", [n[0]], "v", [n[0] - at.Y]);
                    at.Y = n[0];
                    break;
                case 'L' when n[1] == at.Y:
                    text = Shorter("H", [n[0]], "h", [n[0] - at.X]);
                    at = (n[0], n[1]);
                    break;
                case 'L' when n[0] == at.X:
                    text = Shorter("V", [n[1]], "v", [n[1] - at.Y]);
                    at = (n[0], n[1]);
                    break;
                case 'A':
                    string shape = string.Join(' ', given.Take(5).Select(static v => v.ToString(CultureInfo.InvariantCulture))) + " ";
                    text = Shorter("A" + shape, [n[5], n[6]], "a" + shape, [n[5] - at.X, n[6] - at.Y]);
                    at = (n[5], n[6]);
                    break;
                default:
                    bool isSmooth = command == 'C' && handle is { } last && Math.Abs((2 * at.X) - last.X - n[0]) < 0.02 && Math.Abs((2 * at.Y) - last.Y - n[1]) < 0.02;
                    string letter = isSmooth ? "S" : command.ToString();
                    double[] points = isSmooth ? n[2..] : n;
                    (double x, double y) = at;
                    // A path may begin with a relative point, but nobody expects it.
                    text = command == 'M' && result.Length == 0
                        ? letter + Join(points)
                        : Shorter(letter, points, letter.ToLowerInvariant(), [.. points.Select((v, i) => v - (i % 2 == 0 ? x : y))]);
                    next = command == 'C' ? (n[2], n[3]) : null;
                    at = (n[^2], n[^1]);
                    start = command == 'M' ? at : start;
                    break;
            }

            handle = next;
            bool isRepeated = rows[index] >= LongRow && text[0] == letterBefore && text[0] is not ('Z' or 'M' or 'm');
            letterBefore = text[0];
            _ = result.Append(result.Length == 0 ? "" : " ").Append(isRepeated ? text[1..] : text);
        }

        return result.ToString();

        double Round(double value)
        {
            double rounded = Math.Round(value, decimals);
            return rounded == 0 ? 0 : rounded;
        }

        string Join(double[] numbers)
        {
            return string.Join(' ', numbers.Select(v => Round(v).ToString(CultureInfo.InvariantCulture)));
        }

        string Shorter(string letter, double[] numbers, string relative, double[] offsets)
        {
            string whole = letter + Join(numbers);
            string part = relative + Join(offsets);
            return part.Length < whole.Length ? part : whole;
        }
    }

    // How long the row of commands of one kind is that each command stands in.
    private static int[] RowsOf(List<(char Command, double[] Numbers)> commands)
    {
        int[] rows = new int[commands.Count];
        for (int i = 0; i < rows.Length;)
        {
            int next = i;
            while (next < rows.Length && commands[next].Command == commands[i].Command)
            {
                next++;
            }

            Array.Fill(rows, next - i, i, next - i);
            i = next;
        }

        return rows;
    }

    /// <summary>The commands of path data.</summary>
    /// <exception cref="FormatException">The path has a relative command, or one for a smooth curve.</exception>
    public static List<(char Command, double[] Numbers)> Read(string path)
    {
        var commands = new List<(char, double[])>();
        char command = 'M';
        var numbers = new List<double>();
        foreach (Match token in Token().Matches(path))
        {
            if (char.IsAsciiLetter(token.Value[0]))
            {
                command = token.Value[0];
                if (command == 'Z')
                {
                    commands.Add(('Z', []));
                }

                continue;
            }

            numbers.Add(double.Parse(token.Value, CultureInfo.InvariantCulture));
            if (numbers.Count == command switch { 'H' or 'V' => 1, 'C' => 6, 'Q' => 4, 'A' => 7, 'M' or 'L' => 2, _ => throw new FormatException($"The path has the command {command}.") })
            {
                commands.Add((command, [.. numbers]));
                numbers.Clear();
                command = command == 'M' ? 'L' : command;
            }
        }

        return commands;
    }
}
