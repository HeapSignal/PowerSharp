#!/usr/bin/env dotnet
// BrowserChecks: opens the exports of the compatibility corpus in a browser without a window (T35.15.05, NFR-NFR-244, NFR-NFR-245).
//
//   dotnet run tools/CompatRunner/BrowserChecks.cs -- --out <dir> [--engine chromium|firefox|webkit]
//
// It writes each family of CompatFixtures to --out as PDF 1.7, PDF 2.0, SVG (a file for each slide) and HTML5, and opens them in the engine, or in all three without --engine:
//   PDF    in PDFium with the viewer of Chromium and in pdf.js with that of Firefox: as many pages as the deck has slides, and in pdf.js something on each page. WebKit of Playwright has no viewer.
//   SVG    the browser reads the file as SVG, and it draws something.
//   HTML5  no script fails, and the page draws something.
// The nightly jobs svg-browsers and web-browsers compare how exports look; this checks only that every family opens. A damaged file of each kind is added, which must fail, so that the run can see a failure.
//
// The report compat-browsers.tsv has a line for each file and engine: engine, file, verdict (ok or failed) and what the browser said. Exit codes: 0 everything opened, 1 a file did not, or a damaged one did,
// 2 usage error or a browser is not installed. The browsers are those of Playwright, found as in the tests (POWERSHARP_BROWSER, PLAYWRIGHT_BROWSERS_PATH). File-based apps publish with NativeAOT by default,
// which would restore the ILCompiler packages, so it is off (spec 02 section 2).
#:project ../PowerSharp.CorpusGen/PowerSharp.CorpusGen.csproj
#:project ../../src/PowerSharp.Export.Pdf/PowerSharp.Export.Pdf.csproj
#:project ../../src/PowerSharp.Export.Svg/PowerSharp.Export.Svg.csproj
#:project ../../src/PowerSharp.Export.Web/PowerSharp.Export.Web.csproj
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:include ../../tests/PowerSharp.Export.Svg.Tests/Visual/BrowserRenderer.cs
#:include BrowserRenderer.Pdf.cs
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property NuGetLockFilePath=packages.BrowserChecks.lock.json
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

global using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Globalization;
using PowerSharp;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Export.Web;
using PowerSharp.Rendering;
using PowerSharp.Testing.Imaging;

const int Width = 1280;
const int Height = 720;

// The film of the fixture `media` has the start of an MP4 file and then nothing that a browser could play, so what a player says does not count.
const string Watch = "window.problems = []; addEventListener('error', event => { if (!event.target?.closest?.('video, audio')) window.problems.push(String(event.message ?? 'a resource did not load')); }, true); addEventListener('unhandledrejection', event => window.problems.push(String(event.reason)));";

string? output = null;
List<BrowserEngine> engines = [BrowserEngine.Chromium, BrowserEngine.Firefox, BrowserEngine.WebKit];
bool usage = args.Length % 2 != 0;
for (int i = 0; i + 1 < args.Length; i += 2)
{
    if (args[i] == "--out")
    {
        output = Path.GetFullPath(args[i + 1]);
    }
    else if (args[i] == "--engine" && Enum.TryParse(args[i + 1], ignoreCase: true, out BrowserEngine named) && Enum.IsDefined(named))
    {
        engines = [named];
    }
    else
    {
        usage = true;
    }
}

if (usage || output is null)
{
    Console.Error.WriteLine("usage: BrowserChecks --out <dir> [--engine chromium|firefox|webkit]");
    return 2;
}

Directory.CreateDirectory(output);
List<(string Name, int Pages)> files = [];
foreach (string family in CompatFixtures.Families)
{
    using var deck = Presentation.Load(CompatFixtures.Generate(family, DocumentFormat.Pptx, RenderingLayoutServices.Default));
    int slides = deck.Slides.Count(static slide => !slide.Hidden);
    foreach ((string kind, PdfStandard compliance) in ((string, PdfStandard)[])[("-17.pdf", PdfStandard.Pdf17), ("-20.pdf", PdfStandard.Pdf20)])
    {
        string name = family + kind;
        _ = deck.SaveAsPdf(PathOf(name), new PdfExportOptions { Compliance = compliance });
        files.Add((name, slides));
    }

    for (int i = 0; i < deck.Slides.Count; i++)
    {
        string name = string.Create(CultureInfo.InvariantCulture, $"{family}-{i + 1}.svg");
        using FileStream svg = File.Create(PathOf(name));
        _ = deck.Slides[i].SaveAsSvg(svg);
        files.Add((name, 1));
    }

    using FileStream html = File.Create(PathOf(family + ".html"));
    _ = deck.SaveAsHtml5(html);
    files.Add((family + ".html", 1));
}

