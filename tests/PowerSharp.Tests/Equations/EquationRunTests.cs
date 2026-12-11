// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of math runs and control properties: <see cref="EquationRun"/> with its text, <see cref="MathRunProperties"/> and DrawingML
/// run properties, the <c>Cambria Math</c> default of runs that the application creates, control properties created on demand,
/// versioning and clones (T19.01.03, FR-MTH-006, FR-MTH-050, FR-MTH-051, FR-MTH-054, chapter 19 sections 3.2 and 3.3).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-006")]
[Requirement("FR-MTH-050")]
[Requirement("FR-MTH-051")]
[Requirement("FR-MTH-054")]
public sealed class EquationRunTests
{
    // ---- Text (invariant 3, FR-MTH-053) ----

    [TestMethod]
    public void Run_HoldsItsText_AndAnEmptyTextIsAllowed()
    {
        var run = new EquationRun("x+1");
        var empty = new EquationRun(string.Empty);

        Assert.AreEqual("x+1", run.Text);
        Assert.AreEqual(string.Empty, empty.Text);
        Assert.IsNull(run.Parent);
        Assert.AreEqual("EquationRun", run.GetType().Name);
    }

    [TestMethod]
    public void Run_KeepsMathematicalAlphanumericCharactersAndSpacesExactly()
    {
        const string Text = "\U0001D465 \u210E  \U0001D7D8\u00A0";
        var run = new EquationRun(Text);

        Assert.AreEqual(Text, run.Text);
        run.Text = "\U0001D6FC\u212C";
        Assert.AreEqual("\U0001D6FC\u212C", run.Text);
    }

