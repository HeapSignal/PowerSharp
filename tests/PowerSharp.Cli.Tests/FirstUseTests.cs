// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

/// <summary>What a person meets who uses the program for the first time: wrong files, wrong names and messages that have to be clear without the code numbers.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-142")]
public sealed class FirstUseTests
{
    private static readonly string[] s_commands = ["inspect", "validate", "describe", "lint", "scan", "convert --to pdf", "render", "merge -o m.pptx", "compress -o c.pptx", "diff"];

    public static IEnumerable<object[]> Commands => s_commands.Select(static command => new object[] { command });

    [TestMethod]
    [DynamicData(nameof(Commands))]
    public void AnEmptyFile_IsNamedAsEmpty_AndNothingElseIsSaid(string command)
    {
        using var cli = new CliRunner();
        string empty = cli.Write("empty.pptx", string.Empty);

        CliRun run = RunOn(cli, command, empty);

        Assert.AreEqual(ExitCodes.Input, run.ExitCode);
        Assert.Contains("The input is empty, it has 0 bytes", run.Error);
        Assert.HasCount(1, Lines(run.Error), run.Error);
        Assert.HasCount(2, run.Error.Split("empty.pptx"), "The name is there once.");
        Assert.DoesNotContain("PS06", run.Output);
    }

    [TestMethod]
    [DynamicData(nameof(Commands))]
    public void AMissingPassword_IsOneMessage_WithAdviceForTheProgram(string command)
    {
        using var cli = new CliRunner();
        string deck = cli.Deck("secret.pptx", password: "right");
        if (command == "inspect")
        {
            // It tells that the file is encrypted, and needs no password for that.
            return;
        }

        CliRun none = RunOn(cli, command, deck);
        cli.Variables["PASSWORD"] = "wrong";
        CliRun wrong = RunOn(cli, command + " --password-env PASSWORD", deck);

        Assert.AreEqual(ExitCodes.Password, none.ExitCode);
        Assert.HasCount(1, Lines(none.Error), none.Error);
        Assert.Contains("--password-env", none.Error);
        Assert.DoesNotContain("PasswordProvider", none.Error + none.Output);
        Assert.AreEqual(ExitCodes.Password, wrong.ExitCode);
        Assert.HasCount(1, Lines(wrong.Error), wrong.Error);
        Assert.DoesNotContain("attempt", wrong.Error);
    }

    [TestMethod]
    public void AFileThatIsNoPresentation_SaysSo()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("describe", cli.Write("letter.pptx", "Dear reader"));

