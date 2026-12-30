// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Export.Xps;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// Loads the XAML pages of the corpus decks in WPF and compares them with the XPS pages of the same slides, which WPF draws too (T30.24.03). WPF is the one of Windows PowerShell, so the test
/// needs Windows and no package; elsewhere, and without <c>POWERSHARP_WPF</c>, it is inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.ReferenceRunner)]
[Requirement("RR-WEB-006")]
[Requirement("TR-WEB-012")]
public sealed class XamlWpfTests
{
    /// <summary>The environment variable that turns the test on: it takes about ten minutes for the corpus.</summary>
    private const string Variable = "POWERSHARP_WPF";

    private const double MinSsim = 0.97;

    /// <summary>Gets the decks of the corpus that a consumer opens.</summary>
    public static IEnumerable<object[]> Decks => CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => new object[] { file.Id });

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(TestTimeouts.Slow)]
    public void PagesOfADeck_LoadInWpf_AndLookLikeTheXpsPages(string id)
    {
        string powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(powerShell))
        {
            Assert.Inconclusive("Loading XAML pages needs WPF, which is the one of Windows PowerShell.");
        }

        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            Assert.Inconclusive("The check in WPF is opt-in: set " + Variable + " to 1. Nothing was started.");
        }

        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var folder = new TestTempDirectory();
        string pages = Directory.CreateDirectory(folder.GetPath("xaml")).FullName;
        string pictures = Directory.CreateDirectory(folder.GetPath("pictures")).FullName;
        string document = folder.GetPath("deck.xps");
        using (var deck = Presentation.Load(new MemoryStream(file.ReadAllBytes())))
        {
            _ = deck.SaveAsXaml(new DirectoryExportOutput(pages));
            _ = deck.SaveAsXps(document);
        }

        Render(powerShell, pages, document, pictures);

        string[] numbers = [.. Directory.GetFiles(pages, "slide-*.xaml").Select(static path => Path.GetFileNameWithoutExtension(path)["slide-".Length..])];
        var problems = new List<string>();
        foreach (string number in numbers)
        {
            string name = Path.Combine(pictures, number);
            if (!File.Exists(name + ".xaml.png") || !File.Exists(name + ".xps.png"))
            {
                problems.Add($"slide {number}: " + string.Join(" ", Directory.GetFiles(pictures, number + ".*.error.txt").Select(static path => Path.GetFileName(path) + " " + File.ReadAllText(path))));
                continue;
            }

            RgbaImage xaml = TestPng.Read(File.ReadAllBytes(name + ".xaml.png"));
            RgbaImage xps = TestPng.Read(File.ReadAllBytes(name + ".xps.png"));
            double ssim = (xaml.Width, xaml.Height) == (xps.Width, xps.Height) ? ImageComparer.Compare(xps, xaml).Ssim : 0;
            if (ssim < MinSsim)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"slide {number}: SSIM {ssim:0.0000}, {xaml.Width}x{xaml.Height} and {xps.Width}x{xps.Height}"));
            }
        }

        Assert.IsNotEmpty(numbers);
        Assert.IsEmpty(problems, id + ", " + numbers.Length + " pages:\n" + string.Join('\n', problems));
    }

    private static void Render(string powerShell, string pages, string document, string pictures)
    {
        var start = new ProcessStartInfo(powerShell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string argument in (string[])["-NoProfile", "-NonInteractive", "-STA", "-ExecutionPolicy", "Bypass", "-File", Script(), "-Xaml", pages, "-Xps", document, "-Output", pictures])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new AssertFailedException("PowerShell did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }

    private static string Script()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return Path.Combine(directory!, "eng", "interop", "render-in-wpf.ps1");
    }
}
