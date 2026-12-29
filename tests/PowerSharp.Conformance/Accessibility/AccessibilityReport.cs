// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Reporting;
using DeckReport = PowerSharp.Accessibility.AccessibilityReport;

namespace PowerSharp.Conformance.Accessibility;

/// <summary>A clause of PDF/UA-2 that veraPDF has rules for.</summary>
/// <param name="Clause">The number, for example <c>8.2.5.28</c>. It stands for the clauses below it too, unless the map has them.</param>
/// <param name="Title">What it is about.</param>
/// <param name="Criteria">The success criteria of WCAG 2.2 that a file with a failed rule breaks; none for a technical clause.</param>
public sealed record AccessibilityClause(string Clause, string Title, IReadOnlyList<string> Criteria);

/// <summary>A lint rule of PowerSharp that tests a success criterion.</summary>
/// <param name="Rule">The code, for example <c>PSL3810</c>.</param>
/// <param name="Clauses">The clauses of PDF/UA-2 that ask for the same; none when PDF/UA leaves it to WCAG.</param>
public sealed record AccessibilityCheck(string Rule, IReadOnlyList<string> Clauses);

/// <summary>A success criterion of WCAG 2.2.</summary>
/// <param name="Id">The number, for example <c>1.1.1</c>.</param>
/// <param name="Name">The name.</param>
/// <param name="Level">The level, <c>A</c> or <c>AA</c>.</param>
public sealed record AccessibilityMapCriterion(string Id, string Name, string Level);

