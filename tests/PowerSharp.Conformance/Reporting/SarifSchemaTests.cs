// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Conformance.Reporting;

/// <summary>
/// The SARIF logs of a deck with something of every kind (T40.25.05): they are valid against the official schema (the suite <c>sarif-2.1.0-schema</c> of
/// <c>tests/external-suites.json</c>), and the same deck gives the same bytes. When the schema is not in the cache, the tests that need it are inconclusive. The reduced copy in
/// <c>tests/fixtures/schemas</c> is for the unit tests, which run without the cache; a test here compares it with the official schema.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-ENH-181")]
[Requirement("TR-ENH-006")]
public sealed class SarifSchemaTests
{
    private static readonly Lazy<byte[]> s_deck = new(SeededDeckBuilder.Build);

    private static readonly Dictionary<string, Func<Presentation, string>> s_reports = new(StringComparer.Ordinal)
    {
        ["lint"] = static deck => new DeckLinter().Lint(deck).Findings.Select(static finding => finding.ToFinding()).ToSarif(new SarifOptions { Presentation = deck }),
        ["inspection"] = static deck => InspectDocumentTool.Run(deck, null, "sarif").Report!,
        ["security"] = static deck => ScanSecurityTool.Run(deck, null, "sarif").Report!,
        ["accessibility"] = static deck => CheckAccessibilityTool.Run(deck, null, "sarif").Report!,
        ["brand"] = static deck => CheckBrandKitTool.Run(deck, JsonElement.Parse("""{ "allowedFonts": [ "No such font" ], "gridSpacing": 7 }"""), BrandReportFormat.Sarif).Report!,
    };

    public static IEnumerable<string> Reports => s_reports.Keys;

    [TestMethod]
    [DynamicData(nameof(Reports))]
    public void TheLog_IsValidAgainstTheSchema(string report)
    {
        using Presentation deck = Load();

        var log = JsonElement.Parse(s_reports[report](deck));

        IReadOnlyList<string> errors = Schema().Validate(log);
        Assert.IsEmpty(errors, string.Join('\n', errors.Take(10)));
        Assert.IsGreaterThan(0, log.GetProperty("runs")[0].GetProperty("results").GetArrayLength());
    }

    [TestMethod]
    [DynamicData(nameof(Reports))]
    public void TheSameFile_GivesTheSameBytes(string report)
    {
        using Presentation first = Load();
        using Presentation second = Load();

        string log = s_reports[report](first);

        Assert.AreEqual(log, s_reports[report](first));
        Assert.AreEqual(log, s_reports[report](second));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // Scans the deck and reads the large schema twice: 0.4 s alone, much more on a busy runner.
    public void ALogThatIsWrong_FailsTheSchema()
    {
        using Presentation deck = Load();
        string log = s_reports["security"](deck);

        Assert.IsNotEmpty(Schema().Validate(JsonElement.Parse(log.Replace("\"2.1.0\"", "\"2.0.0\"", StringComparison.Ordinal))));
        Assert.IsNotEmpty(Schema().Validate(JsonElement.Parse(log.Replace("\"message\":", "\"massage\":", StringComparison.Ordinal))));
    }

    // Whatever the reduced copy says about a definition or a member is what the official schema says; it only leaves out members.
    [TestMethod]
    public void TheReducedCopyOfTheUnitTests_AgreesWithTheOfficialSchema()
    {
        JsonElement official = Official();
        var reduced = JsonElement.Parse(File.ReadAllText(RepositoryFiles.Path("tests/fixtures/schemas/sarif-schema-2.1.0-subset.json")));
        List<string> differences = [];

        Compare("sarifLog", reduced, official, differences);
        foreach (JsonProperty definition in reduced.GetProperty("definitions").EnumerateObject())
        {
            Compare(definition.Name, definition.Value, official.GetProperty("definitions").GetProperty(definition.Name), differences);
        }

        Assert.IsEmpty(differences, string.Join('\n', differences));
    }

    private static void Compare(string path, JsonElement reduced, JsonElement official, List<string> differences)
    {
        if (reduced.ValueKind != JsonValueKind.Object || official.ValueKind != JsonValueKind.Object)
        {
            if (!JsonElement.DeepEquals(reduced, official))
            {
                differences.Add($"{path}: {reduced.GetRawText()}, but the official schema has {official.GetRawText()}");
            }

            return;
        }

        bool isMembers = path.EndsWith("/properties", StringComparison.Ordinal);
        foreach (string name in reduced.EnumerateObject().Concat(official.EnumerateObject()).Select(static property => property.Name).Distinct())
        {
            if (!isMembers && name is "$schema" or "$id" or "id" or "$comment" or "title" or "description" or "default" or "definitions")
            {
                continue;
            }

            bool isInReduced = reduced.TryGetProperty(name, out JsonElement mine);
            bool isInOfficial = official.TryGetProperty(name, out JsonElement theirs);
            if (isInReduced && isInOfficial)
            {
                Compare($"{path}/{name}", mine, theirs, differences);
            }
            else if (isInReduced || !isMembers)
            {
                differences.Add($"{path}/{name} is only in the {(isInReduced ? "reduced copy" : "official schema")}");
            }
        }
    }

    private static MiniJsonSchema Schema()
    {
        return new MiniJsonSchema(Official());
    }

    private static JsonElement Official()
    {
        try
        {
            return JsonElement.Parse(ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory)).Read("sarif-2.1.0-schema")[0]);
        }
        catch (SuiteNotCachedException exception)
        {
            Assert.Inconclusive(exception.Message);
            throw;
        }
    }

    private static Presentation Load()
    {
        return Presentation.Load(new MemoryStream(s_deck.Value, writable: false));
    }
}
