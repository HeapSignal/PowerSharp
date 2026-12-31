// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The program behind the playground. worker.js runs it once for each step, in the same runtime, so the deck and the compiler stay in memory between the steps.
//   code <Program.cs> <outcome.json>                  compiles C# code and runs it in the current folder
//   operations <ops.json> <outcome.json> [deck]       applies JSON operations to a deck, or to a new one
//   markdown <document.md> <outcome.json>             makes a deck from a Markdown document
//   draw <number> <slide.svg>                         draws a slide of the deck that came of the last step, the first being 0
//   play <show.html>                                  writes a page that plays that deck
// Files go through the file system that the runtime has in memory; nothing leaves the browser.

using System.Globalization;
using System.Text.Json;
using PowerSharp.DocsPlayground;

try
{
    Outcome outcome;
    switch (args)
    {
        case ["code", string file, string result]:
            outcome = await Session.Bench.RunCodeAsync(File.ReadAllText(file), Session.Compiler);
            File.WriteAllText(result, JsonSerializer.Serialize(outcome, OutcomeJson.Default.Outcome));
            return 0;
        case ["operations", string file, string result, .. string[] deck]:
            outcome = Session.Bench.Apply(File.ReadAllText(file), deck.FirstOrDefault());
            File.WriteAllText(result, JsonSerializer.Serialize(outcome, OutcomeJson.Default.Outcome));
            return 0;
        case ["markdown", string file, string result]:
            outcome = Session.Bench.Import(File.ReadAllText(file));
            File.WriteAllText(result, JsonSerializer.Serialize(outcome, OutcomeJson.Default.Outcome));
            return 0;
        case ["draw", string number, string picture]:
            File.WriteAllText(picture, Session.Bench.Draw(int.Parse(number, CultureInfo.InvariantCulture)));
            return 0;
        case ["play", string page]:
            using (FileStream written = File.Create(page))
            {
                Session.Bench.Play(written);
            }

            return 0;
        default:
            Console.Error.WriteLine("The page asked for a step that the program does not have.");
            return 2;
    }
}
catch (Exception error)
{
    // The page shows the first line of the error output, and the console of the browser has the rest.
    Console.Error.WriteLine(error.Message);
    Console.Error.WriteLine(error);
    return 1;
}
