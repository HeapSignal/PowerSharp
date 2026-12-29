// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual;

/// <summary>Two habits of MuPDF, whose <c>mutool</c> reads XPS packages for the visual suites and the tests of the text (T28.12.01, T28.12.03), that say nothing about a package.</summary>
public static class MuPdfXps
{
    private const string Relationships = "_rels/.rels";
    private const string StartOfMsXps = "http://schemas.microsoft.com/xps/2005/06/fixedrepresentation";
    private const string StartOfOpenXps = "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation";

    /// <summary>
    /// Makes a copy of an OpenXPS package that MuPDF opens as one. Newer versions, such as 1.26, look at the content before the extension, and there they know only the relationship type of
    /// MS XPS (<c>xps_recognize_doc_content</c>): a package of OpenXPS with a thumbnail or another picture is opened as a comic book, whose pages are its pictures. The copy names the
    /// start part a second time, with that type. Its reader knows both types, and everything else stays as it was written.
    /// </summary>
    /// <param name="package">A package of either variant.</param>
    /// <returns>The copy; a package of MS XPS as it is.</returns>
    public static byte[] Recognizable(byte[] package)
    {
        ArgumentNullException.ThrowIfNull(package);
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(Relationships) ?? throw new AssertFailedException("The package has no " + Relationships + ".");
            XDocument document;
            using (Stream content = entry.Open())
            {
                document = XDocument.Load(content);
            }

            XElement? start = document.Root!.Elements().FirstOrDefault(static element => (string?)element.Attribute("Type") == StartOfOpenXps);
            if (start is null)
            {
                return package;
            }

            start.AddAfterSelf(new XElement(start.Name, new XAttribute("Id", "MuPdf"), new XAttribute("Type", StartOfMsXps), new XAttribute("Target", (string)start.Attribute("Target")!)));
            entry.Delete();
            using Stream changed = zip.CreateEntry(Relationships).Open();
            document.Save(changed);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Cuts a page to the size that MuPDF draws. It reads the width and the height of a <c>FixedPage</c> as whole numbers (<c>xps_load_fixed_page</c>), so a page that is 117.33 units of
    /// 1/96 inch high is drawn 117 units high, which is two pixels less at 600 DPI.
    /// </summary>
    /// <param name="page">The page in its full size.</param>
    /// <param name="width">The width of the page in points.</param>
    /// <param name="height">The height of the page in points.</param>
    /// <param name="dpi">The resolution of the picture.</param>
    /// <returns>The part that MuPDF draws.</returns>
    public static RgbaImage Cut(RgbaImage page, double width, double height, int dpi)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Crop(0, 0, Math.Min(page.Width, Pixels(width, dpi)), Math.Min(page.Height, Pixels(height, dpi)));
    }

    // The writer rounds the numbers to a few decimals, so 959.9999 units are 960.
    private static int Pixels(double points, int dpi)
    {
        return (int)Math.Ceiling(Math.Floor(Math.Round(points * 96 / 72, 3)) * dpi / 96);
    }
}
