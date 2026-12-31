// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Sanitization;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Slides;

/// <summary>The controls of pages that are no slides.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-005")]
public sealed class PageControlTests
{
    private static readonly Rect2D s_bounds = new(new Point2D(new Length(1_270_000), new Length(1_270_000)), new Size2D(new Length(5_080_000), new Length(3_810_000)));

    [TestMethod]
    public void AControlOfALayoutAndAMaster_IsWrittenAndRead()
    {
        Presentation deck = ObjectDecks.Load(ObjectDecks.Save(WithControls()));

        Assert.AreEqual("WindowsMediaPlayer1", deck.Layouts[0].Controls.Single().Name);
        ActiveXControl control = deck.Masters[0].Controls.Single();
        Assert.AreEqual("https://example.com/m.wmv", control.Properties[0].Value);
        Assert.IsNotNull(control.Fallback);
        Assert.IsTrue(ElementRef.TryOf(control, out ElementRef? reference));
        Assert.AreSame(control, reference.Resolve(deck).Node);
    }

    [TestMethod]
    public void AChangedControlOfALoadedLayout_IsWritten()
    {
        Presentation deck = ObjectDecks.Load(ObjectDecks.Save(WithControls()));

        deck.Layouts[0].Controls[0].SetProperty("URL", "https://example.com/new.wmv");

        Assert.AreEqual("https://example.com/new.wmv", ObjectDecks.Load(ObjectDecks.Save(deck)).Layouts[0].Controls[0].Properties[0].Value);
    }

    [TestMethod]
    public void ACopyOfALayout_HasItsControls()
    {
        Presentation deck = WithControls();

        SlideLayout copy = deck.Masters[0].Layouts.AddCopy(deck.Layouts[0]);

        Assert.HasCount(1, copy.Controls);
        Assert.HasCount(1, ObjectDecks.Load(ObjectDecks.Save(deck)).Layouts[^1].Controls);
    }

    [TestMethod]
    public void AScanFindsThem_AndASanitizationRemovesThem()
    {
        Presentation deck = WithControls();

        Assert.AreEqual(2, deck.ScanSecurity().Findings.Count(static finding => finding.Check == SecurityCheck.ActiveXControls));
        _ = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.EmbeddedObjects] });

        Assert.IsEmpty(deck.Layouts[0].Controls);
        Assert.IsEmpty(deck.Masters[0].Controls);
    }

    private static Presentation WithControls()
    {
        var deck = Presentation.Create();
        _ = deck.Layouts[0].Controls.AddWindowsMediaPlayer(s_bounds, new Uri("https://example.com/l.wmv"));
        _ = deck.Masters[0].Controls.AddWindowsMediaPlayer(s_bounds, new Uri("https://example.com/m.wmv"));
        return deck;
    }
}