/// <summary>The table <c>wcag-map.json</c> (T36.14.04, FR-TST-344): what the rules of veraPDF for PDF/UA-2 and the accessibility checks of PowerSharp mean for WCAG 2.2.</summary>
public sealed class AccessibilityMap
{
    private const string Resource = "Accessibility/wcag-map.json";
    private static readonly Lazy<AccessibilityMap> s_default = new(static () =>
    {
        using Stream stream = typeof(AccessibilityMap).Assembly.GetManifestResourceStream(Resource) ?? throw new InvalidOperationException(Resource + " is not embedded.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    private AccessibilityMap(AccessibilityMapFile file)
    {
        Wcag = file.Wcag;
        Specification = file.Specification;
        Criteria = file.Criteria;
        Clauses = file.Clauses;
        Checks = file.Checks;
    }

    /// <summary>Gets the table of the repository.</summary>
    public static AccessibilityMap Default => s_default.Value;

    /// <summary>Gets the edition of WCAG.</summary>
    public string Wcag { get; }

    /// <summary>Gets the standard whose clauses the table has, as veraPDF names it.</summary>
    public string Specification { get; }

    /// <summary>Gets the criteria that the catalog of the library leaves out.</summary>
    public IReadOnlyList<AccessibilityMapCriterion> Criteria { get; }

    /// <summary>Gets the clauses.</summary>
    public IReadOnlyList<AccessibilityClause> Clauses { get; }

    /// <summary>Gets the lint rules.</summary>
    public IReadOnlyList<AccessibilityCheck> Checks { get; }

    /// <summary>Reads a table.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The table.</returns>
    /// <exception cref="JsonException">The text has another form.</exception>
    public static AccessibilityMap Parse(string json)
    {
        AccessibilityMapFile file = JsonSerializer.Deserialize(json, AccessibilityMapJson.Default.AccessibilityMapFile) ?? throw new JsonException("The map is null.");
        return file.SchemaVersion == 1 ? new AccessibilityMap(file) : throw new JsonException("The map has an unknown schema version.");
    }

    /// <summary>Finds the clause of a rule: the longest one that the clause of the rule begins with.</summary>
    /// <param name="clause">The clause of the rule, for example <c>8.2.5.28.2</c>.</param>
    /// <returns>The clause, or <see langword="null"/> when the table has none.</returns>
    public AccessibilityClause? Find(string clause)
    {
        return Clauses.Where(entry => clause == entry.Clause || clause.StartsWith(entry.Clause + ".", StringComparison.Ordinal)).MaxBy(static entry => entry.Clause.Length);
    }
}

/// <summary>Something that is wrong for a success criterion or a clause.</summary>
/// <param name="Source"><c>veraPDF</c> or <c>PowerSharp</c>.</param>
/// <param name="Rule">The rule, for example <c>8.2.5.28.2-1</c> or <c>PSL3810</c>.</param>
/// <param name="Clauses">The clauses of PDF/UA-2 that it breaks.</param>
/// <param name="Message">What is wrong.</param>
public sealed record AccessibilityEvidence(string Source, string Rule, IReadOnlyList<string> Clauses, string Message);

/// <summary>The result of one success criterion.</summary>
/// <param name="Id">The number, for example <c>1.1.1</c>.</param>
/// <param name="Name">The name.</param>
/// <param name="Level">The level, <c>A</c> or <c>AA</c>.</param>
/// <param name="Status">The result of both sources together.</param>
/// <param name="Evidence">What is wrong; empty unless the criterion fails.</param>
public sealed record AccessibilityCriterionRow(string Id, string Name, string Level, AccessibilityStatus Status, IReadOnlyList<AccessibilityEvidence> Evidence);

/// <summary>
/// How the PDF export of one deck meets WCAG 2.2 and PDF/UA-2 (T36.14.04, FR-TST-344). The report of the library on the deck says what its content breaks, and the report of veraPDF what
/// the file breaks; <see cref="AccessibilityMap"/> brings the rules of both to the same criteria and clauses.
/// </summary>
public sealed class ExportAccessibilityReport
{
    private const string VeraPdfSource = "veraPDF";
    private const string LibrarySource = "PowerSharp";

    private ExportAccessibilityReport(string file, bool isValidated, AccessibilityCriterionRow[] criteria, AccessibilityEvidence[] technical)
    {
        File = file;
        IsValidated = isValidated;
        Criteria = criteria;
        Technical = technical;
    }

    /// <summary>Gets the corpus ID or another name of the file.</summary>
    public string File { get; }

    /// <summary>Gets a value indicating whether veraPDF checked the file. Without it, only the checks of the library count.</summary>
    public bool IsValidated { get; }

    /// <summary>Gets the criteria in the order of the standard.</summary>
    public IReadOnlyList<AccessibilityCriterionRow> Criteria { get; }

    /// <summary>Gets the failed rules of veraPDF that belong to no success criterion: technical clauses, and clauses that the table does not have.</summary>
    public IReadOnlyList<AccessibilityEvidence> Technical { get; }

    /// <summary>Brings the two reports together.</summary>
    /// <param name="file">The corpus ID or another name of the file.</param>
    /// <param name="deck">The report of the library on the deck.</param>
    /// <param name="pdf">The report of veraPDF for PDF/UA-2 on its export, or <see langword="null"/> when it was not validated.</param>
    /// <param name="map">The table; <see langword="null"/> for that of the repository.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentException">The report of veraPDF is for another standard.</exception>
    public static ExportAccessibilityReport Create(string file, DeckReport deck, VeraPdfReport? pdf, AccessibilityMap? map = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentNullException.ThrowIfNull(deck);
        map ??= AccessibilityMap.Default;
        var evidence = new Dictionary<string, List<AccessibilityEvidence>>(StringComparer.Ordinal);
        var technical = new List<AccessibilityEvidence>();
        foreach (VeraPdfFinding finding in pdf?.Findings ?? [])
        {
            if (finding.Specification != map.Specification)
            {
                throw new ArgumentException("The report of veraPDF has a rule of " + finding.Specification + ", and the table is for " + map.Specification + ".", nameof(pdf));
            }

            var item = new AccessibilityEvidence(VeraPdfSource, finding.Rule, [finding.Clause], finding.Messages.Count > 0 ? finding.Messages[0] : finding.Description);
            IReadOnlyList<string> criteria = map.Find(finding.Clause)?.Criteria ?? [];
            foreach (string criterion in criteria)
            {
                Add(criterion, item);
            }

            if (criteria.Count == 0)
            {
                technical.Add(item);
            }
        }

        foreach (AccessibilityCriterionResult result in deck.Criteria)
        {
            foreach (LintFinding finding in result.Findings)
            {
                Add(result.Id, new AccessibilityEvidence(LibrarySource, finding.RuleId, map.Checks.FirstOrDefault(check => check.Rule == finding.RuleId)?.Clauses ?? [], finding.Message));
            }
        }

        // A criterion that only veraPDF tests passes when the file conforms, and nobody has looked at it when there is no report.
        AccessibilityStatus untested = pdf is null ? AccessibilityStatus.NeedsReview : AccessibilityStatus.Pass;
        IEnumerable<AccessibilityCriterionRow> rows = deck.Criteria.Select(result => Row(result.Id, result.Name, result.Level, result.Status))
            .Concat(map.Criteria.Select(criterion => Row(criterion.Id, criterion.Name, criterion.Level, untested)));
        return new ExportAccessibilityReport(file, pdf is not null, [.. rows.OrderBy(static row => Version.Parse(row.Id))], [.. technical]);

        void Add(string criterion, AccessibilityEvidence item)
        {
            if (!evidence.TryGetValue(criterion, out List<AccessibilityEvidence>? items))
            {
                evidence.Add(criterion, items = []);
            }

            items.Add(item);
        }

        AccessibilityCriterionRow Row(string id, string name, string level, AccessibilityStatus status)
        {
            return evidence.TryGetValue(id, out List<AccessibilityEvidence>? items)
                ? new AccessibilityCriterionRow(id, name, level, AccessibilityStatus.Fail, items)
                : new AccessibilityCriterionRow(id, name, level, status, []);
        }
    }

    /// <summary>Gives the report as a Markdown section: a row for each criterion that applies, and the technical clauses that fail.</summary>
    /// <returns>The text, with LF line ends.</returns>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        text.Append("### ").Append(File).Append("\n\n");
        if (!IsValidated)
        {
            text.Append("veraPDF did not check this file.\n\n");
        }

        text.Append("| WCAG 2.2 | Level | Result | PDF/UA-2 | Findings |\n|---|---|---|---|---|\n");
        foreach (AccessibilityCriterionRow row in Criteria.Where(static row => row.Status != AccessibilityStatus.NotApplicable))
        {
            text.Append(CultureInfo.InvariantCulture, $"| {row.Id} {row.Name} | {row.Level} | {Describe(row.Status)} | {string.Join(", ", row.Evidence.SelectMany(static item => item.Clauses).Distinct(StringComparer.Ordinal))} | ");
            text.AppendJoin("; ", row.Evidence.GroupBy(static item => (item.Source, item.Rule)).Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key.Source} {group.Key.Rule} ({group.Count()})"))).Append(" |\n");
        }

        foreach (AccessibilityEvidence item in Technical)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n- PDF/UA-2 {item.Rule}, no success criterion: {item.Message.ReplaceLineEndings(" ")}\n");
        }

        return text.Append('\n').ToString();
    }

    /// <summary>Gives the findings to a log of the harness, one for each criterion and rule.</summary>
    /// <param name="log">A builder that <see cref="AccessibilityLog.CreateBuilder"/> made.</param>
    internal void AddTo(SarifRunBuilder log)
    {
        foreach (AccessibilityCriterionRow row in Criteria)
        {
            foreach (IGrouping<(string Source, string Rule), AccessibilityEvidence> group in row.Evidence.GroupBy(static item => (item.Source, item.Rule)))
            {
                Add(AccessibilityLog.RulePrefix + row.Id, group.Key.Source, group.Key.Rule, group.First(), group.Count());
            }
        }

        foreach (AccessibilityEvidence item in Technical)
        {
            Add(AccessibilityLog.TechnicalRule, item.Source, item.Rule, item, 1);
        }

        void Add(string rule, string source, string sourceRule, AccessibilityEvidence item, int count)
        {
            string[] place = File.Split('/', 2);
            _ = log.AddFinding(new HarnessFinding(
                rule,
                source + " " + sourceRule + ": " + item.Message,
                place[0],
                place.Length > 1 ? place[1] : null,

                // What the deck itself lacks is no fault of the export.
                Level: source == VeraPdfSource ? SarifLevel.Error : SarifLevel.Note,
                Metrics: new Dictionary<string, double> { ["findings"] = count },
                Details: new Dictionary<string, string> { ["pdfUa2"] = string.Join(", ", item.Clauses), ["source"] = source, ["sourceRule"] = sourceRule }));
        }
    }

    private static string Describe(AccessibilityStatus status)
    {
        return status switch
        {
            AccessibilityStatus.Pass => "pass",
            AccessibilityStatus.Fail => "**fail**",
            AccessibilityStatus.NeedsReview => "needs review",
            _ => "not applicable",
        };
    }
}

/// <summary>
/// The reports of a test run for the dashboard of the night (FR-TST-344, FR-TST-481): <c>accessibility.sarif</c> with a rule for each success criterion, so that the dashboard lists which files
/// break which criterion, and <c>accessibility.md</c> with the whole report of each file.
/// </summary>
public static class AccessibilityLog
{
    /// <summary>The name of the harness in SARIF logs and on the dashboard.</summary>
    public const string Harness = "powersharp-accessibility";

