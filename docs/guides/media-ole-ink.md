# Media, embedded objects and ink

Video, audio, embedded files (OLE objects) and ink are shapes. PowerSharp stores and returns their bytes; it never plays or runs them.

<!-- snippet-context
static Slide slide = null!;
static byte[] mp4 = null!;
static byte[] workbook = null!;
static Stream captions = null!;
static Rect2D bounds;
-->

The examples need the package `PowerSharp` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
```

They use what your program has already: `slide` (`Slide`), `mp4` (`byte[]`), `workbook` (`byte[]`), `captions` (`Stream`) and `bounds` (`Rect2D`).

## Video with captions

```csharp
VideoShape video = slide.Shapes.Shapes.AddVideo(mp4, bounds, "video/mp4");
_ = video.Captions.AddWebVtt(captions, "English", "en");
```

## An embedded file

The file comes from memory or from a stream.

```csharp
EmbeddedObjectShape frame = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "budget.xlsx"), bounds);
```

See the samples [VideoWithCaptionsSample](../../samples/Media/VideoWithCaptionsSample/Program.cs) and [EmbedWorkbookSample](../../samples/Media/EmbedWorkbookSample/Program.cs), which also reads the embedded file back.
