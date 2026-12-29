// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.Animation;
using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

/// <summary>Tests of <see cref="LegacyDiagramShape.ConvertToSmartArt"/> (T15.10.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-153")]
public sealed class LegacyDiagramToSmartArtTests
{
    internal static string Group(string editAs, params string[] content)
    {
        return "<v:group id=\"_x0000_s1026\" editas=\"" + editAs + "\" coordsize=\"4000,2000\">" + string.Concat(content) + "</v:group>";
    }

    internal static string Box(int id, string text, int kind = 0, int top = 0, string element = "rect")
    {
        return $"<v:{element} id=\"_s{id}\" o:spid=\"_x0000_s{id}\" o:dgmnodekind=\"{kind}\" style=\"left:0;top:{top};width:500;height:300\">"
            + (text.Length == 0 ? string.Empty : "<v:textbox><div>" + text + "</div></v:textbox>") + $"</v:{element}>";
    }

    internal static string Relations(params (int Child, int Parent)[] relations)
    {
        return "<o:diagram v:ext=\"edit\"><o:relationtable v:ext=\"edit\">"
            + string.Concat(relations.Select(static relation => $"<o:rel v:ext=\"edit\" idsrc=\"#_s{relation.Child}\" iddest=\"#_s{relation.Parent}\"/>"))
            + "</o:relationtable></o:diagram>";
    }

    private static LegacyDiagramShape Load(string diagram)
    {
        return ObjectDecks.Load(LegacyDiagramMappingTests.Deck(diagram)).Slides[0].Shapes.Shapes.OfType<LegacyDiagramShape>().Single();
    }

