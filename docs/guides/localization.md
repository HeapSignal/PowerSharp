# Localization

PowerSharp gives the texts of a deck to a translation tool and puts the translations back. It has no translation memory: the interchange format is XLIFF 2.1.

The code of this guide is the program [samples/PowerSharp.Samples.Localization](../../samples/PowerSharp.Samples.Localization/Program.cs).

<!-- snippet-context
static Presentation deck = null!;
static Stream stream = null!;
static string language = null!;
-->

The examples need the package `PowerSharp.Rendering` and these namespaces:

```csharp
using System.Xml.Linq;
using PowerSharp;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.Localization;
using PowerSharp.Rendering.Lint;
```

They use what your program has already: `deck` (`Presentation`), `stream` (`Stream`) and `language` (`string`).

## Export and import

```csharp
deck.ExportXliff(stream, new XliffOptions { TargetLanguage = language });
```

Each paragraph is a unit. With `Granularity = XliffGranularity.Shape` it is each shape. Formatted runs, fields and line breaks are inline codes that a translator moves but does not change. `IncludeNotes`, `IncludeAltText`, `IncludeChartText` and `IncludeComments` say what is exported besides the text of the slides.

The IDs of the units come from the slide, the shape and the paragraph. They stay the same while the deck does, so a tool can match a later export with what it has translated.

```csharp
XliffImportResult result = deck.ImportXliff(stream);
foreach (XliffImportIssue issue in result.Issues)
{
    Console.WriteLine($"{issue.UnitId}: {issue.Message}");
}
```

The import sets the language of the texts, and the direction for a language that is written from right to left. A unit that cannot be used does not stop the others:

| Kind of the issue | What happened |
|---|---|
| `MissingTarget` | The unit has no translation, or only a part of it |
| `UnitNotInDeck` | The deck has no text for the unit |
| `UnitNotInDocument` | A text of the deck is not in the document |
| `DuplicateUnit` | Two files of the document have the unit |
| `SourceChanged` | The deck does not have the text or the formatting that was translated, or the source lacks the inline codes of the export; the message names the missing ones |
| `MalformedUnit` | The inline codes of the target are not right |
| `NotTranslatable` | The document says that the unit is not to be translated |

An agent uses the tool `export_xliff` and the operation `importXliff`.

## Find texts that will not fit

Translations are often longer. The rule `PSL4010` makes a copy of the deck with texts that are 1.4 times as long, lays it out and reports what does not fit. It takes a second layout of the whole deck, so it is off until you turn it on:

```csharp
using var measurement = new LayoutMeasurement();
LintRuleRegistry rules = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build();
LintOptions options = LintOptions.Default.WithRule("PSL4010", new LintRuleSettings { Enabled = true });
```

To see such a deck yourself, use the operation `pseudoLocalize`. `PseudoLocalizer.Transform` does the same for one text: `Next steps` becomes accented letters in brackets, padded with `~`.

## Languages that are written from right to left

```csharp
ApplyResult mirrored = deck.Apply([new MirrorForRtlOperation { TargetLanguage = language }]);
```

Shapes, connectors, the columns of tables and the axes of charts change sides. Pictures move to their mirrored place but are not flipped. Name other shapes that must not be flipped, such as a logo made of shapes, in `KeepUnmirrored`. Without `Slides` the layouts and masters are mirrored too.
