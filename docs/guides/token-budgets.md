# Token budgets

A model reads a limited number of tokens, and you pay for them. PowerSharp counts tokens wherever it cuts something to a size: views of a deck, chunks for a search index, and the results of tools.

<!-- snippet-context
static Presentation deck = null!;
static ITokenEstimator tokens = null!;
-->

The examples need the package `PowerSharp.Ai.Tokenizers` and these namespaces:

```csharp
using Microsoft.ML.Tokenizers;
using PowerSharp;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai;
using PowerSharp.Ai.Tokenizers;
```

They use what your program has already: `deck` (`Presentation`) and `tokens` (`ITokenEstimator`).

## The estimate

`HeuristicTokenEstimator` needs no vocabulary and no package. It is the default everywhere. The number is an estimate, so leave room.

```csharp
DeckView view = deck.Describe(new DescribeOptions { MaxTokens = 4000 });
```

The view then has as much as fits, and says what was left out.

How far it is from the exact count, on the 2.4 million estimated tokens of our corpus (texts in 28 languages, code, and views of decks as JSON):

| Vocabulary | All texts | English and other Latin texts | Farthest script | 95 % of the samples are within |
|---|---|---|---|---|
| `o200k_base` | 7.7 % too high | 7.2 % too high | Thai, 18 % too high | 19 % |
| `cl100k_base` | 6.5 % too high | 7.4 % too high | Greek, 9 % too low | 21 % |
| `r50k_base` | 12.2 % too low | 10.7 % too low | Thai, 32 % too low | 35 % |

A single short text can be much farther off. Use the exact count when a limit is strict, or when most of your decks are in a script that is far off.

## The exact count

The package `PowerSharp.Ai.Tokenizers` counts with the vocabulary of a model, through `Microsoft.ML.Tokenizers`. Only this package needs that dependency.

```shell
dotnet add package PowerSharp.Ai.Tokenizers --prerelease
```

The vocabulary is a file that you bring. PowerSharp never loads one from the network. Download it once and ship it with your application:

| `TokenEncoding` | File |
|---|---|
| `O200kBase` | `https://openaipublic.blob.core.windows.net/encodings/o200k_base.tiktoken` |
| `Cl100kBase` | `https://openaipublic.blob.core.windows.net/encodings/cl100k_base.tiktoken` |
| `R50kBase` | `https://openaipublic.blob.core.windows.net/encodings/r50k_base.tiktoken` |

The documentation of your model says which one it uses. A file with other content is refused, because its counts would be wrong.

```csharp
BpeTokenEstimator exact = BpeTokenEstimator.Load(TokenEncoding.O200kBase, "o200k_base.tiktoken");
DeckView view = deck.Describe(new DescribeOptions { MaxTokens = 4000, Tokens = exact });
```

Loading takes much longer than counting. Make one estimator when your application starts, and use it from all threads.

For another vocabulary, make the tokenizer yourself. This one reads the two files of a byte pair encoding:

```csharp
var own = new BpeTokenEstimator(BpeTokenizer.Create("vocab.json", "merges.txt"));
```

The count is the number of tokens of the text alone. A model adds a few for each message and tool, and a text that looks like a special token counts as ordinary text.

## The count of a service

Some models have no public vocabulary, only a service that counts. Give PowerSharp one method, and keep the answers, because it asks often:

```csharp
internal sealed class ModelTokens(Func<string, int> count) : ITokenEstimator
{
    public int Count(ReadOnlySpan<char> text) => count(text.ToString());
}
```

The count must be the same each time for the same text, or two views of one deck can differ.

## Views, chunks and tools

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
