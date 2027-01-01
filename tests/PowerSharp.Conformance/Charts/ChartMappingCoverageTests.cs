// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Charts.Mapping;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// Every row of the mapping tables of spec 16 holds in reading and in writing (T16.02.04). The rows come from the chapter, so that a new row without a test fails. A row is checked by its own words: a value or an element
/// that it names is changed in the file of a chart; then the members that it names, and that is the read test, have to change in the model, and the change has to be in the part that is written from the model, which is the
/// write test. What a row calls preserved has to be written. The rows that need more than that have tests that name them with <see cref="MappingRowAttribute"/> (<see cref="ChartMappingValueTests"/>, <see cref="ChartMappingPartTests"/>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-004")]
public sealed partial class ChartMappingCoverageTests
{
    // How many charts are tried for a row: a value can be without effect in one of them.
    private const int MaxDonors = 12;

    // The elements that the rows of a table are children of, where the rows do not say it.
    private static readonly Dictionary<string, string> s_parents = new(StringComparer.Ordinal)
    {
        ["5.3.1"] = "^chartSpace$",
        ["5.3.2"] = "^chart$",
        ["5.3.3"] = "^view3D$",
        ["5.3.4"] = "^(floor|sideWall|backWall)$",
        ["5.4.1"] = "^plotArea$",
        ["5.4.2"] = "^plotArea$",
        ["5.4.3"] = "Chart$",
        ["5.4.5"] = "^ser$",
        ["5.4.6"] = "^dTable$",
        ["5.6.2"] = "^dLbls?$",
        ["5.6.3"] = "^trendline$",
        ["5.6.4"] = "^errBars$",
        ["5.7.1"] = "Ax$",
        ["5.7.2"] = "Ax$",
        ["5.8.1"] = "^title$",
        ["5.8.2"] = "^legend$",
        ["5.10.1"] = "^chartStyle$",
        ["5.11.5"] = "^axis$",
    };

    // The rare charts that cannot be written.
    private static readonly List<string> s_refused = [];

    private static readonly Lazy<Donor[]> s_donors = new(static () => [.. MakeDonors()]);

    // Between a row and what is wrong with it.
    private const string Separator = " => ";

    public TestContext TestContext { get; set; } = null!;

