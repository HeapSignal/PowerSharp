// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the placeholder value type and its enumerations: defaults, the effective index, equality and the retention of an
/// unknown type token (T07.02.01, FR-DOM-100, FR-DOM-101, FR-DOM-111, SR-DOM-030..033).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-100")]
[Requirement("FR-DOM-101")]
[Requirement("FR-DOM-111")]
public sealed class PlaceholderTests
{
    private static readonly string[] s_schemaTokens =
    [
        "obj", "title", "body", "ctrTitle", "subTitle", "dt", "sldNum", "ftr", "hdr", "chart", "tbl", "clipArt", "dgm", "media",
        "sldImg", "pic",
    ];

    private static readonly string[] s_typeNames =
    [
        "Object", "Title", "Body", "CenteredTitle", "Subtitle", "DateTime", "SlideNumber", "Footer", "Header", "Chart",
        "Table", "ClipArt", "Diagram", "Media", "SlideImage", "Picture", "Unknown",
    ];

    private static readonly string[] s_kindNames =
        ["Content", "VerticalContent", "Text", "VerticalText", "Picture", "Chart", "Table", "SmartArt", "Media", "OnlineImage"];

    private static readonly string[] s_sizeNames = ["Full", "Half", "Quarter"];

    private static readonly string[] s_orientationNames = ["Horizontal", "Vertical"];

    // ---- Defaults ----

    [TestMethod]
    public void Default_IsTheSchemaDefaultMarker()
    {
        Placeholder placeholder = new();

        Assert.AreEqual(PlaceholderRole.Object, placeholder.Type);
        Assert.IsNull(placeholder.Index);
        Assert.AreEqual(PlaceholderOrientation.Horizontal, placeholder.Orientation);
        Assert.AreEqual(PlaceholderExtent.Full, placeholder.Size);
        Assert.IsFalse(placeholder.HasCustomPrompt);
        Assert.AreEqual("obj", placeholder.TypeToken);
        Assert.AreEqual(placeholder, default(Placeholder));
    }

    [TestMethod]
    public void Constructor_KeepsEveryMember()
    {
        var placeholder = new Placeholder(
            PlaceholderRole.Picture, 13u, PlaceholderOrientation.Vertical, PlaceholderExtent.Quarter, HasCustomPrompt: true);

        Assert.AreEqual(PlaceholderRole.Picture, placeholder.Type);
        Assert.AreEqual(13u, placeholder.Index);
        Assert.AreEqual(PlaceholderOrientation.Vertical, placeholder.Orientation);
        Assert.AreEqual(PlaceholderExtent.Quarter, placeholder.Size);
        Assert.IsTrue(placeholder.HasCustomPrompt);
    }

    // ---- Index ----

    [TestMethod]
    public void EffectiveIndex_IsZeroWhenIdxIsAbsent_AndTheIndexOtherwise()
    {
        Assert.AreEqual(0u, new Placeholder().EffectiveIndex);
        Assert.AreEqual(0u, new Placeholder(Index: 0).EffectiveIndex);
        Assert.AreEqual(1u, new Placeholder(Index: 1).EffectiveIndex);
        Assert.AreEqual(uint.MaxValue, new Placeholder(Index: uint.MaxValue).EffectiveIndex);
    }

    [TestMethod]
    public void AbsentIndex_AndIndexZero_AreDifferentValuesThatBindAlike()
    {
        var absent = new Placeholder(PlaceholderRole.Title);
        var zero = new Placeholder(PlaceholderRole.Title, Index: 0);

        Assert.IsNull(absent.Index);
        Assert.AreEqual(0u, zero.Index);
        Assert.AreNotEqual(absent, zero);
        Assert.AreEqual(absent.EffectiveIndex, zero.EffectiveIndex);
    }

    [TestMethod]
    public void NoLayoutCounterpart_Is4294967295()
    {
        Assert.AreEqual(4294967295u, Placeholder.NoLayoutCounterpart);
        Assert.AreEqual(Placeholder.NoLayoutCounterpart, new Placeholder(Index: Placeholder.NoLayoutCounterpart).EffectiveIndex);
    }

    // ---- Equality ----

    [TestMethod]
    public void Equality_ComparesEveryMember()
    {
        var baseline = new Placeholder(PlaceholderRole.Body, 1u, PlaceholderOrientation.Vertical, PlaceholderExtent.Half, true);
        var same = new Placeholder(PlaceholderRole.Body, 1u, PlaceholderOrientation.Vertical, PlaceholderExtent.Half, true);

        Assert.AreEqual(baseline, same);
        Assert.IsTrue(baseline == same);
        Assert.IsFalse(baseline != same);
        Assert.AreEqual(baseline.GetHashCode(), same.GetHashCode());

        Assert.AreNotEqual(baseline, baseline with { Type = PlaceholderRole.Title });
        Assert.AreNotEqual(baseline, baseline with { Index = 2u });
        Assert.AreNotEqual(baseline, baseline with { Index = null });
        Assert.AreNotEqual(baseline, baseline with { Orientation = PlaceholderOrientation.Horizontal });
        Assert.AreNotEqual(baseline, baseline with { Size = PlaceholderExtent.Full });
        Assert.AreNotEqual(baseline, baseline with { HasCustomPrompt = false });
    }

