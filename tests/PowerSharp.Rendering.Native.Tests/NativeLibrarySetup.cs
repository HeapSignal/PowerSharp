// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Native.Tests;

/// <summary>Loads the native library before the first test, whatever the order of the tests is.</summary>
[TestClass]
public static class NativeLibrarySetup
{
    [AssemblyInitialize]
    public static void Initialize(TestContext context)
    {
        NativeBuild.LoadFirst();
    }
}
