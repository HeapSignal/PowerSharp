// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;

namespace PowerSharp.Cli;

/// <summary>The presentation that a command writes: its format is the one of its extension, and it is there completely or not at all.</summary>
/// <param name="Path">The file.</param>
/// <param name="Format">The format.</param>
internal sealed record DocumentOutput(string Path, ExportFormat Format)
{
    /// <summary>Checks the output before the work starts.</summary>
    /// <exception cref="UsageException">The extension is not one of a presentation.</exception>
    /// <exception cref="CliException">The file exists or cannot be written.</exception>
    public static DocumentOutput Of(string path, bool overwrite)
    {
        if (!ExportFormats.TryFromExtension(System.IO.Path.GetExtension(path), out ExportFormat format) || ExportFormats.GetKind(format) != ExportFormatKind.Document)
        {
            throw new UsageException("The output needs the extension of a presentation, such as .pptx or .odp; 'powersharp convert' writes the other formats.");
        }

        OutputGuard.Check(path, overwrite);
        return new DocumentOutput(path, format);
    }

    /// <summary>Checks the output of a command that writes over its input when no other file is named.</summary>
    /// <exception cref="UsageException">The extension is not one of a presentation.</exception>
    /// <exception cref="CliException">The file exists or cannot be written.</exception>
    public static DocumentOutput OfOrInput(CommandContext context, string input)
    {
        string? output = context.Line.Get("output");
        return output is null && !context.Options.Overwrite && File.Exists(input)
            ? throw new CliException(ExitCodes.Output, "Without -o the command replaces its input: " + input + ". Name another file with -o, or use --overwrite.")
            : Of(output ?? input, context.Options.Overwrite);
    }

    /// <summary>Loads the input of a command that writes this output.</summary>
    public Presentation Load(CommandContext context, string input)
    {
        return InputFiles.Read(() =>
        {
            context.Token.ThrowIfCancellationRequested();
            return Presentation.Load(input, BeforeReplacing(context.Options.ToLoadOptions(context.Password, context.Output), Path));
        }, input);
    }

    /// <summary>
    /// The options to load an input with when the command writes <paramref name="output"/>: a file that exists can be the input, which is then replaced while the presentation is
    /// open. It is read completely and closed first, because Windows does not replace an open file.
    /// </summary>
    internal static LoadOptions BeforeReplacing(LoadOptions options, string output)
    {
        return File.Exists(output) ? options with { SourceAccess = Primitives.Blobs.SourceAccess.LoadIntoMemory } : options;
    }

    /// <summary>Writes the presentation.</summary>
    public void Save(CommandContext context, Presentation presentation)
    {
        var options = new ConvertOptions { Format = Format, Overwrite = context.Options.Overwrite, Diagnostics = context.Output };
        _ = Converter.Convert(presentation, Path, options, context.Token);
    }

    /// <summary>Shows the path.</summary>
    public string Display()
    {
        return InputFiles.Display(System.IO.Path.GetFullPath(Path), Path);
    }
}
