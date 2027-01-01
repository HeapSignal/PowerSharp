// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads the nodes of the timing tree (SR-ANI-010 to SR-ANI-019, SR-ANI-110).</summary>
internal static class TimeNodeReader
{
    private const TimingAttributeSet PaceAttributes = TimingAttributeSet.RepeatCount | TimingAttributeSet.RepeatDuration | TimingAttributeSet.Speed | TimingAttributeSet.Accelerate
        | TimingAttributeSet.Decelerate | TimingAttributeSet.AutoReverse;

    private const TimingAttributeSet RareAttributes = TimingAttributeSet.SyncBehavior | TimingAttributeSet.TimeFilter | TimingAttributeSet.EventFilter | TimingAttributeSet.Display
        | TimingAttributeSet.MasterRelation | TimingAttributeSet.BuildLevel;

    /// <summary>Reads a node.</summary>
    /// <param name="element">The element. The node refers to it, so it is not changed any more.</param>
    /// <param name="context">The read. The depth of the tree is within its limits.</param>
    /// <param name="deep">Whether the child nodes are read too.</param>
    /// <returns>The node, or <see langword="null"/> when the element is no time node or lacks its <c>p:cTn</c>; the list keeps such an element.</returns>
    public static TimeNode? Read(TimingElement element, TimingReadContext context, bool deep = true)
    {
        if (!TimingXml.IsTimeNode(element.Name))
        {
            return null;
        }

        BehaviorNode? behavior = BehaviorReader.Create(element.Name.LocalName);
        bool isMedia = element.Name.LocalName is "audio" or "video";
        TimingElement? place = behavior is not null ? element.Element(TimingXml.CommonBehavior) : isMedia ? element.Element(TimingXml.CommonMedia) : element;
        if (place is not { } holder || holder.Element(TimingXml.CommonNode) is not { } common)
        {
            context.Report?.Invoke(DiagnosticDescriptors.TimingTreeIsNotCanonical, element.Name.LocalName);
            return null;
        }

        TimeNode node = behavior ?? element.Name.LocalName switch
        {
            "par" => new ParallelTimeNode(),
            "seq" => new SequenceTimeNode(),
            "excl" => new ExclusiveTimeNode(),
            "audio" => new MediaTimeNode(MediaNodeKind.Audio),
            _ => (TimeNode)new MediaTimeNode(MediaNodeKind.Video),
        };
        element.MarkItem();
        CommonChildren parts = FindChildren(common);
        ReadCommon(node.Timing, common, in parts, context);
        switch (node)
        {
            case BehaviorNode:
                BehaviorReader.Read(behavior!, element, holder, context);
                break;
            case SequenceTimeNode sequence:
                ReadSequence(sequence, element, context);
                break;
            case MediaTimeNode media:
                ReadMedia(media, element, holder, context);
                break;
            default:
                break;
        }

        // Not before, so that the values of the file do not count as changes.
        node.ReadSource = element;
        if (deep)
        {
            if (node.IsContainer && parts.Children is { } children)
            {
                ReadList(children, node.Children, context);
            }

            if (parts.SubNodes is { } subNodes)
            {
                ReadList(subNodes, node.SubNodes, context);
            }
        }

        return node;
    }

    private static void ReadList(TimingElement list, TimeNodeList nodes, TimingReadContext context)
    {
        foreach (TimingElement element in list.Elements())
        {
            if (Read(element, context) is { } node)
            {
                nodes.Add(node);
            }
        }
    }

    // How the time of the node runs.
    private static void ReadPace(CommonTimeNode timing, TimingElement element, TimingReadContext context)
    {
        timing.RepeatCount = context.Repeat(element, TimingAttributes.RepeatCount);
        timing.RepeatDuration = context.Time(element, TimingAttributes.RepeatDur);
        if (context.Percentage(element, TimingAttributes.Spd) is { } speed)
        {
            if (speed.Units == 0)
            {
                context.Invalid(element, TimingAttributes.Spd);
            }
            else
            {
                timing.Speed = speed;
            }
        }

        ReadEasing(timing, element, context);
        timing.AutoReverse = context.Boolean(element, TimingAttributes.AutoRev);
    }

