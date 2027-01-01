// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// Gives a deck of the corpus without the parts that a save leaves out on purpose, so that a round trip compares all others: the signatures when a part is written again (FR-SEC-160), and the macro project with its
/// signatures in flat XML, which PowerPoint refuses with macros (spec 21, open question 28). <c>SignatureSaveStageTests</c> and <c>VbaRoundTripTests</c> check that a save leaves them out.
/// </summary>
internal static class DroppedParts
{
    private static readonly string[] s_signatures = ["_xmlsignatures/"];
    private static readonly string[] s_signaturesAndMacros = ["_xmlsignatures/", "ppt/vbaProject", "ppt/_rels/vbaProject"];

    /// <summary>Removes the signatures of a package.</summary>
    internal static byte[] WithoutSignatures(byte[] package)
    {
        return Without(package, s_signatures);
    }

    /// <summary>Removes the signatures and the macro project of a package.</summary>
    internal static byte[] WithoutSignaturesAndMacros(byte[] package)
    {
        return Without(package, s_signaturesAndMacros);
    }

    private static byte[] Without(byte[] package, string[] names)
    {
        using var output = new MemoryStream();
        output.Write(package);
        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry[] dropped = [.. archive.Entries.Where(entry => IsDropped(entry.FullName))];
            if (dropped.Length == 0)
            {
                return package;
            }

            Array.ForEach(dropped, static entry => entry.Delete());
            Edit(archive.GetEntry("[Content_Types].xml")!, element => (string?)element.Attribute("PartName") is { } part && IsDropped(part.TrimStart('/')));
            foreach ((string relationships, string folder) in (ReadOnlySpan<(string, string)>)[("_rels/.rels", string.Empty), ("ppt/_rels/presentation.xml.rels", "ppt/")])
            {
                Edit(archive.GetEntry(relationships)!, element => (string?)element.Attribute("Target") is { } target && IsDropped(target.StartsWith('/') ? target[1..] : folder + target));
            }
        }

        return output.ToArray();

        bool IsDropped(string name)
        {
            return names.Any(start => name.StartsWith(start, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static void Edit(ZipArchiveEntry entry, Func<XElement, bool> isDropped)
    {
        using Stream stream = entry.Open();
        var document = XDocument.Load(stream, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        document.Root!.Elements().Where(isDropped).Remove();
        stream.SetLength(0);
        document.Save(stream, System.Xml.Linq.SaveOptions.DisableFormatting);
    }
}
