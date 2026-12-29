// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Calibration;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Conformance.Calibration;

/// <summary>The deck of color swatches that PowerPoint draws for the calibration of the transforms (T04.09.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CalibrationDeckTests
{
    private const string Sidecar = "corpus/calibration/color-transforms.pptx.manifest.json";

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void Deck_HasTheSwatchesOfTheList()
    {
        using var list = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(Sidecar)));
        JsonElement[] swatches = [.. list.RootElement.GetProperty("swatches").EnumerateArray()];
        using var deck = Presentation.Load(ColorCalibrationDeck.Build());
        (int Slide, VectorShape Shape)[] shapes = [.. deck.Slides.SelectMany(static (slide, index) => slide.Shapes.Shapes.OfType<VectorShape>().Select(shape => (index + 1, shape)))];

        Assert.HasCount(swatches.Length, shapes);
        Assert.AreEqual(ColorCalibrationDeck.TransformSwatches, swatches.Count(static swatch => swatch.GetProperty("slide").GetInt32() == 1));
        for (int i = 0; i < shapes.Length; i++)
        {
            JsonElement swatch = swatches[i];
            (int slide, VectorShape shape) = shapes[i];
            Rect2D bounds = shape.GetSlideBounds();
            ColorSpec color = ((SolidFill)shape.Format.Fill!).Color!;
            string transform = swatch.GetProperty("transform").GetString()!;
            Assert.AreEqual(swatch.GetProperty("slide").GetInt32(), slide);
            Assert.AreEqual(swatch.GetProperty("name").GetString(), shape.Name);
            Assert.AreEqual(swatch.GetProperty("center")[0].GetDouble(), bounds.X.ToPoints() + (bounds.Width.ToPoints() / 2), 1e-9, shape.Name);
            Assert.AreEqual(swatch.GetProperty("center")[1].GetDouble(), bounds.Y.ToPoints() + (bounds.Height.ToPoints() / 2), 1e-9, shape.Name);
            Assert.AreEqual(transform.Split(' ')[0], color.Transforms.Count == 0 ? string.Empty : color.Transforms.Single().ElementName, shape.Name);
            Assert.AreEqual(swatch.GetProperty("base").GetString()!.Split(' ')[0], BaseElement(color.Kind), shape.Name);
        }
    }

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void Deck_HasEveryTransformOverTwelveColors()
    {
        ILookup<string, DeckSwatch> kinds = ColorCalibrationDeck.Swatches.Where(static swatch => swatch.Slide == 1).ToLookup(static swatch => swatch.Transform.Split(' ')[0]);

        Assert.HasCount(28, kinds);
        Assert.IsTrue(kinds.All(static kind => kind.Select(static swatch => swatch.Base).Distinct().Count() == 12));
        Assert.HasCount(4 * 12, kinds["hue"]);
        Assert.HasCount(4 * 12, kinds["hueOff"]);
        Assert.HasCount(5 * 12, kinds["tint"]);
        Assert.HasCount(12, kinds["gray"]);
    }

    [TestMethod]
    [Requirement("TR-CORE-005")]
    public void CommittedList_IsTheOneOfTheTool()
    {
        Assert.AreEqual(ColorCalibrationDeck.Sidecar(), File.ReadAllText(RepositoryFiles.Path(Sidecar)).ReplaceLineEndings("\n"));
        CollectionAssert.AreEqual(ColorCalibrationDeck.Build(), ColorCalibrationDeck.Build());
    }

    private static string BaseElement(ColorKind kind)
    {
        return kind switch
        {
            ColorKind.Srgb => "srgbClr",
            ColorKind.ScRgb => "scrgbClr",
            ColorKind.Hsl => "hslClr",
            _ => kind.ToString(),
        };
    }
}