    // The charts serve every test of the class, so the first one does not make them in its own time.
    [ClassInitialize]
    public static void MakeTheCharts(TestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.WriteLine($"{s_donors.Value.Length} charts");
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EveryRow_IsReadAndWritten()
    {
        IReadOnlyList<ChartMappingRow> rows = ChartMappingTable.Read(CorpusApi.Default.RepositoryRoot);
        Assert.IsGreaterThan(500, rows.Count);
        NamedRow[] named = [.. FindNamedRows(typeof(ChartMappingCoverageTests).Assembly.GetTypes())];

        // Table 5.14.1 has a test for each of its rows in ChartDefaultsTests, which reads the table as well.
        string[] faults = [.. FindFaults(rows.Where(static row => row.Table != "5.14.1"), named)];

        TestContext.WriteLine($"{rows.Count} rows, {named.Length} named by tests, {faults.Length} faults");
        Assert.IsEmpty(s_refused, string.Join('\n', s_refused));
        Assert.IsEmpty(faults, "Rows without a read test or a write test:\n" + string.Join('\n', faults));
    }

    // Rows that lack a member, an element, or a test of one side, as a check of the check.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // Run alone, it makes a deck for every chart type first.
    public void ARowWithoutAnEffect_IsReported()
    {
        const string Chapter = """
            **Table 5.3.1: sample.**

            | Element or attribute | Model member | Default and notes |
            |---|---|---|
            | `c:roundedCorners@val` | `Chart.RoundedCorners` | |
            | `c:lang@val` | `Chart.Nothing` | |
            | `c:notThere@val` | `Chart.Date1904` | |
            | `c:onlyRead@val` | `Chart.Date1904` | |
            | `c:named@val` | `Chart.Date1904` | |

            | `c:other` | not a row of the table | |
            """;
        IReadOnlyList<ChartMappingRow> rows = ChartMappingTable.Parse(Chapter);

        string[] faults = [.. FindFaults(rows, [new("5.3.1", "c:onlyRead@val", MappingSides.Read), new("5.3.1", "c:named@val", MappingSides.Read), new("5.3.1", "c:named@val", MappingSides.Write)])];

        Assert.HasCount(5, rows);
        Assert.HasCount(3, faults);
        Assert.Contains("c:lang@val", faults[0]);
        Assert.Contains("read", faults[0]);
        Assert.Contains("c:notThere@val", faults[1]);
        Assert.Contains("c:onlyRead@val", faults[2]);
        Assert.Contains("no write test", faults[2]);
        Assert.DoesNotContain("no read test", faults[2]);
    }

    // A test that names a row that is not there, or that could be two, covers nothing and says so.
    [TestMethod]
    [DataRow("5.3.1", "c:gone@val", "no row")]
    [DataRow("5.3.1", "c:spPr", "2 rows")]
    [DataRow("5.3.2", "c:lang@val", "no row")]
    public void ANameWithoutOneRow_IsReported(string table, string name, string expected)
    {
        const string Chapter = """
            **Table 5.3.1: sample.**

            | Element or attribute | Model member | Default and notes |
            |---|---|---|
            | `c:lang@val` | `Chart.EditingLanguage` | |
            | `c:a/c:spPr`, `c:spPr` | `Chart.Format` | |
            | `c:b/c:spPr`, `c:spPr` | `Chart.Format` | |
            """;

        string fault = FindFaults(ChartMappingTable.Parse(Chapter), [new(table, name, MappingSides.Both), new("5.3.1", "c:a/c:spPr: c:spPr", MappingSides.Both)]).First();

        Assert.Contains(name, fault);
        Assert.Contains(expected, fault);
    }

    // The attributes of the tests, and the rows of the cases for the tests that run once for each case.
    private static IEnumerable<NamedRow> FindNamedRows(IEnumerable<Type> types)
    {
        foreach (MethodInfo method in types.Where(static type => type.IsDefined(typeof(TestClassAttribute))).SelectMany(static type => type.GetMethods()).Where(static method => method.IsDefined(typeof(TestMethodAttribute))))
        {
            foreach (MappingRowAttribute row in method.GetCustomAttributes<MappingRowAttribute>())
            {
                yield return new NamedRow(row.Table, row.Row, row.Sides);
            }

            if (method.GetCustomAttribute<MappingCasesAttribute>() is { } cases)
            {
                foreach (MappingCase one in ChartMappingCases.All)
                {
                    yield return new NamedRow(one.Table, one.Row, cases.Sides);
                }
            }
        }
    }

    // A row is covered by a test that names it, and otherwise by its own words.
    private static IEnumerable<string> FindFaults(IEnumerable<ChartMappingRow> rows, IReadOnlyCollection<NamedRow> named)
    {
        (ChartMappingRow Row, ChartMarkupTarget Target)[] all = [.. rows.SelectMany(static row => GetTargets(row).Select(target => (row, target)))];
        foreach (NamedRow name in named.DistinctBy(static name => (name.Table, name.Row)))
        {
            int count = all.Where(one => name.IsFor(one.Row, one.Target)).DistinctBy(static one => one.Row.Name).Count();
            if (count != 1)
            {
                yield return $"{name.Table} {name.Row}{Separator}a test names it, but {(count == 0 ? "no row has" : count.ToString(CultureInfo.InvariantCulture) + " rows have")} this name";
            }
        }

        foreach ((ChartMappingRow row, ChartMarkupTarget target) in all)
        {
            MappingSides sides = named.Where(name => name.IsFor(row, target)).Aggregate((MappingSides)0, static (sides, name) => sides | name.Sides);
            if (sides != MappingSides.Both && Check(row, target, GetMembers(row)) is { } fault)
            {
                yield return $"{row}: {target}{Separator}{fault}{(sides.HasFlag(MappingSides.Read) ? string.Empty : ", no read test")}{(sides.HasFlag(MappingSides.Write) ? string.Empty : ", no write test")}";
            }
        }
    }

    // The parts of the first cell outside of parentheses.
    private static ChartMarkupTarget[] GetTargets(ChartMappingRow row)
    {
        ChartMarkupTarget[] targets = [.. TokenPattern().Matches(ParenthesisPattern().Replace(row.Cells[0], string.Empty)).Select(match => ChartMarkupTarget.Parse(match.Groups[1].Value, s_parents.GetValueOrDefault(row.Table)))];
        return targets.Length > 0 ? targets : [new ChartMarkupTarget([row.Name], null, null)];
    }

    private static string[] GetMembers(ChartMappingRow row)
    {
        string text = row.Cells[row.Table == "5.9" ? 4 : 1];
        return text.Contains("preserved", StringComparison.Ordinal) ? [] : [.. MemberPattern().Matches(ParenthesisPattern().Replace(text, string.Empty)).Select(static match => match.Groups[1].Value.Split('.')[^1])];
    }

    private static string? Check(ChartMappingRow row, ChartMarkupTarget target, string[] members)
    {
        bool isRead = false;
        bool isWritten = false;
        int tried = 0;
        string reason = string.Empty;
        foreach (Donor donor in s_donors.Value)
        {
            foreach (string part in donor.Package.ChartFamily.ToArray())
            {
                XElement root = donor.Roots[part];
                XElement? element = root.DescendantsAndSelf().FirstOrDefault(target.IsMatch);
                if (element is null || tried++ == MaxDonors)
                {
                    continue;
                }

                foreach (Action<XElement> change in GetChanges(row, target, element))
                {
                    XElement copy = new(root);
                    change(copy.DescendantsAndSelf().First(target.IsMatch));
                    byte[] changed = donor.With(part, copy);
                    try
                    {
                        isRead |= members.Length == 0 || donor.Read(changed).Any(line => IsAbout(line, members));
                        isWritten |= Count(ChartPackage.Read(FeatureCorpus.Rewrite(changed)), part, target) == Count(copy, target) && Count(ChartPackage.Read(donor.Rewritten), part, target) == Count(root, target);
                    }
                    catch (PowerSharpException refused)
                    {
                        // A chart without what the change took away cannot be written, so the chart as it was shows the row.
                        reason = refused.GetType().Name + ": " + refused.Message;
                        isRead |= members.Length == 0 || donor.Has(members);
                        isWritten |= Count(ChartPackage.Read(donor.Rewritten), part, target) == Count(root, target);
                    }

                    if (isRead && isWritten)
                    {
                        return null;
                    }
                }
            }
        }

        return tried == 0 ? "no chart has it" : (isRead ? string.Empty : "not read as " + string.Join(", ", members) + "; ") + (isWritten ? string.Empty : "not written") + (reason.Length > 0 ? " (" + reason + ")" : string.Empty);
    }

    private static bool IsAbout(string line, string[] members)
    {
        return line[..line.IndexOf('=', StringComparison.Ordinal)].Split('/', '[').Any(step => members.Contains(step, StringComparer.Ordinal));
    }

    // The values of an attribute, or the number of the elements, in their order.
    private static string Count(XElement root, ChartMarkupTarget target)
    {
        return string.Join('|', root.DescendantsAndSelf().Where(target.IsMatch).Select(element => target.Attribute is { } attribute ? Normalize(element.Attribute(attribute)!.Value) : element.HasElements ? "+" : element.Value));
    }

    private static string Count(ChartPackage package, string part, ChartMarkupTarget target)
    {
        return package.Has(part) ? Count(package.Xml(part), target) : "no part";
    }

    private static string Normalize(string value)
    {
        return value switch
        {
            "true" => "1",
            "false" => "0",
            _ => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number.ToString("R", CultureInfo.InvariantCulture) : value,
        };
    }

    // Other values that the row allows, or the element is left out.
    private static IEnumerable<Action<XElement>> GetChanges(ChartMappingRow row, ChartMarkupTarget target, XElement element)
    {
        if (target.Attribute is not { } attribute)
        {
            if (!element.HasElements && element.Value.Length > 0)
            {
                foreach (string value in GetValues(row, element.Value))
                {
                    yield return changed => changed.Value = value;
                }
            }

            if (element.Parent is not null)
            {
                yield return static changed => (changed.Parent is { Name.LocalName: "ext" } extension ? extension : changed).Remove();
            }

            yield break;
        }

        foreach (string value in GetValues(row, element.Attribute(attribute)!.Value))
        {
            yield return changed => changed.SetAttributeValue(attribute, value);
        }
    }

    private static IEnumerable<string> GetValues(ChartMappingRow row, string old)
    {
        string[] named = [.. NamePattern().Matches(row.Cells[0]).Select(static match => match.Groups[1].Value)];
        if (named.Contains(old, StringComparer.Ordinal))
        {
            return named.Where(value => value != old).Take(3);
        }

        if (old is "0" or "1" or "true" or "false")
        {
            return [old is "0" or "false" ? "1" : "0", "2"];
        }

        return double.TryParse(old, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? [(number + 1).ToString("R", CultureInfo.InvariantCulture), (number - 1).ToString("R", CultureInfo.InvariantCulture), (number / 2).ToString("R", CultureInfo.InvariantCulture)]
            : [old + "x", .. named.Take(3)];
    }

    private static IEnumerable<Donor> MakeDonors()
    {
        foreach ((string name, Func<byte[]> make) in ChartDecks.All.Concat(ChartEdits.All.Where(static edit => edit.Key != "presets")).Append(new("declared", ChartDecks.Declared)))
        {
            yield return new Donor(name, ChartPackage.Read(make()));
        }

        foreach (string name in ChartDecks.RareNames)
        {
            Donor? donor = null;
            try
            {
                donor = new Donor("rare " + name, ChartPackage.Read(ChartDecks.Rare(name)));
            }
            catch (PowerSharpException refused)
            {
                s_refused.Add(name + ": " + refused.Message);
            }

            if (donor is not null)
            {
                yield return donor;
            }
        }

        foreach (ChartVariant type in ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown)))
        {
            yield return new Donor(type.ToString(), ChartPackage.Read(ChartEdits.Create(type)));
        }
    }

