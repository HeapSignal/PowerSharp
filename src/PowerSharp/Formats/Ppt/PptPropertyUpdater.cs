// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// Updates the properties of a binary presentation (FR-DOM-307, FR-PPT-341): the two property sets are written from the edited properties and every other stream and storage of the compound file is copied. Properties that the
/// password hides are encrypted again with the session of the document, whose keys the rest of the file keeps.
/// </summary>
internal sealed class PptPropertyUpdater : IPropertyUpdater
{
    private PptPropertyUpdater()
    {
    }

    internal static PptPropertyUpdater Instance { get; } = new();

    /// <inheritdoc/>
    public IReadOnlyList<DocumentFormat> Formats => PptInspector.Instance.Formats;

    /// <inheritdoc/>
    public void Update(InspectionContext context, PresentationMetadata properties, Stream output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(output);
        PropertySetStreams streams = PropertySetBuilder.Build(
            properties, PropertySetBuilder.DefaultSourceCodePage, writeThumbnail: true, null, context.Scope.Diagnostics, PptLimits.From(context.Scope.Limits));
        PptSummaryOutput summary = Prepare(context, streams);
        context.Source.Position = 0;
        using var file = CompoundFile.Open(context.Source, context.Scope);
        Set(file.Root, PptStreamSet.SummaryInformationName, summary.SummaryInformation);
        Set(file.Root, PptStreamSet.DocumentSummaryInformationName, summary.DocumentSummaryInformation);
        Set(file.Root, EncryptedSummaryStream.StreamName, summary.EncryptedSummary);
        file.Save(output, new CfbWriteOptions(), context.Scope);
    }

    private static PptSummaryOutput Prepare(InspectionContext context, PropertySetStreams streams)
    {
        if (context.Password is not { } password)
        {
            return EncryptedSummaryStream.Prepare(streams, encryptDocumentProperties: false, null, context.Scope.Diagnostics);
        }

        LoadOptions options = context.Options.ToPasswordOptions() with { Password = password, PasswordProvider = null };
        context.Source.Position = 0;
        using var decryptor = new PptPersistDecryptor(options, context.Scope);
        var reader = PptReader.Open(context.Source, context.FileName, options.Ppt, context.Scope, decryptor);
        bool isHidden = reader.Store.IsEncrypted && reader.Streams.File.Root.GetStream(EncryptedSummaryStream.StreamName) is not null;
        if (isHidden)
        {
            reader.Store.OpenEncryptionSession();
        }

        return EncryptedSummaryStream.Prepare(streams, isHidden, isHidden ? decryptor.GetBlockKeys() : null, context.Scope.Diagnostics);
    }

    private static void Set(CfbStorage root, string name, byte[]? content)
    {
        if (content is null)
        {
            _ = root.Remove(name);
            return;
        }

        (root.GetStream(name) ?? root.AddStream(name)).SetContent(content);
    }
}
