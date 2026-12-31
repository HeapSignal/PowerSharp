// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Cli.Commands;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-156")]
public sealed class CancellationTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("pdf")]
    [DataRow("png")]
    public void ASignalDuringAConversion_LeavesNothingAndGives130(string format)
    {
        // The signal comes as soon as the command writes its first temporary file. A full computer can give the watcher no processor until the file is in its place, and then the signal is
        // too late for this conversion: a longer one gives it more time.
        int slides = 40;
        while (!IsCancelled(format, slides))
        {
            slides *= 4;
            Assert.IsLessThan(3000, slides, "No conversion ended with the signal.");
        }
    }

    private static bool IsCancelled(string format, int slides)
    {
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner();
        string deck = cli.Deck("in/deck.pptx", slides: slides);
        _ = Directory.CreateDirectory(cli["out"]);
        bool ended = false;

        // A thread of its own: the conversion can keep every thread of the pool busy until it ends.
        var watcher = new Thread(Watch);
        watcher.Start();
        CliRun run = cli.Run(cancellation, "convert", deck, "--to", format, "-o", cli["out"] + "/");
        Volatile.Write(ref ended, true);
        watcher.Join();
        if (run.ExitCode == ExitCodes.Success)
        {
            // Too late means that everything is there, and nothing else.
            Assert.HasCount(format == "pdf" ? 1 : slides, Directory.GetFiles(cli["out"], "*." + format));
            Assert.IsEmpty(Directory.GetFiles(cli["out"], "*.tmp"));
            return false;
        }

        Assert.AreEqual(ExitCodes.Cancelled, run.ExitCode, run.Error);
        Assert.Contains("Cancelled", run.Error);
        Assert.IsEmpty(run.Output);
        CliRunner.AssertList(cli.Files, "in/deck.pptx");
        return true;

        void Watch()
        {
            while (!Volatile.Read(ref ended))
            {
                if (Directory.EnumerateFileSystemEntries(cli["out"]).Any())
                {
                    _ = cancellation.Signal();
                    return;
                }
            }
        }
    }

    [TestMethod]
    public void ASignalWhileSlidesAreDrawn_LeavesNothing()
    {
        // The note that there is no native renderer comes with the first slide.
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner { OnError = () => cancellation.Signal() };
        CliRun run = cli.Run(cancellation, "render", cli.Deck(slides: 3), "--renderer", "native", "--out-dir", cli["out"]);
        Assert.AreEqual(ExitCodes.Cancelled, run.ExitCode, run.Error);
        Assert.Contains("PS2601", run.Error);
        CliRunner.AssertList(cli.Files, "deck.pptx");
        Assert.IsFalse(Directory.Exists(cli["out"]), "The folder was made for the images.");
    }

    /// <summary>A person starts a command that reads the standard input, and types nothing: the system does not end such a read by itself.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow("--ops -", false, ExitCodes.Cancelled)]
    [DataRow("--ops -", true, ExitCodes.Limit)]
    [DataRow("--ops ops.json --password-stdin", false, ExitCodes.Cancelled)]
    [DataRow("--ops ops.json --password-stdin", true, ExitCodes.Limit)]
    public void AnInputThatNeverComes_CanBeCancelledAndTimedOut(string options, bool hasTimeout, int exitCode)
    {
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string ops = cli.Write("ops.json", """{"ops":[]}""");
        using var output = new MemoryStream();
        using var input = new SilentInput(() => hasTimeout || cancellation.Signal());
        var host = new CliHost(input, output, output, static _ => null);
        string[] args = ["apply", deck, .. options.Replace("ops.json", ops, StringComparison.Ordinal).Split(' '), "--dry-run", .. hasTimeout ? (string[])["--timeout", "1"] : []];
        Assert.AreEqual(exitCode, new CliApplication(host).Run(args, cancellation), System.Text.Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    public void ASignalBeforeTheWork_EndsEveryCommand()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        string ops = cli.Write("ops.json", """{"ops":[]}""");
        foreach (string[] args in new string[][]
        {
            ["convert", deck, "--to", "pdf"], ["convert", deck, deck, "--to", "pdf", "-o", cli["out"]], ["render", deck], ["render", deck, "--marks"], ["render", deck, "--contact-sheet"],
            ["validate", deck], ["lint", deck], ["describe", deck], ["describe", deck, "--template"], ["apply", deck, "--ops", ops, "--dry-run"], ["merge", deck, "-o", cli["out.pptx"]], ["compress", deck, "-o", cli["out.pptx"]],
        })
        {
            using var cancellation = new CancellationHandler();
            Assert.IsTrue(cancellation.Signal());
            Assert.AreEqual(ExitCodes.Cancelled, cli.Run(cancellation, args).ExitCode, string.Join(' ', args));
        }

        Assert.HasCount(2, cli.Files, string.Join(' ', cli.Files));
    }

    [TestMethod]
    public void TheSecondSignal_EndsTheProgram()
    {
        using var cancellation = new CancellationHandler();
        cancellation.Listen();
        Assert.IsTrue(cancellation.Signal(), "The program cleans up.");
        Assert.IsFalse(cancellation.Signal(), "The system ends it.");
        Assert.IsFalse(cancellation.IsTimeout);
    }

    [TestMethod]
    public void ASignalAfterTheTimeRanOut_DoesNotChangeTheReason()
    {
        using var cancellation = new CancellationHandler();
        using var cli = new CliRunner { Commands = new CommandTable(new CommandSpec("wait", "Waits.", string.Empty, 0, 0, [], Wait)) };
        Assert.AreEqual(ExitCodes.Limit, cli.Run(cancellation, "wait", "--timeout", "1").ExitCode);
        Assert.IsTrue(cancellation.IsTimeout);

        int Wait(CommandContext context)
        {
            Assert.IsTrue(context.Token.WaitHandle.WaitOne(TimeSpan.FromMinutes(1)));
            _ = cancellation.Signal();
            context.Token.ThrowIfCancellationRequested();
            return 0;
        }
    }

    /// <summary>An input that gives nothing until it is disposed.</summary>
    private sealed class SilentInput(Func<bool> whenRead) : MemoryStream
    {
        private readonly ManualResetEventSlim _end = new();

        public override int Read(byte[] buffer, int offset, int count)
        {
            _ = whenRead();
            _end.Wait();
            return 0;
        }

        protected override void Dispose(bool disposing)
        {
            _end.Set();
            base.Dispose(disposing);
        }
    }
}
