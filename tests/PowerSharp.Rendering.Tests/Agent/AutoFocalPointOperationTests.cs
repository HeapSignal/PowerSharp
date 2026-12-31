// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Images;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>T14.29.02: <c>"focalPoint": "auto"</c> of <c>addPicture</c>, <c>replaceImage</c> and <c>cropImage</c> (spec 14 section 12.3, FR-IMG-120).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-120")]
public sealed class AutoFocalPointOperationTests
{
    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };
    private static readonly FocalPointJson s_auto = new(JsonElement.Parse("\"auto\""));

    [TestMethod]
    public void AddPicture_CoversTheBoundsAroundTheSubject()
    {
        using var deck = new CompressionDeck();
        byte[] png = Subject();
        AddPictureOperation add = Add(deck, png) with { FocalPoint = s_auto };

        Apply(deck, add);

        PictureShape frame = deck.Slide.Shapes.Shapes.OfType<PictureShape>().Single();
        Assert.AreEqual(Expected(png, static (picture, focus) => picture.CropToFill(focus)), frame.Fill.SourceRect);
        Assert.IsGreaterThan(0.4, frame.Fill.SourceRect!.Value.Left.ToFraction(), "The subject is at the right.");

        // The view shows the crop that was found.
        string view = deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout)).ToJson();
        StringAssert.Contains(view, "\"crop\":{", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AddPicture_ThatShowsTheWholeImage_IsNotCropped()
    {
        using var deck = new CompressionDeck();
        Apply(deck, Add(deck, Subject()) with { FocalPoint = s_auto, Fit = PictureFit.Contain });

        Assert.IsNull(deck.Slide.Shapes.Shapes.OfType<PictureShape>().Single().Fill.SourceRect);
    }

    [TestMethod]
    public void ReplaceImage_CoversTheFrameAroundTheSubject()
    {
        using var deck = new CompressionDeck();
        byte[] png = Subject();
        PictureShape frame = deck.Picture(deck.Add(CompressionDeck.Png(50, 50)), CompressionDeck.Inch, CompressionDeck.Inch);

        Apply(deck, new ReplaceImageOperation { Target = ElementRef.Of(frame).ToString(), Source = Source(png), FocalPoint = s_auto });

        Assert.AreEqual(Expected(png, static (picture, focus) => picture.CropToFill(focus)), frame.Fill.SourceRect);
    }

    [TestMethod]
    public void CropImage_KeepsTheSubjectInView()
    {
        using var deck = new CompressionDeck();
        byte[] png = Subject();
        PictureShape frame = deck.Picture(deck.Add(png), CompressionDeck.Inch, CompressionDeck.Inch);
        var crop = new CropImageOperation { Target = ElementRef.Of(frame).ToString(), Mode = CropMode.Fill, FocalPoint = s_auto };

        Assert.AreEqual(ApplyStatus.Applied, deck.Presentation.Apply([crop], s_services with { DryRun = true }).Status);
        Assert.IsNull(frame.Fill.SourceRect);

        Apply(deck, crop);
        Assert.AreEqual(Expected(png, static (picture, focus) => picture.CropToFill(focus)), frame.Fill.SourceRect);

        Apply(deck, new CropImageOperation { Target = crop.Target, Mode = CropMode.Reset });
        Apply(deck, crop with { Mode = null, AspectRatio = new AspectRatioJson(JsonElement.Parse("\"1:2\"")) });
        Assert.AreEqual(Expected(png, static (picture, focus) => picture.CropToAspectRatio(0.5, focus)), frame.Fill.SourceRect);
    }

    [TestMethod]
    public void AnSvg_HasASubjectToo()
    {
        using var deck = new CompressionDeck();
        AddPictureOperation add = Add(deck, []) with
        {
            Source = new ImageSourceSpecJson { Svg = "<svg xmlns='http://www.w3.org/2000/svg' width='400' height='200'><rect width='400' height='200' fill='white'/><circle cx='100' cy='80' r='25' fill='red'/></svg>" },
            FocalPoint = s_auto,
        };

        Apply(deck, add);

        // Half of the width shows, around 0.25: nothing is cut off at the left.
        RelativeRect crop = deck.Slide.Shapes.Shapes.OfType<PictureShape>().Single().Fill.SourceRect!.Value;
        Assert.IsTrue(crop.Left.ToFraction() < 0.06 && crop.Right.ToFraction() > 0.44, crop.ToString());
    }

    [TestMethod]
    public void Errors()
    {
        using var deck = new CompressionDeck();
        byte[] damaged = CompressionDeck.Png(40, 40)[..45];
        PictureShape good = deck.Picture(deck.Add(Subject()), CompressionDeck.Inch, CompressionDeck.Inch);
        PictureShape bad = deck.Picture(deck.Add(damaged), CompressionDeck.Inch, CompressionDeck.Inch);
        DeckOperation[] needService =
        [
            Add(deck, Subject()) with { FocalPoint = s_auto },
            new ReplaceImageOperation { Target = ElementRef.Of(good).ToString(), Source = Source(Subject()), FocalPoint = s_auto },
            new CropImageOperation { Target = ElementRef.Of(good).ToString(), Mode = CropMode.Fill, FocalPoint = s_auto },
        ];
        foreach (DeckOperation operation in needService)
        {
            OpError error = deck.Presentation.Apply([operation], ApplyOptions.Default).Errors.Single();
            Assert.AreEqual(("PSA1413", "/ops/0/focalPoint"), (error.Code, error.JsonPointer), operation.Op);
        }

        // Only the search for the subject needs the pixels.
        AddPictureOperation unreadable = Add(deck, damaged);
        Assert.AreEqual(ApplyStatus.Applied, deck.Presentation.Apply([unreadable], s_services with { DryRun = true }).Status);
        Assert.AreEqual("PSA1401", deck.Presentation.Apply([unreadable with { FocalPoint = s_auto }], s_services).Errors.Single().Code);
        Assert.AreEqual("PSA1401", deck.Presentation.Apply([new CropImageOperation { Target = ElementRef.Of(bad).ToString(), Mode = CropMode.Fill, FocalPoint = s_auto }], s_services).Errors.Single().Code);
    }

    // The same edit through the API.
    private static RelativeRect? Expected(byte[] png, Action<PictureShape, FocalPoint> edit)
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(png);
        PictureShape frame = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);
        edit(frame, FocalPoint.Choose(image, FocalPointMode.Auto, RenderingLayoutServices.Default.Images));
        return frame.Fill.SourceRect;
    }

    private static byte[] Subject()
    {
        using RasterImage subject = NearDuplicateTests.Subject();
        return CompressionDeck.Encode(subject, new PngEncoderOptions());
    }

    private static AddPictureOperation Add(CompressionDeck deck, byte[] png)
    {
        return new AddPictureOperation
        {
            Target = ElementRef.Of(deck.Slide).ToString(),
            Source = Source(png),
            Bounds = new BoundsJson { X = LengthJson.FromEmu(0), Y = LengthJson.FromEmu(0), Width = LengthJson.FromEmu(CompressionDeck.Inch), Height = LengthJson.FromEmu(CompressionDeck.Inch) },
            Fit = PictureFit.Cover,
        };
    }

    private static ImageSourceSpecJson Source(byte[] png)
    {
        return new ImageSourceSpecJson { DataUri = "data:image/png;base64," + Convert.ToBase64String(png) };
    }

    private static void Apply(CompressionDeck deck, DeckOperation operation)
    {
        ApplyResult result = deck.Presentation.Apply([operation], s_services);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }
}
