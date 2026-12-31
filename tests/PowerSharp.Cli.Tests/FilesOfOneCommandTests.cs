// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export;

namespace PowerSharp.Cli.Tests;

/// <summary>The files that one command reads and writes: none may take the place of another, and every name that the system allows works.</summary>
[TestClass]
public sealed class FilesOfOneCommandTests
{
    /// <summary>A report or a log that has the name of the input would replace the presentation.</summary>
    [TestMethod]
    [DataRow("validate deck.pptx --sarif deck.pptx")]
    [DataRow("validate deck.pptx --diagnostics deck.pptx")]
    [DataRow("lint deck.pptx --sarif ./deck.pptx")]
    [DataRow("describe deck.pptx --diagnostics deck.pptx")]
    [DataRow("render deck.pptx --diagnostics deck.pptx")]
    [DataRow("diff deck.pptx other.pptx --diagnostics other.pptx")]
    [DataRow("apply deck.pptx --ops ops.json -o out.pptx --diagnostics ops.json")]
    [DataRow("convert deck.pptx --to pdf --options options.json --diagnostics options.json")]
    public void AReport_DoesNotReplaceAnInput(string command)
    {
        using var cli = new CliRunner();
        _ = cli.Deck();
        _ = cli.Deck("other.pptx", slides: 3);
        _ = cli.Write("ops.json", """{"ops":[]}""");
        _ = cli.Write("options.json", "{}");
        string[] args = Args(cli, command);
        byte[][] before = [.. cli.Files.Select(file => File.ReadAllBytes(cli[file]))];
        string[] names = cli.Files;
        CliRun run = cli.Run([.. args, "--overwrite"]);
        Assert.AreEqual(2, run.ExitCode, run.Error);
        CliRunner.AssertList(cli.Files, names);
        for (int i = 0; i < names.Length; i++)
        {
            CollectionAssert.AreEqual(before[i], File.ReadAllBytes(cli[names[i]]), names[i]);
        }
    }

    /// <summary>Two outputs with one name: the second would replace the first, and the program would say that both are there.</summary>
    [TestMethod]
    [DataRow("convert deck.pptx -o out.pdf --diagnostics out.pdf")]
    [DataRow("compress deck.pptx -o out.pptx --diagnostics out.pptx")]
    [DataRow("lint deck.pptx --fix -o out.pptx --sarif out.pptx")]
    [DataRow("validate deck.pptx --sarif out.txt --diagnostics out.txt")]
    [DataRow("merge deck.pptx -o out.pptx --diagnostics out.pptx")]
    public void TwoOutputs_HaveTwoNames(string command)
    {
        using var cli = new CliRunner();
        _ = cli.Deck();
        CliRun run = cli.Run([.. Args(cli, command), "--overwrite"]);
        Assert.AreEqual(2, run.ExitCode, run.Error);
        CliRunner.AssertList(cli.Files, "deck.pptx");
    }

