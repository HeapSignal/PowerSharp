// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class TraceCaptureTests
{
    private static readonly string[] s_marker = ["dotnet", Path.Combine(AppContext.BaseDirectory, "powersharp-bench.dll"), "marker"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void StartInfo_IsTheCommandWithTheVariablesOfTheRuntime()
    {
        ProcessStartInfo start = TraceCapture.CreateStartInfo("a.nettrace", ["dotnet", "x.dll", "run"]);

        Assert.AreEqual("dotnet", start.FileName);
        CollectionAssert.AreEqual(new[] { "x.dll", "run" }, start.ArgumentList.ToArray());
        Assert.AreEqual("1", start.Environment["DOTNET_EnableEventPipe"]);
        Assert.AreEqual(TraceCapture.Providers, start.Environment["DOTNET_EventPipeConfig"]);
        Assert.AreEqual(Path.GetFullPath("a.nettrace"), start.Environment["DOTNET_EventPipeOutputPath"]);
    }

    [TestMethod]
    public void Capture_WritesATraceWithTheSamplesAndTheNamesOfTheMethods()
    {
        string file = Path.Combine(TestContext.TestRunDirectory!, Guid.NewGuid().ToString("N") + ".nettrace");
        using StringWriter error = new();

        Assert.AreEqual(0, TraceCapture.Capture(file, s_marker, error), error.ToString());

        byte[] trace = File.ReadAllBytes(file);
        Assert.IsTrue(trace.AsSpan().StartsWith("Nettrace"u8));
        Assert.IsTrue(Names(trace, "Microsoft-DotNETCore-SampleProfiler"), "no CPU samples");
        Assert.IsTrue(Names(trace, "Microsoft-Windows-DotNETRuntimeRundown"), "no names of methods");
    }

    [TestMethod]
    public void Report_OfAShortRun_ReadsTheWholeFile()
    {
        string file = Path.Combine(TestContext.TestRunDirectory!, Guid.NewGuid().ToString("N") + ".nettrace");
        using StringWriter error = new();
        Assert.AreEqual(0, TraceCapture.Capture(file, s_marker, error), error.ToString());
        byte[] trace = File.ReadAllBytes(file);

        var report = TraceReport.Read(trace);

        // The command prints a line: it ends before a method of the library is sampled, or shortly after.
        Assert.IsTrue(report.Methods.All(method => method.Inclusive <= report.Samples && method.Exclusive <= method.Inclusive));
        Assert.StartsWith("### marker\n", report.ToMarkdown("marker"));
        Assert.ThrowsExactly<InvalidDataException>(() => TraceReport.Read(trace[..(trace.Length / 2)]));
        Assert.ThrowsExactly<InvalidDataException>(() => TraceReport.Read([1, 2, 3, 4, 5, 6, 7, 8, 9]));
    }

    /// <summary>T25.16.03: a trace made by hand, with two samples in the library, one of the harness alone and one of a thread that waits.</summary>
    [TestMethod]
    public void Report_CountsTheSamplesOfTheLibraryAndLeavesTheHarnessOut()
    {
        ulong[][] stacks = [[0x1010, 0x2010, 0x3010], [0x2020, 0x2010, 0x3010], [0x3010], [0x9000]];

        var report = TraceReport.Read(Trace([(0x3000, "PowerSharp.Bench.BenchmarkRunner", "Run"), (0x1000, "System.Buffer", "Clear"), (0x2000, "PowerSharp.Rendering.Raster.Rows`1[System.Int32]", "Fill")], stacks));

        Assert.AreEqual(2, report.Samples);
        CollectionAssert.AreEqual(new HotMethod[] { new("Rows`1[System.Int32].Fill", 2, 1), new("Buffer.Clear", 1, 1) }, report.Methods.ToArray());
        string text = report.ToMarkdown("page");
        Assert.Contains("| `Rows`1[System.Int32].Fill` | 100.0% |\n", text);
        Assert.Contains("| `Buffer.Clear` | 50.0% |\n", text);
    }

    [TestMethod]
    public void Capture_CommandThatFailsOrDoesNotExist_SaysSo()
    {
        string file = Path.Combine(TestContext.TestRunDirectory!, Guid.NewGuid().ToString("N") + ".nettrace");
        using StringWriter error = new();

        Assert.AreEqual(2, TraceCapture.Capture(file, [s_marker[0], s_marker[1], "no-such-command"], error));
        Assert.AreEqual(string.Empty, error.ToString());
        Assert.AreEqual(2, TraceCapture.Capture(file, ["powersharp-no-such-program"], error));
        Assert.Contains("powersharp-no-such-program", error.ToString());
    }

    // Version 4 of the format: the kinds of events, the stacks, the samples and the methods, each in a block of its own.
    private static byte[] Trace((ulong Start, string Type, string Method)[] methods, ulong[][] stacks)
    {
        byte[] kinds = [.. Event(0, 0, [.. BitConverter.GetBytes(1), .. Wide("Microsoft-DotNETCore-SampleProfiler"), .. BitConverter.GetBytes(0)]), .. Event(0, 0, [.. BitConverter.GetBytes(2), .. Wide("Microsoft-Windows-DotNETRuntimeRundown"), .. BitConverter.GetBytes(144)])];
        byte[] samples = [.. stacks.SelectMany(static (_, index) => Event(1, index + 1, [2, 0, 0, 0]))];
        byte[] names = [.. methods.SelectMany(static method => Event(2, 0, [.. new byte[16], .. BitConverter.GetBytes(method.Start), .. BitConverter.GetBytes(0x100), .. new byte[8], .. Wide(method.Type), .. Wide(method.Method), .. Wide("()")]))];
        byte[] stackBlock = [.. BitConverter.GetBytes(1), .. BitConverter.GetBytes(stacks.Length), .. stacks.SelectMany(static stack => (byte[])[.. BitConverter.GetBytes(stack.Length * 8), .. stack.SelectMany(BitConverter.GetBytes)])];
        List<byte> file = [.. "Nettrace"u8, .. Name("!FastSerialization.1")];
        file.AddRange([5, 5, 1, 4, 0, 0, 0, 4, 0, 0, 0, .. Name("Trace"), 6, .. new byte[48], 6]);
        foreach ((string type, byte[] content) in new[] { ("MetadataBlock", Events(kinds)), ("StackBlock", stackBlock), ("EventBlock", Events(samples)), ("SPBlock", new byte[12]), ("EventBlock", Events(names)) })
        {
            file.AddRange([5, 5, 1, 2, 0, 0, 0, 2, 0, 0, 0, .. Name(type), 6, .. BitConverter.GetBytes(content.Length)]);
            file.AddRange(new byte[(4 - (file.Count % 4)) % 4]);
            file.AddRange([.. content, 6]);
        }

        return [.. file, 1];

        static byte[] Name(string text)
        {
            return [.. BitConverter.GetBytes(text.Length), .. Encoding.UTF8.GetBytes(text)];
        }

        static byte[] Wide(string text)
        {
            return Encoding.Unicode.GetBytes(text + "\0");
        }

        // The header of the block has 20 bytes and says that the headers of the events are short.
        static byte[] Events(byte[] events)
        {
            return [20, 0, 1, 0, .. new byte[16], .. events];
        }

        // Which kind, the stack, the time and the size.
        static byte[] Event(int kind, int stack, byte[] payload)
        {
            return [1 | 8 | 128, (byte)kind, (byte)stack, 7, (byte)((payload.Length & 0x7F) | 0x80), (byte)(payload.Length >> 7), .. payload];
        }
    }

    // A provider is named in the file only when one of its events is in it.
    private static bool Names(byte[] trace, string provider)
    {
        return trace.AsSpan().IndexOf(Encoding.Unicode.GetBytes(provider + "\0")) >= 0;
    }
}