        Assert.AreEqual(ExitCodes.Input, run.ExitCode);
        Assert.Contains("The file is damaged, or it is no presentation.", run.Error);
        Assert.DoesNotContain("offset", run.Error);
        Assert.HasCount(1, Lines(run.Error), run.Error);
        Assert.IsGreaterThan(1, Lines(cli.Run("describe", cli["letter.pptx"], "--verbose").Error).Length, "--verbose has everything.");
    }

    [TestMethod]
    public void AFileThatWasCutOff_IsConverted_WithAPlainWarning()
    {
        using var cli = new CliRunner();
        string deck = CutOff(cli);

        CliRun one = cli.Run("convert", deck, "--to", "markdown", "-o", cli["one.md"]);
        CliRun several = cli.Run("convert", deck, cli.Deck("good.pptx"), "--to", "markdown", "-o", cli["out"]);
        CliRun described = cli.Run("describe", deck);

        Assert.AreEqual(ExitCodes.Success, one.ExitCode, one.Error);
        Assert.Contains("warning: The file is damaged. What could be read was used, so content can be missing.", one.Error);
        Assert.Contains("warning: The file is damaged.", described.Error);
        Assert.IsTrue(Lines(several.Error).All(static line => line.Contains("cut.pptx: ", StringComparison.Ordinal)), several.Error);
        Assert.DoesNotContain("damaged", cli.Run("describe", cli["good.pptx"]).Error);
    }

    [TestMethod]
    public void HelpAsAWord_IsTheHelp()
    {
        using var cli = new CliRunner();
        Assert.AreEqual(cli.Run("--help"), cli.Run("help"));
        Assert.AreEqual(cli.Run("convert", "--help"), cli.Run("help", "convert"));
        Assert.AreEqual(ExitCodes.Usage, cli.Run("help", "nothing").ExitCode);
    }

    [TestMethod]
    public void AHyphen_IsNoFile()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        foreach (string[] line in (string[][])[["convert", deck, "--to", "pdf", "-o", "-"], ["convert", "-", "--to", "pdf"], ["render", deck, "-o", "-"], ["lint", deck, "--sarif", "-"]])
        {
            CliRun run = cli.Run(line);
            Assert.AreEqual(ExitCodes.Usage, run.ExitCode, string.Join(' ', line));
            Assert.Contains("standard input", run.Error);
        }

        Assert.IsFalse(File.Exists("-"));
        cli.Input = """{"ops":[{"op":"replaceText","find":"Slide","replace":"Page"}]}"""u8.ToArray();
        Assert.AreEqual(ExitCodes.Success, cli.Run("apply", deck, "--ops", "-", "--dry-run").ExitCode);
    }

    [TestMethod]
    public void APattern_FindsPresentations_AsTheShellsOfUnixDo()
    {
        using var cli = new CliRunner();
        _ = cli.Deck("b.pptx");
        _ = cli.Deck("a.pptx", slides: 1);
        _ = cli.Write("~$a.pptx", "lock");
        _ = cli.Write("a.docx", "text");

        CliRun validated = cli.Run("validate", cli["*"], "--json");
        CliRun merged = cli.Run("merge", cli["?.pptx"], "-o", cli["all.pptx"]);
        CliRun one = cli.Run("convert", cli["a.*"], "-o", cli["a.txt"]);
        CliRun none = cli.Run("convert", cli["z*.pptx"], "--to", "pdf");

        Assert.AreEqual(ExitCodes.Success, validated.ExitCode, validated.Error);
        Assert.AreEqual(2, validated.Json("cli/findings").GetProperty("results").GetArrayLength());
        Assert.Contains("a: 1 slide, 0 masters", merged.Output);
        Assert.Contains("3 slides -> ", merged.Output);
        Assert.AreEqual(ExitCodes.Success, one.ExitCode, one.Error);
        Assert.AreEqual(ExitCodes.Input, none.ExitCode);
        Assert.Contains("No presentation has a name like this", none.Error);
    }

    [TestMethod]
    public void AMissingArgument_IsNotCalledTheInput_WhenThereIsAnInput()
    {
        using var cli = new CliRunner();
        Assert.Contains("An argument is missing.", cli.Run("diff", "a.pptx").Error);
        Assert.Contains("The input is missing.", cli.Run("diff").Error);
    }

    [TestMethod]
    public void SlidesThatAreNotThere_AreExplainedWithoutTheWordsOfTheAgents()
    {
        using var cli = new CliRunner();
        CliRun run = cli.Run("convert", cli.Deck(), "--to", "pdf", "--slides", "7");
        Assert.AreEqual(ExitCodes.Usage, run.ExitCode);
        Assert.Contains("The presentation has 2 slides.", run.Error);
        Assert.DoesNotContain("refs", run.Error);
    }

    [TestMethod]
    public void AnOutputInAnotherPlace_IsAnsweredWithTheWayToNameIt()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        _ = cli.Write("ops.json", """{"ops":[{"op":"replaceText","find":"Slide","replace":"Page"}]}""");
        byte[] before = File.ReadAllBytes(deck);

        CliRun converted = cli.Run("convert", deck, cli["deck.pdf"]);
        CliRun missing = cli.Run("convert", deck, cli["letter.txt2"]);
        CliRun rendered = cli.Run("render", deck, "-o", cli["one.png"]);
        CliRun applied = cli.Run("apply", deck, "--ops", cli["ops.json"]);
        CliRun corrected = cli.Run("lint", deck, "--fix");

        Assert.AreEqual(ExitCodes.Input, converted.ExitCode);
        Assert.Contains("If it is the output, write -o before it.", converted.Error);
        Assert.DoesNotContain("-o", missing.Error);
        Assert.AreEqual(ExitCodes.Usage, rendered.ExitCode);
        Assert.Contains("this looks like a file: " + cli["one.png"], rendered.Error);
        Assert.IsFalse(Path.Exists(cli["one.png"]));
        Assert.AreEqual(ExitCodes.Success, cli.Run("render", deck, "-o", cli["two.png"] + "/").ExitCode, "A separator at the end says that it is a folder.");
        foreach (CliRun run in (CliRun[])[applied, corrected])
        {
            Assert.AreEqual(ExitCodes.Output, run.ExitCode, run.Error);
            Assert.Contains("Name another file with -o, or use --overwrite.", run.Error);
        }

        CollectionAssert.AreEqual(before, File.ReadAllBytes(deck));
        Assert.AreEqual(ExitCodes.Input, cli.Run("apply", cli["none.pptx"], "--ops", cli["ops.json"]).ExitCode);
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void AFolderWithoutPermission_IsNamed_AndNotATemporaryFile()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var cli = new CliRunner();
        string deck = cli.Deck();
        string folder = cli["closed"];
        _ = Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            if (CanWrite(folder))
            {
                Assert.Inconclusive("This user may write everywhere.");
            }

            CliRun run = cli.Run("convert", deck, "-o", Path.Combine(folder, "deck.pdf"));
            Assert.AreEqual(ExitCodes.Output, run.ExitCode);
            Assert.Contains("There is no permission to write into the folder", run.Error);
            Assert.DoesNotContain(".tmp", run.Error);

            File.SetUnixFileMode(deck, UnixFileMode.None);
            CliRun unread = cli.Run("diff", cli.Deck("other.pptx"), deck);
            Assert.AreEqual(ExitCodes.Input, unread.ExitCode);
            Assert.Contains("There is no permission to read the input: " + deck, unread.Error);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(deck, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-156")]
    [DataRow("export")]
    [DataRow("export --single-file")]
    public void ASignalDuringCodeExport_LeavesNoFolder(string command)
    {
        // The first diagnostic comes while the deck is loaded, before anything is written.
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner { OnError = () => cancellation.Signal() };
        string deck = CutOff(cli);

        CliRun run = cli.Run(cancellation, ["code", .. command.Split(' '), deck, cli["code"], "--verbose"]);

        Assert.AreEqual(ExitCodes.Cancelled, run.ExitCode, run.Error);
        Assert.IsFalse(Path.Exists(cli["code"]));
    }

    // The first part of a deck with everything in it: the list of the parts, at its end, is gone.
    private static string CutOff(CliRunner cli)
    {
        byte[] bytes = File.ReadAllBytes(cli.Deck("whole.pptx"));
        string path = cli["cut.pptx"];
        File.WriteAllBytes(path, bytes[..(bytes.Length * 9 / 10)]);
        return path;
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            File.WriteAllText(Path.Combine(folder, "probe"), string.Empty);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static CliRun RunOn(CliRunner cli, string command, string file)
    {
        string[] words = [.. command.Split(' ').Select(word => word.EndsWith(".pptx", StringComparison.Ordinal) ? cli[word] : word)];
        return cli.Run([.. words, file, .. words[0] == "diff" ? [file] : (string[])[]]);
    }

    private static string[] Lines(string text)
    {
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }
}
