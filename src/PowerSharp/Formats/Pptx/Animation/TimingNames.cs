// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml.Linq;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>The names of the elements that the readers of the timing tree look for, in the namespace of PresentationML. A name is looked up in a table when it is made from its text, which takes longer than the reading of an element.</summary>
internal static class TimingNames
{
    public static readonly XName AnimMotion = TimingXml.P + "animMotion";
    public static readonly XName AttrName = TimingXml.P + "attrName";
    public static readonly XName BldSub = TimingXml.P + "bldSub";
    public static readonly XName By = TimingXml.P + "by";
    public static readonly XName CharRg = TimingXml.P + "charRg";
    public static readonly XName ClrVal = TimingXml.P + "clrVal";
    public static readonly XName Cond = TimingXml.P + "cond";
    public static readonly XName EndCondLst = TimingXml.P + "endCondLst";
    public static readonly XName EndSync = TimingXml.P + "endSync";
    public static readonly XName From = TimingXml.P + "from";
    public static readonly XName Hsl = TimingXml.P + "hsl";
    public static readonly XName Iterate = TimingXml.P + "iterate";
    public static readonly XName NextCondLst = TimingXml.P + "nextCondLst";
    public static readonly XName Par = TimingXml.P + "par";
    public static readonly XName PrevCondLst = TimingXml.P + "prevCondLst";
    public static readonly XName PRg = TimingXml.P + "pRg";
    public static readonly XName Progress = TimingXml.P + "progress";
    public static readonly XName RCtr = TimingXml.P + "rCtr";
    public static readonly XName Rgb = TimingXml.P + "rgb";
    public static readonly XName Rtn = TimingXml.P + "rtn";
    public static readonly XName SldTgt = TimingXml.P + "sldTgt";
    public static readonly XName StCondLst = TimingXml.P + "stCondLst";
    public static readonly XName Tav = TimingXml.P + "tav";
    public static readonly XName TmAbs = TimingXml.P + "tmAbs";
    public static readonly XName TmPct = TimingXml.P + "tmPct";
    public static readonly XName Tmpl = TimingXml.P + "tmpl";
    public static readonly XName Tn = TimingXml.P + "tn";
    public static readonly XName To = TimingXml.P + "to";
    public static readonly XName Val = TimingXml.P + "val";
}

