# PowerSharp.Rendering.Native

Bindings to the optional Rust rendering core. When no native build exists for a platform, PowerSharp uses the managed rasterizer instead.

> **Status: pre-release.** The API can still change. No system uses the core by itself yet: a render uses it when you ask for it. It follows chapter 26 (native core) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Rendering.Native --prerelease
```

## Usage

Create a factory and give it to the options of a picture. A page that the core cannot draw is drawn by the managed rasterizer, with the same result within a small tolerance.

```csharp
using System;
using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;

using var presentation = Presentation.Load("deck.pptx");
IRasterBackendFactory factory = NativeRenderCore.CreateFactory(new NativeBackendOptions(NativeMode.Prefer));
using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions
{
    Width = 1920,
    BackendOptions = RasterBackendOptions.Default with { Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) },
});
image.Save("slide-1.png");
Console.WriteLine($"Drawn by {image.Backend}");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
