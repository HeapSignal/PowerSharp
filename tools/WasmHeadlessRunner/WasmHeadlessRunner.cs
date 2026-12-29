#!/usr/bin/env dotnet
// WasmHeadlessRunner: loads a published browser-wasm app in a headless Chromium and checks what it draws (T25.11.03, T25.11.04, T25.20.03; TR-RAS-013, NFR-RAS-010, FR-RAS-352).
//
//   dotnet publish tests/PowerSharp.Rendering.Wasm.Tests -c Release
//   dotnet run tools/WasmHeadlessRunner/WasmHeadlessRunner.cs -- hash --browser <file> [--scalar]
//   dotnet run tools/WasmHeadlessRunner/WasmHeadlessRunner.cs -- time --browser <file> [--store <folder> --branch <name>] [--summary <file>] [--delay <ms>]
//   dotnet publish samples/PowerSharp.Samples.BrowserRendering -c Release
//   dotnet run tools/WasmHeadlessRunner/WasmHeadlessRunner.cs -- sample --browser <file> [--picture <file>]
//
// hash     compares the SHA-256 of every surface that the test app draws with the committed hashes: tests/scenes/golden/hashes.json for the conformance scenes at 96 DPI and
//          tests/PowerSharp.Rendering.Wasm.Tests/hashes.json for the typical slide.
// time     times the typical slide with a width of 1920 pixels, reports the median and adds it to a trend store (tools/PowerSharp.Bench) as raster.wasm.typical1080p. More than
//          400 ms is a warning, not a failure: the budget is a SHOULD.
// sample   opens a deck in the sample, reads the pixels of the canvas, and compares them with what the same code draws in this process: at two sizes, for two slides.
//
// Options:
//   --browser <file>   chrome-headless-shell, Chrome or Chromium (POWERSHARP_SMOKE_BROWSER); see tests/PowerSharp.Smoke.Browser/chrome-for-testing.json
//   --app <folder>     the published app (default: the wwwroot folder of the publish output of the project that belongs to the command)
//   --expected <file>  hash: hashes instead of the committed ones, a JSON file with "surfaces"; several are read together. sample: the same, for "slide-<number>/<width>"
//   --timeout <s>      the longest time for the whole run, default 600
//   --no-sandbox       start the browser without its sandbox (always when CI=true: the runner images restrict user namespaces)
//   --root <folder>    the repository (default: the nearest folder above the current one with PowerSharp.slnx)
//   --scalar           hash: the scalar kernels in a runtime that has vectors
//   --store, --branch  time: the trend store and the branch of the commit; POWERSHARP_BENCH_MACHINE names the computer (docs/perf/machines.md)
//   --summary <file>   time: adds the result to a Markdown file, for example $GITHUB_STEP_SUMMARY
//   --delay <ms>       time: makes every render longer, to see the warning
//   --picture <file>   sample: writes a picture of the page
//
// Exit codes: 0 passed, 1 failed, 2 usage error. The only network that it uses is a server and the browser on 127.0.0.1.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../PowerSharp.Bench/PowerSharp.Bench.csproj
#:include HeadlessPage.cs
#:include PageResults.cs
#:include SampleCheck.cs
#:include ../../samples/PowerSharp.Samples.BrowserRendering/DeckViewer.cs

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Bench;
using PowerSharp.Tools.WasmHeadlessRunner;

const string TestApp = "tests/PowerSharp.Rendering.Wasm.Tests";
const string Sample = "samples/PowerSharp.Samples.BrowserRendering";

string? command = args.FirstOrDefault();
var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
for (int i = 1; i < args.Length; i++)
{
    bool isSwitch = args[i] is "--scalar" or "--no-sandbox";
    bool isOption = args[i] is "--browser" or "--app" or "--expected" or "--timeout" or "--root" or "--store" or "--branch" or "--summary" or "--delay" or "--picture";
    if (!isSwitch && (!isOption || i + 1 == args.Length))
    {
        return Usage($"unknown or incomplete option '{args[i]}'");
    }

    string name = args[i];
    if (!values.TryGetValue(name, out List<string>? list))
    {
        values.Add(name, list = []);
    }

    list.Add(isSwitch ? string.Empty : args[++i]);
}

string? Value(string name)
{
    return values.TryGetValue(name, out List<string>? list) ? list[^1] : null;
}

if (command is not ("hash" or "time" or "sample"))
{
    return Usage("the command is hash, time or sample");
}

string? browser = Value("--browser") ?? Environment.GetEnvironmentVariable("POWERSHARP_SMOKE_BROWSER");
if (!File.Exists(browser))
{
    return Usage("name a Chromium with --browser or POWERSHARP_SMOKE_BROWSER");
}

