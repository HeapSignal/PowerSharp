// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Samples.BrowserRendering;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tools.WasmHeadlessRunner;

/// <summary>Drives samples/PowerSharp.Samples.BrowserRendering as a person would, and compares the pixels of its canvas with those that the same code draws here (T25.20.03).</summary>
internal static class SampleCheck
{
    /// <summary>Opens a deck, looks at the first slide, makes the page narrower, and turns to the second slide.</summary>
    /// <param name="page">The page; nothing is loaded yet.</param>
    /// <param name="font">The font of the sample.</param>
    /// <param name="expected">Hashes by <c>slide-&lt;number&gt;/&lt;width&gt;</c>, or <see langword="null"/> to draw the slides here.</param>
    /// <param name="picture">Where to write a picture of the page, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Ends the check.</param>
    /// <returns>A message for each failure.</returns>
    public static async Task<List<string>> RunAsync(HeadlessPage page, byte[] font, IReadOnlyDictionary<string, string>? expected, string? picture, CancellationToken cancellationToken)
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-browser-rendering-");
        try
        {
            string file = Path.Combine(folder.FullName, "deck.pptx");
            byte[] deck = CreateDeck();
            await File.WriteAllBytesAsync(file, deck, cancellationToken);
            using var viewer = new DeckViewer(deck, font);

            // Two pixels of the screen for each CSS pixel, as on many telephones and laptops.
            await ResizeAsync(page, 700, cancellationToken);
            await page.OpenAsync("index.html", cancellationToken);
            await page.WaitAsync("document.getElementById('file')?.disabled === false", cancellationToken);
            string status = await StatusAsync(page, cancellationToken);
            if (status != "Ready")
            {
                return [$"the page started with '{status}'"];
            }

            int requests = page.Requests.Count;
            JsonNode document = await page.SendAsync("DOM.getDocument", [], cancellationToken);
            JsonNode input = await page.SendAsync("DOM.querySelector", new JsonObject { ["nodeId"] = document["root"]!["nodeId"]!.DeepClone(), ["selector"] = "#file" }, cancellationToken);
            _ = await page.SendAsync("DOM.setFileInputFiles", new JsonObject { ["nodeId"] = input["nodeId"]!.DeepClone(), ["files"] = new JsonArray(file) }, cancellationToken);
            var failures = new List<string>();
            int wide = await CheckAsync(page, viewer, 1, expected, failures, cancellationToken);
            if (picture is not null)
            {
                JsonNode shot = await page.SendAsync("Page.captureScreenshot", new JsonObject { ["format"] = "png" }, cancellationToken);
                await File.WriteAllBytesAsync(picture, Convert.FromBase64String(shot["data"]!.GetValue<string>()), cancellationToken);
            }

            await ResizeAsync(page, 500, cancellationToken);
            await page.WaitAsync($"document.getElementById('slide').width !== {wide}", cancellationToken);
            int narrow = await CheckAsync(page, viewer, 1, expected, failures, cancellationToken);
            if (narrow >= wide)
            {
                failures.Add($"the page became narrower and the picture did not: {wide} and {narrow} pixels");
            }

            _ = await page.EvaluateAsync("document.getElementById('next').click()", cancellationToken);
            _ = await CheckAsync(page, viewer, 2, expected, failures, cancellationToken);
            if (page.Requests.Count > requests)
            {
                failures.Add("the page asked a server: " + string.Join(' ', page.Requests.Skip(requests)));
            }

            return failures;
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    // Waits for a slide, compares the pixels of the canvas and gives their number in a row.
    private static async Task<int> CheckAsync(
        HeadlessPage page, DeckViewer viewer, int number, IReadOnlyDictionary<string, string>? expected, List<string> failures, CancellationToken cancellationToken)
    {
        await page.WaitAsync("document.getElementById('file').disabled === false && document.getElementById('status').textContent !== 'Ready'", cancellationToken);
        string status = await StatusAsync(page, cancellationToken);
        if (!status.StartsWith(string.Create(CultureInfo.InvariantCulture, $"Slide {number} of 2: "), StringComparison.Ordinal))
        {
            throw new InvalidDataException($"slide {number} is not shown: {status}");
        }

        JsonNode canvas = (await page.EvaluateAsync(
            """
            (async () => {
                const canvas = document.getElementById('slide');
                const { data } = canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height);
                const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', data));
                return {
                    width: canvas.width,
                    height: canvas.height,
                    screen: Math.round(canvas.getBoundingClientRect().width * devicePixelRatio),
                    hash: [...hash].map((byte) => byte.toString(16).padStart(2, '0')).join(''),
                };
            })()
            """,
            cancellationToken))!;
        int width = canvas["width"]!.GetValue<int>();
        int height = canvas["height"]!.GetValue<int>();
        string actual = canvas["hash"]!.GetValue<string>();
        string name = string.Create(CultureInfo.InvariantCulture, $"slide-{number}/{width}");
        using RenderedImage image = viewer.Draw(number - 1, width, out _);
        string? wanted = expected is null ? Hash(image) : expected.GetValueOrDefault(name);
        Console.WriteLine($"{name}: {width} x {height}, {actual}, \"{status}\"");
        if (width != canvas["screen"]!.GetValue<int>() || height != image.Height)
        {
            failures.Add($"{name}: the canvas has {width} x {height} pixels, the screen {canvas["screen"]} in a row, and the picture of the library a height of {image.Height}");
        }

        if (actual != wanted)
        {
            failures.Add($"{name}: expected {wanted ?? "a hash, and there is none"}, the canvas has {actual}");
        }

        return width;
    }

    private static async Task<string> StatusAsync(HeadlessPage page, CancellationToken cancellationToken)
    {
        return (await page.EvaluateAsync("document.getElementById('status').textContent", cancellationToken))!.GetValue<string>();
    }

    private static async Task ResizeAsync(HeadlessPage page, int width, CancellationToken cancellationToken)
    {
        _ = await page.SendAsync(
            "Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = width, ["height"] = 900, ["deviceScaleFactor"] = 2, ["mobile"] = false }, cancellationToken);
    }

    private static string Hash(RenderedImage image)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.Pixels.GetRowSpan(y));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // Two slides with text, which needs the font of the sample, and shapes with straight, slanted and round edges.
    private static byte[] CreateDeck()
    {
        using var presentation = Presentation.Create();
        foreach (string text in (string[])["Drawn in the browser", "The second slide"])
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            VectorShape box = slide.Shapes.Shapes.AddTextBox(Bounds(0.8, 0.5, 8, 1.2), text);
            box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(221, 235, 247));
            foreach ((PresetShape preset, double x, byte red) in ((PresetShape, double, byte)[])[(PresetShape.Ellipse, 0.8, 192), (PresetShape.Star5, 4, 112), (PresetShape.RoundRectangle, 7.2, 47)])
            {
                VectorShape shape = slide.Shapes.Shapes.AddGeometry(preset, Bounds(x, 2.4, 2.6, 2.6));
                shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, 111, (byte)(255 - red)));
            }
        }

        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }

    private static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }
}