    private static void ReadRare(CommonTimeNode timing, TimingElement element, TimingReadContext context)
    {
        if (context.Token(element, TimingAttributes.SyncBehavior) is { } sync)
        {
            timing.SetSyncBehaviorFromToken(sync);
        }

        timing.TimeFilter = TimingReadContext.Text(element, TimingAttributes.TmFilter);
        timing.EventFilter = TimingReadContext.Text(element, TimingAttributes.EvtFilter);
        timing.Display = context.Boolean(element, TimingAttributes.Display);
        if (context.Token(element, TimingAttributes.MasterRel) is { } relation)
        {
            timing.SetMasterRelationFromToken(relation);
        }

        timing.BuildLevel = context.Integer(element, TimingAttributes.BldLvl);
    }

    private static void ReadCommon(CommonTimeNode timing, TimingElement element, in CommonChildren children, TimingReadContext context)
    {
        TimingAttributeSet has = element.AttributeSet();
        if ((has & TimingAttributeSet.Id) != 0 && context.Unsigned(element, TimingAttributes.Id) is { } id)
        {
            timing.SetFileId(id);
        }

        if ((has & (TimingAttributeSet.PresetId | TimingAttributeSet.PresetClass | TimingAttributeSet.PresetSubtype)) != 0)
        {
            timing.PresetId = context.Integer(element, TimingAttributes.PresetID);
            if (context.Token(element, TimingAttributes.PresetClass) is { } presetClass)
            {
                timing.SetPresetClassFromToken(presetClass);
            }

            timing.PresetSubtype = context.Integer(element, TimingAttributes.PresetSubtype);
        }

        if ((has & TimingAttributeSet.Duration) != 0)
        {
            timing.Duration = context.Time(element, TimingAttributes.Dur);
        }

        if ((has & PaceAttributes) != 0)
        {
            ReadPace(timing, element, context);
        }

        if ((has & TimingAttributeSet.Restart) != 0 && context.Token(element, TimingAttributes.Restart) is { } restart)
        {
            timing.SetRestartFromToken(restart);
        }

        if ((has & TimingAttributeSet.Fill) != 0 && context.Token(element, TimingAttributes.Fill) is { } fill)
        {
            timing.SetFillFromToken(fill);
        }

        if ((has & RareAttributes) != 0)
        {
            ReadRare(timing, element, context);
        }

        if ((has & TimingAttributeSet.GroupId) != 0)
        {
            timing.GroupId = context.Unsigned(element, TimingAttributes.GrpId);
        }

        if ((has & TimingAttributeSet.AfterEffect) != 0)
        {
            timing.IsAfterEffect = context.Boolean(element, TimingAttributes.AfterEffect);
        }

        if ((has & TimingAttributeSet.NodeType) != 0 && context.Token(element, TimingAttributes.NodeType) is { } nodeType)
        {
            timing.SetNodeTypeFromToken(nodeType);
        }

        if ((has & TimingAttributeSet.NodePlaceholder) != 0)
        {
            timing.IsPlaceholderNode = context.Boolean(element, TimingAttributes.NodePh);
        }

        if (children.Start is { } start)
        {
            if (ConditionReader.ReadOnly(start, context) is { } only)
            {
                timing.SetReadStartCondition(only);
            }
            else
            {
                ConditionReader.ReadList(start, timing.StartConditions, context);
            }
        }

        if (children.End is { } end)
        {
            ConditionReader.ReadList(end, timing.EndConditions, context);
        }

        if (children.EndSync is { } endSync)
        {
            timing.EndSync = ConditionReader.Read(endSync, context);
        }

        if (children.Iterate is not null)
        {
            timing.Iterate = ConditionReader.ReadIteration(children.Iterate, context);
        }
    }

