# Conversion and the command line

`PowerSharp.Conversion` converts in one call between the formats, merges decks and makes them smaller. `PowerSharp.Cli` does the same from a shell.

<!-- snippet-context
static string folder = null!;
-->

The examples need the package `PowerSharp.Conversion` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.Conversion;
```

They use what your program has already: `folder` (`string`).

## One call

```csharp
_ = Converter.Convert(Path.Combine(folder, "deck.pptx"), Path.Combine(folder, "deck.pdf"));
_ = PresentationMerger.Merge([Path.Combine(folder, "first.pptx"), Path.Combine(folder, "second.pptx")], Path.Combine(folder, "all.pptx"), new MergeOptions { SectionPerSource = true });

using var presentation = Presentation.Load(Path.Combine(folder, "all.pptx"));
_ = PresentationCompressor.Compress(presentation);
Console.WriteLine(ExtractedText.Extract(presentation).ToPlainText());
```

An output that exists already is an error; `new ConvertOptions { Overwrite = true }` replaces it.

Formats that make one file for each slide (PNG, JPEG, SVG and others) do not write the file that you name. They write into its folder, with the name of the input and the number of the slide: `Converter.Convert("deck.pptx", "out/deck.png")` gives `out/deck_001.png`, `out/deck_002.png` and so on. `ConvertOptions.NamePattern` sets other names, and `ConversionResult.Outputs` lists what was written.

`ToPlainText` separates the slides by a form feed (U+000C), which many consoles do not show. `ExtractedText.Slides` has the text of each slide on its own.

## The helpers

| Helper | What it does |
|---|---|
| `Converter.Convert` | one input (path, stream or presentation) to one output; the format comes from `ConvertOptions.Format` or the extension |
| `Converter.ConvertAsync` | the same, asynchronous, with progress |
| `Converter.ConvertPerSlide` | one file for each slide, named by an `OutputNamer` |
| `Converter.ConvertBatch` | many files into a folder; a file that fails is listed and the others go on |
| `PresentationMerger.Merge` | several presentations into one |
| `PresentationCompressor.Compress` | smaller pictures and fonts, unused masters removed |
| `ExtractedText.Extract` | the text per slide, as plain text, Markdown, JSON or prompt text |

`ConvertOptions` has `Format`, `Slides`, `IncludeHidden`, `Overwrite`, `NamePattern`, `MaxDegreeOfParallelism`, `Load`, `Diagnostics` and one options object for each format (`Pdf`, `Html`, `Svg`, `Raster` and so on).

```csharp
string[] inputs = Directory.GetFiles(folder, "*.pptx");
BatchConversionResult batch = Converter.ConvertBatch(inputs, Path.Combine(folder, "pdf"), new ConvertOptions { Format = ExportFormat.Pdf });
foreach (BatchItemResult item in batch.Items.Where(item => item.Result is null))
{
    Console.WriteLine($"{Path.GetFileName(item.InputPath)}: {item.ErrorCode}");
}
```

## The tool

The command line tool `powersharp` has these helpers as commands. The [command line guide](cli.md) lists every command, option, exit code and example.

Samples: [ConvertFolder](../../samples/Conversion/ConvertFolder/Program.cs) and [ExtractTextForPrompt](../../samples/Conversion/ExtractTextForPrompt/Program.cs). The behavior is tested in [the conversion tests](../../tests/PowerSharp.Conversion.Tests).
