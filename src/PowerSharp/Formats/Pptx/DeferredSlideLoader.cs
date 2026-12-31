// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx;

/// <summary>A slide whose part was not read at the load, with what the load knows about it.</summary>
/// <param name="loader">What reads the slide.</param>
/// <param name="slide">The slide.</param>
/// <param name="part">The part of the slide.</param>
/// <param name="notesPart">The part of its notes slide, or <see langword="null"/>.</param>
/// <param name="commentParts">The parts of its comments.</param>
/// <param name="number">The number that the slide had when the presentation was loaded, which the number fields of its part show.</param>
internal sealed class DeferredSlide(DeferredSlideLoader loader, Slide slide, PartGraphNode part, PartGraphNode? notesPart, IReadOnlyList<PartGraphNode> commentParts, int number) : DeferredContent
{
    private readonly bool _hasThemeOverride = Parts.CommonSlideDataMapper.FindRelated(part, PartKind.ThemeOverride) is not null;

    /// <summary>Gets the slide.</summary>
    public Slide Slide { get; } = slide;

    /// <summary>Gets the part of the slide.</summary>
    public PartGraphNode Part { get; } = part;

    /// <summary>Gets the part of the notes slide, which is read with the slide, or <see langword="null"/>.</summary>
    public PartGraphNode? NotesPart { get; } = notesPart;

    /// <summary>Gets the parts of the comments, which are read with the slide.</summary>
    public IReadOnlyList<PartGraphNode> CommentParts { get; } = commentParts;

    /// <summary>Gets the number that the slide had when the presentation was loaded.</summary>
    public int Number { get; } = number;

    /// <summary>Gets or sets the failure of the read, which every later access throws again.</summary>
    internal ExceptionDispatchInfo? Failure { get; set; }

    /// <inheritdoc/>
    internal override bool Has(DeferredContentKind kind)
    {
        return kind switch
        {
            DeferredContentKind.Comments => CommentParts.Count > 0,
            DeferredContentKind.Notes => NotesPart is not null,
            DeferredContentKind.ThemeOverride => _hasThemeOverride,
            _ => true,
        };
    }

    /// <inheritdoc/>
    internal override void Load()
    {
        loader.Load(this);
    }
}

/// <summary>
/// Reads the slides of a presentation that was loaded with <see cref="LoadOptions.DeferSlideParsing"/>, each at the first access to its content (spec 21 FR-PPTX-035, D-179,
/// T21.21.02). It is the only place where a deferred slide is read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who calls.</b> The slide, in the getters and setters of its content (<see cref="DeferredContent"/>). What counts or lists something that slides contribute when they are read,
/// such as the images and the preserved content of a presentation, calls <see cref="LoadAll"/> before it looks, and before it takes a lock of its own.
/// </para>
/// <para>
/// <b>Threads.</b> One slide is read at a time. A second thread that asks for a slide waits, and finds it complete. The thread that reads a slide gets no other slide read on the way:
/// it sees the rest of the presentation as it is, like the load of a presentation does.
/// </para>
/// <para>
/// <b>No change.</b> The read is silent (<see cref="PresentationVersion.BeginSilence"/>): the version, the history, the open transaction and the list of changed parts do not see it.
/// </para>
/// <para>
/// <b>Failures.</b> A slide that could not be read stays deferred and throws the same failure at every access, so that nobody sees half of it; its part can still be saved as it is.
/// A slide whose part is not well-formed XML has no content when the policy of the load repairs damage; it is still saved as it was read until it is edited (<see cref="Damaged"/>).
/// </para>
/// </remarks>
internal sealed class DeferredSlideLoader
{
    private readonly Presentation _presentation;
    private readonly Func<DeferredSlide, bool> _read;
    private readonly Lock _gate = new();

    // The slides that wait, in the order of the slide list of the document. Guarded by _gate after the load.
    private readonly List<DeferredSlide> _waiting = [];
    private readonly List<DeferredSlide> _damaged = [];
    private bool _isReading;
    private bool _isSaving;
    private bool _hasZoomsRead;
    private int _count;
    private int _readCount;

