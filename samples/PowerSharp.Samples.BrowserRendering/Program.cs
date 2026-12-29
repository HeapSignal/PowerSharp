// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The program behind the page. The page runs it once for each step, in the same runtime, and the open deck stays in memory between the steps. Files go through the file system
// that the runtime has in memory; nothing leaves the browser.
//   open <deck.pptx> <answer.json>                              opens a deck: {"slides": 3}
//   draw <number> <width> <slide.rgba> <answer.json>            draws a slide, the first being 1. The file has 4 bytes for each pixel (red, green, blue, alpha), row by row, as
//                                                               ImageData of a canvas wants them. {"width": 960, "height": 540, "milliseconds": 85.2, "diagnostics": ["PS1201: ..."]}
//   license <OFL.txt>                                           writes the license of the font

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using PowerSharp;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Samples.BrowserRendering;

try
{
    switch (args)
    {
        case ["open", string deck, string answer]:
            var opened = new DeckViewer(File.ReadAllBytes(deck), ReadResource("NotoSans-Regular.ttf"));
            State.Viewer?.Dispose();
            State.Viewer = opened;
            WriteJson(answer, json => json.WriteNumber("slides", opened.Count));
            return 0;
        case ["draw", string number, string width, string pixels, string answer]:
            Draw(int.Parse(number, CultureInfo.InvariantCulture) - 1, int.Parse(width, CultureInfo.InvariantCulture), pixels, answer);
            return 0;
        case ["license", string file]:
            File.WriteAllBytes(file, ReadResource("OFL.txt"));
            return 0;
        default:
            Console.Error.WriteLine("The page asked for a step that the program does not have.");
            return 2;
    }
}
catch (Exception error) when (error is PowerSharpException or IOException or InvalidOperationException)
{
    // The page shows what it finds on the error output.
    Console.Error.WriteLine(error.Message);
    return 1;
}

static void Draw(int index, int width, string pixels, string answer)
{
    DeckViewer viewer = State.Viewer ?? throw new InvalidOperationException("No deck is open.");
    long start = Stopwatch.GetTimestamp();
    using RenderedImage image = viewer.Draw(index, width, out IReadOnlyList<Diagnostic> found);
    TimeSpan time = Stopwatch.GetElapsedTime(start);
    using (FileStream file = File.Create(pixels))
    {
        for (int y = 0; y < image.Height; y++)
        {
            file.Write(image.Pixels.GetRowSpan(y));
        }
    }

    WriteJson(answer, json =>
    {
        json.WriteNumber("width", image.Width);
        json.WriteNumber("height", image.Height);
        json.WriteNumber("milliseconds", time.TotalMilliseconds);
        json.WriteStartArray("diagnostics");
        foreach (Diagnostic diagnostic in found)
        {
            json.WriteStringValue($"{diagnostic.Code}: {diagnostic.Message}");
        }

        json.WriteEndArray();
    });
}

static void WriteJson(string path, Action<Utf8JsonWriter> write)
{
    using FileStream file = File.Create(path);
    using var json = new Utf8JsonWriter(file);
    json.WriteStartObject();
    write(json);
    json.WriteEndObject();
}

static byte[] ReadResource(string name)
{
    using Stream resource = typeof(DeckViewer).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException("The sample was built without this file.", name);
    using var copy = new MemoryStream();
    resource.CopyTo(copy);
    return copy.ToArray();
}

/// <summary>What stays between two steps.</summary>
internal static class State
{
    /// <summary>Gets or sets the open deck. When a file cannot be opened, the deck before stays open.</summary>
    public static DeckViewer? Viewer { get; set; }
}
