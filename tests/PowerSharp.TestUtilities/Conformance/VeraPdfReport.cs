// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Testing.Conformance;

/// <summary>A rule of a veraPDF profile that a file breaks (FR-TST-343).</summary>
/// <param name="Specification">The standard, for example <c>ISO 14289-2:2024</c>.</param>
/// <param name="Clause">The clause of the standard, for example <c>8.2.5.28.2</c>.</param>
/// <param name="TestNumber">The number of the test in the clause.</param>
/// <param name="Description">What the rule asks for.</param>
/// <param name="ObjectType">The kind of the object that the rule tests, for example <c>SEFigure</c>.</param>
/// <param name="Test">The condition that did not hold.</param>
/// <param name="FailedChecks">The number of objects that break the rule. The report does not name all of them.</param>
/// <param name="Locations">The places that the report names, as veraPDF writes them, in their order.</param>
/// <param name="Messages">The messages that the report has for these places; the same message stands here once.</param>
public sealed record VeraPdfFinding(
    string Specification,
    string Clause,
    int TestNumber,
    string Description,
    string ObjectType,
    string Test,
    int FailedChecks,
    IReadOnlyList<string> Locations,
    IReadOnlyList<string> Messages)
{
    /// <summary>Gets the rule as veraPDF lists it: clause and test number, for example <c>8.2.5.28.2-1</c>.</summary>
    public string Rule => string.Create(CultureInfo.InvariantCulture, $"{Clause}-{TestNumber}");

    /// <summary>Gets the rule with its standard, which is unique over all profiles, for example <c>ISO 14289-2:2024 8.2.5.28.2-1</c>.</summary>
    public string RuleId => Specification + " " + Rule;

    /// <summary>Gives the rule, what it asks for, and the first places.</summary>
    /// <returns>One line of text.</returns>
    public override string ToString()
    {
        const int Shown = 3;
        string places = string.Join(", ", Locations.Take(Shown));
        string more = FailedChecks > Math.Min(Shown, Locations.Count) ? string.Create(CultureInfo.InvariantCulture, $" ({FailedChecks} in all)") : string.Empty;
        return RuleId + ": " + (Messages.Count > 0 ? Messages[0] : Description) + (places.Length == 0 ? string.Empty : " at " + places) + more;
    }
}

/// <summary>
/// The machine-readable report that veraPDF writes with <c>--format xml</c> for one file (T36.14.02, FR-TST-343). The elements and attributes that are read here are those of the reports of
/// veraPDF 1.x; everything else is ignored.
/// </summary>
/// <param name="Version">The version of veraPDF, or <see langword="null"/> when the report does not name it.</param>
/// <param name="ProfileName">The name of the profile, for example <c>PDF/A-4 validation profile</c>.</param>
/// <param name="IsCompliant">Whether the file conforms to the profile.</param>
/// <param name="PassedRules">The number of rules that the file keeps.</param>
/// <param name="Findings">The rules that it breaks, in the order of the report.</param>
public sealed record VeraPdfReport(string? Version, string ProfileName, bool IsCompliant, int PassedRules, IReadOnlyList<VeraPdfFinding> Findings)
{
    /// <summary>Reads a report.</summary>
    /// <param name="xml">The text.</param>
    /// <returns>The report.</returns>
    /// <exception cref="FormatException">
    /// The text is no report of one validated file: it is not XML, it has no validation report because veraPDF could not read the file, or it says that the file does not conform and names no rule.
    /// </exception>
    public static VeraPdfReport Parse(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new FormatException("The report of veraPDF is not XML: " + exception.Message, exception);
        }

        XElement[] validations = [.. document.Descendants("validationReport")];
        if (validations.Length != 1)
        {
            string? cause = document.Descendants("exceptionMessage").FirstOrDefault()?.Value.Trim();
            throw new FormatException(
                string.Create(CultureInfo.InvariantCulture, $"The report of veraPDF has {validations.Length} validation reports instead of one") + (cause is { Length: > 0 } ? ": " + cause : "."));
        }

        XElement validation = validations[0];
        VeraPdfFinding[] findings = [.. validation.Descendants("rule").Where(static rule => (string?)rule.Attribute("status") == "failed").Select(ReadFinding)];
        bool compliant = (string?)validation.Attribute("isCompliant") switch
        {
            "true" => true,
            "false" => false,
            _ => throw new FormatException("The report of veraPDF does not say whether the file conforms."),
        };
        if (compliant != (findings.Length == 0))
        {
            throw new FormatException(compliant ? "The report of veraPDF says that the file conforms, and has failed rules." : "The report of veraPDF says that the file does not conform, and names no rule.");
        }

        XElement? release = document.Descendants("releaseDetails").FirstOrDefault(static details => (string?)details.Attribute("id") == "core")
            ?? document.Descendants("releaseDetails").FirstOrDefault();
        return new VeraPdfReport(
            (string?)release?.Attribute("version"),
            (string?)validation.Attribute("profileName") ?? string.Empty,
            compliant,
            Number(validation.Element("details"), "passedRules"),
            findings);
    }

    private static VeraPdfFinding ReadFinding(XElement rule)
    {
        XElement[] checks = [.. rule.Elements("check").Where(static check => (string?)check.Attribute("status") != "passed")];
        return new VeraPdfFinding(
            Required(rule, "specification"),
            Required(rule, "clause"),
            Number(rule, "testNumber"),
            Text(rule, "description"),
            Text(rule, "object"),
            Text(rule, "test"),
            Math.Max(Number(rule, "failedChecks"), checks.Length),
            [.. checks.Select(static check => Text(check, "context")).Where(static place => place.Length > 0)],
            [.. checks.Select(static check => Text(check, "errorMessage")).Where(static message => message.Length > 0).Distinct(StringComparer.Ordinal)]);
    }

    private static string Required(XElement rule, string name)
    {
        return (string?)rule.Attribute(name) ?? throw new FormatException("A failed rule in the report of veraPDF has no " + name + ".");
    }

    private static string Text(XElement parent, string name)
    {
        return string.Join(' ', (parent.Element(name)?.Value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static int Number(XElement? element, string name)
    {
        return int.TryParse((string?)element?.Attribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;
    }
}
