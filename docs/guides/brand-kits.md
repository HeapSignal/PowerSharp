# Brand kits

A brand kit says which fonts, colors, sizes and places a deck may use. The linter checks a deck against it, and an operation repairs what has one clear repair.

<!-- snippet-context
static Presentation template = null!;
static Presentation deck = null!;
static BrandKit kit = null!;
-->

The examples need the package `PowerSharp` and these namespaces:

```csharp
using System.Text.Json;
using PowerSharp;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Brand;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
```

They use what your program has already: `template` (`Presentation`) and `deck` (`Presentation`).

## Make a kit

```csharp
BrandKit kit = template.DeriveBrandKit();
File.WriteAllText("brand-kit.json", kit.ToJson());
```

The kit of a template has the fonts and the twelve colors of its theme, the smallest text size of its layouts, a grid that the placeholders are on, the places of the titles, and the pictures of the masters as logos. Read it before you use it: a picture of a master can also be decoration.

A kit is a record, so change what you need:

```csharp
BrandKit strict = kit with
{
    AllowedFonts = ["Aptos", "Aptos Display"],
    Palette = [.. kit.Palette, ColorSpec.FromHex("#0B6E4F")],
    MinFontSize = Length.FromPoints(14),
};
```

`ColorTolerance` is a color difference (CIEDE2000); the default of 3 lets colors pass that people hardly tell apart. `BrandKit.TryParse` reads the JSON and says where it is wrong. The schema is [brand-kit.schema.json](../../schemas/agent/brand-kit.schema.json).

## Check

```csharp
LintReport report = new DeckLinter().Lint(deck, new LintOptions { BrandKit = kit });
foreach (LintFinding finding in report.Findings)
{
    Console.WriteLine($"{finding.RuleId} {finding.Ref}: {finding.Message}");
}
```

The rules `PSL4001` to `PSL4005` are for brand kits; [PSL40xx](../agents/codes/PSL40xx.md) explains each. Without a kit they find nothing. An agent uses the tools `derive_brand_kit` and `check_brand_kit`; the second also writes SARIF.

## Repair

```csharp
using JsonDocument json = JsonDocument.Parse(kit.ToJson());
ApplyResult repaired = deck.Apply([new ApplyBrandKitOperation { Kit = json.RootElement.Clone() }]);
```

`applyBrandKit` replaces fonts, replaces a color by the nearest one of the palette when they differ by no more than `ColorTolerance`, moves shapes to the grid when they are within `SnapTolerance`, and puts titles into place. What it leaves is a warning `PSA4013` in the result. `Targets` limits it to some slides or shapes.
