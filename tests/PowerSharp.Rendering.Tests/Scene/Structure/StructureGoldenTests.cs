// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Tests.Visual;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>
/// The structure of the accessible deck, which <c>PdfUaTests</c> of tests/PowerSharp.Conformance exports and validates with veraPDF (T24.26.05): slides, notes pages and handouts.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-014")]
public sealed class StructureGoldenTests
{
    [TestMethod]
    [DataRow("slides")]
    [DataRow("notes")]
    [DataRow("handout")]
    public void AccessibleDeck_HasItsStructure(string pages)
    {
        using Presentation deck = AccessibleDeck.Create();
        PageLayoutOptions layout = pages switch
        {
            "notes" => new NotesPageLayout(),
            "handout" => new HandoutPageLayout(),
            _ => SlidePageLayout.Default,
        };
        using var session = RenderSession.Create(deck, new RenderOptions { Structure = StructureMode.Tagged, PageLayout = layout, Fonts = TestFonts.Options, Time = new TestClock() }, TestFonts.Provider);
        var text = new StringBuilder();
        foreach (PageRef page in session.GetPages(PageSelection.AllSlides))
        {
            _ = text.Append(StructureDump.Of(session.BuildPage(page).DisplayList, text: true));
        }

        string path = RepositoryFiles.Path($"tests/PowerSharp.Rendering.Tests/Scene/Snapshots/structure/accessible-deck-{pages}.txt");
        if (SnapshotMode.IsUpdateMode())
        {
            File.WriteAllText(path, text.ToString());
        }

        Assert.AreEqual(Snapshot.Normalize(File.ReadAllText(path)), Snapshot.Normalize(text.ToString()));
    }
}
