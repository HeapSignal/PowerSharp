// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Gate;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Gate;

/// <summary>T26.15.03: an automatic choice needs every processor feature that the gate measured with, and PS2605 names what is missing.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CpuLevelTests
{
    // The bits of `ps_simd::detect` (native/include/powersharp_render.h).
    private const ulong Sse41 = 1 << 1;
    private const ulong Avx2 = 1 << 2;
    private const ulong Neon = 1 << 16;

    [TestMethod]
    [DataRow("win-x64", Sse41 | Avx2, Sse41, false)]
    [DataRow("win-x64", Sse41 | Avx2, Sse41 | Avx2, true)]
    [DataRow("linux-arm64", Neon, Neon, true)]
    [DataRow("linux-arm64", Neon, 0UL, false)]
    public void Auto_NeedsEveryFeatureOfTheEntry(string rid, ulong required, ulong found, bool enabled)
    {
        NativeCoreStatus status = Load(rid, [new GateEntry(rid, required)], found);

        Assert.IsTrue(status.Loaded);
        Assert.AreEqual(enabled, status.EnabledByGate);
        Assert.HasCount(enabled ? 0 : 1, status.Diagnostics);
    }

    [TestMethod]
    public void Report_NamesTheRidAndTheFeatures()
    {
        Diagnostic missing = Load("win-x64", [new GateEntry("win-x64", Sse41 | Avx2)], Sse41).Diagnostics.Single();
        Assert.AreEqual("PS2605", missing.Code.Value);
        StringAssert.Contains(missing.Message, "win-x64 needs the processor features 0x6, and 0x2 were found");

        StringAssert.Contains(Load("osx-arm64", [], Neon).Diagnostics.Single().Message, "osx-arm64 has no gate result");
    }

    private static NativeCoreStatus Load(string rid, IReadOnlyList<GateEntry> gate, ulong found)
    {
        using var fake = new FakeNativeApi();
        var host = new NativeCoreHost(static _ => new NativeLoadResult(1, [], null), () => new NativeNegotiation(PsStatus.Ok, CpuFeatures: found, Api: fake.Api), gate, rid);
        return host.Load(null).Status;
    }
}
