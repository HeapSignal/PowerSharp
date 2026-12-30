// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Rendering;
using PowerSharp.CorpusGen;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;

namespace PowerSharp.Benchmarks.Native;

/// <summary>What only a new process can measure. The benchmark program starts itself with one of these names and reads one number from its output.</summary>
internal static class NativeProbe
{
    /// <summary>The milliseconds that loading the library and creating a context take, with the code that the runtime compiles for them.</summary>
    public const string Load = "native-probe-load";

    /// <summary>
    /// The bytes by which the memory of the process grows at most while it draws one page, read over and over by a thread: not every system tells the
    /// largest value, and that also has what the start of the process needed.
    /// Arguments: backend, width, height.
    /// </summary>
    public const string Memory = "native-probe-memory";

    /// <summary>Measures when <paramref name="arguments"/> name a probe.</summary>
    /// <returns>Whether they do.</returns>
    public static bool TryRun(string[] arguments, TextWriter output)
    {
        double? value = arguments switch
        {
            [Load] => LoadMilliseconds(),
            [Memory, var backend, var width, var height] => PeakBytes(backend, int.Parse(width, CultureInfo.InvariantCulture), int.Parse(height, CultureInfo.InvariantCulture)),
            _ => null,
        };
        if (value is { } measured)
        {
            output.WriteLine(measured.ToString("R", CultureInfo.InvariantCulture));
        }

        return value is not null;
    }

    /// <summary>Starts a process with a probe and returns its number.</summary>
    public static double Start(params string[] arguments)
    {
        // The program is either run by dotnet or is its own executable. A test program, which does not know the probes, has the executable beside it.
        string self = Environment.ProcessPath ?? throw new InvalidOperationException("The path of the process is unknown.");
        Assembly benchmarks = typeof(NativeProbe).Assembly;
        string[] program = [];
        if (Path.GetFileNameWithoutExtension(self) == "dotnet")
        {
            program = [benchmarks.Location];
        }
        else if (Assembly.GetEntryAssembly() != benchmarks)
        {
            self = Path.Combine(AppContext.BaseDirectory, benchmarks.GetName().Name + (OperatingSystem.IsWindows() ? ".exe" : ""));
        }

        using Process process = Process.Start(new ProcessStartInfo(self, [.. program, .. arguments]) { RedirectStandardOutput = true })!;
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0
            ? double.Parse(text, CultureInfo.InvariantCulture)
            : throw new InvalidOperationException($"The probe {arguments[0]} ended with {process.ExitCode}.");
    }

    /// <summary>The median of the numbers of several processes, one after the other.</summary>
    public static double Median(int processes, params string[] arguments)
    {
        double[] values = [.. Enumerable.Range(0, processes).Select(_ => Start(arguments)).Order()];
        return values[processes / 2];
    }

    private static double LoadMilliseconds()
    {
        PsContextOptions options = ContextOptions.Create(ResourceLimits.Server, new NativeBackendOptions(NativeMode.Prefer), 1f);
        long start = Stopwatch.GetTimestamp();
        INativeRenderApi api = NativeCoreHost.Shared.Load(null).Api ?? throw new InvalidOperationException("The library is not there.");
        PsStatus status = api.CreateContext(options, out nint context);
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (status != PsStatus.Ok)
        {
            throw new InvalidOperationException($"The context was not created: {status}.");
        }

        api.DestroyContext(context);
        return elapsed;
    }

    private static double PeakBytes(string backend, int width, int height)
    {
        using var presentation = Presentation.Load(Input.Deck(SizeClass.XS).Bytes);
        RasterBackendKind kind = backend == "native" ? RasterBackendKind.Native : RasterBackendKind.Managed;

        // A small page first: the code, the fonts and the library are no memory of the page.
        using (RenderedImage small = presentation.Slides[0].RenderToImage(RenderBenchmarks.Options(64, 36, kind)))
        {
            if (small.Backend != kind)
            {
                throw new InvalidOperationException($"The page was drawn by {small.Backend}.");
            }
        }

        GC.Collect();
        long before = Environment.WorkingSet;
        long peak = before;
        bool isDone = false;
        var watch = new Thread(() =>
        {
            while (!Volatile.Read(ref isDone))
            {
                peak = Math.Max(peak, Environment.WorkingSet);
                Thread.Sleep(0);
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
        };
        watch.Start();
        using RenderedImage image = presentation.Slides[0].RenderToImage(RenderBenchmarks.Options(width, height, kind));
        Volatile.Write(ref isDone, true);
        watch.Join();
        return Math.Max(peak, Environment.WorkingSet) - before;
    }
}
