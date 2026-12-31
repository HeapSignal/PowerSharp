// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Tests.Vba;

/// <summary>The links that run a macro go with the macro, in the model (FR-VBA-141) and in a file that cannot have macros (FR-VBA-100, FR-VBA-101), and the members of <see cref="MacroProject"/> that look at the source.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MacroLinksAcrossFormatsTests
{
    [TestMethod]
    [Requirement("FR-VBA-100")]
    [Requirement("FR-VBA-101")]
    [DataRow(DocumentFormat.Pptx, false)]
    [DataRow(DocumentFormat.Pptx, true)]
    [DataRow(DocumentFormat.PptxFlatXml, false)]
    [DataRow(DocumentFormat.Odp, false)]
    public void MacroFreeSave_LeavesNoLinkOfAShapeOfTextOrOfANotesPage(DocumentFormat format, bool fromFile)
    {
        using Presentation created = Linked();
        using Presentation deck = fromFile ? Presentation.Load(Save(created, DocumentFormat.Pptm), new LoadOptions()) : created;

        byte[] file = Save(deck, format);

        Assert.DoesNotContain("ppaction://macro", TextOf(file));
        using var loaded = Presentation.Load(file, new LoadOptions());
        Assert.IsEmpty(Links(loaded).Where(static link => link.ActionType != LinkAction.NextSlide));
        Assert.HasCount(4, Links(deck).Where(static link => link.ActionType == LinkAction.Macro), "The model stays as it is.");
    }

    [TestMethod]
    [Requirement("FR-VBA-102")]
    public void MacroEnabledSave_KeepsTheLinks()
    {
        using Presentation deck = Linked();
        using var loaded = Presentation.Load(Save(deck, DocumentFormat.Pptm), new LoadOptions());

        Assert.HasCount(4, Links(loaded).Where(static link => link.ActionType == LinkAction.Macro));
    }

    [TestMethod]
    [Requirement("FR-VBA-141")]
    [DataRow("null")]
    [DataRow("method")]
    [DataRow("module")]
    [DataRow("removeVbaProject")]
    [DataRow("removeModule")]
    public void WhatTheLinksRan_IsRemoved_AndTheLinksDoNothing(string how)
    {
        using Presentation created = Linked();
        using var deck = Presentation.Load(Save(created, DocumentFormat.Pptm), new LoadOptions());

        switch (how)
        {
            case "null":
                deck.MacroProject = null;
                break;
            case "method":
                Assert.IsTrue(deck.RemoveVbaProject());
                break;
            case "module":
                Assert.IsTrue(deck.MacroProject!.Modules.Remove("tools"));
                break;
            default:
                ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(
                    deck, how == "removeModule" ? """{ "ops": [ { "op": "removeModule", "module": "Tools" } ] }""" : """{ "ops": [ { "op": "removeVbaProject" } ] }""");
                Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
                break;
        }

        Assert.IsEmpty(Links(deck).Where(static link => link.ActionType == LinkAction.Macro));
        Assert.HasCount(1, Links(deck).Where(static link => link.ActionType == LinkAction.NextSlide), "Another action stays.");
    }

    [TestMethod]
    [Requirement("FR-VBA-141")]
    public void AModuleThatTheLinksDoNotNeed_LeavesThem()
    {
        using Presentation deck = Linked();
        _ = deck.MacroProject!.Modules.AddStandardModule("Spare");

        Assert.IsTrue(deck.MacroProject.Modules.Remove("Spare"));
        Assert.IsFalse(deck.MacroProject.Modules.Remove("Spare"));
        MacroProject former = deck.MacroProject;
        deck.MacroProject = MacroProject.FromBinary(former.ToBinary());
        Assert.IsTrue(former.Modules.Remove("Tools"), "The project is no longer the one of the presentation.");

        Assert.HasCount(4, Links(deck).Where(static link => link.ActionType == LinkAction.Macro));
    }

    [TestMethod]
    [Requirement("IR-VBA-001")]
    [Requirement("FR-VBA-142")]
    [Requirement("FR-VBA-160")]
    public void Project_ListsItsMacrosAndAnalyzesThem()
    {
        var project = new MacroProject("P");
        project.Modules.AddStandardModule("Tools").SourceCode += "Public Sub Auto_Open()\nShell \"x\"\nEnd Sub\nPrivate Sub Hidden()\nEnd Sub\nFunction Twice(a, b)\nEnd Function\n";

        Assert.AreEqual("Auto_Open/0/True Twice/2/False", string.Join(' ', project.Macros.Select(static macro => $"{macro.Name}/{macro.ParameterCount}/{macro.IsAutoRun}")));
        Assert.AreEqual(MacroRiskReport.Analyze(project).ToJson(), project.Analyze().ToJson());
        Assert.IsNotEmpty(project.Analyze().Findings);
    }

    [TestMethod]
    [Requirement("FR-VBA-162")]
    [DataRow("Set a = GetObject(, \"Outlook.Application\")", "VBAR010")]
    [DataRow("Set a = GetObject(PathOf(1, 2), \"Word.Application\")", "VBAR011")]
    [DataRow("Set a = GetObject(\"Word.Application\")", "VBAR011")]
    [DataRow("Set a = CreateObject(\"My.Class\", \"Word.Application\")", "")]
    [DataRow("Set a = GetObject(b, c, \"Word.Application\")", "")]
    public void TheClassOfGetObject_IsItsSecondArgument(string statement, string rule)
    {
        var project = new MacroProject("P");
        project.Modules.AddStandardModule("Tools").SourceCode += "Sub X()\n" + statement + "\nEnd Sub\n";

        Assert.AreEqual(rule, string.Join(' ', project.Analyze().Findings.Select(static finding => finding.RuleId)));
    }

    [TestMethod]
    [Requirement("FR-VBA-042")]
    public void ASourceWithTheNameOfAnotherModule_IsWrittenWithItsOwn()
    {
        var project = new MacroProject("P");
        project.Modules.AddStandardModule("Tools").SourceCode = "Attribute VB_Name = \"Other\"\nSub X()\nEnd Sub\n";
        using var stream = new MemoryStream();
        using var deck = Presentation.Create();
        deck.MacroProject = project;
        var diagnostics = new List<PowerSharp.Primitives.Diagnostics.Diagnostic>();
        deck.Save(stream, DocumentFormat.Pptm, new SaveOptions { Diagnostics = new() { Sink = new Sink(diagnostics) } });

        Assert.Contains("PS3304", diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));
        Assert.StartsWith("Attribute VB_Name = \"Tools\"\r\nSub X()", MacroProject.FromBinary(project.ToBinary()).Modules[0].SourceCode);
    }

    private static Presentation Linked()
    {
        var deck = Presentation.Create();
        if (deck.Slides.Count == 0)
        {
            _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        }

        deck.EnsureVbaProject().Modules.AddStandardModule("Tools").SourceCode += "Sub Hello()\nEnd Sub\n";
        Slide slide = deck.Slides[0];
        VectorShape box = slide.Shapes.Shapes.AddTextBox(s_box, "Run it");
        box.ClickAction = Hyperlink.RunMacro("Hello");
        box.HoverAction = Hyperlink.RunMacro("Tools.Hello");
        box.TextBody!.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.RunMacro("Hello");
        slide.EnsureNotes().Shapes.Shapes.AddTextBox(s_box, "Notes").ClickAction = Hyperlink.RunMacro("Hello");
        slide.Shapes.Shapes.AddTextBox(s_box, "Next").ClickAction = Hyperlink.NextSlide;
        return deck;
    }

    private static readonly Rect2D s_box = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(1));

    private static List<Hyperlink> Links(Presentation deck)
    {
        return [.. deck.Hyperlinks.Select(static use => use.Value), .. deck.Slides[0].Notes?.Shapes.Shapes.Select(static shape => shape.ClickAction).OfType<Hyperlink>() ?? []];
    }

    private static byte[] Save(Presentation deck, DocumentFormat format)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, format);
        return stream.ToArray();
    }

    private static string TextOf(byte[] file)
    {
        if (file[0] != (byte)'P')
        {
            return System.Text.Encoding.UTF8.GetString(file);
        }

        using var archive = new ZipArchive(new MemoryStream(file));
        return string.Concat(archive.Entries.Where(static entry => entry.FullName.EndsWith("xml", StringComparison.Ordinal)).Select(static entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }));
    }

    private sealed class Sink(List<PowerSharp.Primitives.Diagnostics.Diagnostic> diagnostics) : PowerSharp.Primitives.Diagnostics.IDiagnosticsSink
    {
        public PowerSharp.Primitives.Diagnostics.DiagnosticAction Report(PowerSharp.Primitives.Diagnostics.Diagnostic diagnostic)
        {
            diagnostics.Add(diagnostic);
            return default;
        }
    }
}
