// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>What a PDF file has.</summary>
/// <param name="Count">The number of its pages.</param>
/// <param name="Width">The width of the first page in points.</param>
internal sealed record PdfPages(int Count, double Width);

/// <summary>
/// Draws the pages of a PDF file of PowerPoint with <c>pdftoppm</c> of Poppler, at the width asked for. PowerPoint for macOS writes no picture files for a script. Gradients,
/// shadows, soft edges and glows can be pictures in the PDF file, which PowerPoint drew at a resolution of its own.
/// </summary>
/// <param name="run">Runs a program.</param>
internal sealed partial class PdfPictures(ProgramRunner run)
{
    private const string Draws = "pdftoppm";
    private const string Lists = "pdfinfo";

    /// <summary>Gets the program and its version, for the provenance.</summary>
    /// <param name="timeout">The time it may take.</param>
    /// <returns>For example <c>pdftoppm 26.08.0</c>.</returns>
    public string Version(TimeSpan timeout)
    {
        ScriptResult result = Run(Draws, ["-v"], timeout);
        Match match = VersionPattern().Match(result.Error + result.Output);
        return match.Success ? $"{Draws} {match.Groups[1].Value}" : throw new PowerPointException(PowerPointFailure.Unavailable, "pdftoppm does not say its version.");
    }

    /// <summary>Counts the pages of a file and measures the first.</summary>
    /// <param name="pdf">The file.</param>
    /// <param name="timeout">The time it may take.</param>
    /// <returns>The pages.</returns>
    public PdfPages Read(string pdf, TimeSpan timeout)
    {
        string text = Run(Lists, [pdf], timeout).Output;
        Match count = CountPattern().Match(text);
        Match size = SizePattern().Match(text);
        return count.Success && size.Success
            ? new PdfPages(int.Parse(count.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture))
            : throw new PowerPointException(PowerPointFailure.Refused, "pdfinfo gave no number and size of the pages.");
    }

    /// <summary>Draws every page as <c>slide-&lt;number&gt;.png</c>.</summary>
    /// <param name="pdf">The file.</param>
    /// <param name="folder">The folder for the pictures.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="timeout">The time it may take.</param>
    public void Draw(string pdf, string folder, int width, TimeSpan timeout)
    {
        _ = Run(Draws, ["-png", "-scale-to-x", width.ToString(CultureInfo.InvariantCulture), "-scale-to-y", "-1", pdf, Path.Combine(folder, "slide")], timeout);
    }

    private ScriptResult Run(string program, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        ScriptResult result;
        try
        {
            result = run(program, arguments, timeout);
        }
        catch (Win32Exception exception)
        {
            throw new PowerPointException(PowerPointFailure.Unavailable, $"{program} of Poppler does not start: {exception.Message}");
        }

        // A file that takes too long is a failure of that file. PowerPoint is not blocked by it, so the run goes on.
        return result.ExitCode switch
        {
            0 => result,
            null => throw new PowerPointException(PowerPointFailure.Refused, $"{program} took too long."),
            _ => throw new PowerPointException(PowerPointFailure.Refused, $"{program} failed: {result.Error.Trim()}"),
        };
    }

    [GeneratedRegex(@"version ([0-9]+(?:\.[0-9]+)*)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(@"^Pages:\s+([0-9]{1,6})\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex CountPattern();

    [GeneratedRegex(@"^Page size:\s+([0-9]{1,6}(?:\.[0-9]+)?) x ", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex SizePattern();
}
