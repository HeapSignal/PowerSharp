// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Smoke.Scenarios;
using PowerSharp.Smoke.Scenarios.Steps;

namespace PowerSharp.Rendering.Native.Smoke;

/// <summary>Entry point: draws a slide with the native core of the package. With <c>--expect-managed</c> the platform has no library, and the managed rasterizer has to draw it.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is not ([] or ["--expect-managed"]))
        {
            Console.Error.WriteLine("usage: PowerSharp.Rendering.Native.Smoke [--expect-managed]");
            return 2;
        }

        string temporaryDirectory = Directory.CreateTempSubdirectory("powersharp-native-smoke-").FullName;
        try
        {
            var deck = new DocumentState();
            var scenario = new SmokeScenario([.. DocumentSteps.CreateAll(deck), NativeRenderStep.Create(deck, args.Length == 0 ? NativeCoreUse.Needed : NativeCoreUse.Absent)]);
            return scenario.Run(new ConsoleHost(temporaryDirectory)) ? 0 : 1;
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    private sealed class ConsoleHost(string temporaryDirectory) : ISmokeHost
    {
        public string TemporaryDirectory => temporaryDirectory;

        public void WriteLine(string line)
        {
            Console.Out.WriteLine(line);
        }

        public Stream OpenAsset(string name)
        {
            return typeof(Program).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException($"The smoke asset '{name}' does not exist.", name);
        }
    }
}
