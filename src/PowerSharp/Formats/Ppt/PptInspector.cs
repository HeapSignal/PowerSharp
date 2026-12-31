// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Security.Rc4;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Inspects PPT, PPS and POT files (FR-DOM-305, FR-DOM-306, NFR-PPT-004): the slide list, the slide size and the macros come from the document container and no slide, picture or object is read;
/// the document properties come from the property-set streams alone.
/// </summary>
/// <remarks>Of an encrypted file only the properties can be read, without a password when the file keeps them in the open (FR-SEC-007) and with the password when it does not (FR-SEC-076).</remarks>
internal sealed class PptInspector : IPresentationInspector
{
    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot];

    /// <summary>Gets the inspector.</summary>
    internal static PptInspector Instance { get; } = new();

    /// <inheritdoc />
    public IReadOnlyList<DocumentFormat> Formats => s_formats;

    /// <inheritdoc />
    public PresentationFacts Inspect(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Encryption is { IsEncrypted: true, OpensWithoutPassword: false })
        {
            return PresentationFacts.None;
        }

        OperationScope scope = context.Scope;
        context.Source.Position = 0;
        using var decryptor = new PptPersistDecryptor(new LoadOptions(), scope);
        var reader = PptReader.Open(context.Source, context.FileName, new PptLoadOptions(), scope, decryptor);
        if (reader.Store.IsEncrypted)
        {
            reader.Store.OpenEncryptionSession();
        }

        if (reader.Store.TryGet(reader.Directory.DocumentPersistId, PersistObjectRecordKind.Document, out PersistObject document) != PersistLookupStatus.Found)
        {
            return PresentationFacts.None;
        }

        DocumentContainerInfo info = DocumentContainerReader.Read(document, scope.Diagnostics);
        SlideLists lists = SlideListReader.Read(reader.Store, document, scope.Diagnostics);
        return new PresentationFacts
        {
            IsWriteProtected = PptWriteProtection.Exists(document.Reader, info.DocInfo),
            HasMacros = VbaStorageLocator.Find(info.DocInfo, reader.Store, reader.Limits, scope.Diagnostics) is not null,
            SlideCount = lists.Slides.Count,
            DeckSize = info.Atom is { HasSlideSize: true } atom ? atom.DeckSize : null,
            Content = context.Options.IncludeContentSummary ? Summarize(info, lists) : null,
        };
    }

    /// <inheritdoc />
    public PresentationMetadata ReadProperties(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OperationScope scope = context.Scope;
        var properties = new PresentationMetadata();
        context.Source.Position = 0;
        if (context.Password is { } password && ReadEncrypted(context, password) is { } encrypted)
        {
            _ = EncryptedSummaryStream.MapProperties(encrypted, properties, scope.Diagnostics, PptLimits.From(scope.Limits));
            return properties;
        }

        context.Source.Position = 0;
        using var file = CompoundFile.Open(context.Source, scope);
        _ = EncryptedSummaryStream.ReadPlaintextProperties(file, properties, scope.Diagnostics, PptLimits.From(scope.Limits));
        return properties;
    }

    // The keys of the stream come from the encryption session of the document, which the user edits name.
    private static EncryptedSummaryContent? ReadEncrypted(InspectionContext context, SecretValue password)
    {
        LoadOptions options = context.Options.ToPasswordOptions() with { Password = password, PasswordProvider = null };
        using var decryptor = new PptPersistDecryptor(options, context.Scope);
        var reader = PptReader.Open(context.Source, context.FileName, options.Ppt, context.Scope, decryptor);
        if (!reader.Store.IsEncrypted || reader.Streams.File.Root.GetStream(EncryptedSummaryStream.StreamName) is not { } summary)
        {
            return null;
        }

        reader.Store.OpenEncryptionSession();
        if (!reader.Store.IsSessionOpen)
        {
            return null;
        }

        using Stream stream = summary.OpenRead();
        byte[] content = new byte[stream.Length];
        stream.ReadExactly(content);
        return decryptor.DecryptEncryptedSummary(content);
    }

    // The comments and the hidden slides are in the slides, which are not read.
    private static PresentationContentSummary Summarize(DocumentContainerInfo info, SlideLists lists)
    {
        int notes = 0;
        foreach (SlideListEntry slide in lists.Slides)
        {
            notes += slide.Notes is not null ? 1 : 0;
        }

        return new PresentationContentSummary
        {
            SlideCount = lists.Slides.Count,
            NotesPageCount = notes,
            ExternalRelationshipCount = Count(ExternalObjectKind.Hyperlink) + Count(ExternalObjectKind.OleLink) + Count(ExternalObjectKind.AviMovie) + Count(ExternalObjectKind.MciMovie)
                + Count(ExternalObjectKind.WavAudioLink) + Count(ExternalObjectKind.MidiAudio),
            EmbeddedObjectCount = Count(ExternalObjectKind.OleEmbed) + Count(ExternalObjectKind.Control),
        };

        int Count(ExternalObjectKind kind)
        {
            int count = 0;
            foreach (ExternalObjectEntry _ in info.ExternalObjects.OfKind(kind))
            {
                count++;
            }

            return count;
        }
    }
}