    private static string Outline(DiagramShape frame)
    {
        var text = new StringBuilder();
        foreach (SmartArtItem node in frame.Diagram.Nodes)
        {
            Write(node);
        }

        return text.ToString();

        void Write(SmartArtItem node)
        {
            _ = text.Append(node.IsAssistant ? "*" : string.Empty).Append(string.Join('/', node.Text.Paragraphs.Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text)))));
            if (node.Children.Count > 0)
            {
                _ = text.Append('(');
                foreach (SmartArtItem child in node.Children)
                {
                    Write(child);
                }

                _ = text.Append(')');
            }

            _ = text.Append(';');
        }
    }

    [TestMethod]
    [DataRow("orgchart", SmartArtLayout.OrganizationChart)]
    [DataRow("cycle", SmartArtLayout.BasicCycle)]
    [DataRow("radial", SmartArtLayout.BasicRadial)]
    [DataRow("stacked", SmartArtLayout.BasicPyramid)]
    [DataRow("venn", SmartArtLayout.BasicVenn)]
    [DataRow("bullseye", SmartArtLayout.BasicTarget)]
    public void EachKind_GetsItsLayout_AndItsTextAfterASave(string editAs, SmartArtLayout layout)
    {
        LegacyDiagramShape legacy = Load(Group(editAs, Relations((1028, 1028), (1029, 1028), (1030, 1028)), Box(1028, "One", 1), Box(1029, "Two", top: 400), Box(1030, "Three", top: 800)));
        Presentation presentation = legacy.Presentation!;

        DiagramShape converted = legacy.ConvertToSmartArt();

        Assert.AreEqual(SmartArtLibraryEntries.Layout(SmartArtLibrary.BuiltIn, layout).UniqueId, converted.Diagram.Definitions!.Layout!.UniqueId);
        string expected = editAs is "orgchart" or "radial" ? "One(Two;Three;);" : "One;Two;Three;";
        Assert.AreEqual(expected, Outline(converted));
        DiagramShape read = ObjectDecks.Load(ObjectDecks.Save(presentation)).Slides[0].Shapes.Shapes.OfType<DiagramShape>().Single();
        Assert.AreEqual(expected, Outline(read));
    }

    [TestMethod]
    public void TheDiagram_TakesThePlaceOfTheFrame()
    {
        LegacyDiagramShape legacy = Load(Group("venn", Box(1028, "One")));
        ShapeList shapes = legacy.Presentation!.Slides[0].Shapes.Shapes;
        int index = shapes.IndexOf(legacy);
        uint id = legacy.Id;

        DiagramShape converted = legacy.ConvertToSmartArt();

        Assert.AreEqual((index, id, "Chart of the team", "Who"), (shapes.IndexOf(converted), converted.Id, converted.Name, converted.AltText));
        Assert.AreEqual((1_000_000L, 2_000_000L, 4_000_000L, 2_000_000L), (converted.Transform!.Offset!.Value.X.Emu, converted.Transform.Offset.Value.Y.Emu, converted.Transform.Extent!.Value.Width.Emu, converted.Transform.Extent.Value.Height.Emu));
        Assert.IsEmpty(shapes.OfType<LegacyDiagramShape>());
    }

    [TestMethod]
    public void OrganizationChart_KeepsLevelsAssistantsAndEmptyBoxes_InTheOrderOfTheTable()
    {
        LegacyDiagramShape legacy = Load(Group(
            "orgchart",
            Relations((1028, 1028), (1031, 1028), (1029, 1028), (1030, 1028), (1032, 1029)),
            Box(1032, "Clerk", 4),
            Box(1030, string.Empty, 4),
            Box(1029, "Sales", 4),
            Box(1031, "Aide", 2),
            Box(1028, "Head", 1),
            Box(1040, string.Empty)));

        Assert.AreEqual("Head(*Aide;Sales(Clerk;);;);", Outline(legacy.ConvertToSmartArt()));
    }

    [TestMethod]
    public void OrganizationChartWithoutATable_ListsItsBoxesOnOneLevel()
    {
        Assert.AreEqual("A;B;", Outline(Load(Group("orgchart", Box(1028, "A"), Box(1029, "B"))).ConvertToSmartArt()));
    }

    [TestMethod]
    public void CyclesAndUnknownShapesInTheTable_DoNotLoseANode()
    {
        LegacyDiagramShape legacy = Load(Group("orgchart", Relations((1028, 1029), (1029, 1030), (1030, 1028), (9999, 1028), (1031, 9999)), Box(1028, "A"), Box(1029, "B"), Box(1030, "C"), Box(1031, "D")));

        Assert.AreEqual("C(B(A;););D;", Outline(legacy.ConvertToSmartArt()));
    }

    [TestMethod]
    public void VeryDeepTable_StaysWithinTheLevels()
    {
        const int Count = 200;
        IEnumerable<int> ids = Enumerable.Range(2000, Count);
        LegacyDiagramShape legacy = Load(Group("orgchart", [Relations([.. ids.Select(static id => (id, Math.Max(id - 1, 2000)))]), .. ids.Select(static id => Box(id, "N"))]));

        Assert.HasCount(Count, legacy.ConvertToSmartArt().Diagram.GetAllNodes());
    }

    [TestMethod]
    public void Radial_PutsTheRootInTheCenter_WhateverTheTableSays()
    {
        LegacyDiagramShape legacy = Load(Group("radial", Box(1029, "Spoke"), Box(1028, "Hub", 1), Box(1030, "Other spoke")));

        Assert.AreEqual("Hub(Spoke;Other spoke;);", Outline(legacy.ConvertToSmartArt()));
    }

    [TestMethod]
    public void Pyramid_ReadsFromTheTop()
    {
        LegacyDiagramShape legacy = Load(Group("stacked", Box(1028, "Base", top: 1500, element: "shape"), Box(1029, "Middle", top: 700, element: "shape"), Box(1030, "Top", element: "shape")));

        Assert.AreEqual("Top;Middle;Base;", Outline(legacy.ConvertToSmartArt()));
    }

    [TestMethod]
    public void TextOfSeveralParagraphs_StaysInOneNode()
    {
        LegacyDiagramShape legacy = Load(Group("cycle", "<v:shape id=\"_s1028\"><v:textbox><div>Ada</div><div><b>Lead</b> engineer</div></v:textbox></v:shape>"));

        Assert.AreEqual("Ada/Lead engineer;", Outline(legacy.ConvertToSmartArt()));
    }

    [TestMethod]
    [DataRow("venn")]
    [DataRow("something")]
    public void WithoutTextOrKind_NothingChanges(string editAs)
    {
        string box = editAs == "venn" ? Box(1028, string.Empty) : Box(1028, "Text");
        Presentation presentation = ObjectDecks.Load(LegacyDiagramMappingTests.Deck(Group(editAs, box)));
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        string[] before = [.. shapes.Select(static shape => shape.Name)];
        if (shapes.OfType<LegacyDiagramShape>().SingleOrDefault() is not { } legacy)
        {
            Assert.AreEqual("something", editAs);
            return;
        }

        _ = Assert.ThrowsExactly<InvalidOperationException>(legacy.ConvertToSmartArt);

        CollectionAssert.AreEqual(before, shapes.Select(static shape => shape.Name).ToArray());
        Assert.AreSame(shapes, legacy.ParentCollection);
    }

    [TestMethod]
    public void Undo_BringsTheOldDiagramBack()
    {
        LegacyDiagramShape legacy = Load(Group("venn", Box(1028, "One")));
        Presentation presentation = legacy.Presentation!;
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        _ = legacy.ConvertToSmartArt();
        Assert.IsNotNull(history.Undo());

        Assert.AreSame(legacy, shapes.OfType<LegacyDiagramShape>().Single());
        Assert.IsEmpty(shapes.OfType<DiagramShape>());
    }

    [TestMethod]
    public void BuildOfTheOldKinds_IsRemoved()
    {
        LegacyDiagramShape legacy = Load(Group("venn", Box(1028, "One")));
        Slide slide = legacy.Presentation!.Slides[0];
        SlideTiming timing = slide.GetOrCreateTiming();
        timing.Builds.Add(new LegacyDiagramBuild(legacy.Id));
        timing.Builds.Add(new ParagraphBuild(slide.Shapes.Shapes[0].Id));

        _ = legacy.ConvertToSmartArt();

        Assert.IsInstanceOfType<ParagraphBuild>(timing.Builds.Single());
    }
}
