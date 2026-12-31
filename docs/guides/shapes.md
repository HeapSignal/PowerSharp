# Shapes and geometry

The shape tree of a slide is `slide.Shapes.Shapes`. A position and size is a `Rect2D` of `Length` values, so units are always explicit.

<!-- snippet-context
static Slide slide = null!;
-->

The examples need the package `PowerSharp` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
```

They use what your program has already: `slide` (`Slide`).

## Add shapes and connect them

```csharp
ShapeList shapes = slide.Shapes.Shapes;
VectorShape start = shapes.AddGeometry(PresetShape.RoundRectangle, new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "Start");
VectorShape end = shapes.AddGeometry(PresetShape.Ellipse, new Rect2D(Length.FromInches(5), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "End");
_ = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(start, 3), ConnectorEndpoint.To(end, 1));
shapes.BringToFront(start);
```

`shapes.Remove(shape)` takes a shape off the slide.

## Find shapes and their place

`Descendants` goes into groups too. `GetSlideBounds` gives the bounds on the slide, after the rotation and the groups of the shape.

```csharp
foreach (Shape shape in slide.Shapes.Descendants())
{
    Rect2D bounds = shape.GetSlideBounds();
    Console.WriteLine($"{shape.Name}: {bounds}");
}
```

See [BuildFromTemplate](../../samples/DocumentModel/BuildFromTemplate/Program.cs) and [StylingSample](../../samples/Formatting/StylingSample/Program.cs).
