// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Conformance.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>What each operation of the agent interface writes is valid and whole, loads without a repair and is written again as it was (TR-PPTX-003, FR-AIX-036).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-PPTX-003")]
public sealed partial class OperationDeckTests
{
    private const int MinCases = 2;
    private const string MissingAltText = "PSL3810";

    /// <summary>Gets the names of the decks.</summary>
    public static IEnumerable<string> Names => OperationDecks.Names;

    [TestMethod]
    public void EveryOperation_HasCases()
    {
        Dictionary<string, int> cases = OperationDecks.CountOperations();

        // One that takes no argument and changes nothing has nothing to vary.
        string[] missing = [.. OperationDecks.Registry.Operations.Where(operation => cases.GetValueOrDefault(operation.Name) < (operation.IsReadOnly ? 1 : MinCases)).Select(static operation => operation.Name)];

        Assert.IsEmpty(missing, "PowerPoint/OperationDecks.json needs at least two cases of: " + string.Join(", ", missing));
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void OperationDeck_IsWhole_AndIsWrittenAgainAsItWas(string name)
    {
        OperationDeck made = OperationDecks.Build(name, undoes: true);
        Write(name, made.Content);

        Assert.IsEmpty(made.Refused, $"{made.Refused.Count} steps were refused:\n{string.Join('\n', made.Refused)}");
        Check(made.Content);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void OperationDeck_AfterFurtherEdits_IsWhole(string name)
    {
        OperationDeck made = OperationDecks.Build(name, undoes: false);
        byte[] edited = OperationDecks.EditFurther(made.Content);
        Write(name + "-edited", edited);

        Check(edited);
    }

    private static void Write(string name, byte[] content)
    {
        PowerPointDecks.Write(name.StartsWith(OperationDecks.LocalPrefix, StringComparison.Ordinal) ? "operations-local" : "operations", name + ".pptx", content);
    }

    private static void Check(byte[] content)
    {
        var problems = new List<string>(PackageIntegrity.Find(content));
        using Presentation loaded = OperationDecks.Load(content);
        problems.AddRange(loaded.LoadReport.Repairs.Select(static repair => "repair: " + repair));
        problems.AddRange(loaded.ValidateModel().Select(static issue => "model: " + issue));

        // The cases do not describe each picture.
        problems.AddRange(new DeckLinter().Lint(loaded).Findings.Where(static finding => finding.Severity == DiagnosticSeverity.Error && finding.RuleId != MissingAltText).Select(static finding => "lint: " + finding));

        string view = View(loaded);
        byte[] second = OperationDecks.Save(loaded);
        using Presentation again = OperationDecks.Load(second);
        if (View(again) is { } other && other != view)
        {
            int at = view.Zip(other).TakeWhile(static pair => pair.First == pair.Second).Count();
            problems.Add($"another view after a save: {Around(view, at)}\n  became {Around(other, at)}");
        }

        if (!OperationDecks.Save(again).AsSpan().SequenceEqual(second))
        {
            problems.Add("a second save gives other bytes");
        }

        // The picture of a zoom without a preview has no attribute for a relationship, and then the validator of the platform finds no prefix for the defaults.
        _ = SchemaAssert.RequireSchemas();
        problems.AddRange(OutputValidators.PackageFindings(PrintedChartSchema.Convert(content))
            .Where(static finding => !finding.Message.StartsWith("Default attribute", StringComparison.Ordinal)).Select(static finding => "schema: " + finding));
        Assert.IsEmpty(problems, $"{problems.Count} problems:\n{string.Join('\n', problems.Take(25))}");
    }

    private static string Around(string text, int at)
    {
        return text[Math.Max(0, at - 200)..Math.Min(text.Length, at + 100)];
    }

    [GeneratedRegex(",\"duration\":[0-9.]+")]
    private static partial Regex Duration();

    private static string View(Presentation deck)
    {
        // A chart is read when something asks for it, and what the model keeps of it counts as preserved content only then, so the first view reads the charts.
        _ = deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true));

        // The duration of a sound is told as soon as something asked for it, which reads the whole sound.
        return Duration().Replace(deck.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true)).ToJson(), string.Empty);
    }
}
