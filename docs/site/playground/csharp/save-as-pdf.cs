using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Export.Pdf;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

using var deck = Presentation.Load("harbor.pptx");

// A browser has no fonts for programs, so the playground puts two into the folder "fonts". On your computer you can leave this out.
var drawing = new RenderOptions
{
    Fonts = new FontOptions
    {
        Sources = new FontSourceSet { Folders = ["fonts"], IncludeSystemFonts = false },
        DefaultRegularFont = "Archivo",
    },
};

_ = deck.SaveAsPdf("harbor.pdf", new PdfExportOptions { Rendering = drawing });

// The first slide, with columns that grow.
Slide first = deck.Slides[0];
Animate(first, "Chart", AnimationPreset.Wipe, AnimationVariant.Bottom, 1.5);
using (RenderedImage image = first.RenderToImage(new RasterOptions { Width = 1280 }, drawing))
{
    image.Save("harbor.png");
}

// A second slide that shows the picture of the first one.
Slide second = deck.Slides.AddCopy(first);
_ = second.Shapes.Shapes.Remove(second.Shapes.Shapes.First(shape => shape.Name == "Chart"));
_ = second.Shapes.Shapes.Remove(second.Shapes.Shapes.First(shape => shape.Name == "Line"));
second.Background.SetFill(Fill.Solid(ColorSpec.FromHex("3A1A3D")));
Write("Title", 0, "That slide, as a picture");
Write("Note", 0, $"{new FileInfo("harbor.png").Length / 1000}");
Write("Note", 1, "kilobytes of PNG");
var place = new Rect2D(Length.FromInches(0.8), Length.FromInches(2.95), Length.FromInches(6.6), Length.FromInches(3.7125));
PictureShape picture = second.Shapes.Shapes.AddPicture(deck.Images.AddFile("harbor.png").Reference, place);
picture.Name = "Picture";
picture.Transform = picture.Transform! with { Rotation = Angle.FromDegrees(-3) };
picture.Format.Line = LineProperties.Solid(ColorSpec.FromHex("F4FAF8"), Length.FromPoints(8));
Animate(second, "Picture", AnimationPreset.Fly, AnimationVariant.Bottom, 0.9);

deck.Save("copy.pptx");
Console.WriteLine("Three files. Download them below.");

void Write(string shape, int paragraph, string text) =>
    ((VectorShape)second.Shapes.Shapes.First(s => s.Name == shape)).TextBody!.Paragraphs[paragraph].Runs.First().Text = text;

static void Animate(Slide slide, string shape, AnimationPreset type, AnimationVariant from, double seconds)
{
    _ = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.Shapes.First(s => s.Name == shape),
        EffectPresets.Resolve(type, from), EffectTrigger.WithPrevious, new EffectOptions { Duration = TimeSpan.FromSeconds(seconds) });
    SlideTransition transition = slide.GetOrCreateTransition();
    transition.Set(TransitionKind.Fade);
    transition.AdvanceAfter = TimeSpan.FromSeconds(4);
}
