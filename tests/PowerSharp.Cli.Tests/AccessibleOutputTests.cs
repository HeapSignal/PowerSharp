// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Output;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

/// <summary>
/// The output can be read without its colors, because it has none (T35.13.06): no command writes an escape sequence, whatever NO_COLOR and the variables that ask for color say, the severity
/// of a finding is a word, and each command can write JSON.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-217")]
public sealed class AccessibleOutputTests
{
    // A run of each command that has a result, and the least that its JSON names.
    private static readonly Dictionary<string, (string[] Arguments, string Property)> s_runs = new(StringComparer.Ordinal)
    {
        ["convert"] = (["{deck}", "-o", "{out}.txt"], "results"),
        ["inspect"] = (["{deck}", "--text"], "slideCount"),
        ["render"] = (["{deck}", "--slides", "1", "--width", "64", "-o", "{out}"], "images"),
        ["validate"] = (["{damaged}"], "results"),
        ["describe"] = (["{deck}"], "deck"),
        ["apply"] = (["{deck}", "--ops", "{ops}", "--dry-run"], "status"),
        ["lint"] = (["{deck}"], "findings"),
        ["scan"] = (["{deck}"], "findings"),
        ["merge"] = (["{deck}", "{other}", "-o", "{out}.pptx"], "output"),
        ["compress"] = (["{deck}", "-o", "{out}.pptx"], "output"),
        ["diff"] = (["{deck}", "{other}"], "changes"),
        ["code"] = (["export", "{deck}", "{out}"], "output"),
    };

    /// <summary>Gets the names of the commands, so that a new command needs a run here.</summary>
    public static IEnumerable<string> Commands => CommandTable.Create(OutputFormatTable.Default).Commands.Select(static command => command.Name);

    [TestMethod]
    [DynamicData(nameof(Commands))]
    public void ACommand_WritesNoColor_WhateverTheVariablesSay(string command)
    {
        using var cli = new CliRunner();
        CliRun plain = Run(cli, command, "plain");
        AssertPlain(plain);
        foreach ((string name, string value) in ((string, string)[])[("NO_COLOR", "1"), ("CLICOLOR_FORCE", "1"), ("FORCE_COLOR", "3")])
        {
            cli.Variables.Clear();
            cli.Variables[name] = value;
            cli.Variables["TERM"] = "xterm-256color";

            CliRun run = Run(cli, command, name);

            AssertPlain(run);
            Assert.AreEqual(plain.Output.Replace("plain", name, StringComparison.Ordinal), run.Output, name);
            Assert.AreEqual(plain.Error.Replace("plain", name, StringComparison.Ordinal), run.Error, name);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Commands))]
    public void ACommand_CanWriteJson(string command)
    {
        using var cli = new CliRunner();

        CliRun run = Run(cli, command, "json", "--json");

        AssertPlain(run);
        using var json = JsonDocument.Parse(run.Output);
        Assert.IsTrue(json.RootElement.TryGetProperty(s_runs[command].Property, out _), run.Output);
        Assert.Contains("--json", cli.Run(command, "--help").Output);
    }

    [TestMethod]
    public void ASeverity_IsAWord()
    {
        using var cli = new CliRunner();
        string damaged = Repairs.Damage(cli.Deck());

        Assert.MatchesRegex(@"\b(info|warning|error)\b", cli.Run("validate", damaged).Output);
        Assert.MatchesRegex(@"\b(info|warning|error)\b", cli.Run("lint", damaged).Output);
        Assert.MatchesRegex(@"^(info|warning|error) PS\d+: ", cli.Run("inspect", damaged, "--text", "--verbose").Error);
        Assert.StartsWith("error", cli.Run("inspect", cli["none.pptx"]).Error);
    }

    [TestMethod]
    public void TheHelp_HasNoColor()
    {
        using var cli = new CliRunner();
        AssertPlain(cli.Run("--help"));
        AssertPlain(cli.Run("--version"));
        AssertPlain(cli.Run("nothing"));
    }

    private static CliRun Run(CliRunner cli, string command, string name, params string[] options)
    {
        Assert.IsTrue(s_runs.TryGetValue(command, out (string[] Arguments, string Property) run), "The command has no run in this test: " + command);
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["{deck}"] = DeckOf(cli, "deck.pptx", 2),
            ["{other}"] = DeckOf(cli, "other.pptx", 3),
            ["{damaged}"] = Repairs.Damage(cli.Deck("damaged.pptx")),
            ["{ops}"] = cli.Write("ops.json", """{"ops":[{"op":"replaceText","find":"Slide","replace":"Page"}]}"""),
        };
        string[] arguments = [.. run.Arguments.Select(argument => files.GetValueOrDefault(argument) ?? argument.Replace("{out}", cli[name], StringComparison.Ordinal))];

        CliRun result = cli.Run([command, .. arguments, .. options]);

        Assert.IsLessThanOrEqualTo(ExitCodes.Findings, result.ExitCode, result.Error);
        Assert.IsNotEmpty(result.Output);
        return result;
    }

    // The same file for every run: a deck holds the time it was made, so the size of another one can differ by a byte.
    private static string DeckOf(CliRunner cli, string name, int slides)
    {
        return File.Exists(cli[name]) ? cli[name] : cli.Deck(name, slides);
    }

    private static void AssertPlain(CliRun run)
    {
        Assert.DoesNotContain("\u001b", run.Output);
        Assert.DoesNotContain("\u009b", run.Output);
        Assert.DoesNotContain("\u001b", run.Error);
        Assert.DoesNotContain("\u009b", run.Error);
    }
}
