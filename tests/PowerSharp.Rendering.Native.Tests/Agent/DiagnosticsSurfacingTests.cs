// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Agent;

/// <summary>T26.18.02: what the native core reports, and why it is not used, is in the results of the tools, once for each call.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-NAT-261")]
public sealed class DiagnosticsSurfacingTests
{
    private const string Slide = """{"slide":"slide#1","maxLongEdge":200}""";
    private const string Sheet = """{"maxLongEdge":320}""";
    private const string Export = """{"format":"tiff","tiff":{"raster":{"dpi":36}},"output":{"target":"a.tiff"}}""";

    [TestMethod]
    [DataRow("missing", "PS2601")]
    [DataRow("mismatch", "PS2602")]
    [DataRow("gate", "PS2605")]
    public async Task LoadProblem_IsInTheResultOfEachCallOnce(string problem, string code)
    {
        using var fake = new FakeNativeApi();
        NativeRasterBackendFactory factory = problem switch
        {
            "missing" => ToolHost.Factory(null),
            "mismatch" => ToolHost.Factory(null, PsStatus.AbiMismatch),
            _ => ToolHost.Factory(fake.Api, mode: NativeMode.Auto),
        };
        using ToolHost host = await ToolHost.CreateAsync(factory);

        // The first call loads the library.
        foreach ((string tool, string arguments, string member) in new[] { ("render_slide", Slide, "warnings"), ("render_contact_sheet", Sheet, "warnings"), ("export_presentation", Export, "diagnostics") })
        {
            (JsonElement result, _) = await host.CallAsync(tool, arguments);

            Assert.AreEqual(1, ToolHost.Codes(result, member).Count(found => found == code), result.ToString());
            JsonElement warning = result.GetProperty(member).EnumerateArray().First(item => item.GetProperty("code").GetString() == code);
            Assert.IsGreaterThan(0, warning.GetProperty("message").GetString()!.Length);
            Assert.IsGreaterThan(0, warning.GetProperty("severity").GetString()!.Length);
        }

        Assert.AreEqual(0, fake.Renders);
    }

    [TestMethod]
    public async Task FallbackOfManyPages_IsReportedOnce()
    {
        using var fake = new FakeNativeApi { RenderStatus = PsStatus.Unsupported, LastError = "why" };
        using ToolHost host = await ToolHost.CreateAsync(ToolHost.Factory(fake.Api));

        (JsonElement sheet, _) = await host.CallAsync("render_contact_sheet", Sheet);

        Assert.IsGreaterThan(1, fake.Renders);
        Assert.AreEqual("PS2604", ToolHost.Codes(sheet, "warnings").Single());
        StringAssert.Contains(sheet.GetProperty("warnings")[0].GetProperty("message").GetString(), "why");
    }

    [TestMethod]
    public async Task DisabledMode_LoadsNothingAndReportsNothing()
    {
        using var fake = new FakeNativeApi();
        using ToolHost host = await ToolHost.CreateAsync(ToolHost.Factory(fake.Api, mode: NativeMode.Disabled));

        (JsonElement result, _) = await host.CallAsync("render_slide", Slide);

        Assert.AreEqual("managed", result.GetProperty("backend").GetString());
        Assert.IsFalse(result.TryGetProperty("warnings", out _));
    }
}
