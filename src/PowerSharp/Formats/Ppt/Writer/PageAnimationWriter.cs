// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes what moves on the pages of a save: the transition, the extended timing with its hash, and the settings for PowerPoint 97 on the shapes (FR-PPT-327, FR-PPT-361).
/// </summary>
/// <param name="presentation">The presentation.</param>
/// <param name="options">The save options.</param>
/// <param name="objects">Takes the sounds.</param>
/// <param name="reporter">Receives the diagnostics.</param>
/// <param name="losses">Receives a sound that cannot be read.</param>
internal sealed class PageAnimationWriter(Presentation presentation, PptSaveOptions options, ExternalObjectWriter objects, DiagnosticsReporter reporter, PptWriteLosses losses)
{
    private const byte SettingsVersion = 1;

    private readonly Dictionary<PptPageEntry, Dictionary<Shape, byte[]>> _atoms = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<BlobId, byte[]> _sounds = [];

    /// <summary>Gets or sets the context of the save, which has the identifiers of the shapes.</summary>
    internal PptWriteContext? Context { get; set; }

    /// <summary>Tells whether a page has a timing that says something.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when the page has time nodes.</returns>
    internal static bool HasTiming(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PageAnimationMapper.TimingOf(page.Page) is { IsReadOnly: false, HasRoot: true };
    }

