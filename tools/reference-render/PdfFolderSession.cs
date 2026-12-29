// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>What <c>powerpoint.json</c> of a folder with PDF files says about the PowerPoint for macOS that wrote them.</summary>
internal sealed record PdfFolderInfo
{
    /// <summary>The name of the file.</summary>
    public const string FileName = "powerpoint.json";

    /// <summary>Gets the version of PowerPoint.</summary>
    public required string Version { get; init; }

    /// <summary>Gets its build.</summary>
    public required string Build { get; init; }

    /// <summary>Gets the version of macOS.</summary>
    public required string OsVersion { get; init; }

    /// <summary>Gets the date of the export.</summary>
    public required DateOnly Date { get; init; }
}

/// <summary>
/// The PDF files that PowerPoint for macOS wrote before, in a folder that it may use: <c>&lt;SHA-256 of the corpus file&gt;.pdf</c>. The session starts no PowerPoint. It is for a
/// computer on which another program controls PowerPoint, and gives the same pictures as <see cref="MacPowerPointSession"/>.
/// </summary>
/// <param name="folder">The folder.</param>
/// <param name="pictures">Draws the pictures.</param>
internal sealed class PdfFolderSession(string folder, PdfPictures pictures) : IPowerPointSession
{
    private string? _pdf;

    /// <inheritdoc/>
    public string Platform => ReferenceProvenance.MacOS;

    /// <inheritdoc/>
    public bool AsksBeforeRepair => true;

    /// <inheritdoc/>
    public IReadOnlyList<string> Formats { get; } = ["pptx", "ppt"];

    /// <inheritdoc/>
    public PowerPointInfo Start(TimeSpan timeout)
    {
        string path = Path.Combine(folder, PdfFolderInfo.FileName);
        if (!File.Exists(path))
        {
            throw new PowerPointException(PowerPointFailure.Unavailable, $"The folder of the PDF files has no {PdfFolderInfo.FileName}.");
        }

        PdfFolderInfo info = JsonSerializer.Deserialize(File.ReadAllBytes(path), PdfFolderJson.Default.PdfFolderInfo) ?? throw new JsonException($"{PdfFolderInfo.FileName} has no object.");
        return new PowerPointInfo(info.Version, info.Build, info.OsVersion, info.Date.ToString("O", CultureInfo.InvariantCulture), pictures.Version(timeout));
    }

    /// <inheritdoc/>
    public OpenedFile Open(string path, TimeSpan timeout)
    {
        string pdf = Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) + ".pdf");
        if (!File.Exists(pdf))
        {
            throw new PowerPointException(PowerPointFailure.Refused, "The folder has no PDF file of this file.");
        }

        PdfPages pages = pictures.Read(pdf, timeout);
        if (Slides(path) is { } slides && slides != pages.Count)
        {
            throw new PowerPointException(PowerPointFailure.Refused, string.Create(CultureInfo.InvariantCulture, $"The PDF file has {pages.Count} pages and the presentation {slides} slides."));
        }

        _pdf = pdf;
        return new OpenedFile(pages.Count, pages.Width, IsReadOnly: true);
    }

    // The number of slides that a package declares; a binary file or an unusual package is not counted.
    private static int? Slides(string path)
    {
        byte[] content = File.ReadAllBytes(path);
        if (!content.AsSpan().StartsWith("PK"u8))
        {
            return null;
        }

        using ZipArchive zip = new(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
        if (zip.GetEntry("ppt/presentation.xml") is not { } part)
        {
            return null;
        }

        using Stream stream = part.Open();
        return XDocument.Load(stream).Descendants().Count(static element => element.Name.LocalName == "sldId" && element.Parent?.Name.LocalName == "sldIdLst");
    }

    /// <inheritdoc/>
    public void Export(string pageKind, string folder, int width, TimeSpan timeout)
    {
        if (pageKind != "slide")
        {
            throw new PowerPointException(PowerPointFailure.Unsupported, $"The PDF files of PowerPoint for macOS have no {pageKind} pages.");
        }

        pictures.Draw(_pdf ?? throw new InvalidOperationException("No file is open."), folder, width, timeout);
    }

    /// <inheritdoc/>
    public void Close(TimeSpan timeout)
    {
        _pdf = null;
    }

    /// <inheritdoc/>
    public bool Restart(TimeSpan timeout)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(PdfFolderInfo))]
internal sealed partial class PdfFolderJson : JsonSerializerContext;
