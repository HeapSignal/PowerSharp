// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Native.Tests.Agent;

namespace PowerSharp.Rendering.Native.Tests;

/// <summary>Loads the native library before the first test, whatever the order of the tests is, and draws a slide with the tools of an agent, so that no test pays for the compilation of all that code out of its ten seconds.</summary>
[TestClass]
public static class NativeLibrarySetup
{
    [AssemblyInitialize]
    public static async Task InitializeAsync(TestContext context)
    {
        NativeBuild.LoadFirst();
        using ToolHost host = await ToolHost.CreateAsync(null);
        (_, byte[] image) = await host.CallAsync("render_slide", """{"slide":"slide#1","maxLongEdge":200}""");
        Assert.IsNotEmpty(image);
        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