    /// <summary>Initializes the loader.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="read">Reads a slide; returns <see langword="false"/> when its part is damaged and the damage was repaired by leaving the content out.</param>
    public DeferredSlideLoader(Presentation presentation, Func<DeferredSlide, bool> read)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(read);
        _presentation = presentation;
        _read = read;
    }

    /// <summary>Gets how many slides wait.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Gets how many slides were read, successfully or not.</summary>
    public int ReadCount => Volatile.Read(ref _readCount);

    /// <summary>Gets the slides that wait. Only a save looks at it (<see cref="RunSave"/>).</summary>
    public IReadOnlyList<DeferredSlide> Waiting => _waiting;

    /// <summary>Gets the slides that have no content because their part is damaged. Only a save looks at it (<see cref="RunSave"/>).</summary>
    public IReadOnlyList<DeferredSlide> Damaged => _damaged;

    /// <summary>
    /// Runs a save. The save works with the slides that wait, and they must go on waiting until it ends, so no other thread reads one in the meantime.
    /// </summary>
    /// <param name="save">The save.</param>
    public void RunSave(Action save)
    {
        ArgumentNullException.ThrowIfNull(save);
        lock (_gate)
        {
            bool isNested = _isSaving;
            _isSaving = true;
            try
            {
                save();
            }
            finally
            {
                _isSaving = isNested;
            }
        }
    }

    /// <summary>Adds a slide during the load.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="part">Its part.</param>
    /// <param name="notesPart">The part of its notes, or <see langword="null"/>.</param>
    /// <param name="commentParts">The parts of its comments.</param>
    /// <param name="isHidden">Whether the slide is hidden.</param>
    public void Add(Slide slide, PartGraphNode part, PartGraphNode? notesPart, IReadOnlyList<PartGraphNode> commentParts, bool isHidden)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(commentParts);
        var deferred = new DeferredSlide(this, slide, part, notesPart, commentParts, slide.Number);
        _waiting.Add(deferred);
        _count = _waiting.Count;
        slide.Defer(deferred, isHidden);
    }

    /// <summary>Reads a slide, unless it was read or this thread is reading one.</summary>
    /// <param name="deferred">The slide.</param>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="PowerSharpException">The slide cannot be read with the options of the load.</exception>
    public void Load(DeferredSlide deferred)
    {
        ArgumentNullException.ThrowIfNull(deferred);
        lock (_gate)
        {
            if (_isReading || !deferred.Slide.IsDeferred)
            {
                return;
            }

            deferred.Failure?.Throw();
            ObjectDisposedException.ThrowIf(_presentation.IsDisposed, _presentation);
            PresentationVersion stamp = _presentation.VersionStamp;
            _isReading = true;
            _readCount++;
            stamp.BeginSilence();
            try
            {
                if (!_read(deferred))
                {
                    deferred.Slide.ClearContent();
                    _damaged.Add(deferred);
                }

                _ = _waiting.Remove(deferred);
                Volatile.Write(ref _count, _waiting.Count);
                deferred.Slide.CompleteDeferred();
            }
            catch (Exception exception)
            {
                deferred.Failure = ExceptionDispatchInfo.Capture(exception);
                throw;
            }
            finally
            {
                stamp.EndSilence();
                _isReading = false;
            }
        }
    }

    /// <summary>Reads every slide that waits.</summary>
    public void LoadAll()
    {
        if (Count > 0)
        {
            _ = LoadWhere(static _ => true);
        }
    }

    /// <summary>Reads a slide that leaves the presentation, and the slides that link to it, as far as they can be read.</summary>
    /// <param name="slide">The slide, which is still in the presentation.</param>
    public void LoadBeforeRemoval(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (Count > 0 && _presentation.SourcePackage!.Content.Tracker!.TryGetSourcePart(slide, out PartName part))
        {
            _ = TryLoadWhere(deferred => ReferenceEquals(deferred.Slide, slide) || LeadsTo(deferred.Part, part) || (deferred.NotesPart is { } notes && LeadsTo(notes, part)));
        }

        static bool LeadsTo(PartGraphNode page, PartName target)
        {
            return page.Outgoing.Any(edge => edge.Target.Name == target);
        }
    }

    /// <summary>Reads every slide that waits and can be read.</summary>
    /// <returns><see langword="false"/> when a slide cannot be read; it goes on throwing its failure.</returns>
    public bool TryLoadAll()
    {
        return TryLoadWhere(static _ => true);
    }

    private bool TryLoadWhere(Predicate<DeferredSlide> isNeeded)
    {
        if (Count == 0)
        {
            return true;
        }

        lock (_gate)
        {
            bool isComplete = true;
            foreach (DeferredSlide deferred in _waiting.FindAll(isNeeded))
            {
                try
                {
                    Load(deferred);
                }
                catch (PowerSharpException)
                {
                    isComplete = false;
                }
            }

            return isComplete;
        }
    }

    /// <summary>
    /// Reads the slides with comments: a comment whose author is not in the document adds an author to the presentation. A save does without them, because it keeps those comments as
    /// they are.
    /// </summary>
    public void LoadComments()
    {
        if (Count > 0)
        {
            lock (_gate)
            {
                if (!_isSaving)
                {
                    _ = LoadWhere(static slide => slide.CommentParts.Count > 0);
                }
            }
        }
    }

    /// <summary>
    /// Reads the slides that can have a zoom, once: a zoom whose target is not in the document holds the number of a slide, which no new slide may get, or the zoom would show it. The
    /// presentation calls it before it gives a slide a number. The other slides go on waiting, and one that cannot be read keeps its failure for its own access.
    /// </summary>
    public void LoadZooms()
    {
        if (Count > 0)
        {
            lock (_gate)
            {
                if (!_isReading && !_hasZoomsRead)
                {
                    _hasZoomsRead = true;
                    _ = TryLoadWhere(static slide => MayContain(slide.Part, "sldZmObj"u8));
                }
            }
        }
    }

    /// <summary>Reads the slides that can link to a custom show, before one leaves the presentation: the removal resets the links to it.</summary>
    public void LoadCustomShowLinks()
    {
        if (Count > 0)
        {
            _ = TryLoadWhere(static slide => MayContain(slide.Part, "customshow"u8) || (slide.NotesPart is { } notes && MayContain(notes, "customshow"u8)));
        }
    }

    /// <summary>Reads the slides that refer to custom XML, before a part of it leaves the presentation: the removal ends the references to it.</summary>
    public void LoadCustomXmlReferences()
    {
        if (Count > 0)
        {
            _ = TryLoadWhere(static slide => Refers(slide.Part) || (slide.NotesPart is { } notes && Refers(notes)));
        }

        static bool Refers(PartGraphNode page)
        {
            return page.Outgoing.Any(static edge => PresentationPartReader.IsKind(edge, PartKind.CustomXmlItem));
        }
    }

    /// <summary>Tells whether the XML of a part can contain a word, without parsing it. An encoding of two bytes for each character is not looked into.</summary>
    /// <param name="page">The part.</param>
    /// <param name="word">The word, in ASCII.</param>
    /// <returns><see langword="false"/> when the word is not there.</returns>
    internal static bool MayContain(PartGraphNode page, ReadOnlySpan<byte> word)
    {
        using var content = new PooledByteStream();
        using (Stream source = page.Part.OpenRead())
        {
            source.CopyTo(content);
        }

        ReadOnlySpan<byte> bytes = content.Written;
        bool hasWideCharacters = bytes.Length < 2 || bytes[0] is 0 or 0xFE or 0xFF || bytes[1] == 0;
        return hasWideCharacters || bytes.IndexOf(word) >= 0;
    }

    /// <summary>Reads the slides that a test names.</summary>
    /// <param name="isNeeded">The test.</param>
    /// <returns><see langword="true"/> when a slide was read.</returns>
    public bool LoadWhere(Predicate<DeferredSlide> isNeeded)
    {
        ArgumentNullException.ThrowIfNull(isNeeded);
        lock (_gate)
        {
            if (_isReading)
            {
                return false;
            }

            List<DeferredSlide> needed = _waiting.FindAll(isNeeded);
            foreach (DeferredSlide deferred in needed)
            {
                Load(deferred);
            }

            return needed.Count > 0;
        }
    }
}
