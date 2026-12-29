// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Equivalence;

/// <summary>Every number of threads draws the same bytes through the binding (T26.17.06, TR-NAT-011, RR-NAT-004).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-NAT-011")]
[Requirement("RR-NAT-004")]
public sealed class ThreadEquivalenceTests
{
    private static readonly int[] s_threads = [2, 3, 8];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Scenes_AnyNumberOfThreads_AreTheSame()
    {
        List<string> failures = [];
        List<string> hashes = [];
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            byte[] expected = Compare(info.Name, threads => EquivalencePages.Draw(info, threads, large: true), failures);
            hashes.Add(Convert.ToHexStringLower(SHA256.HashData(expected)) + " " + info.Name);
        }

        WriteHashes(hashes);
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CorpusPages_AnyNumberOfThreads_AreTheSame()
    {
        _ = NativeBuild.ApiOrInconclusive();
        List<string> failures = [];
        foreach ((string name, DisplayList page) in EquivalencePages.CorpusOrInconclusive())
        {
            _ = Compare(name, threads => EquivalencePages.Draw(name, page, RasterBackendOptions.Default, threads, large: true), failures);
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    // The job `surface hashes` of native.yml compares the files of all platforms (RR-NAT-004).
    private static void WriteHashes(List<string> hashes)
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_PARITY_OUTPUT") is { Length: > 0 } folder)
        {
            _ = Directory.CreateDirectory(folder);
            hashes.Sort(StringComparer.Ordinal);
            File.WriteAllText(Path.Combine(folder, "surface-hashes.txt"), string.Join('\n', hashes) + "\n");
        }
    }

    // Gives the drawing of one thread.
    private static byte[] Compare(string name, Func<int, byte[]> draw, List<string> failures)
    {
        byte[] expected = draw(1);
        failures.AddRange(s_threads
            .Select(threads => (threads, Difference: EquivalencePages.Difference(expected, draw(threads))))
            .Where(static result => result.Difference is not null)
            .Select(result => $"{name}, {result.threads} threads: {result.Difference}"));
        return expected;
    }
}
