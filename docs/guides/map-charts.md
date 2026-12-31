# Map charts

A map chart (`ChartVariant.RegionMap`) colors countries, states, counties or postal codes by a value. The outlines of the regions are not in the data: the application that saved the chart got them from an online map service and put them into the file. PowerSharp calls no service, so it works with the outlines that the file has or that you supply.

<!-- snippet-context
static Chart chart = null!;
-->

The examples need the package `PowerSharp` and these namespaces:

```csharp
using PowerSharp.Charts;
```

They use what your program has already: `chart` (`Chart`).

## What works without outlines of your own

- A map that is loaded and saved keeps its outlines byte for byte, in both forms that files have.
- `RegionMapSettings` gives the projection, the names of regions, the colors and the area. `RegionMapSettings.Cache` gives the outlines as the file has them.
- A picture, a PDF or an SVG shows the map when the outlines are in the readable form (`cx:clear`). The other form (`cx:binary`) has no public description; the picture that the file keeps for older applications is drawn then, or a placeholder, and a diagnostic says so.
- A new map has no outlines. An application with a map service gets them when it opens the file.

You can change values, colors, the projection and the names that show, and you can remove regions.

## Edits that need other outlines

Two kinds of edits need outlines that the file may not have:

- a region that was not in the data and has no outline, and
- another `Area`, such as states instead of countries, when there are no outlines of such regions.

They throw `FeatureNotSupportedException` with the code `PSA3702`, and the chart stays as it was. The operations of agents fail with the same code. A map without any outlines is not checked.

## Supply outlines

`SetGeometry` replaces the outlines of the map. Give those of all regions that the map shows, the new ones too, and edit the data after that:

```csharp
var map = (RegionMapSettings)chart.Series[0].Extended!;

RegionGeometry north = new("North", [[new GeoPoint(50, 0), new GeoPoint(50, 10), new GeoPoint(55, 10), new GeoPoint(55, 0)]]);
RegionGeometry south = new("South", [[new GeoPoint(45, 0), new GeoPoint(45, 10), new GeoPoint(50, 10), new GeoPoint(50, 0)]]);
map.SetGeometry("Example outlines", RegionMapArea.DataOnly, [north, south], attribution: "Outlines: example");

chart.Series[0].AddPoint("South", 12);
```

- Latitudes come first, in degrees; places are rounded to a hundred-thousandth of a degree.
- A region can have several rings: islands and other parts, and the holes in them.
- The name must be the one in the categories of the chart. When names are ambiguous, set `RegionGeometry.Id` and give the same identifiers to the data with `DataSeries.SetEntityIds`.
- Check the license of the outlines, and pass the note that it asks for as `attribution`.

PowerSharp draws these outlines. Other applications may ask their own map service for the regions instead.
