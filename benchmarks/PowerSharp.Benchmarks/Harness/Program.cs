// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Native;

if (NativeProbe.TryRun(args, Console.Out))
{
    return 0;
}

// The benchmarks that are on the harness; the other classes of this project move over with the area tasks of epic E35.
return BenchmarkCli.Run(args, new BenchmarkCatalog(HarnessCatalog.Create()), Console.Out, Console.Error);
