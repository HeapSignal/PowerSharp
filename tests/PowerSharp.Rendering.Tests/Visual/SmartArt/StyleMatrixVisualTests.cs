// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Visual.SmartArt;

/// <summary>
/// All 38 color styles and the 13 quick styles that the library has on a Basic Block List and an Organization Chart (T18.28.04), a slide for each. The decks <c>smartart-styles-*</c> are made here and have no drawing, so PowerPoint
/// lays their diagrams out and colors them itself; PowerPoint for macOS drew them (<c>corpus/smartart/visual/styles/README.md</c>). The step <c>smartart</c> of
/// <c>eng/windows/Run-WindowsTasks.ps1</c> makes decks of the same kind with PowerPoint for Windows, which <see cref="EveryStyle_LooksAsInPowerPointForWindows"/> compares.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SMA-006")]
public sealed class StyleMatrixVisualTests
{
    // The pictures of a sheet.
    private const int Columns = 8;
    private const int PictureWidth = 200;
    private const int PictureHeight = 113;

    private static readonly SmartArtNodeSpec[] s_list = [.. Enumerable.Range(1, 5).Select(static i => new SmartArtNodeSpec(string.Create(CultureInfo.InvariantCulture, $"Node {i}")))];
    private static readonly SmartArtNodeSpec[] s_chart = [new("Node 1", [new("Node 2", IsAssistant: true), new("Node 3"), new("Node 4", [new("Node 5")])])];

    internal static VisualFixture[] Fixtures =>
    [
        Fixture(SmartArtLayout.BasicBlockList, false), Fixture(SmartArtLayout.OrganizationChart, false), Fixture(SmartArtLayout.BasicBlockList, true), Fixture(SmartArtLayout.OrganizationChart, true),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(SmartArtLayout.BasicBlockList, false)]
    [DataRow(SmartArtLayout.BasicBlockList, true)]
    [DataRow(SmartArtLayout.OrganizationChart, false)]
    [DataRow(SmartArtLayout.OrganizationChart, true)]
    [Timeout(TestTimeouts.Slow)]
    public void EveryStyle_LooksAsBefore(SmartArtLayout layout, bool quickStyles)
    {
        VisualFixture fixture = Fixture(layout, quickStyles);
        using Presentation deck = fixture.Load();
        Assert.HasCount(quickStyles ? 13 : 38, deck.Slides);

        ExpectedPictures.AssertMatches(fixture.Folder, fixture.Name, Sheet([.. Enumerable.Range(1, deck.Slides.Count).Select(page => ReferenceRun.Render(deck.Slides[page - 1], new RenderOptions { Fonts = TestFonts.Options }, PictureWidth, PictureHeight))]));
    }

    [TestMethod]
    [DataRow(SmartArtLayout.BasicBlockList, false)]
    [DataRow(SmartArtLayout.BasicBlockList, true)]
    [DataRow(SmartArtLayout.OrganizationChart, false)]
    [DataRow(SmartArtLayout.OrganizationChart, true)]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EveryStyle_LooksAsInPowerPoint(SmartArtLayout layout, bool quickStyles)
    {
        VisualFixture fixture = Fixture(layout, quickStyles);
        using Presentation deck = fixture.Load();
        using var run = new ReferenceRun(TestContext, fixture.Name);
        List<string> faults = [];
        foreach ((int page, RgbaImage expected, _) in fixture.PowerPointPages(deck))
        {
            string style = Styles(quickStyles)[page - 1].ToString()!;
            RgbaImage actual = run.Compare(fixture.Name, page, [style], deck.Slides[page - 1], expected);
            SmartArtVisualTests.CheckFills(faults, $"{fixture.Name}#{page} {style}", expected, actual);
        }

        SmartArtVisualTests.Finish(run, faults, TestContext);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "drawing of the file")]
    [DataRow(true, DisplayName = "layout engine")]
    [Timeout(3_600_000, CooperativeCancellation = true)]
    public void EveryStyle_LooksAsInPowerPointForWindows(bool engine)
    {
        using var files = ReferencePictures.Open("smartart", "smartart");
        using var run = new ReferenceRun(TestContext, engine ? "visual-smartart-styles-engine" : "visual-smartart-styles-drawing");
        List<string> faults = [];
        SmartArtVisualTests.CompareDecks(
            files,
            [.. files.Names.Where(static name => name.StartsWith("smartart-colors-", StringComparison.Ordinal) || name.StartsWith("smartart-quickstyles-", StringComparison.Ordinal))],
            engine, "style", run, faults, TestContext);
        SmartArtVisualTests.Finish(run, faults, TestContext);
    }

    private static VisualFixture Fixture(SmartArtLayout layout, bool quickStyles)
    {
        string name = $"smartart-styles-{(quickStyles ? "quick" : "colors")}-{(layout == SmartArtLayout.OrganizationChart ? "chart" : "list")}";

        // With the exact view of the cameras, as the public methods draw it.
        return new VisualFixture(name, "SmartArt", () => CreateDeck(layout, quickStyles), 0.93) { HasExpectedPictures = false, Options = new() { Contributors = SceneContributors.Default with { Islands = new ManagedRasterBackend() } }, Width = PictureWidth };
    }

    // The library has no definition of the quick style Sunset Scene, which no version of PowerPoint that was asked offers (T18.11.05).
    private static object[] Styles(bool quickStyles)
    {
        return quickStyles
            ? [.. Enum.GetValues<SmartArtQuickStyle>().Where(static style => SmartArtLibrary.BuiltIn.TryGetQuickStyle(style, out _))]
            : [.. Enum.GetValues<SmartArtColorStyle>()];
    }

    private static Presentation CreateDeck(SmartArtLayout layout, bool quickStyles)
    {
        var deck = Presentation.Create();
        ThemeFonts fonts = deck.Masters[0].Theme.Fonts;
        (fonts.Major.Latin, fonts.Minor.Latin) = (new ThemeFont("Calibri"), new ThemeFont("Calibri"));
        var bounds = new Rect2D(Length.FromPoints(80), Length.FromPoints(60), Length.FromPoints(800), Length.FromPoints(420));
        foreach (object style in Styles(quickStyles))
        {
            Slide slide = deck.Slides.Add(deck.Layouts[0]);
            slide.Shapes.Shapes.Clear();
            var options = new SmartArtCreateOptions { Nodes = layout == SmartArtLayout.OrganizationChart ? s_chart : s_list };
            _ = slide.Shapes.Shapes.AddSmartArt(bounds, layout, style is SmartArtQuickStyle quick ? options with { QuickStyle = quick } : options with { ColorStyle = (SmartArtColorStyle)style });
        }

        return deck;
    }

    // All slides of a deck in one picture, from left to right.
    private static RgbaImage Sheet(IReadOnlyList<RgbaImage> pages)
    {
        (int width, int height) = (pages[0].Width, pages[0].Height);
        RgbaImage sheet = new(width * Columns, height * ((pages.Count + Columns - 1) / Columns));
        sheet.Pixels.AsSpan().Fill(255);
        for (int i = 0; i < pages.Count; i++)
        {
            for (int y = 0; y < height; y++)
            {
                pages[i].Pixels.AsSpan(y * width * 4, width * 4).CopyTo(sheet.Pixels.AsSpan(((((i / Columns * height) + y) * width * Columns) + (i % Columns * width)) * 4));
            }
        }

        return sheet;
    }
}