    [GeneratedRegex(@"\([^()]*(?:\([^()]*\)[^()]*)*\)", RegexOptions.CultureInvariant)]
    private static partial Regex ParenthesisPattern();

    [GeneratedRegex(@"`((?:[a-z0-9]+:\w+/)*(?:[a-z0-9]+:\w+)?(?:@\w+)?)`", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"`([A-Z][\w.]*)`", RegexOptions.CultureInvariant)]
    private static partial Regex MemberPattern();

    [GeneratedRegex(@"`(\w+)`", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    /// <summary>A row that a test names.</summary>
    private sealed record NamedRow(string Table, string Row, MappingSides Sides)
    {
        public bool IsFor(ChartMappingRow row, ChartMarkupTarget target)
        {
            if (row.Table != Table)
            {
                return false;
            }

            string text = target.ToString();
            return Row.Split(": ") is [string cell, string name] ? text == name && row.Name.StartsWith(cell, StringComparison.Ordinal) : text == Row || (Row.EndsWith('*') && row.Name.StartsWith(Row[..^1], StringComparison.Ordinal));
        }
    }

    /// <summary>A deck whose charts are changed.</summary>
    private sealed class Donor
    {
        private readonly HashSet<string> _model;

        public Donor(string name, ChartPackage package)
        {
            Name = name;
            Package = package;
            Roots = package.ChartFamily.ToDictionary(static part => part, package.Xml);
            _model = ReadModel(package.ToArray());
            Rewritten = FeatureCorpus.Rewrite(package.ToArray());
        }

        public string Name { get; }

        public ChartPackage Package { get; }

        public Dictionary<string, XElement> Roots { get; }

        public byte[] Rewritten { get; }

        public byte[] With(string part, XElement root)
        {
            byte[] old = Package[part];
            Package.SetXml(part, root);
            byte[] result = Package.ToArray();
            Package[part] = old;
            return result;
        }

        /// <summary>Gives what is another value in the model.</summary>
        public IEnumerable<string> Read(byte[] changed)
        {
            HashSet<string> model = ReadModel(changed);
            return model.Except(_model).Concat(_model.Except(model));
        }

        /// <summary>Tells whether the model has one of the members.</summary>
        public bool Has(string[] members)
        {
            return _model.Any(line => IsAbout(line, members));
        }

        private static HashSet<string> ReadModel(byte[] package)
        {
            using var presentation = Presentation.Load(new MemoryStream(package, writable: false));
            HashSet<string> lines = [];
            int index = 0;
            foreach (ChartShape frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<ChartShape>()))
            {
                string chart = "#" + (index++).ToString(CultureInfo.InvariantCulture);
                lines.UnionWith(ChartModelText.Of(frame.Chart).Select(line => chart + line));
            }

            return lines;
        }
    }
}
