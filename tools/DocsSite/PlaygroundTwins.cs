// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.DocsPlayground;
using PowerSharp.Imaging;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.DocsSite;

/// <summary>The JSON operations that make the same deck as an example in C#.</summary>
/// <param name="Operations">The batch, for <c>Presentation.Create()</c>.</param>
/// <param name="Problems">What no operation can make, or what is wrong with the batch.</param>
/// <param name="Differences">Where the slides or the show of the two decks differ. None when they are equal.</param>
internal sealed record PlaygroundTwin(string Operations, IReadOnlyList<string> Problems, IReadOnlyList<string> Differences);

/// <summary>Writes the examples in C# as JSON operations, and makes sure that the operations make the same.</summary>
internal static partial class PlaygroundTwins
{
    // Lengths and colors are rounded for people, so what is drawn may be off by this much: a part of a point, or of an opacity.
    private const double Near = 0.25;
    private const double NearPart = 0.004;

    // Of 255.
    private const double NearBright = 5;

    // A path that moves a shape is cut into steps, which adds to it.
    private const double NearOnWay = 0.4;

    [GeneratedRegex("-?\\d+(?:\\.\\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex("\"keyframes\":\\[[^\\]]*\\]|\\bd=\"[^\"]+\"|'sha256-[^']+'|data:[^\"')]+|#[0-9A-Fa-f]{6}\\b|-?\\d+(?:\\.\\d+)?(?:[eE][-+]?\\d+)?")]
    private static partial Regex Value();

    /// <summary>Writes the deck that a workbench shows as operations, applies them in the other workbench, and compares.</summary>
    public static PlaygroundTwin Make(Workbench bench, Workbench other)
    {
        return Start(bench, other)();
    }

    /// <summary>Does the part of <see cref="Make"/> that needs the current folder. What it returns compares the two decks, which takes longer and can run beside others.</summary>
    public static Func<PlaygroundTwin> Start(Workbench bench, Workbench other)
    {
        var problems = new List<string>();
        Presentation deck = bench.Deck ?? throw new InvalidOperationException("There is no deck.");
        string operations = OperationsWriter.Write(deck, problems);
        return InFolder<Func<PlaygroundTwin>>(() =>
        {
            Outcome outcome = other.Apply(operations, null);
            problems.AddRange(outcome.Problems.Select(static p => $"operation {p.Operation}: {p.Code} {p.Message}"));
            return () => new PlaygroundTwin(operations, problems, [.. Compare(bench, other)]);
        });
    }

    /// <summary>Where the slides or the shows of two decks differ.</summary>
    private static IEnumerable<string> Compare(Workbench bench, Workbench other)
    {
        int count = bench.Deck!.Slides.Count;
        if (other.Deck?.Slides.Count != count)
        {
            yield return $"{count} slides and {other.Deck?.Slides.Count ?? 0}";
            yield break;
        }

        Dictionary<string, string> names = NamesOf(other.Deck, bench.Deck);
        for (int i = 0; i < count; i++)
        {
            if (Difference(bench.Draw(i), WithNumbersOf(other.Draw(i), names)) is { } difference)
            {
                yield return $"slide {i + 1}: {difference}";
            }
        }

        if (Difference(Sorted(ShowOf(bench)), Sorted(WithNumbersOf(ShowOf(other), names))) is { } inShow)
        {
            yield return $"show: {inShow}";
        }

        static string ShowOf(Workbench bench)
        {
            using var page = new MemoryStream();
            bench.Play(page);
            return Encoding.UTF8.GetString(page.GetBuffer(), 0, (int)page.Length);
        }
    }

