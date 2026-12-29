// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance;

/// <summary>Reads and writes a deck once before the tests, so that no test pays for the compilation of all that code out of its ten seconds.</summary>
[TestClass]
public static class WarmUp
{
    [AssemblyInitialize]
    public static void Run(TestContext context)
    {
        using Presentation presentation = FixtureRoundTrip.Load(MinimalPptx.CreateBuilder(MinimalPptxVariant.Transitional).Build());
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        Assert.IsGreaterThan(0, output.Length);
        context.CancellationToken.ThrowIfCancellationRequested();
    }
}
