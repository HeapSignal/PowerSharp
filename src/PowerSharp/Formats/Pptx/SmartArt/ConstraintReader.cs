// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Packaging.Mce;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads <c>dgm:constrLst</c>, <c>dgm:ruleLst</c> and <c>dgm:varLst</c> (SR-SMA-059 to SR-SMA-061).</summary>
internal static class ConstraintReader
{
    public static ConstraintListElement ReadConstraints(DefinitionElementReader parent)
    {
        IReadOnlyList<Constraint>? cut = parent.CutConstraints();
        DefinitionElementReader element = parent.Child();
        var constraints = new List<Constraint>();
        element.Children(name =>
        {
            if (name != "constr")
            {
                return false;
            }

            constraints.Add(ReadConstraint(element));
            return true;
        });
        return cut is null
            ? new ConstraintListElement { Constraints = constraints, Preservation = element.Close() }
            : new ConstraintListElement { SharedConstraints = cut, Preservation = element.Close() };
    }

    public static RuleListElement ReadRules(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child();
        var rules = new List<Rule>();
        element.Children(name =>
        {
            if (name != "rule")
            {
                return false;
            }

            DefinitionElementReader rule = element.Child("type", "for", "forName", "ptType", "val", "fact", "max");
            ConstraintType type = rule.Token("type", ConstraintType.Unknown);
            ConstraintRelationship relationship = rule.Token("for", ConstraintRelationship.Self);
            string? forName = rule.Optional("forName");
            ElementTypeFilter pointType = rule.Token("ptType", ElementTypeFilter.All);
            double value = rule.Number("val", double.NaN);
            double factor = rule.Number("fact", double.NaN);
            double most = rule.Number("max", double.NaN);
            rule.Leaf();
            rules.Add(new Rule(type, relationship, forName, pointType, value, factor, most) { Preservation = rule.Close() });
            return true;
        });
        return new RuleListElement { Rules = rules, Preservation = element.Close() };
    }

    public static VariableListElement ReadVariables(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child();
        var variables = new LayoutVariables();
        element.Children(name =>
        {
            // A declared variable without val has the schema default. A second declaration of one is preserved.
            switch (name)
            {
                case "orgChart" when variables.OrgChart is null:
                    variables = variables with { OrgChart = Variable(element, static v => v.Boolean("val", false, "orgChart/val")) };
                    return true;
                case "chMax" when variables.ChildMax is null:
                    variables = variables with { ChildMax = Variable(element, static v => v.Integer("val", -1, "chMax/val")) };
                    return true;
                case "chPref" when variables.ChildPreferred is null:
                    variables = variables with { ChildPreferred = Variable(element, static v => v.Integer("val", -1, "chPref/val")) };
                    return true;
                case "bulletEnabled" when variables.BulletEnabled is null:
                    variables = variables with { BulletEnabled = Variable(element, static v => v.Boolean("val", false, "bulletEnabled/val")) };
                    return true;
                case "dir" when variables.Direction is null:
                    variables = variables with { Direction = Variable(element, static v => v.Token("val", LayoutDirection.Normal, "dir/val")) };
                    return true;
                case "hierBranch" when variables.HierarchyBranch is null:
                    variables = variables with { HierarchyBranch = Variable(element, static v => v.Token("val", OrgChartBranchStyle.Standard, "hierBranch/val")) };
                    return true;
                case "animOne" when variables.AnimateOne is null:
                    variables = variables with { AnimateOne = Variable(element, static v => v.Token("val", AnimateOne.One, "animOne/val")) };
                    return true;
                case "animLvl" when variables.AnimateLevel is null:
                    variables = variables with { AnimateLevel = Variable(element, static v => v.Token("val", AnimateLevel.None, "animLvl/val")) };
                    return true;
                case "resizeHandles" when variables.ResizeHandles is null:
                    variables = variables with { ResizeHandles = Variable(element, static v => v.Token("val", ResizeHandles.Relative, "resizeHandles/val")) };
                    return true;
                default:
                    return false;
            }
        });
        return new VariableListElement { Variables = variables, Preservation = element.Close() };
    }