    // Finds the children of a p:cTn in one pass; of several with one name the first counts.
    private static CommonChildren FindChildren(TimingElement element)
    {
        CommonChildren found = default;
        for (TimingElement? next = element.FirstChild; next is { } child; next = child.Next)
        {
            XName name = child.Name;
            if (name == TimingNames.StCondLst)
            {
                found.Start ??= child;
            }
            else if (name == TimingXml.ChildList)
            {
                found.Children ??= child;
            }
            else if (name == TimingXml.SubNodeList)
            {
                found.SubNodes ??= child;
            }
            else if (name == TimingNames.EndCondLst)
            {
                found.End ??= child;
            }
            else if (name == TimingNames.EndSync)
            {
                found.EndSync ??= child;
            }
            else if (name == TimingNames.Iterate)
            {
                found.Iterate ??= child;
            }
        }

        return found;
    }

    // The two parts of the duration may not be longer than the whole; a file where they are is scaled down (PS2017).
    private static void ReadEasing(CommonTimeNode timing, TimingElement element, TimingReadContext context)
    {
        Ratio? accelerate = Fraction(TimingAttributes.Accel);
        Ratio? decelerate = Fraction(TimingAttributes.Decel);
        long sum = (long)(accelerate?.Units ?? 0) + (decelerate?.Units ?? 0);
        if (sum > Ratio.UnitsPerWhole)
        {
            context.Report?.Invoke(DiagnosticDescriptors.AccelDecelAbove100OnRead, "cTn");
            accelerate = new Ratio((int)((long)accelerate!.Value.Units * Ratio.UnitsPerWhole / sum));
            decelerate = new Ratio((int)((long)decelerate!.Value.Units * Ratio.UnitsPerWhole / sum));
        }

        timing.Accelerate = accelerate;
        timing.Decelerate = decelerate;

        Ratio? Fraction(XName name)
        {
            if (context.Percentage(element, name) is not { } value)
            {
                return null;
            }

            if (value.Units is >= 0 and <= Ratio.UnitsPerWhole)
            {
                return value;
            }

            context.Invalid(element, name);
            return null;
        }
    }

    private static void ReadSequence(SequenceTimeNode sequence, TimingElement element, TimingReadContext context)
    {
        sequence.Concurrent = context.Boolean(element, TimingAttributes.Concurrent);
        sequence.PreviousAction = context.Enum<PreviousAction>(element, TimingAttributes.PrevAc, TimeNodeWriter.PreviousActions);
        sequence.NextAction = context.Enum<NextAction>(element, TimingAttributes.NextAc, TimeNodeWriter.NextActions);
        if (element.Element(TimingNames.PrevCondLst) is { } previous)
        {
            ConditionReader.ReadList(previous, sequence.PreviousConditions, context);
        }

        if (element.Element(TimingNames.NextCondLst) is { } next)
        {
            ConditionReader.ReadList(next, sequence.NextConditions, context);
        }
    }

    private static void ReadMedia(MediaTimeNode media, TimingElement element, TimingElement common, TimingReadContext context)
    {
        if (media.Kind == MediaNodeKind.Audio)
        {
            media.IsNarration = context.Boolean(element, TimingAttributes.IsNarration);
        }
        else
        {
            media.FullScreen = context.Boolean(element, TimingAttributes.FullScrn);
        }

        if (context.Percentage(common, TimingAttributes.Vol) is { } volume)
        {
            if (volume.Units is >= 0 and <= Ratio.UnitsPerWhole)
            {
                media.Volume = volume;
            }
            else
            {
                context.Invalid(common, TimingAttributes.Vol);
            }
        }

        media.Mute = context.Boolean(common, TimingAttributes.Mute);
        if (context.Unsigned(common, TimingAttributes.NumSld) is { } slides)
        {
            if (slides > 0)
            {
                media.NumberOfSlides = slides;
            }
            else
            {
                context.Invalid(common, TimingAttributes.NumSld);
            }
        }

        media.ShowWhenStopped = context.Boolean(common, TimingAttributes.ShowWhenStopped);
        media.Target = TargetReader.Read(common.Element(TimingXml.Target), context);
    }

    private struct CommonChildren
    {
        public TimingElement? Start;
        public TimingElement? End;
        public TimingElement? EndSync;
        public TimingElement? Iterate;
        public TimingElement? Children;
        public TimingElement? SubNodes;
    }
}
