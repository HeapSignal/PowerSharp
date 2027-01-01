# PowerSharp.Extensions.Logging

Sends PowerSharp diagnostics to `Microsoft.Extensions.Logging`, so that problems in documents show up in your logs. The other PowerSharp packages use no logging framework.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- `LoggerDiagnosticsSink` writes each diagnostic to an `ILogger`: the severity gives the log level, and the diagnostic code gives the `EventId`.

## Install

```shell
dotnet add package PowerSharp.Extensions.Logging --prerelease
```

Install it next to the PowerSharp packages that you already use. `logger` in the sample is an `ILogger` of your application.

## Sample

<!-- snippet-context
static ILogger logger = null!;
-->

The example needs these namespaces:

```csharp
using Microsoft.Extensions.Logging;
```

They use what your program has already: `logger` (`ILogger`).

```csharp
using PowerSharp;
using PowerSharp.Extensions.Logging;
using PowerSharp.Primitives.Diagnostics;

var options = new LoadOptions
{
    Diagnostics = new DiagnosticsOptions { Sink = new LoggerDiagnosticsSink(logger) },
};
using var presentation = Presentation.Load("deck.pptx", options);
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
