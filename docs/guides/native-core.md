# The native core

PowerSharp draws slides with a rasterizer written in C#. The package `PowerSharp.Rendering.Native` adds a second one, written in Rust, that can draw the same pages. It is optional: nothing in PowerSharp needs it, and a page that it cannot draw is drawn by the managed rasterizer. Both give the same picture within a small tolerance.

## When it helps

The core takes part only when PowerSharp makes pixels: `RenderToImage`, PNG, JPEG, TIFF and GIF, and the parts of a PDF or SVG that have to be pictures. It does not change loading, editing, saving, text layout or a PDF of shapes and text.

It is not faster in every case, so measure it with your own slides before you ship it. PowerSharp switches it on by itself only where a measurement showed that it is at least 1.5 times as fast and draws the same. [The table of these measurements](../perf/native-gate.md) has no such system yet, so today the core draws only when you ask for it.

Stay with the managed rasterizer when the download has to be small, when your platform does not allow native code, or when you draw a few thumbnails.

## Install and use it

```bash
dotnet add package PowerSharp.Rendering.Native --prerelease
```

<!-- snippet-context
static Slide slide = null!;
static string? libraryPath = null;
static IRasterBackendFactory factory = null!;
static RasterOptions withCore = null!;
static int number;
-->

The examples need the package `PowerSharp.Rendering.Native` and these namespaces:

```csharp
using System;
using System.IO;
using PowerSharp;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
```

They use what your program has already: `slide` (`Slide`), `libraryPath` (`string?`) and `number` (`int`).

Create a factory and give it to the options of the picture. Nothing registers itself: options without the factory never use the core.

```csharp
var native = new NativeBackendOptions(NativeMode.Prefer, libraryPath, MaxThreads: 4, MemoryBudgetBytes: 256L << 20);
IRasterBackendFactory factory = NativeRenderCore.CreateFactory(native);
var withCore = new RasterOptions
{
    Width = 1280,
    Backend = RasterBackendKind.Auto,
    BackendOptions = RasterBackendOptions.Default with { Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) },
};
```

Keep one factory for the whole program. It holds the buffers and contexts that the next page uses again. The tools for agents take the same options in `ToolsetOptions.RasterBackend`, and each picture that they return says in `backend` which rasterizer drew it. The command line does not contain the core: `--renderer native` reports `PS2601` there and draws with the managed rasterizer.

[samples/NativeRendering](../../samples/NativeRendering/Program.cs) draws a deck with both and compares the pictures.

## The options

| Option | Meaning | Default |
|---|---|---|
| `Mode` | When the core draws, see below | `Auto` |
| `LibraryPath` | A library file to try first. Only the first load of the process looks at it | none |
| `MaxThreads` | The threads for one page, 1 to 64. The picture is the same for every number | 4, or fewer when the computer has fewer processors; 1 where threads are missing |
| `MemoryBudgetBytes` | The most memory that the core takes for a page. A page that needs more ends with `ResourceLimitExceededException`; it is not drawn by the managed rasterizer instead | the budget of the limits of the render |

`RasterOptions.Backend` decides first, and `Mode` only when it is `Auto`:

| `RasterOptions.Backend` | `NativeMode.Auto` | `NativeMode.Prefer` | `NativeMode.Disabled` |
|---|---|---|---|
| `Managed` | managed | managed | managed |
| `Native` | the core, if it loads | the core, if it loads | managed, with `PS2601` |
| `Auto` | the core where the table of measurements has it on | the core, if it loads | managed |

`Disabled` never loads the library, so it is the switch for "no native code in this process".

## See what happened

```csharp
string answer = factory.IsAvailable ? "The core is there." : "No core: " + factory.UnavailableReason;
Console.Error.WriteLine(answer);
NativeCoreStatus status = NativeRenderCore.Status;
Console.Error.WriteLine($"Loaded {status.Loaded}, version {status.Version}, ABI {status.AbiMajor}.{status.AbiMinor}, on by default {status.EnabledByGate}");
foreach (Diagnostic diagnostic in status.Diagnostics)
{
    Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");
}
```

