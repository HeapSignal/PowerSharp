# Rendering in the browser

PowerSharp draws slides inside a web page with .NET WebAssembly. The presentation stays in the browser: no server opens it and no server draws it.

Two samples show this. Neither needs a package besides .NET itself, a workload or unsafe code.

| Sample | What it does |
|---|---|
| [PowerSharp.Samples.BrowserRendering](../../samples/PowerSharp.Samples.BrowserRendering/Program.cs) | Shows one slide at a time on a canvas, in the resolution of the screen. This guide walks through it |
| [PowerSharp.Samples.BrowserWasm](../../samples/PowerSharp.Samples.BrowserWasm/Program.cs) | Shows all slides as pictures and saves the presentation as PDF |

```bash
dotnet publish samples/PowerSharp.Samples.BrowserRendering -c Release
```

The page is then in `samples/PowerSharp.Samples.BrowserRendering/bin/Release/net10.0/publish/wwwroot`. Any server of static files can serve it; `.wasm` files need the content type `application/wasm`.

<!-- snippet-context
static byte[] deck = null!;
static byte[] font = null!;
static Presentation presentation = null!;
static int index;
static int width;
static string pixels = null!;
static FontOptions fonts = null!;
static RenderedImage image = null!;
-->

The examples need the package `PowerSharp.Rendering` and these namespaces:

```csharp
using System.Collections.Generic;
using System.IO;
using PowerSharp;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
```

They use what your program has already: `deck` (`byte[]`), `font` (`byte[]`), `index` (`int`), `width` (`int`) and `pixels` (`string`).

## The project

The project uses the SDK `Microsoft.NET.Sdk.WebAssembly` with `browser-wasm` as its runtime identifier. These settings matter:

| Setting | Why |
|---|---|
| `WasmEnableSIMD=true` | The drawing code then uses the vector instructions of WebAssembly. Every current browser has them. With `false` the pixels are the same and drawing takes longer; that build links the runtime again and needs the workload `wasm-tools-net10` |
| `WasmEnableThreads=false` | The runtime has one thread, and PowerSharp needs no more |
| `InvariantGlobalization=true` | PowerSharp does not depend on a culture, so the page does not have to load the culture data |
| `TrimMode=full` | Only the code that is used is published |

## Fonts

A browser gives a program no fonts, not even those of the computer. Your application has to bring every font that it draws with: as an embedded resource, as the samples do, or as a file that the page loads. Turn the system fonts off and name a font that stands in for those that a presentation asks for and you do not have:

```csharp
var fonts = new FontOptions
{
    Sources = new FontSourceSet { MemoryFonts = [font], IncludeSystemFonts = false },
    DefaultRegularFont = "Noto Sans",
    DefaultEastAsianFont = "Noto Sans",
    DefaultSymbolFont = "Noto Sans",
};
using Presentation presentation = Presentation.Load(new MemoryStream(deck), new LoadOptions { Fonts = fonts });
```

A script that the font does not have is drawn with the box for missing letters, so choose fonts for the languages of your users. The samples use Noto Sans under the SIL Open Font License and offer the license on the page. Check that the license of your fonts lets you give them to visitors.

## Drawing on a canvas

Keep one `RenderSession` and one `ManagedRasterBackend` for as long as the presentation is open. They hold the fonts, the pictures and the shapes of letters, so the second slide is drawn faster than the first.

```csharp
using RenderSession session = RenderSession.Create(presentation, new RenderOptions { Fonts = fonts });
IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
var backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer });

ScenePage page = session.BuildPage(pages[index]);
using RenderedImage image = backend.Render(page.DisplayList, new RasterOptions { Width = width });
```

`RenderedImage.Pixels` has red, green, blue and alpha of each pixel, and alpha is not multiplied in. `ImageData` of a canvas wants the same, so nothing has to be encoded as PNG and decoded again. The sample writes the pixels into the file system that the runtime has in memory, and the page takes them from there as one array:

```csharp
using (FileStream file = File.Create(pixels))
{
    for (int y = 0; y < image.Height; y++)
    {
        file.Write(image.Pixels.GetRowSpan(y));
    }
}
```

