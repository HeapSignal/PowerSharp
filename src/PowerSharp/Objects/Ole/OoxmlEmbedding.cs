// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Objects;

/// <summary>The OOXML documents that are embedded as package parts, with the programmatic identifiers of SR-MED-028 (FR-MED-095).</summary>
internal static class OoxmlEmbedding
{
    private const string OpenXml = "application/vnd.openxmlformats-officedocument.";

    private static readonly (string ProgId, string ContentType, string Extension)[] s_types =
    [
        ("Word.Document.12", OpenXml + "wordprocessingml.document", "docx"),
        ("Word.DocumentMacroEnabled.12", "application/vnd.ms-word.document.macroEnabled.12", "docm"),
        ("Excel.Sheet.12", OpenXml + "spreadsheetml.sheet", "xlsx"),
        ("Excel.SheetMacroEnabled.12", "application/vnd.ms-excel.sheet.macroEnabled.12", "xlsm"),
        ("PowerPoint.Show.12", OpenXml + "presentationml.presentation", "pptx"),
        ("PowerPoint.ShowMacroEnabled.12", "application/vnd.ms-powerpoint.presentation.macroEnabled.12", "pptm"),
    ];

    // The classes of storages that hold such a document.
    private static readonly (Guid ClassId, string ProgId)[] s_classes =
    [
        (new("F4754C9B-64F5-4B40-8AF4-679732AC0607"), "Word.Document.12"),
        (new("18A06B6B-2F3F-4E2B-A611-52BE631B2D22"), "Word.DocumentMacroEnabled.12"),
        (new("00020830-0000-0000-C000-000000000046"), "Excel.Sheet.12"),
        (new("00020832-0000-0000-C000-000000000046"), "Excel.SheetMacroEnabled.12"),
        (new("CF4F55F4-8F87-4D47-80BB-5808164BB3F8"), "PowerPoint.Show.12"),
        (new("DC020317-E6E2-4A62-B9FA-B3EFE16626F4"), "PowerPoint.ShowMacroEnabled.12"),
    ];

    /// <summary>Gets the type of a file that is a ZIP package and is named one of the document types by its content type or, without one that is known, by its extension.</summary>
    /// <param name="data">The file.</param>
    /// <param name="fileName">Its name.</param>
    /// <param name="contentType">Its content type, or <see langword="null"/>.</param>
    /// <returns>The type, or <see langword="null"/> for a file that becomes a <c>Package</c> object.</returns>
    internal static (string ProgId, string ContentType, string Extension)? Detect(ReadOnlySpan<byte> data, string fileName, string? contentType)
    {
        if (!data.StartsWith("PK\u0003\u0004"u8))
        {
            return null;
        }

        foreach ((string ProgId, string ContentType, string Extension) type in s_types)
        {
            if (string.Equals(type.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        string extension = Path.GetExtension(fileName).TrimStart('.');
        foreach ((string ProgId, string ContentType, string Extension) type in s_types)
        {
            if (string.Equals(type.Extension, extension, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>Gets the extension of a document content type.</summary>
    /// <param name="contentType">The content type.</param>
    /// <returns>The extension without a dot, or <see langword="null"/>.</returns>
    internal static string? ExtensionOf(string? contentType)
    {
        foreach ((_, string type, string extension) in s_types)
        {
            if (string.Equals(type, contentType, StringComparison.OrdinalIgnoreCase))
            {
                return extension;
            }
        }

        return null;
    }

    /// <summary>Gets the extension of the document in a storage.</summary>
    /// <param name="classId">The class of the storage, or <see langword="null"/>.</param>
    /// <param name="names">What can be the program identifier of the object.</param>
    /// <returns>The extension without a dot, or <see langword="null"/>.</returns>
    internal static string? FindExtension(Guid? classId, params ReadOnlySpan<string?> names)
    {
        string? known = Array.Find(s_classes, type => type.ClassId == classId).ProgId;
        foreach (string? name in (ReadOnlySpan<string?>)[.. names, known])
        {
            foreach ((string progId, _, string extension) in s_types)
            {
                if (string.Equals(progId, name, StringComparison.OrdinalIgnoreCase))
                {
                    return extension;
                }
            }
        }

        return null;
    }
}
