// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;

namespace PowerSharp.Export.Svg.Tests.Visual;

/// <summary>What the PDF viewer of a browser says of a file.</summary>
/// <param name="Pages">The pages it counts; 0 when it cannot open the file.</param>
/// <param name="Blank">The numbers of the pages on which it draws nothing. Only pdf.js tells them.</param>
/// <param name="Problem">What it reports, or an empty text.</param>
internal sealed record ViewedPdf(int Pages, IReadOnlyList<int> Blank, string Problem);

/// <summary>The PDF viewers of the browsers (T35.15.05): pdf.js, which is a part of Firefox, and PDFium in Chromium.</summary>
internal sealed partial class BrowserRenderer
{
    // The application of pdf.js is a global of its page. Each page is drawn on a canvas, because the viewer itself draws only those in its window.
    private const string AskPdfJs = """
        (async () => {
            const app = window.PDFViewerApplication;
            if (!app) return JSON.stringify({ pages: 0, blank: [], problem: "pdf.js did not start for " + location.href });
            await app.initializedPromise;
            for (let i = 0; i < 300 && !app.pdfDocument; i++) await new Promise(done => setTimeout(done, 100));
            const file = app.pdfDocument;
            if (!file) return JSON.stringify({ pages: 0, blank: [], problem: "pdf.js cannot open the file" });
            const blank = [];
            for (let number = 1; number <= file.numPages; number++) {
                const page = await file.getPage(number);
                const viewport = page.getViewport({ scale: 0.5 });
                const canvas = document.createElement("canvas");
                canvas.width = Math.ceil(viewport.width);
                canvas.height = Math.ceil(viewport.height);
                const context = canvas.getContext("2d");
                await page.render({ canvasContext: context, canvas, viewport }).promise;
                const pixels = new Uint32Array(context.getImageData(0, 0, canvas.width, canvas.height).data.buffer);
                if (pixels.every(pixel => pixel === pixels[0])) blank.push(number);
            }
            return JSON.stringify({ pages: file.numPages, blank, problem: "" });
        })().catch(error => JSON.stringify({ pages: 0, blank: [], problem: String(error) }))
        """;

    // The viewer of Chromium is an extension with a page of its own. PDFium tells it the number of pages when it has the file, and it shows a dialog when PDFium cannot read it.
    private const string AskPdfium = """
        (() => {
            const viewer = document.querySelector("pdf-viewer")?.shadowRoot;
            const pages = viewer?.querySelector("viewer-toolbar")?.docLength ?? 0;
            const failed = !!viewer?.querySelector("viewer-error-dialog");
            return JSON.stringify({ pages, blank: [], problem: failed ? "PDFium cannot open the file" : pages > 0 ? "" : "wait" });
        })()
        """;

    // Playwright's Firefox saves PDF files instead of showing them, and its configuration wins over the profile. The setting can be changed from a window of the browser itself, which this variable allows.
    private const string SystemAccess = "MOZ_REMOTE_ALLOW_SYSTEM_ACCESS";
    private const string ShowPdf = "Promise.resolve(Services.prefs.setBoolPref('pdfjs.disabled', false)).then(() => 'set')";

    private bool _showsPdf;