    // Shapes have other numbers when they were made in another order, so "256-4" of one deck is "256-7" of the other, and so are the layers of the show.
    private static Dictionary<string, string> NamesOf(Presentation from, Presentation to)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < from.Slides.Count; i++)
        {
            (Slide a, Slide b) = (from.Slides[i], to.Slides[i]);
            names[$"\"id\":{a.Id},\"number\""] = $"\"id\":{b.Id},\"number\"";
            names[$"data-ref=\"slide:{a.Id}"] = $"data-ref=\"slide:{b.Id}";
            if (a.Layout is { Master: not null } design && b.Layout is { Master: { } master } layout && master != to.Masters[0] && design.Master == from.Masters[0])
            {
                // A layout stands for the other master with its layout.
                foreach ((Shape x, (Shape y, string page, string letter)) in PaintingOf(design).Zip([.. PaintingOf(master).Select(s => (s, $"master:{master.Id}", $"m{master.Id}")), .. PaintingOf(layout).Select(s => (s, $"layout:{layout.Id}", $"l{layout.Id}"))]))
                {
                    TakeName(x, y);
                    names[$"data-ref=\"layout:{design.Id}/shape:{x.Id}"] = $"data-ref=\"{page}/shape:{y.Id}";
                    names[$"l{design.Id}-{x.Id}"] = $"{letter}-{y.Id}";
                }
            }

            foreach ((Shape x, Shape y) in a.Shapes.Descendants().Zip(b.Shapes.Descendants()))
            {
                TakeName(x, y);
                names[$"data-ref=\"slide:{a.Id}/shape:{x.Id}"] = $"data-ref=\"slide:{b.Id}/shape:{y.Id}";
                names[$"s{a.Id}-{x.Id}"] = $"s{b.Id}-{y.Id}";
                names[$"\"a{i + 1}-{x.Id}\""] = $"\"a{i + 1}-{y.Id}\"";
                foreach ((SmartArtItem m, SmartArtItem n) in NodesOf(x).Zip(NodesOf(y)))
                {
                    names[$"/node:{m.Key.Value}"] = $"/node:{n.Key.Value}";
                }
            }
        }

        return names;

        static IEnumerable<Shape> PaintingOf(SlideBase page)
        {
            return page.Shapes.Descendants().Where(static s => s.Placeholder is null);
        }

        // A name such as "Table 3" is made from the number.
        static void TakeName(Shape x, Shape y)
        {
            if (y.Name.Length == 0 || UsualName().Replace(x.Name, "") == UsualName().Replace(y.Name, ""))
            {
                x.Name = y.Name;
            }
        }

        static IReadOnlyList<SmartArtItem> NodesOf(Shape shape)
        {
            return shape is DiagramShape frame ? frame.Diagram.GetAllNodes() : [];
        }
    }

    [GeneratedRegex("data-ref=\"(?:slide|layout):\\d+(?:/shape:\\d+)?|\\b[sl]\\d{3,}-\\d+|\"a\\d+-\\d+\"|/node:\\d+|\"id\":\\d+,\"number\"")]
    private static partial Regex NumberOfShape();

    [GeneratedRegex(" \\d+$")]
    private static partial Regex UsualName();

    private static string WithNumbersOf(string text, Dictionary<string, string> names)
    {
        return NumberOfShape().Replace(text, match => names.GetValueOrDefault(match.Value, match.Value));
    }

    // What the layers look like at the end, a rule on each line.
    [GeneratedRegex("(?<=<noscript><style[^>]*>)[^<]+")]
    private static partial Regex LayerRules();

    [GeneratedRegex("(?<=\"initial\":\\[)\\{[^{}]*\\}(?:,\\{[^{}]*\\})+(?=\\])")]
    private static partial Regex InitialLooks();

    // The page lists its layers by their numbers, and so it does what they look like before the first step.
    private static string Sorted(string page)
    {
        page = InitialLooks().Replace(page, static looks => string.Join(',', looks.Value[1..^1].Split("},{").Order(StringComparer.Ordinal).Select(static look => "{" + look + "}")));
        return LayerRules().Replace(page, static rules => string.Join('\n', rules.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)) + "\n");
    }

    /// <summary>The first place where two pictures or pages differ by more than rounding does, or null.</summary>
    internal static string? Difference(string first, string second)
    {
        MatchCollection a = Value().Matches(first), b = Value().Matches(second);
        int endOfA = 0, endOfB = 0;
        for (int i = 0; i <= Math.Max(a.Count, b.Count); i++)
        {
            Match? x = i < a.Count ? a[i] : null, y = i < b.Count ? b[i] : null;
            ReadOnlySpan<char> before = first.AsSpan(endOfA, (x?.Index ?? first.Length) - endOfA);
            if (!before.SequenceEqual(second.AsSpan(endOfB, (y?.Index ?? second.Length) - endOfB)) || (x is null) != (y is null) || (x is not null && !IsNear(x.Value, y!.Value)))
            {
                int same = x is null || y is null ? 0 : x.Value.AsSpan().CommonPrefixLength(y.Value);
                return $"\"{Around(first, (x?.Index ?? endOfA) + same)}\" and \"{Around(second, (y?.Index ?? endOfB) + same)}\"";
            }

            (endOfA, endOfB) = (x is null ? first.Length : x.Index + x.Length, y is null ? second.Length : y.Index + y.Length);
        }

        return null;

        static string Around(string text, int at)
        {
            int from = Math.Max(0, at - 70);
            return text[from..Math.Min(text.Length, at + 40)].ReplaceLineEndings(" ");
        }
    }

    private static bool IsNear(string a, string b)
    {
        if (a == b)
        {
            return true;
        }

        // The hash of a script or a style in the page: they are compared themselves.
        if (a[0] == '\'' && b[0] == '\'')
        {
            return true;
        }

        if (a[0] == 'd' && b[0] == 'd' && a.Contains(";base64,", StringComparison.Ordinal) && b.Contains(";base64,", StringComparison.Ordinal))
        {
            return IsSamePicture(a, b);
        }

        if (a[0] == '"' && b[0] == '"')
        {
            return IsSameMove(a, b);
        }

        if (a[0] == 'd' && b[0] == 'd')
        {
            return a[1] == '=' && b[1] == '=' && IsSameOutline(a[3..^1], b[3..^1]);
        }

        if (a[0] == '#' && b[0] == '#')
        {
            // A color that was mixed with a rounded opacity.
            return Enumerable.Range(0, 3).All(i => Math.Abs(Channel(a, i) - Channel(b, i)) <= 1);
        }

        return double.TryParse(a, CultureInfo.InvariantCulture, out double x) && double.TryParse(b, CultureInfo.InvariantCulture, out double y)
            && Math.Abs(x - y) <= (Math.Abs(x) <= 1 && Math.Abs(y) <= 1 ? NearPart : Near);

        static int Channel(string color, int i)
        {
            return int.Parse(color.AsSpan(1 + (2 * i), 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
    }

    // A shadow or a gradient of rounded numbers has pixels that are a little brighter or darker.
    private static bool IsSamePicture(string a, string b)
    {
        using RasterImage first = Decode(a), second = Decode(b);
        if (Math.Abs(first.Width - second.Width) > 2 || Math.Abs(first.Height - second.Height) > 2 || first.PixelFormat != second.PixelFormat)
        {
            return false;
        }

        // Each part of the picture is as bright in both.
        return PartsOf(first).Zip(PartsOf(second)).All(static p => Math.Abs(p.First - p.Second) <= NearBright);

        static RasterImage Decode(string text)
        {
            return RasterImage.Decode(Convert.FromBase64String(text[(text.IndexOf(',') + 1)..]));
        }

        static double[] PartsOf(RasterImage image)
        {
            const int Parts = 24;
            int channels = image.GetRowSpan(0).Length / image.Width;
            double[] sums = new double[Parts * Parts * channels];
            long[] counts = new long[sums.Length];
            for (int y = 0; y < image.Height; y++)
            {
                Span<byte> row = image.GetRowSpan(y);
                for (int x = 0; x < image.Width * channels; x++)
                {
                    int part = (((y * Parts / image.Height * Parts) + (x / channels * Parts / image.Width)) * channels) + (x % channels);
                    sums[part] += row[x];
                    counts[part]++;
                }
            }

            return [.. sums.Zip(counts, static (sum, count) => count == 0 ? 0 : sum / count)];
        }
    }

    // The page has a point of a move wherever it bends, and a rounded path may bend a little earlier. So the places at the same times are compared.
    private static bool IsSameMove(string a, string b)
    {
        (double Time, string Text, double[] Numbers, string Easing)[] first = FramesOf(a), second = FramesOf(b);
        if (first.Length == 0 || second.Length == 0 || first.Concat(second).Any(f => f.Text != first[0].Text || (f.Easing is not "linear" and not "")))
        {
            return first.Length == second.Length && first.Zip(second).All(static p => p.First.Text == p.Second.Text && p.First.Easing == p.Second.Easing && Math.Abs(p.First.Time - p.Second.Time) < NearPart
                && p.First.Numbers.Zip(p.Second.Numbers).All(static n => Math.Abs(n.First - n.Second) < Near));
        }

        return first.Concat(second).Select(static f => f.Time).All(t => At(first, t).Zip(At(second, t)).All(static n => Math.Abs(n.First - n.Second) < NearOnWay));

        static double[] At((double Time, string Text, double[] Numbers, string Easing)[] frames, double time)
        {
            int next = Array.FindIndex(frames, f => f.Time >= time);
            if (next <= 0)
            {
                return frames[next < 0 ? ^1 : 0].Numbers;
            }

            double part = (time - frames[next - 1].Time) / (frames[next].Time - frames[next - 1].Time);
            return [.. frames[next - 1].Numbers.Zip(frames[next].Numbers, (x, y) => x + (part * (y - x)))];
        }

        static (double Time, string Text, double[] Numbers, string Easing)[] FramesOf(string text)
        {
            return [.. JsonNode.Parse(text["\"keyframes\":".Length..])!.AsArray().Select(static f =>
            {
                string value = f!["v"]!.ToString();
                return ((double)f["t"]!, Number().Replace(value, "0"), Number().Matches(value).Select(static m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray(), f["easing"]?.ToString() ?? "");
            })];
        }
    }

    // An arc may have become other curves with the same outline, so points along the way are compared.
    private static bool IsSameOutline(string a, string b)
    {
        List<List<(double X, double Y)>> first = [.. OutlinesOf(a).Where(static o => !IsSeam(o))], second = [.. OutlinesOf(b).Where(static o => !IsSeam(o))];
        return first.Count == second.Count && first.Zip(second).All(static pair =>
        {
            (List<(double X, double Y)> x, List<(double X, double Y)> y) = pair;
            return x.All(p => DistanceTo(y, p) < Near) && y.All(p => DistanceTo(x, p) < Near);
        });
    }

    // Cells of one color have strips of a point between them where a rounded edge may let the ground through.
    private static bool IsSeam(List<(double X, double Y)> outline)
    {
        return outline.Count == 5 && Math.Min(outline.Max(static p => p.X) - outline.Min(static p => p.X), outline.Max(static p => p.Y) - outline.Min(static p => p.Y)) <= 1.01;
    }

    private static double DistanceTo(List<(double X, double Y)> line, (double X, double Y) point)
    {
        double least = double.PositiveInfinity;
        for (int i = 0; i < line.Count; i++)
        {
            (double x, double y) = line[i];
            (double dx, double dy) = (line[Math.Min(i + 1, line.Count - 1)].X - x, line[Math.Min(i + 1, line.Count - 1)].Y - y);
            double length = (dx * dx) + (dy * dy);
            double part = length == 0 ? 0 : Math.Clamp((((point.X - x) * dx) + ((point.Y - y) * dy)) / length, 0, 1);
            least = Math.Min(least, Math.Pow(x + (part * dx) - point.X, 2) + Math.Pow(y + (part * dy) - point.Y, 2));
        }

        return Math.Sqrt(least);
    }

    private static List<List<(double X, double Y)>> OutlinesOf(string path)
    {
        const int Steps = 12;
        var outlines = new List<List<(double X, double Y)>>();
        foreach ((char command, double[] n) in PathWriter.Read(path))
        {
            if (command == 'M')
            {
                outlines.Add([(n[0], n[1])]);
                continue;
            }

            List<(double X, double Y)> line = outlines[^1];
            (double x, double y) = line[^1];
            switch (command)
            {
                case 'Z':
                    line.Add(line[0]);
                    break;
                case 'H':
                    line.Add((n[0], y));
                    break;
                case 'V':
                    line.Add((x, n[0]));
                    break;
                case 'C' or 'Q':
                    double[] c = command == 'C' ? n : [x + (2 / 3.0 * (n[0] - x)), y + (2 / 3.0 * (n[1] - y)), n[2] + (2 / 3.0 * (n[0] - n[2])), n[3] + (2 / 3.0 * (n[1] - n[3])), n[2], n[3]];
                    for (int i = 1; i <= Steps; i++)
                    {
                        double t = (double)i / Steps, s = 1 - t;
                        line.Add((At(x, c[0], c[2], c[4]), At(y, c[1], c[3], c[5])));

                        double At(double p0, double p1, double p2, double p3)
                        {
                            return (s * s * s * p0) + (3 * s * s * t * p1) + (3 * s * t * t * p2) + (t * t * t * p3);
                        }
                    }

                    break;
                default:
                    line.Add((n[^2], n[^1]));
                    break;
            }
        }

        return outlines;
    }

    /// <summary>Whether an example in C# needs operations made by machine: nobody wrote an example of its name with operations or Markdown.</summary>
    public static bool IsNeeded(string repository, PlaygroundExample example)
    {
        string written = Path.Combine(repository, "docs", "site", "playground", "operations", Path.GetFileNameWithoutExtension(example.File));
        return !File.Exists(written + ".json") && !File.Exists(written + ".md");
    }

    /// <summary>Writes the twins of the examples in C# and says how equal they are, for whoever writes the examples.</summary>
    /// <returns>The exit code.</returns>
    public static async Task<int> TryAsync(string repository, string output, string[] names)
    {
        var pages = new PlaygroundPages(repository, output);
        Compiler compiler = PlaygroundPages.NewCompiler(repository);
        using Workbench bench = PlaygroundPages.NewWorkbench(repository), other = PlaygroundPages.NewWorkbench(repository);
        string folder = Directory.CreateDirectory(Path.Combine(output, "twins")).FullName;
        int different = 0;
        foreach (PlaygroundExample example in pages.Examples.Where(static e => e.Page == PlaygroundPages.CodePage).Select(static e => e.Example))
        {
            string name = Path.GetFileNameWithoutExtension(example.File);
            if (names.Length > 0 ? !names.Contains(name) : !IsNeeded(repository, example))
            {
                continue;
            }

            try
            {
                string text = await File.ReadAllTextAsync(Path.Combine(repository, "docs", "site", "playground", example.File));
                Outcome outcome = await PlaygroundPages.RunAsync(example, text, example.Deck is null ? null : Path.Combine(output, example.Deck), bench, compiler);
                if (bench.Deck is null)
                {
                    Console.WriteLine($"{name}: no deck. {string.Join(" ", outcome.Problems.Select(static p => p.Message))}");
                    continue;
                }

                PlaygroundTwin twin = Make(bench, other);
                await File.WriteAllTextAsync(Path.Combine(folder, name + ".json"), twin.Operations);
                if (twin.Differences.Count > 0)
                {
                    // The two files tell more than the pictures.
                    different++;
                    bench.Deck?.Save(Path.Combine(folder, name + ".pptx"));
                    other.Deck?.Save(Path.Combine(folder, name + ".twin.pptx"));
                }

                string size = string.Create(CultureInfo.InvariantCulture, $"{twin.Operations.Length / 1024.0:0.0} KB, {OperationCount().Count(twin.Operations)} operations, {text.Length / 1024.0:0.0} KB in C#");
                Console.WriteLine($"{name}: {(twin.Differences.Count == 0 ? "equal" : "DIFFERENT")}, {size}");
                foreach (string line in twin.Differences.Concat(twin.Problems.Select(static p => "missing: " + p)))
                {
                    Console.WriteLine("  " + line);
                }
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                different++;
                Console.WriteLine($"{name}: FAILED, {error}");
            }
        }

        return different == 0 ? 0 : 1;
    }

    [GeneratedRegex("\\{ \"op\": \"")]
    private static partial Regex OperationCount();

    internal static T InFolder<T>(Func<T> action)
    {
        string before = Environment.CurrentDirectory;
        string folder = Directory.CreateTempSubdirectory("twins").FullName;
        try
        {
            Environment.CurrentDirectory = folder;
            return action();
        }
        finally
        {
            Environment.CurrentDirectory = before;
            Directory.Delete(folder, recursive: true);
        }
    }
}
