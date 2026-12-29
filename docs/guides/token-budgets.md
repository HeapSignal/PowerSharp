# Token budgets

A model reads a limited number of tokens, and you pay for them. PowerSharp counts tokens wherever it cuts something to a size: views of a deck, chunks for a search index, and the results of tools.

<!-- snippet-context
using PowerSharp;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai;
static Presentation deck = null!;
static ITokenEstimator tokens = null!;
-->

## The estimate

`HeuristicTokenEstimator` needs no vocabulary and no package. It is the default everywhere. The number is an estimate, so leave room.

```csharp
DeckView view = deck.Describe(new DescribeOptions { MaxTokens = 4000 });
```

The view then has as much as fits, and says what was left out.

## The count of a model

Models count differently. When you have a tokenizer for yours, give it to PowerSharp with one method:

```csharp
internal sealed class ModelTokens(Func<string, int> count) : ITokenEstimator
{
    public int Count(ReadOnlySpan<char> text) => count(text.ToString());
}
```

The count must be the same each time for the same text, or two views of one deck can differ.

Use one estimator for all places:

```csharp
DeckView view = deck.Describe(new DescribeOptions { MaxTokens = 4000, Tokens = tokens });
var chunks = new ChunkOptions { MaxTokens = 512, Tokens = tokens };
var tools = new ToolsetOptions { MaxResultTokens = 16000, Tokens = tokens };
```

| Option | Limits |
|---|---|
| `DescribeOptions.MaxTokens` | One view of the deck |
| `ChunkOptions.MaxTokens` | One chunk |
| `ToolsetOptions.MaxResultTokens` | One result of a tool; a longer one is cut and says so |
| `AiBudget.MaxInputTokens`, `AiBudget.MaxOutputTokens` | A whole run of a feature. These count what the model reports, not an estimate |
