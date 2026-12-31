// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Lint.Shapes;

/// <summary>PSL0911: adjust values that the preset of a shape does not define.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-083")]
[Requirement("FR-SHP-450")]
public sealed class UnknownAdjustmentRuleTests
{
    [TestMethod]
    public void AnUnknownNameOfAShape_IsRemoved_AndTheOthersStay()
    {
        using var deck = new ShapeLintDeck();
        VectorShape shape = deck.Rectangle(100, 100);
        shape.Geometry = new PresetGeometry(PresetShape.RoundRectangle, [Guide("extra", 3), Guide("adj", 900_000)]);

        _ = deck.FixAndRecheck("PSL0911");

        GeometryGuide kept = ((PresetGeometry)shape.Geometry!).Adjustments.Single();
        Assert.AreEqual("adj", kept.Name);
        Assert.AreEqual("val 50000", kept.Formula.Text, "The preset limits the value to this one when it draws.");
    }

    [TestMethod]
    public void DefinedNames_AndALockedShape_HaveNoFix()
    {
        using var deck = new ShapeLintDeck();
        deck.Rectangle(100, 100).Geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 5);
        Assert.IsEmpty(deck.Findings("PSL0911"));

        VectorShape locked = deck.Rectangle(200, 100);
        locked.Geometry = new PresetGeometry(PresetShape.Rectangle, [Guide("adj", 5)]);
        locked.Locks = ShapeLockFlags.AdjustHandles;
        LintFinding finding = deck.Findings("PSL0911").Single();
        Assert.IsTrue(finding.SuggestedOps is null || finding.SuggestedOps.Count == 0);
    }

    private static GeometryGuide Guide(string name, long value)
    {
        return new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(value)));
    }
}