// A PDF without its cross-references and half of its objects, an SVG that ends in an element, and a page whose script fails.
foreach (string kind in (string[])[".pdf", ".svg"])
{
    byte[] whole = File.ReadAllBytes(PathOf(files.First(file => file.Name.EndsWith(kind, StringComparison.Ordinal)).Name));
    File.WriteAllBytes(PathOf("damaged" + kind), whole[..(kind == ".pdf" ? 200 : whole.Length / 2)]);
}

File.WriteAllText(PathOf("damaged.html"), "<!DOCTYPE html><html lang=\"en\"><title>Damaged</title><body>Text<script>notThere();</script></body></html>");
files.AddRange([("damaged.pdf", 1), ("damaged.svg", 1), ("damaged.html", 1)]);

List<string> rows = [];
int failures = 0;
foreach (BrowserEngine engine in engines)
{
    if ((engine == BrowserEngine.Chromium ? BrowserRenderer.FindWithPdfium() : BrowserRenderer.Find(engine)) is not { } program)
    {
        Console.Error.WriteLine($"{engine} is not installed. Set PLAYWRIGHT_BROWSERS_PATH to the browsers of Playwright, or POWERSHARP_BROWSER to a program of this engine.");
        return 2;
    }

    int count = 0;
    foreach (IGrouping<string, (string Name, int Pages)> kind in files.GroupBy(static file => Path.GetExtension(file.Name)))
    {
        if (kind.Key == ".pdf" && engine == BrowserEngine.WebKit)
        {
            continue;
        }

        // A script for the start of a page stays for all that follow, and the viewers of PDF need none.
        await using BrowserRenderer browser = kind.Key == ".pdf"
            ? await BrowserRenderer.StartWithPdfAsync(engine, program, CancellationToken.None)
            : await BrowserRenderer.StartAsync(engine, program, CancellationToken.None);
        if (kind.Key == ".html")
        {
            await browser.PreloadAsync(Watch, CancellationToken.None);
        }

        foreach ((string name, int pages) in kind)
        {
            string problem;
            try
            {
                problem = kind.Key switch
                {
                    ".pdf" => Judge(await browser.ViewPdfAsync(PathOf(name), CancellationToken.None), pages),
                    ".svg" => await OpenSvgAsync(browser, PathOf(name)),
                    _ => await OpenHtmlAsync(browser, PathOf(name)),
                };
            }
            catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException or IOException)
            {
                problem = exception.Message;
            }

            bool isExpected = problem.Length == 0 != name.StartsWith("damaged", StringComparison.Ordinal);
            failures += isExpected ? 0 : 1;
            count++;
            string line = string.Join('\t', engine, name, problem.Length == 0 ? "ok" : "failed", string.Join(' ', problem.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
            rows.Add(line);
            if (!isExpected)
            {
                Console.WriteLine(line);
            }
        }
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{engine}: {count} files"));
}

string report = PathOf("compat-browsers.tsv");
File.WriteAllLines(report, rows);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{failures} failures. Report: {report}"));
return failures > 0 ? 1 : 0;

string PathOf(string name)
{
    return Path.Combine(output!, name);
}

static string Judge(ViewedPdf seen, int pages)
{
    return seen.Problem.Length > 0 ? seen.Problem
        : seen.Pages != pages ? string.Create(CultureInfo.InvariantCulture, $"{seen.Pages} pages and not {pages}")
        : seen.Blank.Count > 0 ? "nothing on page " + string.Join(", ", seen.Blank)
        : string.Empty;
}

static async Task<string> OpenSvgAsync(BrowserRenderer browser, string path)
{
    await browser.GoAsync(new Uri(path).AbsoluteUri, Width, Height, CancellationToken.None);
    string root = await browser.AskAsync("Promise.resolve(document.querySelector('parsererror') ? 'an error in the XML' : document.documentElement.localName)", CancellationToken.None);
    return root != "svg" ? root : await SeeAsync(browser);
}

static async Task<string> OpenHtmlAsync(BrowserRenderer browser, string path)
{
    await browser.GoAsync(new Uri(path).AbsoluteUri, Width, Height, CancellationToken.None);
    string problems = await browser.AskAsync("new Promise(done => setTimeout(() => done(window.problems.join('; ')), 300))", CancellationToken.None);
    return problems.Length > 0 ? problems : await SeeAsync(browser);
}

static async Task<string> SeeAsync(BrowserRenderer browser)
{
    RgbaImage window = await browser.ShootAsync(Width, Height, CancellationToken.None);
    ReadOnlySpan<byte> pixels = window.Pixels;
    return pixels[4..].SequenceEqual(pixels[..^4]) ? "the window is empty" : string.Empty;
}
