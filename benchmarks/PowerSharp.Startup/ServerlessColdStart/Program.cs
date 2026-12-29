#!/usr/bin/env dotnet
// ServerlessColdStart: the time from the start of the process until the handler of samples/PowerSharp.Samples.Serverless takes a presentation (T40.33.03, FR-ENH-321).
//
//   dotnet publish samples/PowerSharp.Samples.Serverless -c Release -r linux-x64 -p:PowerSharpSampleAot=true -o artifacts/serverless
//   dotnet run benchmarks/PowerSharp.Startup/ServerlessColdStart/Program.cs -- artifacts/serverless/PowerSharp.Samples.Serverless
//       [--samples <count>] [--store <folder> --branch <name>] [--summary <file>]
//
// The program is the one that the container starts. Every sample is a new process with the argument --ready, which the handler answers as soon as it could read a presentation; the
// conversion is not part of the time. The first process is not counted, because it reads the program from the disk. The median goes into a trend store (tools/PowerSharp.Bench)
// as startup.serverless.aot; POWERSHARP_BENCH_MACHINE names the computer (docs/perf/machines.md).
//
// Exit codes: 0 the median is below 300 ms, 1 it is not or the program failed, 2 usage error.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:project ../../../tools/PowerSharp.Bench/PowerSharp.Bench.csproj

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Bench;

const double Budget = 300;

var options = new Dictionary<string, string>(StringComparer.Ordinal);
bool isUsage = args.Length % 2 == 1 && File.Exists(args[0]);
for (int i = 1; isUsage && i < args.Length; i += 2)
{
    isUsage = args[i] is "--samples" or "--store" or "--branch" or "--summary" && options.TryAdd(args[i], args[i + 1]);
}

if (!isUsage || options.ContainsKey("--store") != options.ContainsKey("--branch")
    || !int.TryParse(options.GetValueOrDefault("--samples", "20"), NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < ColdRunner.MinSamples)
{
    Console.Error.WriteLine($"usage: ServerlessColdStart <program> [--samples <{ColdRunner.MinSamples} or more>] [--store <folder> --branch <name>] [--summary <file>]");
    return 2;
}

string program = Path.GetFullPath(args[0]);
IReadOnlyList<ColdSample> samples;
try
{
    samples = [.. ColdRunner.Run(() => new ProcessStartInfo(program, ["--ready"]), count + 1, stop: new ColdStop("ready")).Skip(1)];
}
catch (InvalidOperationException error)
{
    Console.Error.WriteLine("ServerlessColdStart: " + error.Message);
    return 1;
}

BenchmarkResult result = StartupPublisher.Summarize(new BenchmarkDescriptor("startup.serverless.aot", "startup", "none", "none", string.Empty, ["FR-ENH-321"]), samples);
bool isFast = result.MedianMs < Budget;
string report = string.Create(
    CultureInfo.InvariantCulture,
    $"`{result.Id}` on {result.Environment.Rid}: median {result.MedianMs:F1} ms, 95th percentile {result.P95Ms:F1} ms of {result.Iterations} processes, budget {Budget:F0} ms: {(isFast ? "passed" : "FAILED")}");
Console.WriteLine(report);
if (options.TryGetValue("--summary", out string? summary))
{
    File.AppendAllText(summary, report + "\n");
}

if (options.TryGetValue("--store", out string? store))
{
    Console.WriteLine("added " + new TrendStore(store).Append(new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [result]), options["--branch"]));
}

return isFast ? 0 : 1;
