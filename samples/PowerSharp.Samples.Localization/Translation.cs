// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.Localization;
using PowerSharp.Rendering.Lint;

namespace PowerSharp.Samples.Localization;

/// <summary>The steps of a translation.</summary>
internal static class Translation
{
    /// <summary>Writes the texts of a deck for a translation tool.</summary>
    internal static string Export(Presentation deck, string language)
    {
        using var stream = new MemoryStream();
        deck.ExportXliff(stream, new XliffOptions { TargetLanguage = language });
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Does the work of the translation tool: each source gets a target. The words are pseudo-localized, and the inline codes stay as they are.</summary>
    internal static string FillTargets(string xliff)
    {
        var document = XDocument.Parse(xliff, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        XNamespace ns = document.Root!.Name.Namespace;
        foreach (XElement source in document.Descendants(ns + "source").ToArray())
        {
            source.Parent!.Elements(ns + "target").Remove();
            var target = new XElement(ns + "target", source.Attributes(), source.Nodes());
            foreach (XText text in target.DescendantNodes().OfType<XText>())
            {
                text.Value = PseudoLocalizer.Transform(text.Value);
            }

            source.AddAfterSelf(target);
        }

        return document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    /// <summary>Puts the targets into the deck.</summary>
    internal static XliffImportResult Import(Presentation deck, string xliff)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xliff));
        XliffImportResult result = deck.ImportXliff(stream);
        foreach (XliffImportIssue issue in result.Issues)
        {
            Console.WriteLine($"{issue.UnitId}: {issue.Message}");
        }

        return result;
    }

    /// <summary>Finds the texts that will not fit when a translation makes them longer.</summary>
    internal static LintFinding[] FindRisks(Presentation deck)
    {
        using var measurement = new LayoutMeasurement();
        LintRuleRegistry rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build();
        LintOptions options = LintOptions.Default.WithRule("PSL4010", new LintRuleSettings { Enabled = true });
        return [.. new DeckLinter(rules).Lint(deck, options).Findings.Where(static finding => finding.RuleId == "PSL4010")];
    }

    /// <summary>Turns the layout of a deck around for a language that is written from right to left.</summary>
    internal static ApplyResult Mirror(Presentation deck, string language)
    {
        ApplyResult mirrored = deck.Apply([new MirrorForRtlOperation { TargetLanguage = language }]);
        return mirrored;
    }
}