    /// <summary>Tells whether a page gets the records of an animation: when it has a timing, or when nobody has changed a page that had them in the file.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal bool HasRecords(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return HasTiming(page) || FindRecords(page) is { Records.Length: > 0 };
    }

    /// <summary>Gets the transition that a page declares.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The transition, or <see langword="null"/>.</returns>
    internal static SlideTransition? TransitionOf(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.Transition,
            SlideLayout layout => layout.Transition,
            SlideMaster master => master.Transition,
            _ => null,
        };
    }

    /// <summary>Writes the transition of a page into its show information.</summary>
    /// <param name="body">The body of the atom.</param>
    /// <param name="page">The page.</param>
    /// <returns><see langword="false"/> when the page has no transition.</returns>
    internal bool FillShowInfo(Span<byte> body, PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (TransitionOf(page.Page) is not { } transition)
        {
            return false;
        }

        TransitionWriter.Fill(body, transition, AddSound);
        if (presentation.PptRecords is { } records)
        {
            body[TransitionWriter.DirectionOffset] = records.FindDirection(page.Page, body[TransitionWriter.EffectOffset], body[TransitionWriter.DirectionOffset]);
        }

        return true;
    }

    /// <summary>Writes the settings for PowerPoint 97 of a shape.</summary>
    /// <param name="writer">The writer, in the client data of the shape.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The page.</param>
    internal void WriteShape(RecordWriter writer, Shape shape, PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (GetAtoms(page).TryGetValue(shape, out byte[]? atom))
        {
            writer.BeginContainer((ushort)RecordType.AnimationInfo);
            writer.WriteAtom((ushort)RecordType.AnimationInfoAtom, atom, SettingsVersion);
            writer.EndContainer();
        }
    }

    /// <summary>Writes the hash of the settings and the timing of a page.</summary>
    /// <param name="writer">The writer, in the <c>___PPT10</c> tag of the page.</param>
    /// <param name="page">The page.</param>
    internal void WriteTiming(RecordWriter writer, PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        PptTimingRecords? kept = FindRecords(page);
        if (kept is null && !HasTiming(page))
        {
            return;
        }

        if (kept is not null)
        {
            writer.WriteRecords(kept.Records);
            return;
        }

        SlideTiming timing = PageAnimationMapper.TimingOf(page.Page)!;
        byte[] records = ProgTagWriter.Capture(reporter, target => _ = ExtTimeNodeWriter.Write(target, timing, new Targets(this, page.Page)));
        if (records.Length == 0)
        {
            return;
        }

        writer.BeginAtom((ushort)RecordType.HashCodeAtom);
        writer.WriteUInt32(ComputeHash(page));
        writer.EndAtom();
        for (int at = 0; at < records.Length;)
        {
            int length = RecordHeader.Size + System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(records.AsSpan(at + sizeof(uint)));
            writer.WriteRecord(records.AsSpan(at, length));
            at += length;
        }
    }

    /// <summary>Writes the timing of a page once more as XML, with the hash of the settings that belong to it (FR-PPT-327).</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal void WriteRoundTrip(RecordWriter writer, PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        if (Context is { Plan.WritesRoundTripRecords: true } context && FindRecords(page) is null or { HasXml: true }
            && PageAnimationMapper.TimingOf(page.Page) is { } timing && (timing.IsReadOnly || timing.HasRoot) && RoundTripWriter.WriteTiming(writer, timing, page.Page, context))
        {
            SlideWriter.WriteNumber(writer, RecordType.RoundTripAnimationHashAtom12Atom, ComputeHash(page));
        }
    }

    /// <summary>Computes the hash over the settings of a page, which says that the timing belongs to them. PowerPoint counts sounds and movies without settings too.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The hash.</returns>
    internal uint ComputeHash(PptPageEntry page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Dictionary<Shape, byte[]> atoms = GetAtoms(page);
        var items = new List<(uint, ReadOnlyMemory<byte>)>();
        foreach (Shape shape in page.Page.Shapes.Descendants())
        {
            if (Context!.FileShapeIds.TryGetValue(shape, out uint id) && (atoms.TryGetValue(shape, out byte[]? atom) || (shape is MediaShape && Context.Stage.AddObject(shape) != 0)))
            {
                items.Add((id, atom ?? []));
            }
        }

        return RoundTripHashes.ComputeAnimationHash(items);
    }

    private Dictionary<Shape, byte[]> GetAtoms(PptPageEntry page)
    {
        if (!_atoms.TryGetValue(page, out Dictionary<Shape, byte[]>? atoms))
        {
            atoms = options.WriteLegacyAnimation && HasTiming(page)
                ? LegacyAnimationWriter.Create(
                    PageAnimationMapper.TimingOf(page.Page)!, page.Page.Shapes.FindById, AddSound, color => TextValueConverter.ToColor(color, page.Page.GetEffectiveTheme()),
                    frame => Context!.Stage.AddObject(frame) != 0)
                : [];
            if (FindRecords(page) is { } kept)
            {
                // Making the atoms has added their sounds, which have the identifiers of the file.
                atoms = [];
                foreach (AnimatedShape animated in kept.Shapes)
                {
                    if (animated.Atom is { } atom)
                    {
                        atoms[animated.Shape] = atom;
                    }
                }
            }

            _atoms.Add(page, atoms);
        }

        return atoms;
    }

    // The records name the shapes and the sounds of the file by their identifiers.
    private PptTimingRecords? FindRecords(PptPageEntry page)
    {
        if (!options.WriteLegacyAnimation || Context is not { Plan.WritesRoundTripRecords: true } context || presentation.PptRecords is not { } records || records.FindTiming(page.Page) is not { } kept)
        {
            return null;
        }

        foreach (Shape shape in page.Page.Shapes.Descendants())
        {
            if (records.FindShapeId(shape) is var id && id != 0 && context.FileShapeIds.TryGetValue(shape, out uint own) && own != id)
            {
                return null;
            }
        }

        return kept;
    }

    private uint AddSound(string? name, BlobId? sound)
    {
        if (sound is not { } id)
        {
            return 0;
        }

        if (!_sounds.TryGetValue(id, out byte[]? data))
        {
            using System.IO.Stream content = presentation.Blobs.Get(id).OpenRead();
            data = new byte[(int)content.Length];
            content.ReadExactly(data);
            _sounds.Add(id, data);
        }

        if (data.Length == 0)
        {
            // The data is damaged from its start.
            _ = losses.Report(
                DiagnosticDescriptors.ContentNotConvertible,
                ConversionLossKind.Dropped,
                LossSeverity.DataLoss,
                "sound.unreadable",
                "omitted: the sound cannot be read",
                arguments: [new KeyValuePair<string, string>("kind", "sound"), new KeyValuePair<string, string>("name", MessageText.Sanitize(name ?? string.Empty))],
                key: "sound.unreadable");
            return 0;
        }

        return objects.AddSound(name ?? string.Empty, data);
    }

    private sealed class Targets(PageAnimationWriter owner, SlideBase page) : ITimingTargets
    {
        public Shape? FindShape(uint id, out uint fileId)
        {
            fileId = 0;
            return page.Shapes.FindById(id) is { } shape && owner.Context!.FileShapeIds.TryGetValue(shape, out fileId) ? shape : null;
        }

        public uint AddSound(string? name, BlobId? sound)
        {
            return owner.AddSound(name, sound);
        }

        public Rgb24 Resolve(ColorSpec color)
        {
            return Quantization.ToRgb24(page.GetEffectiveTheme().Resolve(color));
        }

        // The conversion report has the losses; TimingLossRules plans them with the same writer.
        public void Lose(string part)
        {
        }
    }
}
