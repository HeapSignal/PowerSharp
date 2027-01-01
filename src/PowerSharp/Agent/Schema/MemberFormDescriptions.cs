// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.AgentInterface.Operations.Layouts;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// What the members take whose type alone does not say it: those that accept several kinds of JSON, and texts with a fixed vocabulary that the
/// operation checks itself. An agent has only the schema, so the forms are in the description there (FR-AIX-030, FR-AIX-090).
/// </summary>
internal static class MemberFormDescriptions
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        string types = string.Join(
            ", ",
            Enum.GetValues<ChartVariant>().Where(static one => one is not (ChartVariant.Combination or ChartVariant.Unknown)).Select(static one => CamelCase(one.ToString())));
        SchemaConstraint[] constraints =
        [
            Form(typeof(AddChartOperation), "type", "auto for the first recommendation that fits the data, or one of: " + types + "."),
            Form(typeof(AddChartDataJson), "categories", "The categories: a list of texts or numbers, or one list per level, from the axis outwards."),
            Form(typeof(AddChartOperation), "title", "A text, null for no title, or auto."),
            Form(typeof(AddChartOperation), "legend", "right, left, top, bottom, topRight or none."),
            Form(typeof(AddChartOperation), "palette", "The name of a color palette, such as Colorful, Monochrome1, Grayscale or Accessible1; an unknown name is answered with the names."),
            Form(typeof(AddChartOperation), "csv", "CSV text with a header row, the categories in the first column and one series per further column."),
            Form(typeof(AddChartOperation), "tableRef", "The ref of a table whose first row names the series and whose first column holds the categories."),
            Form(typeof(ChartJsonSourceJson), "value", "The data: an array of objects, or an object of arrays."),
            Form(typeof(ChartSeriesDataJson), "type", "A chart type as in addChart, such as line, for a combination."),
            Form(typeof(AddSeriesOperation), "type", "A chart type as in addChart, such as line, for a combination."),
            Form(typeof(SetSeriesTypeOperation), "type", "A chart type as in addChart that can be combined with the other series, such as line."),
            Form(typeof(SetChartTypeOperation), "type", "A chart type as in addChart, such as clusteredColumn."),
            Form(typeof(SetChartStyleOperation), "palette", "The name of a color palette, such as Colorful, Monochrome1, Grayscale or Accessible1; an unknown name is answered with the names."),
            Form(typeof(SetChartDataOperation), "categories", "The categories: a list of texts or numbers, or one list per level, from the axis outwards."),
            Form(typeof(SetChartDataOperation), "csv", "CSV text with a header row, the categories in the first column and one series per further column."),
            Form(typeof(SetChartDataOperation), "tableRef", "The ref of a table whose first row names the series and whose first column holds the categories."),
            Form(typeof(ChartSeriesUpdateJson), "series", "The series: its position from 0, or its name."),
            Form(typeof(ChartBinningJson), "underflow", "Values up to this limit share a bin: none, auto or a number."),
            Form(typeof(ChartBinningJson), "overflow", "Values above this limit share a bin: none, auto or a number."),
            Form(typeof(SetAxisOperation), "title", "A text, or null to remove the title."),
            Form(typeof(SetAxisOperation), "min", "A number, or auto."),
            Form(typeof(SetAxisOperation), "max", "A number, or auto."),
            Form(typeof(SetAxisOperation), "majorUnit", "A number above 0, or auto."),
            Form(typeof(SetAxisOperation), "minorUnit", "A number above 0, or auto."),
            Form(typeof(SetAxisOperation), "logBase", "A number from 2 to 1000, or null for a linear axis."),
            Form(typeof(SetAxisOperation), "crosses", "Where the other axis crosses: autoZero, max, min or a number."),
            Form(typeof(SetAxisOperation), "displayUnits", "none, hundreds, thousands, tenThousands, hundredThousands, millions, tenMillions, hundredMillions, billions, trillions, percentage, or a number above 0."),
            Form(typeof(SetAxisOperation), "tickLabelSkip", "A label for every how many categories: a whole number from 1, or auto."),
            Form(typeof(SetAxisOperation), "tickMarkSkip", "A tick mark for every how many categories: a whole number from 1, or auto."),
            Form(typeof(SetAxisOperation), "categoryType", "text, date or auto."),
            Form(typeof(SetChartTitleOperation), "text", "A text, a list of runs { text, bold, italic, ... }, auto, or null to remove the title."),
            Form(typeof(SetDataLabelsOperation), "text", "The label of one point: a text or a list of runs { text, bold, italic, ... }."),
            Form(typeof(SetDataLabelsOperation), "valueFromCellsRange", "The cells whose texts the labels of a series show, such as Sheet1!$D$2:$D$5."),
            Form(typeof(SetChartLayoutOperation), "layout", "auto, or { x, y, width, height, xMode, yMode, widthMode, heightMode, target } in fractions of the chart; a mode is factor (the usual one) or edge, and mode gives it for all four; target is inner or outer, for the plot area only."),
            Form(typeof(SetChartLinesOperation), "dropLines", "true, false, or a line as in setLine."),
            Form(typeof(SetChartLinesOperation), "highLowLines", "true, false, or a line as in setLine."),
            Form(typeof(SetChartLinesOperation), "seriesLines", "true, false, or a line as in setLine."),
            Form(typeof(SetView3DOperation), "heightPercent", "The height in percent of the width, 5 to 500, or auto."),
            Form(typeof(AddZoomOperation), "target", "The ref of a slide or of a section; for a summary zoom a list of refs of sections."),
            Form(typeof(SetInkBrushOperation), "trace", "The position of the stroke from 0, or all, which is the default."),
            Form(typeof(SetAnimationOperation), "trigger", "onClick (the default), withPrevious, afterPrevious, { onShapeClick: ref } or { onBookmark: { media: ref, name } }; also { shape: ref, bookmark: name } as a view shows it."),
            Form(typeof(SetAnimationOperation), "position", "The place in the sequence: an index from 0, or end."),
            Form(typeof(SetAnimationOperation), "textBuild", "whole, allParagraphs or byLevel."),
            Form(typeof(SetAnimationOperation), "textUnit", "element, word or letter."),
            Form(typeof(SetAnimationOperation), "chartBuild", "asOne, bySeries, byCategory, bySeriesElement or byCategoryElement."),
            Form(typeof(SetAnimationOperation), "smartArtBuild", "asOne, allAtOnce, oneByOne, levelOneByOne or levelAtOnce."),
            Form(typeof(AfterAnimationJson), "kind", "none, dim (needs color), hideAfter or hideOnNextClick."),
            Form(typeof(SetTextBuildOperation), "build", "whole, allParagraphs or byLevel."),
            Form(typeof(SetTextBuildOperation), "unit", "element, word or letter."),
            Form(typeof(SetAnimationTimingOperation), "trigger", "onClick, withPrevious or afterPrevious."),
            Form(typeof(SetAnimationTimingOperation), "restart", "always, whenNotActive or never."),
            Form(typeof(MoveAnimationOperation), "trigger", "onClick, withPrevious or afterPrevious."),
            Form(typeof(MoveAnimationOperation), "toSequence", "main, or interactive: and the index of the sequence; left out, the effect stays in its sequence."),
            Form(typeof(SetMotionPathOperation), "path", "{ preset, direction } or { segments: [ { cmd, points: [ { x, y } ] } ] }; the points are fractions of the slide."),
            Form(typeof(SetMotionPathOperation), "trigger", "The trigger of a new effect, as in setAnimation."),
            Form(typeof(SetMotionPathOperation), "editMode", "relative or fixed."),
            Form(typeof(SetMotionPathOperation), "origin", "parent or layout."),
            Form(typeof(BehaviorJson), "kind", "animate, color, effect, motion, rotation, scale, set or command."),
            Form(typeof(BehaviorJson), "transition", "For effect: in, out or none."),
            Form(typeof(BehaviorJson), "filter", "For effect: a filter such as fade or wipe(left)."),
            Form(typeof(BehaviorJson), "commandType", "For command: call, event or verb."),
            Form(typeof(SetTransitionOperation), "speed", "slow, medium or fast."),
            Form(typeof(AnimateIntentOperation), "pacing", "onClick or auto."),
            Form(typeof(ClearAnimationsOperation), "scope", "all (the default), main or interactive."),
            Form(typeof(AddSmartArtOperation), "layout", "The name of a layout such as BasicProcess or OrganizationChart, or auto for the recommended one; BasicBlockList when left out."),
            Form(typeof(AddSmartArtOperation), "colorStyle", "The name of a color style; an unknown name is answered with the names."),
            Form(typeof(AddSmartArtOperation), "quickStyle", "The name of a quick style; an unknown name is answered with the names."),
            Form(typeof(AddSmartArtOperation), "outline", "The nodes as nested list text, one line per node, in place of nodes."),
            Form(typeof(ConvertTextToSmartArtOperation), "layout", "The name of a layout such as BasicProcess; auto, the recommended one, when left out."),
            Form(typeof(ConvertTextToSmartArtOperation), "colorStyle", "The name of a color style; an unknown name is answered with the names."),
            Form(typeof(ConvertTextToSmartArtOperation), "quickStyle", "The name of a quick style; an unknown name is answered with the names."),
            Form(typeof(SetSmartArtLayoutOperation), "layout", "The name of a layout such as BasicProcess, or auto for the recommended one."),
            Form(typeof(SetSmartArtStyleOperation), "colorStyle", "The name of a color style; an unknown name is answered with the names."),
            Form(typeof(SetSmartArtStyleOperation), "quickStyle", "The name of a quick style; an unknown name is answered with the names."),
            Form(typeof(SetSmartArtNodeFormatOperation), "shape", "primary (the default), all, or the presentation name of a shape of the node."),
            Form(typeof(CellFormatSpecJson), "vertical", "The direction of the text: horz, vert, vert270, wordArtVert, eaVert, mongolianVert or wordArtVertRtl."),
            Form(typeof(MarkTextOperation), "scopes", "slides (the default), notes, layouts, masters, notesMaster, handoutMaster."),
            Form(typeof(AddLayoutOperation), "type", "A layout type such as title, obj, twoObj, secHead, titleOnly or blank."),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Form(Type type, string member, string description)
    {
        return new(type, member, "{ \"description\": \"" + description + "\" }");
    }

    private static string CamelCase(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
