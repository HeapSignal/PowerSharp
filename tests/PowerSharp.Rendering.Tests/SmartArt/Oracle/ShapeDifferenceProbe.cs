// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#pragma warning disable
using System.Text;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Rendering.Tests.Visual.Scene;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.SmartArt.Oracle;

/// <summary>
/// WIP of T18.28.01: compares every diagram that PowerPoint for Windows drew (step <c>smartart-corpus</c>) with the layout engine, shape by shape, and writes <c>summary.txt</c>. With
/// <c>PROBE=smartart-corpus-11#30,...</c> it does only these slides and also writes their shapes (P is PowerPoint, O is ours) and a picture with PowerPoint above ours.
/// The results hold no definitions of Microsoft, but they stay out of Git too.
/// </summary>
[TestClass]
public sealed class ShapeDifferenceProbe
{
    [TestMethod]
    [Timeout(3_600_000)]
    public void EveryDiagram_IsComparedShapeByShape()
    {
        // Not a check yet: it only writes what differs, and only when both folders are named.
        if (Environment.GetEnvironmentVariable("PROBE_OUT") is not { Length: > 0 } outFolder || Environment.GetEnvironmentVariable("PROBE_IN") is not { Length: > 0 } source)
        {
            Assert.Inconclusive("Set PROBE_IN to the folder smartart-corpus of a Windows run and PROBE_OUT to a folder for the result, both as full paths.");
            return;
        }

        string[] ids = (Environment.GetEnvironmentVariable("PROBE") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        Directory.CreateDirectory(outFolder);
        var lines = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Directory.GetFiles(source, "*.pptx"), new ParallelOptions { MaxDegreeOfParallelism = 8 }, path =>
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (ids.Length > 0 && !ids.Any(id => id.StartsWith(name + "#", StringComparison.Ordinal))) { return; }
            using var cases = JsonDocument.Parse(File.ReadAllBytes(Path.ChangeExtension(path, ".json")));
            using var deck = Presentation.Load(File.ReadAllBytes(path), new LoadOptions { Fonts = InstalledFonts.Options });
            foreach (JsonElement entry in cases.RootElement.EnumerateArray())
            {
                int number = entry.GetProperty("slide").GetInt32();
                string id = name + "#" + number;
                if (ids.Length > 0 && !ids.Contains(id)) { continue; }
                string layout = entry.GetProperty("layout").GetString()!;
                string kind = entry.TryGetProperty("case", out JsonElement c) ? c.ToString() : entry.GetProperty("style").GetString()!;
                DiagramShape frame = deck.Slides[number - 1].Shapes.Shapes.OfType<DiagramShape>().Single();
                SmartArtDrawing old = frame.Diagram.Drawing!;
                SmartArtDrawingShape[] expected = [.. old.Shapes];
                string[] first = [.. expected.Select(Line)];
                OracleShape[] a = [.. expected.Select(Read)];
                bool ok = frame.Diagram.TryRefreshDrawing(new SmartArtLayoutService(), out IReadOnlyList<Diagnostic> diagnostics, default);
                SmartArtDrawingShape[] actual = ok ? [.. frame.Diagram.Drawing!.Shapes] : [];
                OracleShape[] b = [.. actual.Select(Read)];
                OracleReport report = LayoutOracle.Compare(a, b, 800 * 12700);
                bool onlyOrder = !report.Passes && a.Length == b.Length && LayoutOracle.Compare(a, Match(a, b), 800 * 12700).Passes;
                lines.Add($"{(report.Passes ? "ok " : "BAD")} {id} {layout[(layout.LastIndexOf('/') + 1)..]} {kind} shift {report.LargestShift:P2} font {report.LargestFontDifference} diffs {report.Differences.Count}{(onlyOrder ? " ORDER" : "")}{(ok ? "" : " NO DRAWING")}");
                if (ids.Length > 0)
                {
                    var text = new StringBuilder();
                    for (int i = 0; i < Math.Max(first.Length, actual.Length); i++)
                    {
                        text.AppendLine($"{i + 1} P {(i < first.Length ? first[i] : "-")}");
                        text.AppendLine($"{i + 1} O {(i < actual.Length ? Line(actual[i]) : "-")}");
                    }
                    File.WriteAllText(Path.Combine(outFolder, id.Replace('#', '-') + ".txt"), text.ToString());
                    RgbaImage picture = ExpectedPictures.Decode(File.ReadAllBytes(Path.Combine(source, name, $"slide{number}.png")));
                    RgbaImage ours = ReferenceRun.Render(deck.Slides[number - 1], new RenderOptions { Fonts = InstalledFonts.Options }, picture.Width, picture.Height);
                    RgbaImage both = new(picture.Width, picture.Height * 2);
                    picture.Pixels.CopyTo(both.Pixels, 0);
                    ours.Pixels.CopyTo(both.Pixels, picture.Pixels.Length);
                    File.WriteAllBytes(Path.Combine(outFolder, id.Replace('#', '-') + ".png"), TestPng.Write(both));
                }
            }
        });
        File.WriteAllLines(Path.Combine(outFolder, "summary.txt"), lines.Order(StringComparer.Ordinal));
    }

    // The shapes of ours in the order of the nearest ones of PowerPoint, to tell a wrong place from a wrong order.
    private static OracleShape[] Match(OracleShape[] expected, OracleShape[] actual)
    {
        List<OracleShape> left = [.. actual];
        return [.. expected.Select(shape =>
        {
            OracleShape nearest = left.MinBy(other => (other.Geometry == shape.Geometry ? 0 : 1e9) + ((other.FirstSize is null) == (shape.FirstSize is null) ? 0 : 1e8) + Math.Abs(shape.X - other.X) + Math.Abs(shape.Y - other.Y) + Math.Abs(shape.Width - other.Width) + Math.Abs(shape.Height - other.Height))!;
            left.Remove(nearest);
            return nearest;
        })];
    }

    private static string Line(SmartArtDrawingShape s)
    {
        OracleShape o = Read(s);
        string fill = s.Properties.Fill?.ToString() ?? "style";
        if (fill.Length > 60) { fill = fill[..60]; }
        DeclaredTransform? t = s.TextTransform;
        string box = t?.Offset is { } at && t.Extent is { } e ? $" text[{at.X.Emu / 12700.0:0.0} {at.Y.Emu / 12700.0:0.0} {e.Width.Emu / 12700.0:0.0} {e.Height.Emu / 12700.0:0.0}]" : "";
        string words = s.Text?.GetPlainText().Replace("\r", " / ").Replace("\n", " / ") ?? "";
        return $"{o.Geometry} [{o.X / 12700:0.0} {o.Y / 12700:0.0} {o.Width / 12700:0.0} {o.Height / 12700:0.0}] r{o.Rotation:0.#} pt {o.FirstSize}/{o.BulletSize}{box} fill {fill} '{(words.Length > 50 ? words[..50] : words)}'";
    }

    private static OracleShape Read(SmartArtDrawingShape shape)
    {
        DeclaredTransform transform = shape.Properties!.Transform!;
        (double? first, double? bullet) = (null, null);
        foreach (Paragraph paragraph in shape.Text?.Paragraphs ?? [])
        {
            if (paragraph.Items.OfType<Run>().FirstOrDefault(static run => run.Text.Length > 0)?.Properties.Size is { } size)
            {
                double points = size.Emu / 12700.0;
                if (paragraph.Properties.Bullet is Bullet.Character or Bullet.AutoNumber || paragraph.Properties.Indent is { Emu: < 0 }) { bullet ??= points; }
                else { first ??= points; }
            }
        }
        return new OracleShape("", shape.Properties.Geometry is PresetGeometry preset ? PresetShapeTokens.ToToken(preset.Preset) : "custom",
            transform.Offset!.Value.X.Emu, transform.Offset.Value.Y.Emu, transform.Extent!.Value.Width.Emu, transform.Extent.Value.Height.Emu, transform.Rotation?.Degrees ?? 0, first, bullet);
    }
}