/// <summary>The names of the attributes of the timing tree, which are in no namespace.</summary>
internal static class TimingAttributes
{
    public static readonly XName Accel = "accel";
    public static readonly XName Accumulate = "accumulate";
    public static readonly XName Additive = "additive";
    public static readonly XName AdvAuto = "advAuto";
    public static readonly XName AfterEffect = "afterEffect";
    public static readonly XName AnimBg = "animBg";
    public static readonly XName AutoRev = "autoRev";
    public static readonly XName AutoUpdateAnimBg = "autoUpdateAnimBg";
    public static readonly XName B = "b";
    public static readonly XName Backwards = "backwards";
    public static readonly XName Bld = "bld";
    public static readonly XName BldLvl = "bldLvl";
    public static readonly XName BldStep = "bldStep";
    public static readonly XName BmkName = "bmkName";
    public static readonly XName Build = "build";
    public static readonly XName BuiltIn = "builtIn";
    public static readonly XName By = "by";
    public static readonly XName Calcmode = "calcmode";
    public static readonly XName CategoryIdx = "categoryIdx";
    public static readonly XName ClrSpc = "clrSpc";
    public static readonly XName Cmd = "cmd";
    public static readonly XName Concurrent = "concurrent";
    public static readonly XName Decel = "decel";
    public static readonly XName Delay = "delay";
    public static readonly XName Dir = "dir";
    public static readonly XName Display = "display";
    public static readonly XName Dur = "dur";
    public static readonly XName End = "end";
    public static readonly XName Evt = "evt";
    public static readonly XName EvtFilter = "evtFilter";
    public static readonly XName Fill = "fill";
    public static readonly XName Filter = "filter";
    public static readonly XName Fmla = "fmla";
    public static readonly XName From = "from";
    public static readonly XName FullScrn = "fullScrn";
    public static readonly XName G = "g";
    public static readonly XName GrpId = "grpId";
    public static readonly XName H = "h";
    public static readonly XName Id = "id";
    public static readonly XName IsNarration = "isNarration";
    public static readonly XName L = "l";
    public static readonly XName Lvl = "lvl";
    public static readonly XName MasterRel = "masterRel";
    public static readonly XName Mute = "mute";
    public static readonly XName Name = "name";
    public static readonly XName NextAc = "nextAc";
    public static readonly XName NodePh = "nodePh";
    public static readonly XName NodeType = "nodeType";
    public static readonly XName NumSld = "numSld";
    public static readonly XName Origin = "origin";
    public static readonly XName Override = "override";
    public static readonly XName Path = "path";
    public static readonly XName PathEditMode = "pathEditMode";
    public static readonly XName PresetClass = "presetClass";
    public static readonly XName PresetID = "presetID";
    public static readonly XName PresetSubtype = "presetSubtype";
    public static readonly XName PrevAc = "prevAc";
    public static readonly XName PrLst = "prLst";
    public static readonly XName PtsTypes = "ptsTypes";
    public static readonly XName R = "r";
    public static readonly XName RAng = "rAng";
    public static readonly XName Rctx = "rctx";
    public static readonly XName RepeatCount = "repeatCount";
    public static readonly XName RepeatDur = "repeatDur";
    public static readonly XName Restart = "restart";
    public static readonly XName Rev = "rev";
    public static readonly XName S = "s";
    public static readonly XName SeriesIdx = "seriesIdx";
    public static readonly XName ShowWhenStopped = "showWhenStopped";
    public static readonly XName Spd = "spd";
    public static readonly XName Spid = "spid";
    public static readonly XName St = "st";
    public static readonly XName SyncBehavior = "syncBehavior";
    public static readonly XName Tm = "tm";
    public static readonly XName TmFilter = "tmFilter";
    public static readonly XName To = "to";
    public static readonly XName Transition = "transition";
    public static readonly XName Type = "type";
    public static readonly XName UiExpand = "uiExpand";
    public static readonly XName Val = "val";
    public static readonly XName ValueType = "valueType";
    public static readonly XName Vol = "vol";
    public static readonly XName X = "x";
    public static readonly XName XfrmType = "xfrmType";
    public static readonly XName Y = "y";
    public static readonly XName ZoomContents = "zoomContents";
}

/// <summary>
/// The attributes of time nodes and behaviors that an element has. Most of them stand on few elements, so that a reader asks once which ones there are, instead of looking for each of them.
/// </summary>
[Flags]
internal enum TimingAttributeSet : long
{
    /// <summary>None of them.</summary>
    None = 0,

    /// <summary>The attribute <c>id</c>.</summary>
    Id = 1L << 0,

    /// <summary>The attribute <c>presetID</c>.</summary>
    PresetId = 1L << 1,

    /// <summary>The attribute <c>presetClass</c>.</summary>
    PresetClass = 1L << 2,

    /// <summary>The attribute <c>presetSubtype</c>.</summary>
    PresetSubtype = 1L << 3,

    /// <summary>The attribute <c>dur</c>.</summary>
    Duration = 1L << 4,

    /// <summary>The attribute <c>repeatCount</c>.</summary>
    RepeatCount = 1L << 5,

    /// <summary>The attribute <c>repeatDur</c>.</summary>
    RepeatDuration = 1L << 6,

    /// <summary>The attribute <c>spd</c>.</summary>
    Speed = 1L << 7,

    /// <summary>The attribute <c>accel</c>.</summary>
    Accelerate = 1L << 8,

    /// <summary>The attribute <c>decel</c>.</summary>
    Decelerate = 1L << 9,

    /// <summary>The attribute <c>autoRev</c>.</summary>
    AutoReverse = 1L << 10,

    /// <summary>The attribute <c>restart</c>.</summary>
    Restart = 1L << 11,

    /// <summary>The attribute <c>fill</c>.</summary>
    Fill = 1L << 12,

    /// <summary>The attribute <c>syncBehavior</c>.</summary>
    SyncBehavior = 1L << 13,

    /// <summary>The attribute <c>tmFilter</c>.</summary>
    TimeFilter = 1L << 14,

    /// <summary>The attribute <c>evtFilter</c>.</summary>
    EventFilter = 1L << 15,