    /// <summary>Starts a browser that shows PDF files.</summary>
    /// <param name="engine">Chromium or Firefox.</param>
    /// <param name="program">The program, from <see cref="FindWithPdfium"/> or <see cref="Find"/>.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>The renderer, with one empty page.</returns>
    public static async Task<BrowserRenderer> StartWithPdfAsync(BrowserEngine engine, string program, CancellationToken ct)
    {
        if (engine != BrowserEngine.Firefox)
        {
            return await StartAsync(engine, program, ct);
        }

        // The browser takes the variables of this process, which has one browser at a time.
        Environment.SetEnvironmentVariable(SystemAccess, "1");
        try
        {
            return await StartAsync(engine, program, ct);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SystemAccess, null);
        }
    }

    /// <summary>Finds a Chromium with the PDF viewer, which the headless shell of Playwright does not have.</summary>
    /// <returns>The path, or <see langword="null"/> when there is none.</returns>
    public static string? FindWithPdfium()
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_BROWSER") is { Length: > 0 } named && EngineOf(named) == BrowserEngine.Chromium && !Path.GetFileName(named).Contains("headless", StringComparison.OrdinalIgnoreCase) && File.Exists(named))
        {
            return named;
        }

        const string Prefix = "chromium-";
        const string Mac = "Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing";
        string[] programs = ["chrome-mac-arm64/" + Mac, "chrome-mac-x64/" + Mac, "chrome-linux64/chrome", "chrome-linux/chrome", "chrome-win64/chrome.exe"];
        return Caches().Where(Directory.Exists)
            .SelectMany(static cache => Directory.EnumerateDirectories(cache, Prefix + "*").OrderByDescending(static path => Number(path, Prefix)))
            .SelectMany(build => programs.Select(program => Path.Combine(build, program)))
            .Concat(Installed(BrowserEngine.Chromium).Where(static program => !program.Contains("headless", StringComparison.Ordinal)))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Opens a PDF file in the viewer of a browser of <see cref="StartWithPdfAsync"/>.</summary>
    /// <param name="file">The path.</param>
    /// <param name="ct">Ends the wait.</param>
    /// <returns>What the viewer says.</returns>
    /// <exception cref="NotSupportedException">The browser is WebKit, whose build of Playwright has no viewer.</exception>
    public async Task<ViewedPdf> ViewPdfAsync(string file, CancellationToken ct)
    {
        if (_engine == BrowserEngine.WebKit)
        {
            throw new NotSupportedException("This build of WebKit has no PDF viewer.");
        }

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
        patience.CancelAfter(s_patience);
        if (_engine == BrowserEngine.Firefox && !_showsPdf)
        {
            JsonNode windows = await SendAsync("browsingContext.getTree", new JsonObject { ["moz:scope"] = "chrome", ["maxDepth"] = 0 }, patience.Token);
            var window = new JsonObject { ["context"] = Text(windows["contexts"]![0]!, "context") };
            _ = await SendAsync("script.evaluate", new JsonObject { ["expression"] = ShowPdf, ["target"] = window, ["awaitPromise"] = true }, patience.Token);
            _showsPdf = true;
        }

        await OpenAsync("about:blank", 1280, 800, patience.Token);
        await OpenAsync(new Uri(file).AbsoluteUri, 1280, 800, patience.Token);
        return _engine == BrowserEngine.Firefox ? Read(await EvaluateAsync(AskPdfJs, patience.Token)) : await AskPdfiumAsync(patience.Token);
    }

    private static ViewedPdf Read(string json)
    {
        JsonNode said = JsonNode.Parse(json)!;
        return new ViewedPdf(said["pages"]!.GetValue<int>(), [.. said["blank"]!.AsArray().Select(static page => page!.GetValue<int>())], said["problem"]!.GetValue<string>());
    }

    private async Task<ViewedPdf> AskPdfiumAsync(CancellationToken ct)
    {
        string page = _page;
        string? viewer = null;
        ViewedPdf said = new(0, [], "Chromium did not start its viewer");
        try
        {
            for (int i = 0; i < 100; i++)
            {
                _page = page;
                if (viewer is null)
                {
                    // The extension has a service worker too, which is no page.
                    JsonNode targets = await SendAsync("Target.getTargets", [], ct);
                    JsonNode? target = targets["targetInfos"]!.AsArray().FirstOrDefault(static info => Text(info!, "type") != "service_worker" && Text(info!, "url") is var url && url.StartsWith("chrome-extension://", StringComparison.Ordinal) && url.EndsWith("/index.html", StringComparison.Ordinal));
                    viewer = target is null ? null : Text(await SendAsync("Target.attachToTarget", new JsonObject { ["targetId"] = Text(target, "targetId"), ["flatten"] = true }, ct), "sessionId");
                }

                if (viewer is not null)
                {
                    _page = viewer;
                    said = Read(await EvaluateAsync(AskPdfium, ct));
                    if (said.Problem != "wait")
                    {
                        return said;
                    }
                }

                await Task.Delay(100, ct);
            }

            return said;
        }
        finally
        {
            _page = page;
        }
    }
}
