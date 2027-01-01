// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using PowerSharp.Export.Web.Tests.Xaml;
using PowerSharp.Export.Xps;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// The script of the Windows kit that compares XAML pages with XPS pages (T30.24.03). WPF lays the picture of a tile brush out in its layout queue, so a page that is drawn before the
/// queue ran has no pattern fills. In a session that nobody is connected to it draws nothing at all, which the script reports and does not score.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("RR-WEB-006")]
public sealed class XamlCheckScriptTests
{
    private const int Pages = 3;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PagesWithPatternFills_AreComparedWithTheirTiles()
    {
        string powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(powerShell))
        {
            Assert.Inconclusive("Loading XAML pages needs WPF, which is the one of Windows PowerShell.");
        }

        using var folder = new TestTempDirectory();
        string pages = Directory.CreateDirectory(folder.GetPath("xaml")).FullName;
        string document = folder.GetPath("deck.xps");
        using (Presentation deck = HtmlDeck.Create([.. Enumerable.Range(0, Pages).Select(static _ => Array.Empty<string>())]))
        {
            PresetPattern[] patterns = [PresetPattern.LargeCheckerBoard, PresetPattern.Horizontal, PresetPattern.WideUpwardDiagonal];
            for (int i = 0; i < Pages; i++)
            {
                deck.Slides[i].Shapes.Shapes.AddGeometry(PresetShape.Rectangle, HtmlDeck.Box(72, 72, 500, 300)).Format.Fill =
                    new PatternFill(patterns[i], ColorSpec.FromSrgb(20, 20, 60), ColorSpec.FromSrgb(240, 230, 200));
            }

            _ = deck.SaveAsXaml(new DirectoryExportOutput(pages), XamlPageWriterTests.Options);
            _ = deck.SaveAsXps(document);
        }

        string[] files = [.. Enumerable.Range(1, Pages).Select(number => Path.Combine(pages, "slide-" + number + ".xaml"))];

        // The second job compares the last XAML page with the first XPS page: the check must see that they differ.
        string jobs = folder.GetPath("jobs.json");
        File.WriteAllText(jobs, JsonSerializer.Serialize(new object[] { new { name = "same", xaml = files, xps = document }, new { name = "other", xaml = files.TakeLast(1), xps = document } }));
        Run(powerShell, jobs, folder.Path);

        using var report = JsonDocument.Parse(File.ReadAllText(folder.GetPath("xaml.json")));
        JsonElement[] results = [.. report.RootElement.EnumerateArray()];
        Assert.HasCount(Pages + 1, results, report.RootElement.GetRawText());
        string problem = results[0].GetProperty("error").GetString()!;
        if (problem.StartsWith("WPF drew nothing in this session (disconnected", StringComparison.Ordinal))
        {
            Assert.IsTrue(results.All(static page => page.GetProperty("ssim").ValueKind == JsonValueKind.Null), "A page without a picture has no similarity. " + report.RootElement.GetRawText());
            Assert.Inconclusive(problem);
        }

        foreach (JsonElement page in results.Take(Pages))
        {
            Assert.IsGreaterThanOrEqualTo(0.97, Similarity(page), report.RootElement.GetRawText());
        }

        Assert.IsLessThan(0.97, Similarity(results[Pages]), report.RootElement.GetRawText());
    }

    private static double Similarity(JsonElement page)
    {
        Assert.AreEqual("", page.GetProperty("error").GetString());
        return page.GetProperty("ssim").GetDouble();
    }

    private static void Run(string powerShell, string jobs, string output)
    {
        string? root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            root = Path.GetDirectoryName(root);
        }

        string script = Path.Combine(root!, "eng", "windows", "office", "Check-Xaml.ps1");
        var start = new ProcessStartInfo(powerShell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in (string[])["-NoProfile", "-NonInteractive", "-STA", "-ExecutionPolicy", "Bypass", "-File", script, "-JobsPath", jobs, "-Out", output])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new AssertFailedException("PowerShell did not start.");
        Task<string> text = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode, text.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }
}