    [TestMethod]
    public void Run_RefusesTextThatBreaksTheRulesOfRunText()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new EquationRun(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\nb"));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\rb"));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\u2028b"));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\u2029b"));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\u0001b"));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\uD800b"));
        Assert.ThrowsExactly<ArgumentException>(() => new EquationRun("a\uFFFFb"));

        var run = new EquationRun("ok");
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => run.Text = "bad\n");
        StringAssert.Contains(exception.Message, "U+");
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Text = null!);
        Assert.AreEqual("ok", run.Text, "A refused value changes nothing.");
    }

    [TestMethod]
    public void Run_Text_RecordsOneChange_OnlyWhenItDiffers()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var run = new EquationRun("a");
        zone.Add(run);

        AssertOneChange(presentation, body, () => run.Text = "b");
        AssertNoChange(presentation, body, () => run.Text = "b");
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => run.Text = "c\n"));
    }

    // ---- Cambria Math (FR-MTH-054) ----

    [TestMethod]
    public void NewRun_DeclaresCambriaMath_AsItsLatinTypeface()
    {
        var run = new EquationRun("x");

        Assert.IsNotNull(run.DrawingProperties);
        Assert.AreEqual("Cambria Math", run.DrawingProperties.Latin!.Typeface);
        Assert.AreSame(run, run.DrawingProperties.Parent);
        Assert.IsNull(run.DrawingProperties.Size, "Only the font is declared.");
        Assert.IsNull(run.DrawingProperties.Italic);
    }

    [TestMethod]
    public void NewRun_WithTheCallersFont_KeepsIt()
    {
        var properties = new RunProperties { Latin = new TextFont("STIX Two Math") };

        var run = new EquationRun("x", properties);

        Assert.AreEqual("STIX Two Math", run.DrawingProperties!.Latin!.Typeface);
    }

    [TestMethod]
    public void NewRun_WithPropertiesThatNameNoLatinFont_AddsCambriaMath_AndKeepsTheRest()
    {
        var properties = new RunProperties { Italic = true, Bold = false, Size = PowerSharp.Primitives.Length.FromPoints(18) };

        var run = new EquationRun("x", properties);

        Assert.AreEqual("Cambria Math", run.DrawingProperties!.Latin!.Typeface);
        Assert.IsTrue(run.DrawingProperties.Italic);
        Assert.IsFalse(run.DrawingProperties.Bold);
        Assert.AreEqual(PowerSharp.Primitives.Length.FromPoints(18), run.DrawingProperties.Size);
        Assert.IsNull(properties.Latin, "The properties that the caller passed are not changed.");
    }

    [TestMethod]
    public void NewRun_CopiesTheDrawingProperties_NeverSharesThem()
    {
        var properties = new RunProperties { Italic = true, Latin = new TextFont("Cambria Math") };
        properties.Preserved.Add(Payload("keep"));
        var owner = new Run("owner", properties);

        var first = new EquationRun("a", owner.Properties);
        var second = new EquationRun("b", owner.Properties);
        first.DrawingProperties!.Italic = false;

        Assert.AreNotSame(first.DrawingProperties, second.DrawingProperties);
        Assert.AreNotSame(owner.Properties, first.DrawingProperties);
        Assert.IsTrue(second.DrawingProperties!.Italic);
        Assert.IsTrue(owner.Properties.Italic);
        Assert.AreEqual(1, first.DrawingProperties.Preserved.Count, "Preserved content is copied.");
        Assert.AreSame(first, first.DrawingProperties.Parent);
    }

    [TestMethod]
    public void RunFromAFile_DeclaresOnlyWhatTheFileHolds()
    {
        var without = EquationRun.CreateFromFile("x", null);
        var with = EquationRun.CreateFromFile("y", new RunProperties { Italic = true });

        Assert.IsNull(without.DrawingProperties, "No a:rPr, no drawing properties.");
        Assert.IsNotNull(with.DrawingProperties);
        Assert.IsNull(with.DrawingProperties.Latin, "A reader does not add a font.");
        Assert.IsTrue(with.DrawingProperties.Italic);
        Assert.AreSame(with, with.DrawingProperties.Parent);
    }

    [TestMethod]
    public void GetOrCreateDrawingProperties_AddsPropertiesThatDeclareNothing_Once()
    {
        var run = EquationRun.CreateFromFile("x", null);

        RunProperties created = run.GetOrCreateDrawingProperties();

        Assert.AreSame(created, run.DrawingProperties);
        Assert.AreSame(created, run.GetOrCreateDrawingProperties());
        Assert.AreSame(run, created.Parent);
        Assert.IsNull(created.Latin);
        Assert.AreEqual("Cambria Math", new EquationRun("y").GetOrCreateDrawingProperties().Latin!.Typeface, "A run that already has them returns them.");
    }

    [TestMethod]
    public void DrawingProperties_OfAnAttachedRun_AreVersionedWithTheBody()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var run = new EquationRun("x");
        zone.Add(run);

        AssertOneChange(presentation, body, () => run.DrawingProperties!.Size = PowerSharp.Primitives.Length.FromPoints(24));
        AssertOneChange(presentation, body, () => run.DrawingProperties!.Italic = true);
        AssertNoChange(presentation, body, () => run.DrawingProperties!.Italic = true);
        Assert.AreSame(presentation, run.DrawingProperties!.Presentation);
    }

    // ---- Math run properties (FR-MTH-050) ----

    [TestMethod]
    public void Properties_AreOwnedFromCreation_AndDeclareNothing()
    {
        var run = new EquationRun("x");
        MathRunProperties properties = run.Properties;

        Assert.IsNotNull(properties);
        Assert.AreSame(run, properties.Parent);
        Assert.AreSame(properties, run.Properties);
        Assert.IsNull(properties.Literal);
        Assert.IsNull(properties.NormalText);
        Assert.IsNull(properties.Script);
        Assert.IsNull(properties.Style);
        Assert.IsNull(properties.Break);
        Assert.IsNull(properties.IsAlignmentPoint);
    }

    [TestMethod]
    public void Properties_ReportTheirDefaults()
    {
        MathRunProperties properties = new EquationRun("x").Properties;

        Assert.IsFalse(properties.EffectiveLiteral);
        Assert.IsFalse(properties.EffectiveNormalText);
        Assert.AreEqual(EquationScript.Roman, properties.EffectiveScript);
        Assert.IsFalse(properties.EffectiveIsAlignmentPoint);

        properties.Literal = true;
        properties.NormalText = true;
        properties.Script = EquationScript.DoubleStruck;
        properties.IsAlignmentPoint = true;

        Assert.IsTrue(properties.EffectiveLiteral);
        Assert.IsTrue(properties.EffectiveNormalText);
        Assert.AreEqual(EquationScript.DoubleStruck, properties.EffectiveScript);
        Assert.IsTrue(properties.EffectiveIsAlignmentPoint);
    }

    [TestMethod]
    public void Properties_HoldEverySixScriptsAndFourStyles()
    {
        MathRunProperties properties = new EquationRun("x").Properties;

        foreach (EquationScript script in new[] { EquationScript.Roman, EquationScript.Script, EquationScript.Fraktur, EquationScript.DoubleStruck, EquationScript.SansSerif, EquationScript.Monospace })
        {
            properties.Script = script;
            Assert.AreEqual(script, properties.Script);
            Assert.AreEqual(script, properties.EffectiveScript);
        }

        foreach (MathStyle style in new[] { MathStyle.Plain, MathStyle.Bold, MathStyle.Italic, MathStyle.BoldItalic })
        {
            properties.Style = style;
            Assert.AreEqual(style, properties.Style);
        }

        properties.Script = null;
        properties.Style = null;
        Assert.IsNull(properties.Script);
        Assert.IsNull(properties.Style);
        Assert.AreEqual(EquationScript.Roman, properties.EffectiveScript);
    }

    [TestMethod]
    public void ScriptAndStyle_KeepAnUnknownToken_AsTheOtherEnumerationsDo()
    {
        MathRunProperties properties = new EquationRun("x").Properties;

        Assert.ThrowsExactly<ArgumentException>(() => properties.Script = EquationScript.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Style = (MathStyle)17);
        Assert.IsNull(properties.Script);

        properties.SetScriptFromToken("calligraphic");
        properties.SetStyleFromToken("x");

        Assert.AreEqual(EquationScript.Unknown, properties.Script);
        Assert.AreEqual("calligraphic", properties.ScriptToken);
        Assert.AreEqual(EquationScript.Roman, properties.EffectiveScript, "An unknown alphabet is laid out as the default.");
        Assert.AreEqual(MathStyle.Unknown, properties.Style);
        Assert.AreEqual("x", properties.StyleToken);

        properties.Script = EquationScript.Unknown;
        Assert.AreEqual("calligraphic", properties.ScriptToken, "A copy of the value that was read can be written back.");

        properties.Script = EquationScript.Fraktur;
        Assert.AreEqual("fraktur", properties.ScriptToken);
        properties.Style = MathStyle.BoldItalic;
        Assert.AreEqual("bi", properties.StyleToken);
        properties.Script = null;
        Assert.IsNull(properties.ScriptToken);
    }

    [TestMethod]
    public void Properties_Tokens_AreTheSchemaTokens()
    {
        MathRunProperties properties = new EquationRun("x").Properties;
        (EquationScript Script, string Token)[] scripts =
        [
            (EquationScript.Roman, "roman"), (EquationScript.Script, "script"), (EquationScript.Fraktur, "fraktur"),
            (EquationScript.DoubleStruck, "double-struck"), (EquationScript.SansSerif, "sans-serif"), (EquationScript.Monospace, "monospace"),
        ];
        (MathStyle Style, string Token)[] styles = [(MathStyle.Plain, "p"), (MathStyle.Bold, "b"), (MathStyle.Italic, "i"), (MathStyle.BoldItalic, "bi")];

        foreach ((EquationScript script, string token) in scripts)
        {
            properties.Script = script;
            Assert.AreEqual(token, properties.ScriptToken);
        }

        foreach ((MathStyle style, string token) in styles)
        {
            properties.Style = style;
            Assert.AreEqual(token, properties.StyleToken);
        }
    }

    [TestMethod]
    public void Break_HoldsAnAlignAtFromOneTo255_OrNone()
    {
        MathRunProperties properties = new EquationRun("x").Properties;

        properties.Break = new EquationBreak(1);
        Assert.AreEqual(1, properties.Break!.AlignAt);
        properties.Break = new EquationBreak(255);
        Assert.AreEqual(255, properties.Break!.AlignAt);
        properties.Break = new EquationBreak(null);
        Assert.IsNotNull(properties.Break);
        Assert.IsNull(properties.Break.AlignAt);
        properties.Break = null;
        Assert.IsNull(properties.Break);
    }

    [TestMethod]
    public void Properties_RecordOneChange_OnlyWhenTheyDiffer()
    {
        (Presentation presentation, TextBody body, EquationZone zone) = NewAttachedZone();
        var run = new EquationRun("x");
        zone.Add(run);
        MathRunProperties properties = run.Properties;

        AssertOneChange(presentation, body, () => properties.Literal = true);
        AssertOneChange(presentation, body, () => properties.NormalText = true);
        AssertOneChange(presentation, body, () => properties.Script = EquationScript.Fraktur);
        AssertOneChange(presentation, body, () => properties.Style = MathStyle.Bold);
        AssertOneChange(presentation, body, () => properties.Break = new EquationBreak(2));
        AssertOneChange(presentation, body, () => properties.IsAlignmentPoint = true);

        AssertNoChange(presentation, body, () => properties.Literal = true);
        AssertNoChange(presentation, body, () => properties.NormalText = true);
        AssertNoChange(presentation, body, () => properties.Script = EquationScript.Fraktur);
        AssertNoChange(presentation, body, () => properties.Style = MathStyle.Bold);
        AssertNoChange(presentation, body, () => properties.Break = new EquationBreak(2));
        AssertNoChange(presentation, body, () => properties.IsAlignmentPoint = true);
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => properties.Style = MathStyle.Unknown));
    }

    // ---- Control properties (FR-MTH-006) ----

    [TestMethod]
    public void Run_HasNoControlProperties()
    {
        var run = new EquationRun("x");

        Assert.IsNull(run.ControlProperties);
        Assert.IsNull(run.ControlPropertiesOrNull);
        Assert.IsNotNull(run.DrawingProperties, "A run formats its text through its drawing properties.");
    }

    [TestMethod]
    public void EveryStructure_ExposesControlProperties_CreatedOnDemand()
    {
        EquationNode[] structures =
        [
            new EquationAccent(), new EquationBar(), new EquationBorderBox(), new EquationBox(), new EquationDelimiter(), new EquationRows(),
            new EquationFraction(), new EquationFunction(), new EquationGroupCharacter(), new EquationLowerLimit(), new EquationUpperLimit(),
            new EquationMatrix(1, 1), new EquationNary(), new EquationPhantom(), new EquationRadical(), new EquationPreSubSuperscript(),
            new EquationSubscript(), new EquationSuperscript(), new EquationSubSuperscript(),
        ];

        Assert.HasCount(19, structures, "The 19 structures of FR-MTH-003.");
        foreach (EquationNode structure in structures)
        {
            string kind = structure.GetType().Name;
            Assert.IsNull(structure.ControlPropertiesOrNull, kind + " creates none before they are read.");

            RunProperties properties = structure.ControlProperties!;

            Assert.IsNotNull(properties, kind);
            Assert.AreSame(structure, properties.Parent, kind);
            Assert.AreSame(properties, structure.ControlProperties, kind);
            properties.Italic = true;
            properties.Latin = new TextFont("Cambria Math");
            Assert.IsTrue(structure.ControlProperties!.Italic, kind);
        }
    }

    [TestMethod]
    public void ControlProperties_FromSeveralThreads_AreOneObject()
    {
        var fraction = new EquationFraction();

        var seen = new RunProperties?[16];
        Parallel.For(0, seen.Length, i => seen[i] = fraction.ControlProperties);

        Assert.IsTrue(seen.All(properties => ReferenceEquals(properties, seen[0])));
        Assert.AreSame(seen[0], fraction.ControlProperties);
        Assert.AreSame(fraction, seen[0]!.Parent);
    }

    // ---- Clone (FR-MTH-009) ----

    [TestMethod]
    public void Clone_CopiesTextPropertiesDrawingPropertiesAndPreservedContent()
    {
        var run = new EquationRun("\U0001D465", new RunProperties { Italic = true, Latin = new TextFont("STIX Two Math") });
        run.Properties.Literal = true;
        run.Properties.Script = EquationScript.Script;
        run.Properties.Style = MathStyle.Bold;
        run.Properties.Break = new EquationBreak(4);
        run.Properties.IsAlignmentPoint = true;
        run.Properties.SetScriptFromToken("odd");
        run.Preserved.Add(Payload("keepRun"));
        run.Properties.Preserved.Add(Payload("keepProps"));
        run.DrawingProperties!.Preserved.Add(Payload("keepDrawing"));

        EquationRun copy = run.Clone();

        Assert.AreNotSame(run, copy);
        Assert.IsNull(copy.Parent);
        Assert.AreEqual("\U0001D465", copy.Text);
        Assert.AreNotSame(run.Properties, copy.Properties);
        Assert.AreSame(copy, copy.Properties.Parent);
        Assert.IsTrue(copy.Properties.Literal);
        Assert.AreEqual(EquationScript.Unknown, copy.Properties.Script);
        Assert.AreEqual("odd", copy.Properties.ScriptToken);
        Assert.AreEqual(MathStyle.Bold, copy.Properties.Style);
        Assert.AreEqual(4, copy.Properties.Break!.AlignAt);
        Assert.IsTrue(copy.Properties.IsAlignmentPoint);
        Assert.AreNotSame(run.DrawingProperties, copy.DrawingProperties);
        Assert.AreSame(copy, copy.DrawingProperties!.Parent);
        Assert.AreEqual("STIX Two Math", copy.DrawingProperties.Latin!.Typeface);
        Assert.IsTrue(copy.DrawingProperties.Italic);
        Assert.AreEqual(1, copy.Preserved.Count);
        Assert.AreEqual(1, copy.Properties.Preserved.Count);
        Assert.AreEqual(1, copy.DrawingProperties.Preserved.Count);
        Assert.AreSame(run.Preserved[0], copy.Preserved[0], "Payloads are immutable, so the copy shares them.");

        copy.Text = "y";
        copy.Properties.Literal = false;
        copy.DrawingProperties.Italic = false;
        Assert.AreEqual("\U0001D465", run.Text);
        Assert.IsTrue(run.Properties.Literal);
        Assert.IsTrue(run.DrawingProperties!.Italic);
    }

    [TestMethod]
    public void Clone_OfARunWithoutDrawingProperties_HasNone()
    {
        var run = EquationRun.CreateFromFile("x", null);

        EquationRun copy = run.Clone();

        Assert.IsNull(copy.DrawingProperties, "A copy does not add the Cambria Math font that the original never declared.");
    }

    [TestMethod]
    public void Clone_OfAnAttachedRun_IsDetached()
    {
        (Presentation _, TextBody _, EquationZone zone) = NewAttachedZone();
        var run = new EquationRun("x");
        zone.Add(run);

        EquationRun copy = run.Clone();

        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Presentation);
        Assert.IsNull(copy.DrawingProperties!.Presentation);
        zone.Add(copy);
        Assert.AreSame(zone, copy.Parent);
        Assert.HasCount(2, zone.Nodes);
    }

    [TestMethod]
    public void Run_IsOwnedByOneZoneOrArgument()
    {
        var run = new EquationRun("x");
        var fraction = new EquationFraction();
        fraction.Numerator.Add(run);

        Assert.ThrowsExactly<InvalidOperationException>(() => new EquationZone().Add(run));
        Assert.AreSame(fraction.Numerator, run.Parent);
        Assert.AreSame(run, fraction.Numerator.Nodes[0]);
    }
}
