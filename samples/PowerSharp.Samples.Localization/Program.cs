// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Exports the texts of a deck as XLIFF, fills in pseudo targets, imports them, and looks at the layout for longer texts and for a right-to-left language.

using System.Globalization;
using PowerSharp;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Samples.Localization;
using PowerSharp.Shapes;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Layouts[0]);
slide.Shapes.Shapes.Clear();
VectorShape title = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(60), Length.FromPoints(40), Length.FromPoints(600), Length.FromPoints(80)), "Quarterly report");
VectorShape button = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(60), Length.FromPoints(160), Length.FromPoints(150), Length.FromPoints(30)), "Read the numbers");

string xliff = Translation.Export(deck, "de-DE");
XliffImportResult result = Translation.Import(deck, Translation.FillTargets(xliff));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{result.UpdatedUnitCount} of {result.UnitCount} texts, {result.Issues.Count} issues"));
Console.WriteLine(title.TextBody!.GetPlainText());

button.TextBody!.SetText("Read the numbers");
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Texts that may not fit: {Translation.FindRisks(deck).Length}"));

double before = title.Transform!.Offset!.Value.X.ToPoints();
Console.WriteLine("Mirrored: " + Translation.Mirror(deck, "ar-SA").Succeeded);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The title moved from {before} to {title.Transform!.Offset!.Value.X.ToPoints()} points"));
