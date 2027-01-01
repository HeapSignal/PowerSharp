# Pictures

How to add, crop, link and compress pictures. The blocks below are one program; `photoPath` is a PNG file of your own.

<!-- snippet-context
static string photoPath = null!;
static Presentation presentation = null!;
static Slide slide = null!;
static PresentationImage photo = null!;
static Rect2D box;
static PictureShape natural = null!;
static PictureShape covering = null!;
static PictureShape contained = null!;
-->

The examples need the package `PowerSharp.Rendering` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
```

They use what your program has already: `photoPath` (`string`).

## Adding a picture

An image is added to the presentation once and then placed in any number of frames. Identical bytes are stored once. Without bounds the frame has the natural size of the image; `Cover` fills the box and crops what does not fit, keeping the focal point in view (fractions of the width and height from the top left); `Contain` shows the whole image inside the box.

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
PresentationImage photo = presentation.Images.AddFile(photoPath);

var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(400), Length.FromPoints(300));
PictureShape natural = slide.Shapes.Shapes.AddPicture(photo.Reference);
PictureShape covering = slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Cover, new FocalPoint(0.5, 0.2));
PictureShape contained = slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Contain);
```

## Picture placeholders

`InsertPicture` puts a picture into a placeholder of the slide. The frame takes the place of the placeholder and stays linked to it, so that it follows the layout.

```csharp
SlideLayout withPicture = presentation.Layouts.First(layout => layout.Shapes.Shapes.Any(shape => shape.Placeholder?.Type == PlaceholderRole.Picture));
Slide captioned = presentation.Slides.Add(withPicture);
Shape placeholder = captioned.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderRole.Picture);
PictureShape inPlaceholder = captioned.Shapes.Shapes.InsertPicture(placeholder, photo.Reference);
```

## Crops

Crops change what the frame shows and never the stored pixels. Ratios are in 1/100000, so `new Ratio(10_000)` is 10 percent. `ResetSize` gives a frame the natural size of its image again.

```csharp
covering.CropToFill(FocalPoint.Center);
covering.CropToAspectRatio(16.0 / 9);
covering.SetCrop(new CropInsets(new Ratio(10_000), Ratio.Zero, new Ratio(10_000), Ratio.Zero));
covering.CropToShape(PresetShape.Ellipse);
contained.CropToFit();
covering.ResetCrop();
natural.ResetSize(ResetSizeMode.NaturalSizeFitToSlide);
```

`FocalPoint.Choose(image, FocalPointMode.Auto, service)` finds the part of the image that stands out, for `CropToFill` to keep in view. The service is `RenderingLayoutServices.Default.Images` of `PowerSharp.Rendering`. An agent asks for the same with `"focalPoint": "auto"` in `addPicture`, `replaceImage` and `cropImage`, and reads the result in the field `crop` of `DeckView`; without the service the operation is refused with PSA1413.

## Corrections

`SetPictureCorrections` of `PowerSharp.Rendering.Images` changes brightness, contrast, saturation, color temperature and sharpness. The corrected image is what every application shows; the original stays in the file, and the next correction starts from it, so corrections never add up and quality is not lost. Neutral values bring the original back.

```csharp
covering.SetPictureCorrections(new PictureCorrectionValues(Brightness: new Ratio(20_000), Contrast: new Ratio(-10_000)));
PictureCorrectionValues corrections = covering.Fill.Blip.GetPictureCorrections();
```

## SVG with a fallback

An SVG picture is stored with a raster image for applications that cannot show SVG. Give the raster yourself, as here, or pass an image processing service in `AddSvgOptions` to have it rendered; with neither, the fallback is a transparent pixel and PS1413 is reported.

```csharp
var svg = SvgPicture.FromText("<svg xmlns='http://www.w3.org/2000/svg' width='80' height='80'><circle cx='40' cy='40' r='30' fill='teal'/></svg>");
SvgImagePair pair = presentation.Images.AddSvg(svg, new AddSvgOptions(Fallback: File.ReadAllBytes(photoPath)));
PictureShape vector = slide.Shapes.Shapes.AddPicture(pair.Fallback.Reference, box);
vector.Fill = vector.Fill with { Blip = presentation.Images.CreateBlip(pair.Svg) };
ShapeGroup? shapes = vector.ConvertSvgToShapes(RenderingLayoutServices.Default.Images!);
```

The last line is optional: `ConvertSvgToShapes` turns such a picture into a group of editable shapes that looks the same. The group takes the place, the name and the ID of the picture; pass `keepPicture: true` to keep both, and `textAsShapes: true` to get outlines instead of text boxes. It needs the image service of `PowerSharp.Rendering` and returns `null` when the image cannot be converted. Agents use the operation `convertSvgToShapes`.

## Linked images

A link is kept beside the embedded image. PowerSharp never opens a link by itself: `EmbedLinkedImages` reads only through the resolver that you give, so you decide what may be read.

```csharp
var link = new Uri("https://example.com/photo.png");
covering.SetLink(link);
IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent>
{
    [link] = new ResourceContent(_ => new(File.OpenRead(photoPath)), Length: null, MediaType: "image/png"),
});
IReadOnlyList<LinkedImageResult> embedded = presentation.Images.EmbedLinkedImages(resolver);
```

## Compression

`CompressImages` reduces images to the resolution that their frames need and deletes cropped areas. It changes the presentation; to compress only the saved file, give the compression options to the save. `RemoveUnused` drops images that nothing shows. With `ContentAware` an image may also change its format when that saves a tenth of its bytes: a photograph stored as PNG becomes a JPEG file, a screenshot stored as JPEG a PNG file. The operation `compressImages` has the same choice as `contentAware`, and `compressPresentation` has it in `images`; the catalog `images` of `DeckView` shows the new formats.

Cropped areas of a JPEG file are cut off without encoding it again, so nothing gets worse; the cut is at the next block of 8 or 16 pixels, and the rest stays cropped.

```csharp
CompressionReport report = presentation.CompressImages(new PictureCompressionOptions(PictureResolution.Ppi150));
int removed = presentation.Images.RemoveUnused();
```

## Copies of the same picture

`FindNearDuplicates` of `PowerSharp.Rendering.Images` groups images that look alike although their bytes differ, such as copies in another size or quality. It compares brightness only, so look at a group before you replace one image by another. The lint rule PSL1408 also compares shape and color, and its fix replaces the later image by the earlier one.

## Samples

[InsertAndCrop](../../samples/Pictures/InsertAndCrop/Program.cs), [ExtractImages](../../samples/Pictures/ExtractImages/Program.cs) and [CompressDeck](../../samples/Pictures/CompressDeck/Program.cs) are complete programs.

## The same changes as operations

Agents and tools use operations. An operation addresses a shape by its reference. The picture operations are `addPicture`, `replaceImage`, `cropImage`, `scalePicture`, `setPictureLocks`, `setPictureCorrections`, `embedLinkedImages`, `setImageLink`, `compressImages` and `removeUnusedImages`; their schemas are in [the published schemas](../agents/schemas/README.md). `compressPresentation` does the usual steps against a large file in one operation: pictures, embedded fonts, unused media and unused layouts.

```csharp
string target = ElementRef.Of(contained).ToString();
ApplyResult result = presentation.Apply(
[
    new CropImageOperation { Target = target, Mode = CropMode.Fill },
    new SetPictureLocksOperation { Target = target, Locks = new PictureLocksJson { NoChangeAspect = true } },
]);
```
