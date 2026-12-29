// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Native.Tests.Agent;

/// <summary>T26.18.01: the results of the tools say which backend drew the pages, and why it was not the native one.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-NAT-260")]
[Requirement("FR-RAS-403")]
public sealed class BackendReportingTests
{
    private const string Slide = """{"slide":"slide#2","maxLongEdge":320}""";
    private const string Sheet = """{"maxLongEdge":320}""";
    private const string Export = """{"format":"png","slides":"2","png":{"dpi":48},"output":{"target":"a.png"}}""";

    [TestMethod]
    [DataRow("render_slide", Slide)]
    [DataRow("render_contact_sheet", Sheet)]
    public async Task Render_SupportedPage_NamesTheNativeBackend(string tool, string arguments)
    {
        using var fake = new FakeNativeApi();
        using ToolHost host = await ToolHost.CreateAsync(ToolHost.Factory(fake.Api));

        (JsonElement result, byte[] image) = await host.CallAsync(tool, arguments);

        Assert.AreEqual("native", result.GetProperty("backend").GetString());
        Assert.IsFalse(result.TryGetProperty("backendFallback", out _));
        Assert.IsFalse(result.TryGetProperty("warnings", out _));
        Assert.IsGreaterThan(0, image.Length);
        Assert.IsGreaterThan(0, fake.Renders);
    }

    [TestMethod]
    [DataRow("render_slide", Slide)]
    [DataRow("render_contact_sheet", Sheet)]
    public async Task Render_CoreFails_NamesTheManagedBackendAndTheCode(string tool, string arguments)
    {
        using var fake = new FakeNativeApi { RenderStatus = PsStatus.Unsupported, LastError = "why" };
        using ToolHost host = await ToolHost.CreateAsync(ToolHost.Factory(fake.Api));

        (JsonElement result, byte[] image) = await host.CallAsync(tool, arguments);

        Assert.AreEqual("managed", result.GetProperty("backend").GetString());
        Assert.AreEqual("PS2604", result.GetProperty("backendFallback").GetString());
        using ToolHost managed = await ToolHost.CreateAsync(null);
        (JsonElement plain, byte[] expected) = await managed.CallAsync(tool, arguments);
        Assert.AreEqual("managed", plain.GetProperty("backend").GetString());
        Assert.IsFalse(plain.TryGetProperty("backendFallback", out _));
        CollectionAssert.AreEqual(expected, image);
    }

    [TestMethod]
    [DataRow(0, 1, 0)]
    [DataRow(-9, 0, 1)]
    public async Task Export_CountsThePagesOfEachBackend(int status, int native, int managed)
    {
        using var fake = new FakeNativeApi { RenderStatus = (PsStatus)status };
        using ToolHost host = await ToolHost.CreateAsync(ToolHost.Factory(fake.Api));

        (JsonElement result, _) = await host.CallAsync("export_presentation", Export);

        JsonElement backends = result.GetProperty("backends");
        Assert.AreEqual(native, backends.GetProperty("native").GetInt32());
        Assert.AreEqual(managed, backends.GetProperty("managed").GetInt32());
        Assert.AreEqual(managed > 0 ? "PS2604" : string.Empty, string.Join(' ', ToolHost.Codes(result, "diagnostics")));
        Assert.IsGreaterThan(0, host.Exported.Length);
    }

    /// <summary>A picture that a cache gives again has the backend that drew it, also after a fallback.</summary>
    [TestMethod]
    [DataRow(0, RasterBackendKind.Native, null)]
    [DataRow(-9, RasterBackendKind.Managed, "PS2604")]
    public void CachedImage_HasTheBackendThatDrewIt(int status, RasterBackendKind backend, string? code)
    {
        using var fake = new FakeNativeApi { RenderStatus = (PsStatus)status };
        using var presentation = Presentation.Create();
        var options = new VisionRenderOptions
        {
            MaxLongEdge = 200,
            Render = new RenderOptions { Cache = new MemoryRenderCacheStore() },
            RasterBackend = new RasterBackendOptions { Backends = RasterBackendRegistry.ManagedOnly.WithNative(ToolHost.Factory(fake.Api)) },
        };
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);

        VisionImage first = slide.RenderForVision(options);
        VisionImage again = slide.RenderForVision(options);

        Assert.AreEqual(1, fake.Renders);
        foreach (VisionImage image in new[] { first, again })
        {
            Assert.AreEqual(backend, image.Backend);
            Assert.AreEqual(code, image.BackendFallback?.Value);
        }

        CollectionAssert.AreEqual(first.Data.ToArray(), again.Data.ToArray());
    }

    /// <summary>With the library: the pictures of both modes are within the tolerance of spec 03 section 7.</summary>
    [TestMethod]
    public async Task BothModes_GivePicturesWithinTheTolerance()
    {
        using ToolHost native = await ToolHost.CreateAsync(NativeBuild.FactoryOrInconclusive());
        using ToolHost managed = await ToolHost.CreateAsync(NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Disabled)));

        foreach ((string tool, string arguments) in new[] { ("render_slide", Slide), ("render_contact_sheet", Sheet), ("export_presentation", Export) })
        {
            (JsonElement result, byte[] drawn) = await native.CallAsync(tool, arguments);
            (JsonElement plain, byte[] expected) = await managed.CallAsync(tool, arguments);
            if (tool == "export_presentation")
            {
                (drawn, expected) = (native.Exported, managed.Exported);
                Assert.AreEqual(1, result.GetProperty("backends").GetProperty("native").GetInt32());
                Assert.AreEqual(1, plain.GetProperty("backends").GetProperty("managed").GetInt32());
            }
            else
            {
                Assert.AreEqual("native", result.GetProperty("backend").GetString(), tool);
                Assert.AreEqual("managed", plain.GetProperty("backend").GetString(), tool);
            }

            ImageComparison comparison = ImageComparer.Compare(TestPng.Read(expected), TestPng.Read(drawn));
            Assert.IsGreaterThanOrEqualTo(0.995, comparison.Ssim, tool);
        }
    }
}