    internal const string RulePrefix = "WCAG-";
    internal const string TechnicalRule = "PDFUA2";

    private static readonly Lock s_gate = new();
    private static readonly SortedDictionary<string, ExportAccessibilityReport> s_reports = new(StringComparer.Ordinal);

    /// <summary>Keeps a report for the log.</summary>
    /// <param name="report">The report.</param>
    public static void Add(ExportAccessibilityReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        lock (s_gate)
        {
            s_reports[report.File] = report;
        }
    }

    /// <summary>Makes the log of some reports.</summary>
    /// <param name="reports">The reports.</param>
    /// <param name="veraPdf">The version of veraPDF, or <see langword="null"/>.</param>
    /// <returns>The run.</returns>
    public static SarifRun ToSarif(IReadOnlyCollection<ExportAccessibilityReport> reports, string? veraPdf)
    {
        ArgumentNullException.ThrowIfNull(reports);
        SarifRunBuilder log = CreateBuilder(reports.SelectMany(static report => report.Criteria));
        foreach (ExportAccessibilityReport report in reports)
        {
            report.AddTo(log);
        }

        return log.WithInvocation(new HarnessInvocation("pdf-ua-2-exports", new Dictionary<string, string> { ["veraPDF"] = veraPdf ?? "unknown" })
        {
            Counts = new Dictionary<string, double> { ["files"] = reports.Count },
        }).Build();
    }

