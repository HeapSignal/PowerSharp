// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Interop;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba.Interop;

/// <summary>
/// The recompile check of T33.10.04 (TR-VBA-003): PowerPoint opens projects that PowerSharp made and edited, compiles their source code and runs a probe macro that writes a file. The library
/// writes no compiled code, so what the macro writes can only come from the source code of the edit.
/// </summary>
/// <remarks>Opt-in (<see cref="PowerPointInterop"/>): inconclusive, and nothing is started, without <c>POWERSHARP_POWERPOINT_WRAPPER</c>. One method, one turn of the wrapper.</remarks>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.ReferenceRunner)]
[Requirement("TR-VBA-003")]
[Requirement("FR-VBA-085")]
public sealed class VbaRecompileTests
{
    private const string Scripting = "*\\G{420B2830-E718-11CF-893D-00A0C9054228}#1.0#0#C:\\Windows\\System32\\scrrun.dll#Microsoft Scripting Runtime";

    // Early binding to the added reference, a class module and a second module: each has to compile.
    private const string Probe = """
        Public Sub Probe(ByVal path As String)
            Dim files As Scripting.FileSystemObject
            Set files = New Scripting.FileSystemObject
            Dim counter As Counter
            Set counter = New Counter
            counter.Add 40
            counter.Add 2
            With files.CreateTextFile(path, True, True)
                .Write Label() & " " & CStr(counter.Total) & " " & Presentations(1).Name
                .Close
            End With
        End Sub

        """;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void MadeAndEditedProjects_CompileAndRunInPowerPoint()
    {
        _ = PowerPointInterop.RequireWrapper();
        using var folder = new TestTempDirectory();
        (string Name, byte[] File, string Label)[] cases =
        [
            ("made.pptm", Save(Make(), DocumentFormat.Pptm), "first"),
            ("made.ppt", Save(Make(), DocumentFormat.Ppt), "first"),
            ("edited.pptm", Edit(Save(Make(), DocumentFormat.Pptm), DocumentFormat.Pptm), "Gr\u00F6\u00DFe"),
            ("edited.ppt", Edit(Save(Make(), DocumentFormat.Ppt), DocumentFormat.Ppt), "Gr\u00F6\u00DFe"),
        ];
        foreach ((string name, byte[] file, _) in cases)
        {
            File.WriteAllBytes(folder.GetPath(name), file);
        }

        string jobs = folder.GetPath("jobs.json");
        string reportPath = folder.GetPath("report.json");
        File.WriteAllText(jobs, JsonSerializer.Serialize(cases.Select(item => new { file = folder.GetPath(item.Name), macro = "Main.Probe", artifact = folder.GetPath(item.Name + ".txt") })), new UTF8Encoding(false));

        string output = PowerPointInterop.Run("run-macros-in-powerpoint.ps1", reportPath, jobs, reportPath);

        using var report = JsonDocument.Parse(File.ReadAllBytes(reportPath));
        Assert.AreEqual(cases.Length, report.RootElement.GetArrayLength(), output);
        foreach (((string name, _, string label), JsonElement result) in cases.Zip(report.RootElement.EnumerateArray()))
        {
            Assert.IsTrue(result.GetProperty("ran").GetBoolean(), name + ": " + result);
            Assert.AreEqual(label + " 42 " + name, File.ReadAllText(folder.GetPath(name + ".txt"), Encoding.Unicode), name);
        }
    }

    private static Presentation Make()
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        MacroProject project = presentation.EnsureVbaProject();
        project.Modules.AddStandardModule("Main").SourceCode += Lines(Probe);
        project.Modules.AddStandardModule("Texts").SourceCode += Lines("Public Function Label() As String\n    Label = \"first\"\nEnd Function\n");
        project.Modules.AddStandardModule("Unused").SourceCode += Lines("Public Function Label() As String\n    Label = \"unused\"\nEnd Function\n").Replace("Label", "Other", StringComparison.Ordinal);
        project.Modules.AddClassModule("Counter").SourceCode += Lines("Private sum As Long\nPublic Sub Add(ByVal value As Long)\n    sum = sum + value\nEnd Sub\nPublic Property Get Total() As Long\n    Total = sum\nEnd Property\n");
        _ = project.References.AddRegistered("Scripting", Scripting);
        return presentation;
    }

    // One module removed, one replaced, one added and one changed.
    private static byte[] Edit(byte[] file, DocumentFormat format)
    {
        using var presentation = Presentation.Load(file);
        MacroProject project = presentation.MacroProject!;
        Assert.IsTrue(project.Modules.Remove("Unused"));
        Assert.IsTrue(project.Modules.Remove("Texts"));
        project.Modules.AddStandardModule("Words").SourceCode += Lines("Public Function Label() As String\n    Label = \"Gr\u00F6\u00DFe\"\nEnd Function\n");
        MacroModule counter = project.Modules.Find("Counter")!;
        counter.SourceCode = counter.SourceCode.Replace("sum + value", "value + sum", StringComparison.Ordinal);
        return Save(presentation, format);
    }

    private static string Lines(string text)
    {
        return text.ReplaceLineEndings("\r\n");
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }
}
