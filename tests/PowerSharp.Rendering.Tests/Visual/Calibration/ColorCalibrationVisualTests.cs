// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Calibration;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual.Calibration;

/// <summary>
/// The calibration deck of the color transforms against the colors that PowerPoint gave its swatches (T04.09.04). <c>tools/calibration/WriteColorDeck.cs</c> writes the deck and took the
/// colors from PowerPoint's pictures; they are of PowerPoint for macOS. <c>ColorTransformVisualTests</c> compares another deck with PowerPoint for Windows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-CORE-005")]
[Requirement("FR-CORE-175")]
public sealed class ColorCalibrationVisualTests
{
    private const string Reference = "corpus/calibration/color-transforms.powerpoint-macos.json";

    // TR-CORE-005.
    private const int Limit = 1;

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DataRow(1, DisplayName = "transforms")]
    [DataRow(2, DisplayName = "linear and HSL base colors")]
    public void EverySwatch_HasTheColorOfPowerPoint(int number)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(Reference)));
        string[] expected = [.. json.RootElement.GetProperty("colors").EnumerateArray().Select(static color => color.GetString()!)];
        Assert.HasCount(ColorCalibrationDeck.Swatches.Count, expected);
        using var deck = Presentation.Load(ColorCalibrationDeck.Build());
        RgbaImage picture = PowerPointRenders.Render(deck.Slides[number - 1]);
        List<string> faults = [];
        for (int i = 0; i < expected.Length; i++)
        {
            DeckSwatch swatch = ColorCalibrationDeck.Swatches[i];
            if (swatch.Slide != number)
            {
                continue;
            }

            (byte red, byte green, byte blue, _) = picture[swatch.X * picture.Width / 960, swatch.Y * picture.Height / 540];
            byte[] theirs = Convert.FromHexString(expected[i]);
            if (Math.Max(Math.Abs(theirs[0] - red), Math.Max(Math.Abs(theirs[1] - green), Math.Abs(theirs[2] - blue))) > Limit)
            {
                faults.Add($"{swatch.Name} {swatch.Base} {swatch.Transform}: {red:X2}{green:X2}{blue:X2} instead of {expected[i]}");
            }
        }

        Assert.IsEmpty(faults, $"{faults.Count} swatches differ:\n{string.Join('\n', faults)}");
    }
}