    [TestMethod]
    public void IsReadonlyRecordStruct()
    {
        Assert.IsTrue(typeof(Placeholder).IsValueType);
        Assert.IsTrue(typeof(Placeholder).IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), inherit: false));
    }

    // ---- Type tokens ----

    [TestMethod]
    public void FromTypeToken_MapsEverySchemaTokenOneToOne()
    {
        Assert.AreEqual(16, s_schemaTokens.Length);
        for (int i = 0; i < s_schemaTokens.Length; i++)
        {
            var placeholder = Placeholder.FromTypeToken(s_schemaTokens[i]);

            Assert.AreEqual((PlaceholderRole)i, placeholder.Type, s_schemaTokens[i]);
            Assert.AreEqual(s_schemaTokens[i], placeholder.TypeToken);
            Assert.AreEqual(new Placeholder((PlaceholderRole)i), placeholder);
        }
    }

    [TestMethod]
    public void FromTypeToken_MapsTheDocumentedMembers()
    {
        Assert.AreEqual(PlaceholderRole.Object, Placeholder.FromTypeToken("obj").Type);
        Assert.AreEqual(PlaceholderRole.Title, Placeholder.FromTypeToken("title").Type);
        Assert.AreEqual(PlaceholderRole.CenteredTitle, Placeholder.FromTypeToken("ctrTitle").Type);
        Assert.AreEqual(PlaceholderRole.Subtitle, Placeholder.FromTypeToken("subTitle").Type);
        Assert.AreEqual(PlaceholderRole.DateTime, Placeholder.FromTypeToken("dt").Type);
        Assert.AreEqual(PlaceholderRole.SlideNumber, Placeholder.FromTypeToken("sldNum").Type);
        Assert.AreEqual(PlaceholderRole.Footer, Placeholder.FromTypeToken("ftr").Type);
        Assert.AreEqual(PlaceholderRole.Header, Placeholder.FromTypeToken("hdr").Type);
        Assert.AreEqual(PlaceholderRole.ClipArt, Placeholder.FromTypeToken("clipArt").Type);
        Assert.AreEqual(PlaceholderRole.Diagram, Placeholder.FromTypeToken("dgm").Type);
        Assert.AreEqual(PlaceholderRole.SlideImage, Placeholder.FromTypeToken("sldImg").Type);
        Assert.AreEqual(PlaceholderRole.Picture, Placeholder.FromTypeToken("pic").Type);
    }

    [TestMethod]
    public void FromTypeToken_TheCameoExtension_IsUnknownAndKeepsItsSpelling()
    {
        var placeholder = Placeholder.FromTypeToken("cameo", index: 14u);

        Assert.AreEqual(PlaceholderRole.Unknown, placeholder.Type);
        Assert.AreEqual("cameo", placeholder.TypeToken);
        Assert.AreEqual(14u, placeholder.Index);
        Assert.AreEqual(14u, placeholder.EffectiveIndex);
    }

    [TestMethod]
    public void FromTypeToken_OtherSpellings_AreUnknownAndKeepThem()
    {
        foreach (string token in new[] { "Title", "OBJ", "ctrtitle", " title", "title ", "", "x" })
        {
            var placeholder = Placeholder.FromTypeToken(token);

            Assert.AreEqual(PlaceholderRole.Unknown, placeholder.Type, token);
            Assert.AreEqual(token, placeholder.TypeToken);
        }
    }

    [TestMethod]
    public void FromTypeToken_KeepsTheOtherMembers()
    {
        var placeholder = Placeholder.FromTypeToken("tbl", 3u, PlaceholderOrientation.Vertical, PlaceholderExtent.Half, true);

        Assert.AreEqual(new Placeholder(PlaceholderRole.Table, 3u, PlaceholderOrientation.Vertical, PlaceholderExtent.Half, true), placeholder);
    }

    [TestMethod]
    public void FromTypeToken_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Placeholder.FromTypeToken(null!));
    }

    [TestMethod]
    public void UnknownType_EqualityComparesTheToken()
    {
        var cameo = Placeholder.FromTypeToken("cameo", 1u);

        Assert.AreEqual(cameo, Placeholder.FromTypeToken("cameo", 1u));
        Assert.AreEqual(cameo.GetHashCode(), Placeholder.FromTypeToken("cameo", 1u).GetHashCode());
        Assert.AreNotEqual(cameo, Placeholder.FromTypeToken("other", 1u));
        Assert.AreNotEqual(cameo, new Placeholder(PlaceholderRole.Unknown, 1u));
        Assert.AreEqual(string.Empty, new Placeholder(PlaceholderRole.Unknown).TypeToken);
    }

    [TestMethod]
    public void With_ChangingFromUnknownToAKnownType_DropsTheKeptToken()
    {
        var cameo = Placeholder.FromTypeToken("cameo", 1u);

        Placeholder title = cameo with { Type = PlaceholderRole.Title };

        Assert.AreEqual("title", title.TypeToken);
        Assert.AreEqual(new Placeholder(PlaceholderRole.Title, 1u), title);
        Assert.AreEqual(new Placeholder(PlaceholderRole.Title, 1u).GetHashCode(), title.GetHashCode());

        // Changing another member keeps the spelling; going to Unknown from a known type has no spelling to keep.
        Assert.AreEqual("cameo", (cameo with { Index = 2u }).TypeToken);
        Assert.AreEqual(string.Empty, (title with { Type = PlaceholderRole.Unknown }).TypeToken);
    }

    [TestMethod]
    public void TypeToken_OfAnUndefinedMember_IsEmpty()
    {
        Assert.AreEqual(string.Empty, new Placeholder((PlaceholderRole)99).TypeToken);
    }

    // ---- Enumerations ----

    [TestMethod]
    public void PlaceholderType_HasTheSixteenSchemaMembersAndUnknown_WithStableValues()
    {
        string[] names = Enum.GetNames<PlaceholderRole>();

        Assert.AreEqual(17, names.Length);
        Assert.AreEqual(0, (int)PlaceholderRole.Object);
        Assert.AreEqual(16, (int)PlaceholderRole.Unknown);
        CollectionAssert.AreEqual(
            s_typeNames,
            names);
    }

    [TestMethod]
    public void PlaceholderKind_HasTheTenKindsOfChapterSevenWithStableValues()
    {
        CollectionAssert.AreEqual(
            s_kindNames,
            Enum.GetNames<PlaceholderKind>());
        Assert.AreEqual(0, (int)PlaceholderKind.Content);
        Assert.AreEqual(9, (int)PlaceholderKind.OnlineImage);
    }

    [TestMethod]
    public void SizeAndOrientation_HaveTheSchemaDefaultsAsTheirZeroValues()
    {
        Assert.AreEqual(PlaceholderExtent.Full, Enum.GetValues<PlaceholderExtent>()[0]);
        Assert.AreEqual(PlaceholderOrientation.Horizontal, Enum.GetValues<PlaceholderOrientation>()[0]);
        CollectionAssert.AreEqual(s_sizeNames, Enum.GetNames<PlaceholderExtent>());
        CollectionAssert.AreEqual(s_orientationNames, Enum.GetNames<PlaceholderOrientation>());
    }

    [TestMethod]
    public void SizeAndOrientationTokens_MapOneToOne()
    {
        Assert.AreEqual("full", PlaceholderTokens.ToToken(PlaceholderExtent.Full));
        Assert.AreEqual("half", PlaceholderTokens.ToToken(PlaceholderExtent.Half));
        Assert.AreEqual("quarter", PlaceholderTokens.ToToken(PlaceholderExtent.Quarter));
        Assert.AreEqual("horz", PlaceholderTokens.ToToken(PlaceholderOrientation.Horizontal));
        Assert.AreEqual("vert", PlaceholderTokens.ToToken(PlaceholderOrientation.Vertical));

        Assert.IsTrue(PlaceholderTokens.TryParse("half", out PlaceholderExtent size));
        Assert.AreEqual(PlaceholderExtent.Half, size);
        Assert.IsTrue(PlaceholderTokens.TryParse("vert", out PlaceholderOrientation orientation));
        Assert.AreEqual(PlaceholderOrientation.Vertical, orientation);

        Assert.IsFalse(PlaceholderTokens.TryParse("Half", out size));
        Assert.AreEqual(PlaceholderExtent.Full, size);
        Assert.IsFalse(PlaceholderTokens.TryParse("diag", out orientation));
        Assert.AreEqual(PlaceholderOrientation.Horizontal, orientation);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlaceholderTokens.ToToken((PlaceholderExtent)7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlaceholderTokens.ToToken((PlaceholderOrientation)7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PlaceholderTokens.ToToken(PlaceholderRole.Unknown));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderTokens.TryParse(null!, out PlaceholderExtent _));
    }
}