    internal static SarifRunBuilder CreateBuilder(IEnumerable<AccessibilityCriterionRow> criteria)
    {
        return new SarifRunBuilder(Harness,
        [
            new HarnessRule(TechnicalRule, "PdfUaClause", "The export breaks a clause of PDF/UA-2 that belongs to no success criterion.", SarifLevel.Error, "FR-TST-344"),
            .. criteria.DistinctBy(static row => row.Id).Select(static row => new HarnessRule(
                RulePrefix + row.Id,
                string.Concat(row.Name.Where(char.IsAsciiLetterOrDigit)),
                "WCAG 2.2 " + row.Id + " " + row.Name + " (level " + row.Level + ") is not met.",
                SarifLevel.Error,
                "FR-TST-344")),
        ]);
    }

    /// <summary>Writes the reports that were kept.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="veraPdf">The version of veraPDF, or <see langword="null"/>.</param>
    internal static void WriteTo(string folder, string? veraPdf)
    {
        if (s_reports.Count == 0)
        {
            return;
        }

        SarifLog.Create(ToSarif(s_reports.Values, veraPdf)).WriteTo(Path.Combine(folder, "accessibility.sarif"));
        System.IO.File.WriteAllText(Path.Combine(folder, "accessibility.md"), "## Accessibility of the PDF exports\n\n" + string.Concat(s_reports.Values.Select(static report => report.ToMarkdown())));
    }
}

internal sealed record AccessibilityMapFile(
    [property: JsonPropertyName("$comment")] string? Comment,
    int SchemaVersion,
    string Wcag,
    string Specification,
    IReadOnlyList<AccessibilityMapCriterion> Criteria,
    IReadOnlyList<AccessibilityClause> Clauses,
    IReadOnlyList<AccessibilityCheck> Checks);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(AccessibilityMapFile))]
internal sealed partial class AccessibilityMapJson : JsonSerializerContext;
