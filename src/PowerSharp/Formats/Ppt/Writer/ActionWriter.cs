// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the actions of shapes and texts as <c>InteractiveInfo</c> containers and the external hyperlinks that they name: the inverse of <c>InteractiveInfoMapper</c> and
/// <c>ExHyperlinkMapper</c> (spec 22, section 5.6, FR-PPT-326).
/// </summary>
/// <remarks>
/// <para>
/// <b>Links</b> to addresses, files, slides and slides of other presentations are external hyperlinks with an identifier; equal links share one. The jumps of a show, macros, programs, OLE
/// verbs, media and custom shows need none.
/// </para>
/// <para>
/// <b>What is lost:</b> the target frame, the history flag and the color source of a link, and the screen tip of an action that is no external hyperlink. An action that the model does not know
/// is reported with <c>PS0102</c>.
/// </para>
/// </remarks>
/// <param name="objects">Gives the identifiers of external hyperlinks and sounds.</param>
/// <param name="losses">Receives what the format has no action for.</param>
internal sealed class ActionWriter(ExternalObjectWriter objects, PptWriteLosses losses)
{
    private const ushort FriendlyNameInstance = 0;
    private const ushort TargetInstance = 1;
    private const ushort NameInstance = 2;
    private const ushort LocationInstance = 3;
    private const ushort ScreenTipInstance = 0;
    private const byte AnimatedFlag = 1;
    private const byte StopSoundFlag = 2;
    private const byte ShowReturnFlag = 4;
    private const string FileScheme = "file:///";

    private readonly Dictionary<(ExternalLink Link, uint FileId), uint> _ids = [];
    private readonly List<(uint Id, string ScreenTip, uint? Flags)> _screenTips = [];
    private readonly HashSet<uint> _kept = [];

    /// <summary>Gets or sets the pages of the file, which give the identifiers of slides.</summary>
    internal PptWriteContext? Context { get; set; }

    /// <summary>Writes the container of an action.</summary>
    /// <param name="writer">The writer, in the client data of a shape or the client text box.</param>
    /// <param name="link">The action.</param>
    /// <param name="isHover">Whether it acts when the pointer is over the object, and not at a click.</param>
    /// <returns><see langword="false"/> when the action does nothing or the format does not have it, and nothing was written.</returns>
    internal bool Write(RecordWriter writer, Hyperlink link, bool isHover)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(link);
        bool hasEffect = link.Sound is not null || link.EndSounds || link.FlashesOnClick;
        if (ToAction(link) is not { } action)
        {
            if (link.ActionType != LinkAction.NoAction)
            {
                _ = losses.Report(
                    DiagnosticDescriptors.ContentNotConvertible,
                    ConversionLossKind.Dropped,
                    LossSeverity.Major,
                    "action." + link.ActionType.ToString(),
                    "omitted: the format has no such action, or its target is not in the presentation",
                    arguments: [new KeyValuePair<string, string>("kind", "action"), new KeyValuePair<string, string>("name", MessageText.Sanitize(link.RawAction ?? link.ActionType.ToString()))],
                    key: "action");
            }

            if (!hasEffect)
            {
                return false;
            }

            action = new Action(PptAction.None);
        }

        writer.BeginContainer((ushort)RecordType.InteractiveInfo, isHover ? (ushort)1 : (ushort)0);
        writer.BeginAtom((ushort)RecordType.InteractiveInfoAtom);
        writer.WriteUInt32(link.Sound is { } sound ? objects.AddSound(sound.Name, sound.Data) : 0);
        PptLinkRecords? jump = action.Kind is PptAction.Jump or PptAction.CustomShow ? FindSource(link) : null;
        writer.WriteUInt32(action.External is { } external ? AddLink(external, link) : jump is { Id: not 0 } ? Keep(jump.Id) : 0);
        writer.WriteByte((byte)action.Kind);
        writer.WriteByte(action.Verb);
        writer.WriteByte(action.Jump);
        writer.WriteByte((byte)((link.FlashesOnClick ? AnimatedFlag : 0) | (link.EndSounds ? StopSoundFlag : 0) | (action.Returns ? ShowReturnFlag : 0)));
        writer.WriteByte((byte)(action is { LinkKind: PptLinkKind.CustomShow, Returns: false } ? PptLinkKind.Nil : jump?.Kind ?? action.LinkKind));
        writer.WriteByte(0);
        writer.WriteByte(0);
        writer.WriteByte(0);
        writer.EndAtom();
        if (action.Name is { } name)
        {
            ProgTagWriter.WriteString(writer, NameInstance, name);
        }

