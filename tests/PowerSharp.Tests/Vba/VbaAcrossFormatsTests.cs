// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>A VBA project that nobody opened between the load and the save in another format.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VbaAcrossFormatsTests
{
    private const string Source = "Sub Hello()\r\nEnd Sub\r\n";

    [TestMethod]
    [Requirement("FR-PPT-239")]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Ppsm)]
    [DataRow(DocumentFormat.Pps, DocumentFormat.Potm)]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Pps)]
    [DataRow(DocumentFormat.Pptm, DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pptm, DocumentFormat.Ppsm)]
    public void UnopenedProject_IsInTheFileOfTheOtherFormat(DocumentFormat from, DocumentFormat to)
    {
        using var loaded = Presentation.Load(CreateFile(from));

        using var saved = Presentation.Load(Save(loaded, to));

        Assert.IsNotNull(saved.MacroProject);
        Assert.AreEqual(Source, saved.MacroProject.Modules.Find("Module1")!.SourceCode);
    }

    [TestMethod]
    [Requirement("FR-PPT-239")]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Pptm)]
    public void UnopenedProject_IsRemovedWithAReportForAMacroFreeFormat(DocumentFormat from)
    {
        using var loaded = Presentation.Load(CreateFile(from));
        var sink = new RecordingDiagnosticsSink();

        using var saved = Presentation.Load(Save(loaded, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } }));

        Assert.IsNull(saved.MacroProject);
        Assert.HasCount(1, sink.With("PS3306"));
        var strict = new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } };
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Save(loaded, DocumentFormat.Pptx, strict));
    }

    private static byte[] CreateFile(DocumentFormat format)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        presentation.EnsureVbaProject().Modules.AddStandardModule("Module1").SourceCode = Source;
        return Save(presentation, format);
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, SaveOptions? options = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format, options ?? new SaveOptions());
        return stream.ToArray();
    }
}
