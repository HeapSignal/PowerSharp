// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the non-visual properties of a shape: name, alternative text, hidden, photo, user-drawn and black-and-white mode
/// (T09.01.03, FR-SHP-020, FR-SHP-021, FR-SHP-022, FR-SHP-026, FR-SHP-027, FR-SHP-029, SR-SHP-027).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-020")]
[Requirement("FR-SHP-021")]
[Requirement("FR-SHP-022")]
[Requirement("FR-SHP-026")]
[Requirement("FR-SHP-027")]
[Requirement("FR-SHP-029")]
public sealed class NonVisualPropertyTests
{
    private static readonly Guid s_seed = new("5d0e7c1a-6b0a-4e0e-9a43-3f2e4f5a6b77");

    private static readonly string[] s_tokens =
    [
        "clr", "auto", "gray", "ltGray", "invGray", "grayWhite", "blackGray", "blackWhite", "black", "white", "hidden",
    ];

    // ---- Fixtures ----

    // A shape inside a presentation, so that its mutations are versioned. The tree is attached to the presentation directly
    // until the pages own their trees (T09.01.02).
    private static (Presentation Presentation, ShapeGroup Shape) NewVersionedShape()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        var shape = new ShapeGroup { Id = 3 };
        tree.Shapes.AttachLast(shape);
        return (presentation, shape);
    }

    // ---- Defaults ----

    [TestMethod]
    public void NewShape_HasEmptyNameAndNoOtherNonVisualValues()
    {
        var shape = new ShapeGroup();

        Assert.AreEqual(string.Empty, shape.Name);
        Assert.IsNull(shape.AltText);
        Assert.IsNull(shape.AltTextTitle);
        Assert.IsFalse(shape.IsHidden);
        Assert.IsFalse(shape.IsPhoto);
        Assert.IsFalse(shape.IsUserDrawn);
        Assert.IsNull(shape.GrayscaleMode);
        Assert.IsNull(shape.BlackWhiteModeToken);
    }

    // ---- Name (FR-SHP-020) ----

    [TestMethod]
    public void Name_RoundTripsEmptySurroundingSpacesAndNonAscii()
    {
        var shape = new ShapeGroup();

        foreach (string name in new[] { "Title 1", string.Empty, "  padded  ", "Grüße 日本語 \U0001F600", "a\tb\r\nc" })
        {
            shape.Name = name;
            Assert.AreEqual(name, shape.Name);
        }
    }

    [TestMethod]
    public void Name_Null_ThrowsAndKeepsTheValue()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            shape.Name = "kept";
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentNullException>(() => shape.Name = null!);

            Assert.AreEqual("kept", shape.Name);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Name_WithNul_ThrowsAndKeepsTheValue()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            shape.Name = "kept";
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentException>(() => shape.Name = "a\0b");
            Assert.ThrowsExactly<ArgumentException>(() => shape.Name = "\0");

            Assert.AreEqual("kept", shape.Name);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void DiagnosticName_AddsTheNameOnlyWhenItIsShortAndNotEmpty()
    {
        var shape = new ShapeGroup { Id = 12 };
        Assert.AreEqual("ShapeGroup 12", shape.DiagnosticName);

        shape.Name = "Title 1";
        Assert.AreEqual("ShapeGroup 12 'Title 1'", shape.DiagnosticName);

        shape.Name = new string('x', 41);
        Assert.AreEqual("ShapeGroup 12", shape.DiagnosticName);

        shape.Name = string.Empty;
        Assert.AreEqual("ShapeGroup 12", shape.DiagnosticName);
    }

    // ---- Alternative text (FR-SHP-021, FR-SHP-029) ----

    [TestMethod]
    public void AltText_DistinguishesNullFromEmpty()
    {
        var shape = new ShapeGroup();

        shape.AltText = string.Empty;
        Assert.IsNotNull(shape.AltText);
        Assert.AreEqual(string.Empty, shape.AltText);

        shape.AltText = null;
        Assert.IsNull(shape.AltText);

        shape.AltTextTitle = string.Empty;
        Assert.AreEqual(string.Empty, shape.AltTextTitle);

        shape.AltTextTitle = null;
        Assert.IsNull(shape.AltTextTitle);
    }

    [TestMethod]
    public void AltText_NullToEmptyAndBack_IsAChangeEachTime()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            long version = presentation.Version;

            shape.AltText = string.Empty;
            shape.AltTextTitle = string.Empty;
            Assert.AreEqual(version + 2, presentation.Version);

            shape.AltText = string.Empty;
            shape.AltTextTitle = string.Empty;
            Assert.AreEqual(version + 2, presentation.Version, "The same value is no change.");

            shape.AltText = null;
            shape.AltTextTitle = null;
            Assert.AreEqual(version + 4, presentation.Version);
        }
    }

    [TestMethod]
    public void AltText_IsStoredExactlyAsGiven()
    {
        var shape = new ShapeGroup();
        const string Text = "  A chart\r\n\twith  spacing, <markup> & é́ \U0001F600  ";

        shape.AltText = Text;
        shape.AltTextTitle = Text;

        Assert.AreEqual(Text, shape.AltText);
        Assert.AreEqual(Text, shape.AltTextTitle);
    }

    [TestMethod]
    public void AltText_WithNul_ThrowsAndKeepsTheValue()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            shape.AltText = "text";
            shape.AltTextTitle = "title";
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentException>(() => shape.AltText = "a\0b");
            Assert.ThrowsExactly<ArgumentException>(() => shape.AltTextTitle = "\0");

            Assert.AreEqual("text", shape.AltText);
            Assert.AreEqual("title", shape.AltTextTitle);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    // ---- Flags (FR-SHP-022, FR-SHP-026) ----

    [TestMethod]
    public void Flags_RoundTripAndAreIndependent()
    {
        var shape = new ShapeGroup();

        shape.IsHidden = true;
        Assert.IsTrue(shape.IsHidden);
        Assert.IsFalse(shape.IsPhoto);
        Assert.IsFalse(shape.IsUserDrawn);

        shape.IsPhoto = true;
        shape.IsUserDrawn = true;
        Assert.IsTrue(shape.IsPhoto);
        Assert.IsTrue(shape.IsUserDrawn);

        shape.IsHidden = false;
        Assert.IsFalse(shape.IsHidden);
        Assert.IsTrue(shape.IsPhoto);
    }

    [TestMethod]
    public void HiddenShape_StaysInTheTreeAndKeepsItsZIndex()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            shape.IsHidden = true;

            Assert.IsNotNull(shape.Tree);
            Assert.AreEqual(0, shape.ZIndex);
        }
    }

    // ---- Version (T09.01.03: each setter increments the version once) ----

    [TestMethod]
    public void EverySetter_IncrementsTheVersionOnceAndOnlyWhenTheValueDiffers()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            long version = presentation.Version;
            Action[] setters =
            [
                () => shape.Name = "Name",
                () => shape.AltText = "alt",
                () => shape.AltTextTitle = "title",
                () => shape.IsHidden = true,
                () => shape.IsPhoto = true,
                () => shape.IsUserDrawn = true,
                () => shape.GrayscaleMode = GrayscaleMode.Gray,
            ];

            foreach (Action set in setters)
            {
                set();
                version++;
                Assert.AreEqual(version, presentation.Version);
            }

            foreach (Action set in setters)
            {
                set();
            }

            Assert.AreEqual(version, presentation.Version, "Assigning the current values changes nothing.");
        }
    }

    [TestMethod]
    public void Setters_OnADetachedShape_DoNotThrowAndHaveNoVersion()
    {
        var shape = new ShapeGroup();

        shape.Name = "x";
        shape.IsHidden = true;
        shape.GrayscaleMode = GrayscaleMode.Black;

        Assert.IsNull(shape.Presentation);
        Assert.AreEqual("x", shape.Name);
    }

    // ---- Black and white mode (FR-SHP-027, SR-SHP-027) ----

    [TestMethod]
    public void BlackWhiteMode_HasTheElevenTokensOfTheSchemaPlusUnknown()
    {
        GrayscaleMode[] expected =
        [
            GrayscaleMode.Color, GrayscaleMode.Automatic, GrayscaleMode.Gray, GrayscaleMode.LightGray,
            GrayscaleMode.InverseGray, GrayscaleMode.GrayWhite, GrayscaleMode.BlackGray, GrayscaleMode.BlackWhite,
            GrayscaleMode.Black, GrayscaleMode.White, GrayscaleMode.Hidden, GrayscaleMode.Unknown,
        ];

        CollectionAssert.AreEqual(expected, Enum.GetValues<GrayscaleMode>());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(i, (int)expected[i], expected[i].ToString());
        }

        Assert.HasCount(11, s_tokens);
    }

    [TestMethod]
    public void BlackWhiteMode_EachSchemaToken_ParsesToItsMemberAndWritesBack()
    {
        for (int i = 0; i < s_tokens.Length; i++)
        {
            var shape = new ShapeGroup();

            shape.SetBlackWhiteModeFromToken(s_tokens[i]);

            Assert.AreEqual((GrayscaleMode)i, shape.GrayscaleMode, s_tokens[i]);
            Assert.AreEqual(s_tokens[i], shape.BlackWhiteModeToken);
            Assert.AreEqual(s_tokens[i], BlackWhiteModeTokens.ToToken((GrayscaleMode)i));
            Assert.AreEqual((GrayscaleMode)i, BlackWhiteModeTokens.Parse(s_tokens[i]));
        }
    }

    [TestMethod]
    public void BlackWhiteMode_AssignedMember_ReportsItsSchemaToken()
    {
        var shape = new ShapeGroup();

        shape.GrayscaleMode = GrayscaleMode.LightGray;

        Assert.AreEqual("ltGray", shape.BlackWhiteModeToken);
    }

    [TestMethod]
    public void BlackWhiteMode_UnknownToken_IsUnknownAndKeepsItsSpelling()
    {
        var shape = new ShapeGroup();

        foreach (string raw in new[] { "future", "Gray", "LTGRAY", string.Empty, " gray" })
        {
            shape.SetBlackWhiteModeFromToken(raw);

            Assert.AreEqual(GrayscaleMode.Unknown, shape.GrayscaleMode, "'" + raw + "'");
            Assert.AreEqual(raw, shape.BlackWhiteModeToken);
        }
    }

    [TestMethod]
    public void BlackWhiteMode_AssigningAMemberOrNull_ReplacesAnUnknownToken()
    {
        var shape = new ShapeGroup();
        shape.SetBlackWhiteModeFromToken("future");

        shape.GrayscaleMode = GrayscaleMode.White;
        Assert.AreEqual("white", shape.BlackWhiteModeToken);

        shape.SetBlackWhiteModeFromToken("future");
        shape.GrayscaleMode = null;
        Assert.IsNull(shape.GrayscaleMode);
        Assert.IsNull(shape.BlackWhiteModeToken);
    }

    [TestMethod]
    public void BlackWhiteMode_AssigningUnknown_IsRejectedUnlessTheShapeAlreadyHoldsOne()
    {
        var shape = new ShapeGroup { GrayscaleMode = GrayscaleMode.Gray };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.GrayscaleMode = GrayscaleMode.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.GrayscaleMode = (GrayscaleMode)99);
        Assert.AreEqual(GrayscaleMode.Gray, shape.GrayscaleMode);

        shape.SetBlackWhiteModeFromToken("future");
        shape.GrayscaleMode = GrayscaleMode.Unknown;

        Assert.AreEqual(GrayscaleMode.Unknown, shape.GrayscaleMode);
        Assert.AreEqual("future", shape.BlackWhiteModeToken, "Assigning Unknown again keeps the raw token.");
    }

    [TestMethod]
    public void BlackWhiteMode_FromTokenNull_Throws()
    {
        var shape = new ShapeGroup();

        Assert.ThrowsExactly<ArgumentNullException>(() => shape.SetBlackWhiteModeFromToken(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BlackWhiteModeTokens.ToToken(GrayscaleMode.Unknown));
    }

    [TestMethod]
    public void BlackWhiteMode_FromToken_RaisesTheVersionOnlyWhenTheStateDiffers()
    {
        (Presentation presentation, ShapeGroup shape) = NewVersionedShape();
        using (presentation)
        {
            long version = presentation.Version;

            shape.SetBlackWhiteModeFromToken("gray");
            shape.SetBlackWhiteModeFromToken("gray");
            Assert.AreEqual(version + 1, presentation.Version);

            shape.SetBlackWhiteModeFromToken("a");
            shape.SetBlackWhiteModeFromToken("a");
            Assert.AreEqual(version + 2, presentation.Version);

            shape.SetBlackWhiteModeFromToken("b");
            Assert.AreEqual(version + 3, presentation.Version, "A different raw token is a change.");
        }
    }
}
