# Slide size and reflow

Change the size of the slides of a deck, for example from 4:3 to widescreen.

<!-- snippet-context
static Presentation deck = null!;
-->

The examples need the package `PowerSharp.Rendering` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Formats;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Reflow;
```

They use what your program has already: `deck` (`Presentation`).

## Choose a mode

```csharp
deck.ResizeSlides(DeckSize.FromPreset(SlideSizePreset.Widescreen), SlideResizeMode.Fit);
```

| Mode | What happens to the content |
|---|---|
| `Scale` | One factor, so that the content fills the new size. Parts can be outside the slide |
| `Fit` | One factor, so that all of the content is on the slide. There can be empty margins |
| `Stretch` | A factor for each direction. Text sizes and line widths take the smaller one |
| `Reflow` | The slide is laid out again |

The first three only calculate, and they are exact. Pictures and circles are distorted by `Stretch`.

## Reflow

Reflow has to measure text, so it is in the package `PowerSharp.Rendering`:

```csharp
ReflowReport report = deck.ReflowSlides(DeckSize.FromPreset(SlideSizePreset.Widescreen));
foreach (UnplacedShape shape in report.Unplaced)
{
    Console.WriteLine($"{shape.Shape} covers {shape.Placeholder} or is outside the slide");
}
```

- Placeholders keep their distance to the nearest edge and take the room between the margins.
- Text that no longer fits gets autofit, and text with autofit is fitted again. `RefittedBodies` counts the texts whose size changed.
- Other shapes keep their place relative to the nearest edge. Pictures, groups and shapes that are as wide as high keep their proportions.
- `Unplaced` has the shapes of which more than a tenth covers a placeholder or is outside the slide. `WasSoBefore` is true for those that did so already. Look at the others.

## As an operation

```csharp
ApplyResult result = deck.Apply(
    [new ResizeSlidesOperation { Size = SlideSizeJson.FromPreset(SlideSizePreset.Widescreen), Mode = SlideResizeMode.Reflow }],
    new ApplyOptions { Layout = RenderingLayoutServices.Default });
```

An agent can look before it decides: the tool `preview_reflow` draws the slides in the new size and does not change the deck. Undo takes a resize back in one step.
