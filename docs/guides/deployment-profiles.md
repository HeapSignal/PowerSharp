# Deployment profiles

How large an application with PowerSharp gets, which settings make it smaller, and which sample to start from. PowerSharp publishes with full trimming and with NativeAOT without a warning.

## Sizes

Measured on 28 December 2026 with version 0.1.0-dev for `osx-arm64`, without symbols. Programs for other systems have other sizes.

| Profile | NativeAOT, one file | Trimmed, with the .NET runtime beside it |
|---|---|---|
| Core | 38.9 MB | 39.7 MB |
| Core and rendering | 42.4 MB | 42.6 MB |
| Core, rendering and PDF | 44.5 MB | 43.6 MB |
| Everything | 161.0 MB | 76.6 MB |

The profiles are programs of this repository, so you can measure them on your own system:

| Profile | Program | Libraries |
|---|---|---|
| Core | `tools/aot/LoadSaveProbe.cs` | `PowerSharp`: loads, changes and saves a PPTX file |
| Core and rendering | `tools/aot/PdfSizeProbe.cs` | also `PowerSharp.Rendering`: draws a slide as PNG |
| Core, rendering and PDF | the same with `-p:ProbeDefine=WITH_PDF` | also `PowerSharp.Export.Pdf` |
| Everything | `tests/PowerSharp.Aot.Smoke` | every library, and nothing in them is trimmed away |

```bash
dotnet publish tools/aot/LoadSaveProbe.cs -c Release -r linux-x64 -o artifacts/size/load-save
```

An application contains only what it uses, so yours is between two rows. For the second column the same programs were published with `PublishTrimmed` in place of `PublishAot`. The workflow `ci` measures the core and the profile with rendering and PDF for `linux-x64` and compares them with the budgets in `eng/size-budgets.json`.

## Settings

These settings go into the project of your application, not into a library:

| Setting | Effect |
|---|---|
| `PublishAot=true` | One native program without the .NET runtime beside it, and the fastest start. It is built for one runtime identifier |
| `PublishTrimmed=true` with `TrimMode=full` | Removes unused code of an application that keeps the .NET runtime. `PublishAot` includes it |
| `InvariantGlobalization=true` | Leaves out the culture data. PowerSharp gives the same results without it, but your own code can then not format for a culture |
| `IlcGenerateStackTraceData=false` | A smaller native program; stack traces of exceptions lose the names of methods |
| `OptimizationPreference=Size` | Makes the compiler of NativeAOT prefer small code to fast code. Measure the time of your own work before you use it: rendering spends most of its time in loops |
| `DebuggerSupport=false`, `EventSourceSupport=false` | Leave out support that a published program seldom needs. Keep `EventSourceSupport` when you collect traces or metrics |

Reference only the packages that you need: `PowerSharp` alone loads, edits and saves, and each export is a package of its own.

## Fonts

Fonts are not part of the sizes above. A container image and a browser have none, so add those of your presentations; see [Fonts and text layout](fonts-and-layout.md).

## Serverless containers

[samples/PowerSharp.Samples.Serverless](../../samples/PowerSharp.Samples.Serverless/Program.cs) is a NativeAOT program that reads a presentation from standard input or a mounted file and writes a PDF. Its [Dockerfile](../../samples/PowerSharp.Samples.Serverless/Dockerfile) puts it into an image that has no shell and no .NET runtime.

```bash
docker build -f samples/PowerSharp.Samples.Serverless/Dockerfile -t powersharp-serverless .
docker run -i --rm --network none powersharp-serverless < deck.pptx > deck.pdf
```

`benchmarks/PowerSharp.Startup/ServerlessColdStart` measures the time until a new process takes a presentation. The budget is 300 ms on `linux-x64`.

## Browsers

In a browser PowerSharp runs with .NET WebAssembly, without a server. [Rendering in the browser](browser-rendering.md) explains the settings, the fonts and the limits.

The published canvas sample has 26.8 MB, of which the browser loads 7.8 MB when the server compresses with Brotli.