    /// <summary>The attribute <c>display</c>.</summary>
    Display = 1L << 16,

    /// <summary>The attribute <c>masterRel</c>.</summary>
    MasterRelation = 1L << 17,

    /// <summary>The attribute <c>bldLvl</c>.</summary>
    BuildLevel = 1L << 18,

    /// <summary>The attribute <c>grpId</c>.</summary>
    GroupId = 1L << 19,

    /// <summary>The attribute <c>afterEffect</c>.</summary>
    AfterEffect = 1L << 20,

    /// <summary>The attribute <c>nodeType</c>.</summary>
    NodeType = 1L << 21,

    /// <summary>The attribute <c>nodePh</c>.</summary>
    NodePlaceholder = 1L << 22,

    /// <summary>The attribute <c>additive</c>.</summary>
    Additive = 1L << 23,

    /// <summary>The attribute <c>accumulate</c>.</summary>
    Accumulate = 1L << 24,

    /// <summary>The attribute <c>xfrmType</c>.</summary>
    TransformType = 1L << 25,

    /// <summary>The attribute <c>override</c>.</summary>
    Override = 1L << 26,

    /// <summary>The attribute <c>from</c>.</summary>
    From = 1L << 27,

    /// <summary>The attribute <c>to</c>.</summary>
    To = 1L << 28,

    /// <summary>The attribute <c>by</c>.</summary>
    By = 1L << 29,

    /// <summary>The attribute <c>rctx</c>.</summary>
    RuntimeContext = 1L << 30,

    /// <summary>The attribute <c>calcmode</c>.</summary>
    CalcMode = 1L << 31,

    /// <summary>The attribute <c>valueType</c>.</summary>
    ValueType = 1L << 32,
}

/// <summary>The bits of <see cref="TimingAttributeSet"/>.</summary>
internal static class TimingAttributeSets
{
    /// <summary>Gets the bit of an attribute.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The bit, or <see cref="TimingAttributeSet.None"/> for another attribute.</returns>
    public static TimingAttributeSet Of(XName name)
    {
        return name.NamespaceName.Length > 0 ? TimingAttributeSet.None : name.LocalName switch
        {
            "id" => TimingAttributeSet.Id,
            "presetID" => TimingAttributeSet.PresetId,
            "presetClass" => TimingAttributeSet.PresetClass,
            "presetSubtype" => TimingAttributeSet.PresetSubtype,
            "dur" => TimingAttributeSet.Duration,
            "repeatCount" => TimingAttributeSet.RepeatCount,
            "repeatDur" => TimingAttributeSet.RepeatDuration,
            "spd" => TimingAttributeSet.Speed,
            "accel" => TimingAttributeSet.Accelerate,
            "decel" => TimingAttributeSet.Decelerate,
            "autoRev" => TimingAttributeSet.AutoReverse,
            "restart" => TimingAttributeSet.Restart,
            "fill" => TimingAttributeSet.Fill,
            "syncBehavior" => TimingAttributeSet.SyncBehavior,
            "tmFilter" => TimingAttributeSet.TimeFilter,
            "evtFilter" => TimingAttributeSet.EventFilter,
            "display" => TimingAttributeSet.Display,
            "masterRel" => TimingAttributeSet.MasterRelation,
            "bldLvl" => TimingAttributeSet.BuildLevel,
            "grpId" => TimingAttributeSet.GroupId,
            "afterEffect" => TimingAttributeSet.AfterEffect,
            "nodeType" => TimingAttributeSet.NodeType,
            "nodePh" => TimingAttributeSet.NodePlaceholder,
            "additive" => TimingAttributeSet.Additive,
            "accumulate" => TimingAttributeSet.Accumulate,
            "xfrmType" => TimingAttributeSet.TransformType,
            "override" => TimingAttributeSet.Override,
            "from" => TimingAttributeSet.From,
            "to" => TimingAttributeSet.To,
            "by" => TimingAttributeSet.By,
            "rctx" => TimingAttributeSet.RuntimeContext,
            "calcmode" => TimingAttributeSet.CalcMode,
            "valueType" => TimingAttributeSet.ValueType,
            _ => TimingAttributeSet.None,
        };
    }
}