        writer.EndContainer();
        return true;
    }

    /// <summary>Writes the <c>ExHyperlink9Container</c> of each link that has a screen tip.</summary>
    /// <param name="writer">The writer, in the data of the <c>___PPT9</c> tag of the document.</param>
    internal void WriteScreenTips(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var records = new SortedDictionary<uint, Action<RecordWriter>>();
        foreach ((uint id, byte[] kept) in Context is { Plan.WritesRoundTripRecords: true } context ? context.Presentation.PptRecords?.GetUnusedLinkExtensions() ?? [] : [])
        {
            records[id] = target => target.WriteRecord(kept);
        }

        // An entry without a screen tip can have flags.
        foreach (uint id in _kept)
        {
            if (Context?.Presentation.PptRecords?.FindLinkExtension(id) is { } known)
            {
                records[id] = target => target.WriteRecord(known);
            }
        }

        foreach ((uint id, string screenTip, uint? flags) in _screenTips)
        {
            records[id] = target => WriteScreenTip(target, id, screenTip, flags);
        }

        foreach (Action<RecordWriter> write in records.Values)
        {
            write(writer);
        }
    }

    private static void WriteScreenTip(RecordWriter writer, uint id, string screenTip, uint? flags)
    {
        writer.BeginContainer((ushort)RecordType.ExternalHyperlink9);
        WriteId(writer, id);
        ProgTagWriter.WriteString(writer, ScreenTipInstance, screenTip);
        SlideWriter.WriteNumber(writer, RecordType.ExternalHyperlinkFlagsAtom, flags ?? 0);
        writer.EndContainer();
    }

    /// <summary>Gives the path that PowerPoint writes for a <c>file</c> address with a drive or a server, which the reader makes such an address of.</summary>
    /// <param name="address">The address or path.</param>
    /// <returns>The path; another address as it is.</returns>
    internal static string ToPath(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!address.StartsWith(FileScheme, StringComparison.OrdinalIgnoreCase))
        {
            return address;
        }

        string path = address[FileScheme.Length..];
        bool isDrive = path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
        return isDrive || path.StartsWith(@"\\", StringComparison.Ordinal) ? path : address;
    }

    /// <summary>Gives the path of a file as the file system has it: as <see cref="ToPath"/>, without the escapes of the address.</summary>
    /// <param name="address">The address or path.</param>
    /// <returns>The path; another address as it is.</returns>
    internal static string ToFilePath(string address)
    {
        string path = ToPath(address);
        return path.Length == address.Length ? path : HyperlinkUrl.UnescapeFilePath(path);
    }

    private static void WriteId(RecordWriter writer, uint id)
    {
        writer.BeginAtom((ushort)RecordType.ExternalHyperlinkAtom);
        writer.WriteUInt32(id);
        writer.EndAtom();
    }

    private static void WriteLink(RecordWriter writer, uint id, ExternalLink link)
    {
        writer.BeginContainer((ushort)RecordType.ExternalHyperlink);
        WriteId(writer, id);
        if (link.FriendlyName is { } name)
        {
            ProgTagWriter.WriteString(writer, FriendlyNameInstance, name);
        }

        if (link.Target is { } target)
        {
            ProgTagWriter.WriteString(writer, TargetInstance, target);
        }

        if (link.Location is { } location)
        {
            ProgTagWriter.WriteString(writer, LocationInstance, location);
        }

        writer.EndContainer();
    }

    private uint AddLink(ExternalLink link, Hyperlink owner)
    {
        // The file that was read can have more than one entry for the same target, and a text for people that is not the target.
        PptLinkRecords? source = FindSource(owner);
        if (source is not null && ((source.FriendlyName is not null && source.Address == PptLinkRecords.Join(link.Target, link.Location)) || IsSameSlide(source, link)))
        {
            link = link with { FriendlyName = source.FriendlyName, Target = source.Target, Location = source.Location };
        }

        if (!_ids.TryGetValue((link, source?.Id ?? 0), out uint id))
        {
            id = objects.Add((writer, own) => WriteLink(writer, own, link), owner);
            _ids.Add((link, source?.Id ?? 0), id);
            if (link.ScreenTip is { Length: > 0 } tip)
            {
                _screenTips.Add((id, tip, source?.ScreenTip == tip ? source.Flags : null));
            }
            else if (source?.Id == id && string.IsNullOrEmpty(source.ScreenTip))
            {
                _ = _kept.Add(id);
            }
        }

        return id;
    }

    private uint Keep(uint id)
    {
        _ = _kept.Add(id);
        return objects.Keep(id);
    }

    private PptLinkRecords? FindSource(Hyperlink link)
    {
        return Context is { Plan.WritesRoundTripRecords: true } context ? context.Presentation.PptRecords?.FindLink(link) : null;
    }

    // A slide without a title has a blank in its place in a file of PowerPoint, and its number in one of this library.
    private static bool IsSameSlide(PptLinkRecords source, ExternalLink link)
    {
        return source is { Target: null, Location: { } location } && link is { Target: null, Location: { } own }
            && location.Split(',', 3) is [var id, var number, var title] && string.IsNullOrWhiteSpace(title)
            && own == FormattableString.Invariant($"{id},{number},Slide {number}");
    }

    // The table of section 5.6 from the model to the file.
    private Action? ToAction(Hyperlink link)
    {
        switch (link.ActionType)
        {
            case LinkAction.NextSlide:
                return Jump(1);
            case LinkAction.PreviousSlide:
                return Jump(2);
            case LinkAction.FirstSlide:
                return Jump(3);
            case LinkAction.LastSlide:
                return Jump(4);
            case LinkAction.LastViewedSlide:
                return Jump(5);
            case LinkAction.EndShow:
                return Jump(6);
            case LinkAction.Url when link.Url is { Length: > 0 } url:
                return External(PptLinkKind.Url, url, url, link.Tooltip);
            case LinkAction.OpenFile when link.Path is { Length: > 0 } file:
                return ToFile(PptLinkKind.File, file, link.Tooltip);
            case LinkAction.OpenPresentation when link.Path is { Length: > 0 } path:
                return ToPresentation(link, path);
            case LinkAction.Slide when link.TargetSlide is { } slide && Context?.Plan.Find(slide) is { } page:
                string title = CleanTitle(slide.GetTitle()) is { Length: > 0 } text ? text : FormattableString.Invariant($"Slide {slide.Number}");
                return new Action(PptAction.Hyperlink)
                {
                    LinkKind = PptLinkKind.Slide,
                    External = new ExternalLink(title, null, FormattableString.Invariant($"{page.RecordId},{slide.Number},{title}"), link.Tooltip),
                };
            case LinkAction.CustomShow when link.TargetCustomShow is { Name: { Length: > 0 } show }:
                return new Action(PptAction.CustomShow) { LinkKind = PptLinkKind.CustomShow, Name = show, Returns = link.ReturnAfterCustomShow };
            case LinkAction.StartStopMedia:
                return new Action(PptAction.Media);
            case LinkAction.Macro when link.MacroName is { Length: > 0 } macro:
                return new Action(PptAction.Macro) { Name = macro };
            case LinkAction.Program when link.Path is { Length: > 0 } program:
                return new Action(PptAction.Program) { Name = ToFilePath(program) };
            case LinkAction.OleVerb when link.OleVerb is >= 0 and <= byte.MaxValue:
                return new Action(PptAction.Ole) { Verb = (byte)link.OleVerb.Value };
            default:
                return null;
        }
    }

    private static Action Jump(byte jump)
    {
        // The first four kinds of a link are these jumps too, and PowerPoint writes both.
        return new Action(PptAction.Jump) { Jump = jump, LinkKind = jump <= 4 ? (PptLinkKind)(jump - 1) : PptLinkKind.Nil };
    }

    // The file has the part behind the number sign by itself, and an address of this document has no other part.
    private static Action External(PptLinkKind kind, string address, string name, string? screenTip)
    {
        int mark = address.IndexOf('#', StringComparison.Ordinal);
        string? target = mark < 0 ? address : mark == 0 ? null : address[..mark];
        string? location = mark < 0 || mark == address.Length - 1 ? null : address[(mark + 1)..];
        return new Action(PptAction.Hyperlink) { LinkKind = kind, External = new ExternalLink(name, target ?? (location is null ? address : null), location, screenTip) };
    }

    // The number sign separates the parts of the address, so the escapes of a file name go after it is split.
    private static Action ToFile(PptLinkKind kind, string address, string? screenTip)
    {
        Action action = External(kind, address, address, screenTip);
        ExternalLink external = action.External!;
        string? target = external.Target is null ? null : ToFilePath(external.Target);
        string name = target is null ? address : external.Location is null ? target : target + "#" + external.Location;
        return action with { External = external with { FriendlyName = name, Target = target } };
    }

    private static Action ToPresentation(Hyperlink link, string path)
    {
        Action action = ToFile(PptLinkKind.Presentation, path, link.Tooltip);

        // A link without a slide opens the first one, which the reader states as a number.
        if (action.External is { Location: null } external && link.SlideIndexInTarget is { } number && (number != 1 || !string.IsNullOrEmpty(link.SlideTitleInTarget)))
        {
            // Nobody knows the identifier of the slide, so the number counts.
            string title = CleanTitle(link.SlideTitleInTarget) is { Length: > 0 } text ? text : FormattableString.Invariant($"Slide {number}");
            return action with { External = external with { Location = FormattableString.Invariant($"-1,{number},{title}") } };
        }

        return action;
    }

    private static string CleanTitle(string? title)
    {
        return title is null ? string.Empty : MessageText.Sanitize(title).Trim();
    }

    private readonly struct Action(PptAction kind)
    {
        public PptAction Kind { get; } = kind;

        internal PptLinkKind LinkKind { get; init; } = PptLinkKind.Nil;

        internal byte Jump { get; init; }

        internal byte Verb { get; init; }

        internal bool Returns { get; init; }

        internal string? Name { get; init; }

        internal ExternalLink? External { get; init; }
    }

    private sealed record ExternalLink(string? FriendlyName, string? Target, string? Location, string? ScreenTip);
}
