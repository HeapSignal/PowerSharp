// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Visual.Suites;

/// <summary>
/// The files beside the drawings of the W3C suite: pictures and fonts. The interpreter opens no other file (spec 14 section 6.2.5), so a test that shows a picture of the folder
/// <c>images</c> gets it as a data URL, and the letters of a font of the folder <c>resources</c> come from the font provider. References to a part of another file stay as they are.
/// </summary>
internal sealed partial class SvgSuiteFiles(IReadOnlyDictionary<string, byte[]> files)
{
    private readonly Dictionary<(string File, string Id, string Family, int Weight, bool IsItalic), FontFace?> _faces = [];

    /// <summary>Puts the pictures that a drawing names into it, and gives it the size of its reference picture when its own is a share of the page.</summary>
    /// <param name="name">The name of the drawing.</param>
    /// <param name="width">The width of the page in pixels.</param>
    /// <param name="height">The height of the page in pixels.</param>
    /// <returns>The drawing without references to pictures.</returns>
    public byte[] Prepare(string name, int width, int height)
    {
        string path = "svg/" + name + ".svg";
        string drawing = Encoding.Latin1.GetString(WithPictures(files[path], "svg", [path]));
        Match root = Root.Match(drawing);
        string sized = RelativeSize.Replace(root.Value, match => string.Create(CultureInfo.InvariantCulture, $"{match.Groups[1].Value}=\"{(match.Groups[1].Value == "width" ? width : height)}\""));
        return Encoding.Latin1.GetBytes(string.Concat(drawing.AsSpan(0, root.Index), sized, drawing.AsSpan(root.Index + root.Length)));
    }

    /// <summary>Gets the fonts for a drawing: those that its <c>font-face</c> elements name, before the fonts of all tests.</summary>
    /// <param name="drawing">The drawing.</param>
    /// <returns>The provider.</returns>
    public IFontProvider FontsOf(byte[] drawing)
    {
        List<FontFace> faces = [];
        foreach (Match match in FontFaces.Matches(Encoding.UTF8.GetString(drawing)))
        {
            string element = match.Value;
            string[] uri = Attribute(element, "xlink:href").Split('#');
            string weight = Attribute(element, "font-weight");
            string family = Attribute(element, "font-family");
            if (uri.Length != 2 || family.Length == 0 || !files.TryGetValue(Resolve("svg", uri[0]), out byte[]? font))
            {
                continue;
            }

            (string, string, string Family, int Weight, bool IsItalic) key = (uri[0], uri[1], family, int.TryParse(weight, out int number) ? number : weight == "bold" ? 700 : 400, Attribute(element, "font-style") is "italic" or "oblique");
            if (!_faces.TryGetValue(key, out FontFace? face))
            {
                face = SvgTestFont.Read(font, uri[1], family, key.Weight, key.IsItalic);
                _faces.Add(key, face);
            }

            if (face is not null)
            {
                faces.Add(face);
            }
        }

        if (Encoding.Latin1.GetString(drawing).Contains("</font>", StringComparison.Ordinal))
        {
            faces.AddRange(SvgTestFont.ReadInside(drawing));
        }

        return TestFonts.WithDocumentFonts(faces);
    }

    [GeneratedRegex("<font-face\\b.*?</font-face>", RegexOptions.Singleline)]
    private static partial Regex FontFaces { get; }

    [GeneratedRegex("(?<=xlink:href=[\"'])[^\"'#:]+\\.(?:png|jpg|svg)(?=[\"'])")]
    private static partial Regex Pictures { get; }

    [GeneratedRegex("<svg\\b[^>]*>")]
    private static partial Regex Root { get; }

    [GeneratedRegex("(?<=\\s)(width|height)\\s*=\\s*[\"']100%[\"']")]
    private static partial Regex RelativeSize { get; }

    private static string Attribute(string element, string name)
    {
        Match match = Regex.Match(element, name + "=[\"']([^\"']*)[\"']");
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static string Resolve(string folder, string path)
    {
        List<string> parts = [.. folder.Split('/')];
        foreach (string part in path.Split('/'))
        {
            if (part == ".." && parts.Count > 0)
            {
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }

        return string.Join('/', parts);
    }

    // Latin-1 keeps every byte, whatever the encoding of the file is.
    private byte[] WithPictures(byte[] drawing, string folder, string[] chain)
    {
        return Encoding.Latin1.GetBytes(Pictures.Replace(Encoding.Latin1.GetString(drawing), match =>
        {
            string name = Resolve(folder, match.Value);
            if (!files.TryGetValue(name, out byte[]? content))
            {
                return match.Value;
            }

            bool isDrawing = name.EndsWith(".svg", StringComparison.Ordinal);
            if (isDrawing)
            {
                // A drawing that shows itself is in error, and stays without the picture.
                if (chain.Contains(name))
                {
                    return match.Value;
                }

                content = WithPictures(content, name[..name.LastIndexOf('/')], [.. chain, name]);
            }

            string type = isDrawing ? "image/svg+xml" : name.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/jpeg";
            return "data:" + type + ";base64," + Convert.ToBase64String(content);
        }));
    }
}