string? root = Value("--root") ?? FindRoot(Environment.CurrentDirectory);
if (root is null)
{
    return Usage("the repository was not found; name it with --root");
}

string app = Value("--app") ?? Path.Combine(root, command == "sample" ? Sample : TestApp, "bin", "Release", "net10.0", "publish", "wwwroot");
if (!File.Exists(Path.Combine(app, "index.html")))
{
    return Usage($"there is no published app in {app}");
}

if (!int.TryParse(Value("--timeout") ?? "600", NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds == 0
    || !int.TryParse(Value("--delay") ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out int delay))
{
    return Usage("--timeout and --delay are whole numbers");
}

if (Value("--store") is null != Value("--branch") is null)
{
    return Usage("--store and --branch belong together");
}

using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
try
{
    bool hasSandbox = Value("--no-sandbox") is null && Environment.GetEnvironmentVariable("CI") != "true";
    await using HeadlessPage page = await HeadlessPage.StartAsync(browser, app, hasSandbox, limit.Token);
    return command switch
    {
        "hash" => await HashAsync(page),
        "time" => await TimeAsync(page),
        _ => await SampleAsync(page),
    };
}
catch (OperationCanceledException) when (limit.IsCancellationRequested)
{
    Console.WriteLine($"FAILED: no result within {seconds} s");
    return 1;
}
catch (Exception error) when (error is InvalidDataException or IOException or TimeoutException or ArgumentException)
{
    Console.WriteLine("FAILED: " + error.Message);
    return 1;
}

async Task<int> HashAsync(HeadlessPage page)
{
    IReadOnlyList<string> files = values.TryGetValue("--expected", out List<string>? named)
        ? named
        : [Path.Combine(root, "tests", "scenes", "golden", "hashes.json"), Path.Combine(root, TestApp, "hashes.json")];
    IReadOnlyDictionary<string, string> expected = PageResults.ReadHashes(files);
    IReadOnlyList<string> lines = await page.RunAsync("index.html?arg=hash" + (Value("--scalar") is null ? string.Empty : "&arg=--scalar"), limit.Token);
    IReadOnlyDictionary<string, string> actual = PageResults.Hashes(lines);
    List<string> failures = PageResults.Compare(actual, expected.Where(static pair => pair.Key.StartsWith("96/", StringComparison.Ordinal)).ToDictionary());
    foreach (string failure in failures)
    {
        Console.WriteLine(failure);
    }

    Console.WriteLine($"{actual.Count} surfaces, kernels: {PageResults.Kernels(lines)}, {failures.Count} difference(s)");
    return failures.Count == 0 ? 0 : 1;
}

async Task<int> TimeAsync(HeadlessPage page)
{
    IReadOnlyList<string> lines = await page.RunAsync($"index.html?arg=time&arg=--delay&arg={delay.ToString(CultureInfo.InvariantCulture)}", limit.Token);
    BenchmarkResult result = PageResults.Trend(PageResults.Times(lines), EnvironmentProbe.Capture(), TimeProvider.System.GetUtcNow());
    string report = PageResults.Describe(result, PageResults.Kernels(lines));
    Console.WriteLine(report);
    if (Value("--summary") is { } summary)
    {
        await File.AppendAllTextAsync(summary, report + "\n");
    }

    if (Value("--store") is { } store)
    {
        Console.WriteLine("added " + new TrendStore(store).Append(new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [result]), Value("--branch")!));
    }

    return 0;
}

async Task<int> SampleAsync(HeadlessPage page)
{
    IReadOnlyDictionary<string, string>? expected = values.TryGetValue("--expected", out List<string>? named) ? PageResults.ReadHashes(named) : null;
    byte[] font = await File.ReadAllBytesAsync(Path.Combine(root, "tests", "PowerSharp.Smoke.Scenarios", "Assets", "Fonts", "NotoSans-Regular.ttf"));
    List<string> failures = await SampleCheck.RunAsync(page, font, expected, Value("--picture"), limit.Token);
    foreach (string failure in failures)
    {
        Console.WriteLine(failure);
    }

    Console.WriteLine(failures.Count == 0 ? "The sample draws what the library draws outside of a browser." : $"{failures.Count} failure(s)");
    return failures.Count == 0 ? 0 : 1;
}

static string? FindRoot(string start)
{
    for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
    {
        if (File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
        {
            return folder.FullName;
        }
    }

    return null;
}

static int Usage(string message)
{
    Console.Error.WriteLine($"WasmHeadlessRunner: {message}. The options are in the header of tools/WasmHeadlessRunner/WasmHeadlessRunner.cs.");
    return 2;
}
