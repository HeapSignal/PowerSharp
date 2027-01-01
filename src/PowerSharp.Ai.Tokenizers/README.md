# PowerSharp.Ai.Tokenizers

Counts tokens exactly for the token budgets of `PowerSharp` and `PowerSharp.Ai`, with the vocabulary of your model. Without this package the budgets use an estimate.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- `BpeTokenEstimator.Load` reads the published vocabularies `r50k_base`, `cl100k_base` and `o200k_base`, and refuses a file that is another one.
- `new BpeTokenEstimator(tokenizer)` counts with any tokenizer of `Microsoft.ML.Tokenizers`, for a vocabulary of another model.

The package has no vocabulary and loads none from the network. You bring the file: the guide says where it is published.

## Install

```shell
dotnet add package PowerSharp.Ai.Tokenizers --prerelease
```

## Sample

```csharp
using PowerSharp;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai.Tokenizers;

BpeTokenEstimator tokens = BpeTokenEstimator.Load(TokenEncoding.O200kBase, "o200k_base.tiktoken");
using var presentation = Presentation.Load("deck.pptx");
DeckView view = presentation.Describe(new DescribeOptions { MaxTokens = 4000, Tokens = tokens });
```

Loading takes much longer than counting. Make one estimator and keep it; several threads can use it.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
