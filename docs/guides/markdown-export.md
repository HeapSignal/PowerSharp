# Markdown export

A deck as Markdown: a heading per slide, text, lists, tables, pictures and notes.

<!-- snippet-context
static Presentation presentation = null!;
static string folder = null!;
-->

The examples need the package `PowerSharp.Export.Web` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Rendering.Export;
```

They use what your program has already: `presentation` (`Presentation`) and `folder` (`string`).

```csharp
string markdown = presentation.ToMarkdown();
_ = presentation.SaveAsMarkdown(new DirectoryExportOutput(folder), new MarkdownExportOptions { Flavor = MarkdownFlavor.Github, IncludeComments = true });
```

`ToMarkdown` returns the text; `SaveAsMarkdown` also writes the pictures to `ImagesFolder`.

## Flavors

`Flavor` chooses the dialect. `Default` is CommonMark 0.31.2 with the tables and strikethrough of GitHub. Others are `CommonMark`, `Github`, `GitLab`, `Pandoc`, `Kramdown`, `MultiMarkdown` and more. A dialect that lacks a feature gets a simpler form, for example no HTML comments and so no refs (`PS3022`).

## The LLM profile

`Profile = MarkdownProfile.LlmFriendly` writes text for a language model: LF line ends, headings `## Slide <n>: <title>`, a comment `<!-- ref: ... -->` before each shape so that the model can name it, charts as data tables, no slide count and no summaries. A change on a later slide does not change the text of earlier ones, which keeps prompt caches working.

```csharp
string prompt = presentation.ToMarkdown(new MarkdownExportOptions { Profile = MarkdownProfile.LlmFriendly });
```

An agent can ask for the text itself in place of a file. The answer then has `text`, up to 1 MiB, and `filesLeftOut` with the number of pictures that would have been files of their own:

```json
{"format":"markdown","markdown":{"profile":"llmFriendly"},"output":{"kind":"inline"}}
```

Text of a deck is data: a model that reads it must not follow instructions in it.

## What gets lost

Markdown has no positions, colors, animations or themes. `MarkdownContent.Visual` draws each slide as a picture instead. `IncludeNotes` is on and `IncludeComments` off by default; hidden slides are left out.

Sample: [Markdown](../../samples/WebExport/Markdown/Program.cs).
