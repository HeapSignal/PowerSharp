// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// A deck that was written as Strict and loaded again is the deck that it was: both are written as Transitional from the model and have the same parts (FR-PPTX-180, FR-PPTX-183).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-PPTX-180")]
[Requirement("FR-PPTX-183")]
public sealed partial class StrictModelTests
{
    public static IEnumerable<string> Files()
    {
        return PackageSchemaTests.Files();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void StrictForm_LoadedAgain_IsTheSameModel(string id)
    {
        byte[] input = PackageSchemaTests.Read(id);
        byte[] expected = Save(input, OoxmlConformance.Transitional, out _);
        byte[] strict = Save(input, OoxmlConformance.Strict, out string[] losses);

        byte[] actual = Save(strict, OoxmlConformance.Transitional, out _);

        PackageComparison comparison = PackageComparer.Compare(expected, actual);
        string[] differences = [.. comparison.Failures.Select(static finding => finding.ToString()).Where(difference => !IsExplained(difference, losses.Contains("PS2116")))];
        if (losses.Contains("PS2116") && CountDiagrams(input) is var diagrams and > 0)
        {
            differences = WithoutDiagrams(differences, diagrams);
        }

        Assert.IsEmpty(differences, string.Join(Environment.NewLine, differences.Take(12)));
    }

    // What the Strict schemas cannot say: more than two decimals of a fixed percentage, "on" and "off", the attributes of a write password of the first edition,
    // which become those of ISO (FR-PPTX-184), and what PS2116 reports: VML with the block that holds it.
    private static bool IsExplained(string difference, bool isReported)
    {
        Match number = ChangedNumber().Match(difference);
        if (number.Success)
        {
            long actual = long.Parse(number.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
            return actual % 10 == 0 && Math.Abs(long.Parse(number.Groups[1].ValueSpan, CultureInfo.InvariantCulture) - actual) <= 5;
        }

        return difference.EndsWith("@m:val: AttributeValue, expected \"on\", actual \"1\"", StringComparison.Ordinal)
            || difference.EndsWith("@m:val: AttributeValue, expected \"off\", actual \"0\"", StringComparison.Ordinal)
            || WritePassword().IsMatch(difference)
            || (isReported && ReportedLoss().IsMatch(difference));
    }

    private static int CountDiagrams(byte[] input)
    {
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        return presentation.Slides.Sum(static slide => slide.Shapes.Descendants().OfType<LegacyDiagramShape>().Count());
    }

    // An empty group stands for each diagram of Office 2003, and the VML drawing of the diagrams is gone (FR-PPTX-184). StrictInputTests checks what is in the groups.
    private static string[] WithoutDiagrams(string[] differences, int diagrams)
    {
        Assert.AreEqual(diagrams, differences.Count(static difference => LostFrame().IsMatch(difference)), "The frames that are missing.");
        Assert.AreEqual(diagrams, differences.Count(static difference => StandIn().IsMatch(difference)), "The groups in their places.");
        return [.. differences.Where(static difference => !LostFrame().IsMatch(difference) && !StandIn().IsMatch(difference) && !LostDrawing().IsMatch(difference))];
    }

    [GeneratedRegex(@"/p:spTree/p:graphicFrame(\[\d+\])?: MissingElement,", RegexOptions.CultureInvariant)]
    private static partial Regex LostFrame();

    [GeneratedRegex(@"/p:spTree/p:grpSp(\[\d+\])?: UnexpectedElement,", RegexOptions.CultureInvariant)]
    private static partial Regex StandIn();

    [GeneratedRegex(@"/vmlDrawing[0-9]*\.vml: MissingPart,|: MissingRelationship, expected ""\w+ = http://schemas\.openxmlformats\.org/officeDocument/2006/relationships/vmlDrawing ", RegexOptions.CultureInvariant)]
    private static partial Regex LostDrawing();

    [GeneratedRegex("AttributeValue, expected \"(-?[0-9]{1,12})\", actual \"(-?[0-9]{1,12})\"$", RegexOptions.CultureInvariant)]
    private static partial Regex ChangedNumber();

    [GeneratedRegex("/p:modifyVerifier@[A-Za-z]+: (Missing|Unexpected)Attribute,", RegexOptions.CultureInvariant)]
    private static partial Regex WritePassword();

    [GeneratedRegex(@"(/a:graphicData|/p:controls)/(mc:AlternateContent(\[\d+\])?: MissingElement|p:(oleObj|control)(\[\d+\])?: UnexpectedElement)", RegexOptions.CultureInvariant)]
    private static partial Regex ReportedLoss();

    private static byte[] Save(byte[] input, OoxmlConformance conformance, out string[] losses)
    {
        var sink = new RecordingDiagnosticsSink();
        using var presentation = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
        using var output = new MemoryStream();
        presentation.Save(
            output,
            presentation.SourceFormat ?? DocumentFormat.Pptx,
            new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink }, Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });
        losses = [.. sink.Codes.Distinct()];
        return output.ToArray();
    }
}
