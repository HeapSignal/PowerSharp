// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.DocsPlayground;

namespace PowerSharp.DocsSite;

/// <summary>
/// The page before the two pages of the playground. Its two pictures do what the pages do: a number in some C# changes and a flower grows in another way, and one operation after the other puts a layer of paper on
/// a slide. Visitors choose the number, or the last operation. The slides of both are drawn while the site is built, and styles alone switch them, so this needs no script.
/// </summary>
internal sealed class PlaygroundStart(string repository, string output)
{
    // The angles of the slides of sunflower.cs.
    private static readonly string[] s_angles = ["137.508", "137", "120"];

    // The shapes that the batch of paper-cut.json adds to the sky, and what each looks like.
    private static readonly (string Name, string Says)[] s_layers =
    [
        ("sun", "a white sun"), ("far", "a first layer of paper"), ("middle", "a second layer of paper"), ("near", "a third layer of paper"), ("title", "the words: Step inside"),
    ];

    private readonly string _sources = Path.Combine(repository, "docs", "site", "playground");

    /// <summary>The page.</summary>
    /// <param name="all">The examples as they are written.</param>
    /// <param name="code">What the page for C# downloads, in megabytes.</param>
    /// <param name="operations">What the page for operations downloads.</param>
    public async Task<string> WriteAsync(PlayData[] pages, IEnumerable<PlaygroundExample> all, int code, int operations, Compiler compiler)
    {
        _ = Directory.CreateDirectory(Path.Combine(output, "playground", "start"));
        using Workbench bench = PlaygroundPages.NewWorkbench(repository);
        await DrawFlowersAsync(bench, compiler, all);
        DrawLayers(bench);

        string angles = string.Concat(s_angles.Select(static angle => $"<label><input type=\"radio\" name=\"angle\" aria-label=\"{angle} degrees\">{angle}</label>"));
        string shapes = string.Concat(s_layers.Select(static layer => $"<label><input type=\"radio\" name=\"layer\" aria-label=\"Up to {layer.Says}\">{layer.Name}</label>"));
        ExampleData[] examples = [.. pages[0].Examples];
        string wall = string.Concat(examples.Select(e => $"<li><a href=\"{pages[0].Path}#{e.Id}\"><img src=\"{e.Picture}\" width=\"1280\" height=\"720\" alt=\"{WebUtility.HtmlEncode(e.PictureText)}\" loading=\"lazy\"><span>{MarkdownHtml.Escape(e.Name)}</span></a></li>"));
        return string.Create(CultureInfo.InvariantCulture, $"""
            <p class="lead">Change an example and see the slide change. Everything runs in your browser, and nothing that you type is sent anywhere.</p>
            <ul class="ways">
            <li><div class="act flower"><div class="frames">{Frames("flower", s_angles.Select(static angle => $"The seeds of a sunflower, each {angle} degrees from the one before"))}</div>
            <fieldset class="note"><legend>Choose an angle</legend><code>double angle =</code>{angles}</fieldset></div>
            <a href="{pages[0].Path}">Write C#</a><span>Any code that uses PowerSharp, compiled and run on this site. Downloads about {code} MB.</span></li>
            <li><div class="act layers"><div class="frames">{Frames("paper", s_layers.Select(static layer => "An evening sky with " + layer.Says).Prepend("An evening sky"))}</div>
            <fieldset class="note"><legend>Choose the last shape</legend><code>"addShape", "as":</code>{shapes}</fieldset></div>
            <a href="{pages[1].Path}">Send operations or Markdown</a><span>The JSON that an agent sends to edit a deck, and Markdown documents. Downloads about {operations} MB and starts faster.</span></li>
            </ul>
            <h2>Or begin with a slide that you like</h2>
            <p class="lead">There are {examples.Length} examples, each in C# and as operations.</p>
            <ul class="wall">{wall}</ul>
            <h2>This is WebAssembly</h2>
            <p class="lead">Both pages start .NET inside the browser. They ask before they download it. The first result can take 20 seconds or more, a phone may not have the memory, and code runs several times slower than on your computer. For real work, <a href="guides/getting-started/">install the package</a>.</p>
            """);

        static string Frames(string name, IEnumerable<string> texts)
        {
            return string.Concat(texts.Select((text, i) => string.Create(CultureInfo.InvariantCulture, $"<img src=\"playground/start/{name}-{i}.svg\" width=\"1280\" height=\"720\" alt=\"{text}\">")));
        }
    }

    private async Task DrawFlowersAsync(Workbench bench, Compiler compiler, IEnumerable<PlaygroundExample> examples)
    {
        PlaygroundExample example = examples.First(static e => e.File == "csharp/sunflower.cs");
        _ = await PlaygroundPages.RunAsync(example, await File.ReadAllTextAsync(Path.Combine(_sources, example.File)), null, bench, compiler);
        for (int i = 0; i < s_angles.Length; i++)
        {
            Write("flower", i, bench.Draw(i));
        }
    }

    private void DrawLayers(Workbench bench)
    {
        string batch = File.ReadAllText(Path.Combine(_sources, "operations", "paper-cut.json"));
        string[] names = ["slide", .. s_layers.Select(static layer => layer.Name)];
        for (int i = 0; i < names.Length; i++)
        {
            Outcome outcome = PlaygroundTwins.InFolder(() => bench.Apply(Part(batch, names[..(i + 1)]), null));
            if (outcome.Problems.Count > 0)
            {
                throw new InvalidOperationException("A part of paper-cut.json was refused: " + outcome.Problems[0].Message);
            }

            Write("paper", i, bench.Draw(0));
        }
    }

    // The operations for those shapes. What moves is of no use in a picture.
    private static string Part(string batch, string[] names)
    {
        JsonNode part = JsonNode.Parse(batch)!;
        JsonArray operations = part["ops"]!.AsArray();
        foreach (JsonNode? operation in operations.ToArray())
        {
            if (operation!["targets"] is JsonArray targets)
            {
                foreach (JsonNode? target in targets.Where(t => !IsThere((string)t!)).ToArray())
                {
                    _ = targets.Remove(target);
                }
            }

            bool isWanted = (string?)operation["op"] != "setAnimation" && operation["targets"] is not JsonArray { Count: 0 }
                && ((string?)operation["target"] is not { } one || IsThere(one)) && ((string?)operation["as"] is not { } name || names.Contains(name));
            if (!isWanted)
            {
                _ = operations.Remove(operation);
            }
        }

        return part.ToJsonString();

        bool IsThere(string target)
        {
            return names.Contains(target[1..].Split('/')[0]);
        }
    }

    private void Write(string name, int i, string picture)
    {
        File.WriteAllText(Path.Combine(output, "playground", "start", string.Create(CultureInfo.InvariantCulture, $"{name}-{i}.svg")), picture, new UTF8Encoding(false));
    }
}