    /// <summary>A pattern without the name of the input gives the images of two inputs the same names.</summary>
    [TestMethod]
    public void ImagesOfTwoInputs_DoNotReplaceEachOther()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("convert", cli.Deck("a.pptx"), cli.Deck("b.pptx"), "--to", "png", "-o", cli["out"], "--name-pattern", "{number}.{ext}", "--overwrite");
        Assert.AreEqual(7, run.ExitCode, run.Output + run.Error);
        StringAssert.Contains(run.Error, "b.pptx", StringComparison.Ordinal);
    }

    /// <summary>A folder with the same deck in two formats: the output of the one has the name of the other, which is an input too.</summary>
    [TestMethod]
    public void AConversionOfAFolderIntoItself_KeepsTheInputs()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck("in/a.pptx", slides: 3);
        Assert.AreEqual(0, cli.Run("convert", cli.Deck("in/a1.pptx", slides: 2), "-o", cli["in/a.odp"]).ExitCode);
        File.Delete(cli["in/a1.pptx"]);
        CliRun run = cli.Run("convert", cli["in"], "--to", "pptx", "-o", cli["in"], "--overwrite");
        Assert.AreEqual(7, run.ExitCode, run.Output + run.Error);
        StringAssert.Contains(cli.Run("describe", deck).Output, "Slide text 3", StringComparison.Ordinal);
    }

    /// <summary>The input is read while it is replaced.</summary>
    [TestMethod]
    public void AConversion_OntoItsInput_KeepsTheContent()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 3);
        CliRun run = cli.Run("convert", deck, "-o", deck, "--overwrite");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        StringAssert.Contains(cli.Run("describe", deck).Output, "Slide text 3", StringComparison.Ordinal);
    }

    /// <summary>
    /// Windows does not replace an open file: a command that writes onto its input has closed it. An exclusive open fails on every platform while somebody holds the file.
    /// </summary>
    [TestMethod]
    public void AnInputThatIsReplaced_IsNotHeldOpen()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 3);
        using var presentation = Presentation.Load(deck, DocumentOutput.BeforeReplacing(new LoadOptions(), deck));
        using var alone = new FileStream(deck, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.HasCount(3, presentation.Slides);
    }

    /// <summary>Names of the greatest length, in letters that take three bytes each, and with spaces and signs.</summary>
    [TestMethod]
    [DataRow("a deck with spaces & signs #1 (50%) 'x'.pptx")]
    [DataRow("-deck.pptx")]
    [DataRow("Präsentation – Übersicht.pptx")]
    [DataRow("e\u0301te\u0301.pptx")]
    [DataRow("long")]
    [DataRow("long wide")]
    public void EveryNameThatTheSystemAllows_Works(string name)
    {
        name = name switch
        {
            "long" => new string('a', 250) + ".pptx",
            "long wide" => new string('\u8CC7', 83) + ".pptx",
            _ => name,
        };
        using var cli = new CliRunner();
        string source = cli.Deck();
        CliRun copy = cli.Run("compress", source, "-o", cli[name]);
        Assert.AreEqual(0, copy.ExitCode, copy.Error);
        CliRun again = cli.Run("compress", cli[name], "-o", cli[name], "--overwrite");
        Assert.AreEqual(0, again.ExitCode, again.Error);
        using (var presentation = Presentation.Load(cli[name]))
        {
            presentation.Save(cli[name]);
        }

        CliRun pdf = cli.Run("convert", cli[name], "--to", "pdf");
        Assert.AreEqual(0, pdf.ExitCode, pdf.Error);
        CliRunner.AssertList(cli.Files.Order(StringComparer.Ordinal), [.. new[] { "deck.pptx", name, Path.ChangeExtension(name, ".pdf") }.Order(StringComparer.Ordinal)]);
    }

    /// <summary>Editors of Windows write a byte order mark before the text.</summary>
    [TestMethod]
    public void AByteOrderMark_IsNotPartOfTheOperations()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        const string Ops = """{"ops":[{"op":"setText","target":"slide:256/shape:2","text":"New"}]}""";
        File.WriteAllText(cli["ops.json"], Ops, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        CliRun file = cli.Run("apply", deck, "--ops", cli["ops.json"], "-o", cli["a.pptx"]);
        cli.Input = File.ReadAllBytes(cli["ops.json"]);
        CliRun input = cli.Run("apply", deck, "--ops", "-", "-o", cli["b.pptx"]);
        Assert.AreEqual((0, 0), (file.ExitCode, input.ExitCode), file.Output + file.Error + input.Output);
    }

    /// <summary>A presentation as one JSON file that an editor saved with a byte order mark.</summary>
    [TestMethod]
    public void AByteOrderMark_IsNotPartOfAPresentationAsCode()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(0, cli.Run("code", "export", cli.Deck(), cli["deck.json"], "--single-file").ExitCode);
        File.WriteAllText(cli["bom.json"], File.ReadAllText(cli["deck.json"]), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        CliRun run = cli.Run("code", "import", cli["bom.json"], cli["again.pptx"], "--single-file");
        Assert.AreEqual(0, run.ExitCode, run.Error);
    }

    /// <summary>The map of the marks has its own name, also when the images have a pattern without an extension.</summary>
    [TestMethod]
    [DataRow("{name}.{number}")]
    [DataRow("{name}.v1.{number}.{ext}")]
    public void TheMapOfMarks_GoesWithItsImage(string pattern)
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("render", cli.Deck(), "--marks", "-o", cli["out"], "--name-pattern", pattern);
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.HasCount(5, cli.Files, string.Join(' ', cli.Files));
    }

    /// <summary>Options that have no effect with another one are not ignored without a word.</summary>
    [TestMethod]
    [DataRow("compress deck.pptx -o out.pptx --no-images --dpi 96")]
    [DataRow("compress deck.pptx -o out.pptx --no-images --quality 50")]
    [DataRow("compress deck.pptx -o out.pptx --no-images --delete-cropped")]
    [DataRow("compress deck.pptx -o out.pptx --no-images --png-to-jpeg")]
    [DataRow("render deck.pptx --contact-sheet --name-pattern {number}.{ext}")]
    public void OptionsWithoutAnEffect_AreAUsageError(string command)
    {
        using var cli = new CliRunner();
        _ = cli.Deck();
        CliRun run = cli.Run(Args(cli, command));
        Assert.AreEqual(2, run.ExitCode, run.Error);
        CliRunner.AssertList(cli.Files, "deck.pptx");
    }

    /// <summary>A folder that cannot be written into, or whose name is that of a file.</summary>
    [TestMethod]
    [DataRow("convert deck.pptx -o file/out.pdf")]
    [DataRow("convert deck.pptx -o file/out.odp")]
    [DataRow("compress deck.pptx -o file/out.pptx")]
    [DataRow("merge deck.pptx -o file/out.pptx")]
    [DataRow("code export deck.pptx file/out")]
    [DataRow("code export deck.pptx file/out.json --single-file")]
    [DataRow("render deck.pptx -o file/out")]
    [DataRow("render deck.pptx --marks -o file/out")]
    [DataRow("validate deck.pptx --sarif file/out.sarif")]
    [DataRow("describe deck.pptx --diagnostics file/out.txt")]
    [DataRow("diff deck.pptx other.pptx --visual file/out")]
    public void AnOutputBelowAFile_IsAnOutputError(string command)
    {
        using var cli = new CliRunner();
        _ = cli.Deck();
        _ = cli.Deck("other.pptx", slides: 3);
        _ = cli.Write("file", "text");
        CliRun run = cli.Run(Args(cli, command));
        Assert.AreEqual(7, run.ExitCode, run.Error);
        CliRunner.AssertList(cli.Files, "deck.pptx", "file", "other.pptx");
    }

    private static string[] Args(CliRunner cli, string command)
    {
        return [.. command.Split(' ').Select(word => (word.Contains('.', StringComparison.Ordinal) || word.StartsWith("file", StringComparison.Ordinal)) && !word.Contains('{', StringComparison.Ordinal) ? cli[word] : word)];
    }
}