The library is loaded once for each process, by the first question about it. `NativeRenderCore.Status` knows no `LibraryPath`, so ask the factory first when you set one. After a render, `Backend` of the picture names the rasterizer that drew it, and `BackendFallback` has the code when the core was asked and did not:

```csharp
using RenderedImage actual = slide.RenderToImage(withCore);
Console.Error.WriteLine($"Slide {number} was drawn by {actual.Backend}. {actual.BackendFallback}");
```

| Code | What happened | What to do |
|---|---|---|
| `PS2601` | No library was found, or the system could not load it. The message lists every path that was tried | Publish for a runtime identifier of the table below, or set `LibraryPath`. A file that is cut off or for another processor is reported like a missing one: compare its size with that in the package |
| `PS2602` | The library is of another version than the binding, and is not used again in this process | Use the library and the assembly of the same package version. Look for an old copy beside the program |
| `PS2603` | The library could not start a drawing context, most often for want of memory. The page was drawn by the managed rasterizer | Use fewer threads or draw fewer pages at once |
| `PS2604` | The core could not draw this page; the managed rasterizer did. The message has the status and the reason | Nothing for a feature that the core does not have. Report the page when the status is `PS_ERR_INTERNAL` or `PS_ERR_DECODE` |
| `PS2605` | The core was loaded, and `Auto` does not use it on this system or processor | Set `NativeMode.Prefer` when your own measurement says that it helps |

These codes are remarks or warnings and never stop a render. To see them, set `Diagnostics` in the options of the render.

## Systems

| Runtime identifiers | How the core comes along |
|---|---|
| `win-x64`, `win-x86`, `win-arm64` | `powersharp_render.dll` beside the program |
| `linux-x64`, `linux-arm64`, `linux-arm` (glibc 2.17 or later), `linux-musl-x64`, `linux-musl-arm64` | `libpowersharp_render.so` |
| `osx-x64`, `osx-arm64` | `libpowersharp_render.dylib` |
| `android-arm64`, `android-x64`, `android-arm`, `android-x86` | One `.so` for each, in the application package |
| `ios-arm64`, `iossimulator-*`, `tvos-arm64`, `tvossimulator-arm64`, `maccatalyst-*` | A static library that becomes part of the application |

On every other system the managed rasterizer draws. The binding looks for the library in this order: `LibraryPath`, the folder of the program, `runtimes/<rid>/native` below it, and then where the system looks.

**NativeAOT.** The binding calls the library through function pointers and needs no code at run time, so it works in a program published with `PublishAot`. The library stays a file of its own beside the program.

**iOS, tvOS and Mac Catalyst.** These systems load no libraries of an application, so the package links the core into it. The binding then finds it under the name `__Internal`, and `LibraryPath` has no effect. There is nothing to set: the package brings the build step, which runs when the project has a runtime identifier.

**The browser.** The package can have a library for `browser-wasm`, which .NET links into the runtime of your app when it is published. That needs the workload: `dotnet workload install wasm-tools`. Without the workload, or with the property `PowerSharpNativeWebAssembly` set to `false`, the app is built as before and draws with the managed rasterizer.

## Compare the two

Draw the slide twice, once with `RasterBackendKind.Managed`:

```csharp
var managedOnly = new RasterOptions { Width = 1280, Backend = RasterBackendKind.Managed };
using RenderedImage expected = slide.RenderToImage(managedOnly);
using RenderedImage actual = slide.RenderToImage(withCore);
```

- **Pictures.** At least 99.9 percent of the pixels differ by at most 2 of 255 in each channel, and none by more than 16. `IsWithinTolerance` in the sample checks that. A larger difference is a mistake of ours: please report the slide.
- **Time.** Draw one page with each before you start the clock, because the first page also compiles code and fills caches. Then take the median of at least 15 renders of your own slides, with nothing else running, and check `Backend` of a picture. If it says `Managed`, you measured the managed rasterizer twice.

In the repository the sample runs with a library that you built yourself:

```bash
cd native
cargo build --release --locked
cd ../samples/NativeRendering
dotnet run -c Release -- ../../native/target/release/libpowersharp_render.so
```

The name is `libpowersharp_render.dylib` on macOS and `powersharp_render.dll` on Windows. [Working on the native core](../dev/native.md) is for those who change it.