```js
const pixels = runtime.Module.FS.readFile('/slide.rgba');
canvas.width = width;
canvas.height = height;
canvas.getContext('2d').putImageData(new ImageData(new Uint8ClampedArray(pixels.buffer), width, height), 0, 0);
```

For a sharp picture the canvas needs one pixel for each pixel of the screen: its width in CSS pixels times `devicePixelRatio`. [canvas.js](../../samples/PowerSharp.Samples.BrowserRendering/wwwroot/canvas.js) measures it, and a `ResizeObserver` in [main.js](../../samples/PowerSharp.Samples.BrowserRendering/wwwroot/main.js) draws the slide again when the window or the zoom changes.

`[JSImport]` can hand the pixels over with one copy less. Its generated code needs `AllowUnsafeBlocks`, which the samples of this repository do not use.

## Limits

- **The managed renderer.** It draws in the browser unless you ask for the native core. The package `PowerSharp.Rendering.Native` can link the core into the runtime when the workload `wasm-tools` is installed ([systems of the native core](native-core.md#systems)). The core is tested less here than on other systems, and the property `PowerSharpNativeWebAssembly=false` leaves it out. The pixels of the managed renderer are those of the managed renderer on Windows, Linux and macOS: a weekly job compares every conformance scene in headless Chromium with the committed hashes.
- **One thread.** Drawing runs on the thread of the page, which cannot react in the meantime. Draw one slide in each step and give the browser time between two steps, as `letThePageDraw` in the samples does. Options such as `MaxDegreeOfParallelism` have no effect.
- **Speed.** The published program is interpreted, with a compiler for the parts that run often. The typical slide of the tests (40 shapes with gradients, pictures and a shadow) at 1920 × 1080 took about 1.7 seconds in Chrome 159 on an Apple M2 Max, more than the goal of 0.4 seconds. A slide with three shapes and a line of text took 0.2 seconds the first time at 1272 × 716 and 0.03 seconds when it was drawn again at 872 × 491. Compiling the program ahead of time (`RunAOTCompilation=true`, with the workload `wasm-tools-net10`) should shorten this and makes the download larger; this repository has not measured it.
- **Memory.** A WebAssembly program can address at most 4 GB, and a browser on a telephone gives it much less. A picture takes 4 bytes for each pixel: 8 MB for 1920 × 1080, and twice that while it is copied. Large photographs in a presentation are decoded in full. Dispose pictures, sessions and presentations as soon as you can.
- **No files and no network.** `Presentation.Load` with a path reads the file system in memory. Linked pictures are not loaded unless you give `RenderOptions.Resources` a resolver.

## Trimming and the size of the download

`dotnet publish` removes the code that is not used, and PowerSharp publishes without a warning of the trimmer. The published sample has 52 files with 26.8 MB, of which the browser loads 7.8 MB when the server compresses them with Brotli and 9.8 MB with gzip. That includes the .NET runtime and the font (0.4 MB).

Let your server compress the files, or publish with `CompressionEnabled=true`, which writes `.br` and `.gz` files beside them; the samples turn that off because a plain file server does not use them. The names of the files in `_framework` change with their content, so browsers can keep them for a long time.

For the sizes of other kinds of applications see [Deployment profiles](deployment-profiles.md).

## Checks

[tools/WasmHeadlessRunner](../../tools/WasmHeadlessRunner/WasmHeadlessRunner.cs) opens a presentation in the published sample in headless Chromium, reads the pixels of the canvas and compares them with those that the library draws outside of a browser:

```bash
dotnet run tools/WasmHeadlessRunner/WasmHeadlessRunner.cs -- sample --browser <path of Chromium>
```

With `time` in place of `sample` it measures the typical slide of the test app `tests/PowerSharp.Rendering.Wasm.Tests` (publish that first) at 1920 × 1080. The weekly workflow does the same and keeps the median as the trend `raster.wasm.typical1080p`; the budget is NFR-RAS-010 of [spec 25](../spec/25-raster-backend.md).