    // A variable is an element with a val. It has no object of its own: what it keeps goes to the list, its raw value under name/val.
    private static T Variable<T>(DefinitionElementReader list, System.Func<DefinitionElementReader, T> read)
    {
        T value = read(list);
        list.Wrapped(list.Reader.LocalName, static _ => false, "val");
        return value;
    }

    private static Constraint ReadConstraint(DefinitionElementReader parent)
    {
        return TryReadPlain(parent) ?? ReadAnyConstraint(parent);
    }

    // Nearly every constraint has only attributes that the model expresses. They are read in one pass: a definition has thousands of them, and asking for eleven names
    // looks through the attributes eleven times (NFR-SMA-005). Null when something of the constraint has to be kept as it is written.
    private static Constraint? TryReadPlain(DefinitionElementReader parent)
    {
        if (!parent.Reader.IsEmptyElement || !parent.Recorder.KeepsNothingYet())
        {
            return null;
        }

        ConstraintType type = ConstraintType.Unknown;
        ConstraintRelationship relationship = ConstraintRelationship.Self;
        string? forName = null;
        ElementTypeFilter pointType = ElementTypeFilter.All;
        ConstraintType referenceType = ConstraintType.None;
        ConstraintRelationship referenceFor = ConstraintRelationship.Self;
        string? referenceForName = null;
        ElementTypeFilter referencePointType = ElementTypeFilter.All;
        BoolOperator comparison = BoolOperator.None;
        double value = 0;
        double factor = 1;
        bool isPlain = true;
        MceXmlReader view = parent.Reader.Mce;
        while (isPlain && view.MoveToNextAttribute())
        {
            isPlain = view.NamespaceURI.Length == 0
                && view.LocalName switch
                {
                    "type" => DefinitionElementReader.TryToken(view.Value, ref type),
                    "for" => DefinitionElementReader.TryToken(view.Value, ref relationship),
                    "forName" => parent.TryName(view.Value, ref forName),
                    "ptType" => DefinitionElementReader.TryToken(view.Value, ref pointType),
                    "refType" => DefinitionElementReader.TryToken(view.Value, ref referenceType),
                    "refFor" => DefinitionElementReader.TryToken(view.Value, ref referenceFor),
                    "refForName" => parent.TryName(view.Value, ref referenceForName),
                    "refPtType" => DefinitionElementReader.TryToken(view.Value, ref referencePointType),
                    "op" => DefinitionElementReader.TryToken(view.Value, ref comparison),
                    "val" => DefinitionElementReader.TryNumber(view.Value, ref value),
                    "fact" => DefinitionElementReader.TryNumber(view.Value, ref factor),
                    _ => false,
                };
        }

        _ = view.MoveToElement();
        return isPlain
            ? parent.Share(new Constraint(type, relationship, forName, pointType, referenceType, referenceFor, referenceForName, referencePointType, comparison, value, factor) { Preservation = DefinitionPreservation.None })
            : null;
    }

    private static Constraint ReadAnyConstraint(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child(
            "type", "for", "forName", "ptType", "refType", "refFor", "refForName", "refPtType", "op", "val", "fact");
        ConstraintType type = element.Token("type", ConstraintType.Unknown);
        ConstraintRelationship relationship = element.Token("for", ConstraintRelationship.Self);
        string? forName = element.Optional("forName");
        ElementTypeFilter pointType = element.Token("ptType", ElementTypeFilter.All);
        ConstraintType referenceType = element.Token("refType", ConstraintType.None);
        ConstraintRelationship referenceFor = element.Token("refFor", ConstraintRelationship.Self);
        string? referenceForName = element.Optional("refForName");
        ElementTypeFilter referencePointType = element.Token("refPtType", ElementTypeFilter.All);
        BoolOperator comparison = element.Token("op", BoolOperator.None);
        double value = element.Number("val", 0);
        double factor = element.Number("fact", 1);
        element.Leaf();
        DefinitionPreservation kept = element.Close();
        var constraint = new Constraint(type, relationship, forName, pointType, referenceType, referenceFor, referenceForName, referencePointType, comparison, value, factor) { Preservation = kept };
        return ReferenceEquals(kept, DefinitionPreservation.None) ? parent.Share(constraint) : constraint;
    }
}
