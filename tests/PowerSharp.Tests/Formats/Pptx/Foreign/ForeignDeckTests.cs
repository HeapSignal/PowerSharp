// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Foreign;

namespace PowerSharp.Tests.Formats.Pptx.Foreign;

/// <summary>
/// Files that break a rule of the standard the way that programs other than PowerPoint do, and that mean one thing only: each loads like the valid deck that it was
/// made from, says so in a diagnostic, and is whole after a save without a change and after a save with one, and valid when every part is written.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-136")]
[Requirement("FR-PKG-152")]
[Requirement("FR-PKG-153")]
[Requirement("FR-PKG-156")]
[Requirement("FR-PKG-444")]
[Requirement("FR-PPTX-240")]
public sealed class ForeignDeckTests
{
    // Every deck with the usual table style gets this note.
    private const string BuiltInStyle = "PS1305";
    private const string Slide3Relationships = "ppt/slides/_rels/slide3.xml.rels";

    // The identifiers of new content come from the bytes of the main part otherwise, and those differ between the forms.
    private static readonly Guid s_idSeed = new("6f1c2a54-0b7e-4d0a-9c55-3f1d0a7be210");
    private static readonly byte[] s_byteOrderMark = [0xEF, 0xBB, 0xBF];
    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true };

    // The form, the change that makes it and the code that tells about it.
    private static readonly Dictionary<string, (Action<ForeignDeck> Change, string? Code)> s_forms = new(StringComparer.Ordinal)
    {
        ["valid"] = (static _ => { }, null),

        // The XML of a part.
        ["xml: line break before the declaration"] = (static deck => EachXml(deck, static bytes => [.. "\r\n"u8, .. bytes]), "PS0693"),
        ["xml: two byte order marks"] = (static deck => EachXml(deck, static bytes => [.. s_byteOrderMark, .. s_byteOrderMark, .. bytes]), "PS0693"),
        ["xml: zero bytes at the end"] = (static deck => deck.EditBytes(ForeignDeck.Slide1, static bytes => [.. bytes, .. new byte[600]]), "PS0693"),
        ["xml: UTF-16 that says UTF-8"] = (static deck => deck.EditBytes(ForeignDeck.Slide1, static bytes => [0xFF, 0xFE, .. Encoding.Convert(Encoding.UTF8, Encoding.Unicode, bytes)]), "PS0693"),

        // The content types.
        ["types: none"] = (static deck => deck.Remove(ForeignDeck.ContentTypes), "PS0626"),
        ["types: only defaults"] = (static deck => deck.Edit(ForeignDeck.ContentTypes, static text => Regex.Replace(text, "<Override [^>]*/>", string.Empty)), "PS2102"),
        ["types: names without a slash"] = (static deck => deck.Replace(ForeignDeck.ContentTypes, "PartName=\"/", "PartName=\""), "PS2102"),

        // The relationships.
        ["relationship: officeDocument in another case"] = (static deck => deck.Replace(ForeignDeck.PackageRelationships, "relationships/officeDocument", "relationships/officedocument"), "PS0634"),
        ["relationship: slide in another case"] = (static deck => deck.Replace(ForeignDeck.MainRelationships, "relationships/slide\"", "relationships/Slide\""), "PS0634"),
        ["relationship: external in another case"] = (static deck => deck.Replace(ForeignDeck.Slide1Relationships, "\"External\"", "\"external\"").Replace(Slide3Relationships, "\"External\"", "\"EXTERNAL\""), "PS0638"),
        ["relationship: address without a mode"] = (static deck => deck.Replace(ForeignDeck.Slide1Relationships, " TargetMode=\"External\"", string.Empty), "PS0638"),
        ["relationship: escapes that need none"] = (static deck => deck.Replace(ForeignDeck.MainRelationships, "slides/slide", "slides/%73lide").Replace(ForeignDeck.Slide1Relationships, "media/image1", "media/image%31"), "PS0638"),
        ["relationship: backslashes"] = (static deck => deck.Replace(ForeignDeck.PackageRelationships, "ppt/pres", "ppt\\pres").Replace(ForeignDeck.MainRelationships, "slides/slide", "slides\\slide").Replace(ForeignDeck.Slide1Relationships, "../media/", "..\\media\\"), "PS0638"),
        ["relationship: white space around targets"] = (static deck => deck.Replace(ForeignDeck.PackageRelationships, "\"ppt/presentation.xml\"", "\" ppt/presentation.xml \"").Replace(ForeignDeck.Slide1Relationships, "\"../media/image1.png\"", "\"&#xA;../media/image1.png \""), null),

        // The names of the items.
        ["name: letters outside ASCII"] = (static deck => deck.Rename(ForeignDeck.Slide1, "ppt/slides/F\u00F6lie1.xml").Rename(ForeignDeck.Slide1Relationships, "ppt/slides/_rels/F\u00F6lie1.xml.rels")
            .Replace(ForeignDeck.MainRelationships, "slides/slide1", "slides/F\u00F6lie1").Replace(ForeignDeck.ContentTypes, "slides/slide1", "slides/F\u00F6lie1"), null),
        ["name: a target with a space for an escaped name"] = (static deck => deck.Rename(ForeignDeck.Picture, "ppt/media/my%20image.png").Replace(ForeignDeck.Slide1Relationships, "media/image1", "media/my image")
            .Replace(Slide3Relationships, "media/image1", "media/my%20image"), "PS0638"),

        ["name: backslashes"] = (static deck => { foreach (string name in deck.Names) { _ = deck.Rename(name, name.Replace('/', '\\')); } }, "PS0614"),

        // The structure.
        ["structure: no list of masters"] = (static deck => deck.Edit("ppt/presentation.xml", static text => Regex.Replace(text, "<p:sldMasterIdLst>.*?</p:sldMasterIdLst>", string.Empty)), "PS2124"),

        // Values.
        ["value: a table style without braces"] = (static deck => deck.Replace(ForeignDeck.Slide2, "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", "5c22544a-7ee6-4342-b048-85bdc9fd1c3a"), "PS0412"),
    };

    private static readonly Lazy<string> s_expected = new(static () => Expected(edit: false));
    private static readonly Lazy<string> s_expectedAfterEdit = new(static () => Expected(edit: true));

    public static IEnumerable<object[]> Forms()
    {
        return s_forms.Keys.Select(static form => new object[] { form });
    }

    [TestMethod]
    [DynamicData(nameof(Forms))]
    public void Load_AForeignForm_ReadsTheSameDeckAndSaysWhatItRepaired(string form)
    {
        using Presentation presentation = Load(Deck(form), out RecordingDiagnosticsSink sink);

        Assert.AreEqual(s_expected.Value, ContentOf(presentation), string.Join('\n', sink.Diagnostics));
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).Where(static code => code != BuiltInStyle).Distinct()];
        string? expected = s_forms[form].Code;
        Assert.IsTrue(expected is null ? codes.Length == 0 : codes.Contains(expected), string.Join('\n', sink.Diagnostics));
    }

    [TestMethod]
    [DynamicData(nameof(Forms))]
    public void Save_AForeignForm_KeepsTheDeckWithAndWithoutAChange(string form)
    {
        byte[] same;
        byte[] edited;
        using (Presentation presentation = Load(Deck(form), out _))
        {
            same = Save(presentation);
            AddShape(presentation);
            edited = Save(presentation);
        }

        using Presentation sameAgain = Load(same, out _);
        Assert.AreEqual(s_expected.Value, ContentOf(sameAgain));
        AssertTargetsAreThere(same);
        using Presentation editedAgain = Load(edited, out _);
        Assert.AreEqual(s_expectedAfterEdit.Value, ContentOf(editedAgain));
        AssertTargetsAreThere(edited);
    }

    [TestMethod]
    public void Load_ControlCharactersInACompressedPart_AreReplacedAndTheRestIsRead()
    {
        byte[] deck = new ForeignDeck().Replace(ForeignDeck.Slide1, "First bullet", "First \u0001\u0000bullet").Build();

        using Presentation presentation = Load(deck, out RecordingDiagnosticsSink sink);

        Assert.HasCount(3, presentation.Slides);
        Assert.IsTrue(presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson().Contains("bullet", StringComparison.Ordinal));
        Assert.AreEqual("PS0692", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).Where(static code => code != BuiltInStyle).Distinct().Single());
    }

    /// <summary>A rewrite of every part leaves nothing of the form behind.</summary>
    [TestMethod]
    [DynamicData(nameof(Forms))]
    public void Save_AForeignFormWithEveryPartWritten_IsValid(string form)
    {
        SchemaSets schemas = SchemaAssert.RequireSchemas();
        using Presentation presentation = Load(Deck(form), out _);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });

        SchemaAssert.Valid(output.ToArray(), schemas, form);
    }

    private static string Expected(bool edit)
    {
        using Presentation presentation = Load(new ForeignDeck().Build(), out _);
        if (edit)
        {
            // The new table gets the content that a file gives it.
            AddShape(presentation);
            using Presentation again = Load(Save(presentation), out _);
            return ContentOf(again);
        }

        return ContentOf(presentation);
    }

    private static byte[] Deck(string form)
    {
        var deck = new ForeignDeck();
        s_forms[form].Change(deck);
        return deck.Build();
    }

    private static void EachXml(ForeignDeck deck, Func<byte[], byte[]> edit)
    {
        foreach (string name in deck.Names.Where(static name => name != ForeignDeck.Picture))
        {
            _ = deck.EditBytes(name, edit);
        }
    }

    private static Presentation Load(byte[] deck, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        return Presentation.Load(new MemoryStream(deck, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink }, IdSeed = s_idSeed });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static void AddShape(Presentation presentation)
    {
        _ = presentation.Slides[0].Shapes.Shapes.AddTable(1, 1, new Rect2D(new Length(1000), new Length(2000), new Length(3_000_000), new Length(400_000)));
    }

    // What the deck holds, as the description for agents tells it, without what names the file, its parts and its bytes.
    private static string ContentOf(Presentation presentation)
    {
        JsonObject view = JsonNode.Parse(presentation.Describe(new DescribeOptions { Detail = DetailLevel.Full }).ToJson())!.AsObject();
        _ = view.Remove("version");
        _ = view.Remove("package");
        Strip(view);
        return view.ToJsonString(s_indented);
    }

    private static void Strip(JsonNode? node)
    {
        if (node is JsonObject value)
        {
            foreach (string name in (string[])["etag", "bytes", "loadReport", "loadDiagnostics", "uncompressedBytes"])
            {
                _ = value.Remove(name);
            }

            foreach (KeyValuePair<string, JsonNode?> member in value)
            {
                Strip(member.Value);
            }
        }
        else if (node is JsonArray items)
        {
            foreach (JsonNode? item in items)
            {
                Strip(item);
            }
        }
    }

    // Every internal target is written as the standard says and is in the package.
    private static void AssertTargetsAreThere(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        var names = zip.Entries.Select(static entry => "/" + entry.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("/" + ForeignDeck.ContentTypes, names);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal)))
        {
            // A part that nothing changed keeps its bytes, with what stands before its XML declaration.
            using var reader = new StreamReader(entry.Open());
            string xml = reader.ReadToEnd().TrimStart('\uFEFF', '\r', '\n');
            var folder = new Uri("http://package/" + entry.FullName[..entry.FullName.LastIndexOf("_rels/", StringComparison.Ordinal)]);
            foreach (XElement relationship in XDocument.Parse(xml).Root!.Elements())
            {
                if ((string?)relationship.Attribute("TargetMode") != "External")
                {
                    string target = ((string)relationship.Attribute("Target")!).Trim();
                    Assert.AreEqual(-1, target.AsSpan().IndexOfAny(" \\\r\n"), entry.FullName + ": " + target);
                    Assert.Contains(new Uri(folder, target).AbsolutePath, names, entry.FullName + ": " + target);
                }
            }
        }
    }
}
