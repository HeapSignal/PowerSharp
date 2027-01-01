# Get started

Make a slide, save it as PowerPoint and PDF, and open a deck that you already have. You need the .NET 10 SDK or a newer one. You do not need Office.

## Install

`PowerSharp.Conversion` has the presentation model and every import and export format. `PowerSharp` alone reads, edits and writes decks without drawing them.

```shell
dotnet new console -o FirstDeck
cd FirstDeck
dotnet add package PowerSharp.Conversion --prerelease
```

PowerSharp is a pre-release: without `--prerelease`, NuGet finds no version.

### Packages from a clone

To use a version that is not on nuget.org, build the packages in a clone of the repository. That needs the .NET 11 SDK and the ASP.NET Core runtime 10.

```shell
dotnet pack PowerSharp.slnx -c Release -p:AllowManagedOnlyNativePackage=true -o artifacts/packages
```

Then, in the folder `FirstDeck`, name the folder of the packages as a source before you add the package:

```shell
dotnet new nugetconfig
dotnet nuget add source /path/to/PowerSharp/artifacts/packages --name powersharp-local --configfile nuget.config
dotnet add package PowerSharp.Conversion --prerelease
```

## Make a deck

Put this into `Program.cs`. Positions and sizes are values of `Length`, so inches, points and centimeters cannot be mixed up.

```csharp
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

using var deck = Presentation.Create();
SlideLayout blank = deck.Layouts.First(layout => layout.LayoutType == SlideLayoutKind.Blank);
Slide slide = deck.Slides.Add(blank);

var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(5), Length.FromInches(2));
VectorShape box = slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, bounds, "Hello from C#");
box.Name = "Greeting";

deck.Save("first.pptx");
_ = deck.SaveAsPdf("first.pdf");
```

Run it with `dotnet run`. `first.pptx` opens in PowerPoint as an ordinary, editable deck.

## Open and change a deck

`Load` finds out the format itself. What PowerSharp does not know stays in the file as it is.

```csharp
using PowerSharp;

using var report = Presentation.Load("first.pptx");
_ = report.ReplaceText("Hello", "Good morning");
Console.WriteLine($"{report.Slides.Count} slide(s)");
report.Save("changed.pptx");
```

## Where to go next

- [Everyday tasks](everyday-tasks.md): titles and bullets, a chart from a CSV file, templates, logos, merging, pictures, notes, themes and passwords.
- [Presentations and slides](slides.md): layouts, sections, notes and slide numbers.
- [Text](text.md) and [Shapes and geometry](shapes.md): what stands on a slide.
- [File formats](file-formats.md): what each format can hold.
- [Working on a deck as an agent](agents.md): let a model edit a deck with checked operations.
