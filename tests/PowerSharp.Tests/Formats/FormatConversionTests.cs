// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.Formats;

/// <summary>Tests of what a presentation keeps in the binary and the OpenDocument format, and that what it loses is in the report.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormatConversionTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(200, 30, 40);

    private static Rect2D Box => new(Length.FromCentimeters(2), Length.FromCentimeters(3), Length.FromCentimeters(12), Length.FromCentimeters(6));

    private static (Presentation Source, VectorShape Shape) Create(string text = "First line")
    {
        var presentation = Presentation.Create();
        SlideLayout blank = presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Blank);
        return (presentation, presentation.Slides.Add(blank).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box, text));
    }

    // The options without the private copies of a round trip, so that the test sees what the format itself holds.
    private static Presentation Convert(Presentation source, DocumentFormat format, List<ConversionLoss>? losses = null)
    {
        var collector = new ConversionReportCollector();
        using var stream = new MemoryStream();
        if (format == DocumentFormat.Ppt)
        {
            source.Save(stream, format, new SaveOptions { Ppt = new PptSaveOptions { WriteRoundTripRecords = false, PreserveDowngradedOoxml = false, ReportCollector = collector } });
        }
        else
        {
            source.Save(stream, format, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector } });
        }

        losses?.AddRange(collector.Report!.Losses);
        stream.Position = 0;
        return Presentation.Load(stream);
    }

    private static VectorShape FirstShape(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<VectorShape>().First();
    }

    private static void AssertReports(DocumentFormat format, string feature, Action<VectorShape> change)
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            change(shape);
            var losses = new List<ConversionLoss>();
            using Presentation converted = Convert(source, format, losses);
            Assert.Contains(feature, losses.Select(static loss => loss.Feature).ToList());
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-353")]
    public void TextThatIsFitted_HasTheSizesOfTheFitInPpt()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            TextBody body = shape.TextBody!;
            ((Run)body.Paragraphs[0].Items[0]).Properties.Size = Length.FromPoints(44);
            body.Paragraphs[0].Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
            body.Properties.Autofit = new Autofit.Normal(new Ratio(92_500), Ratio.FromPercent(20));
            var losses = new List<ConversionLoss>();
            using Presentation converted = Convert(source, DocumentFormat.Ppt, losses);

            Paragraph paragraph = FirstShape(converted).TextBody!.Paragraphs[0];
            Assert.AreEqual(Length.FromPoints(41), ((Run)paragraph.Items[0]).GetEffective().Size);
            Assert.AreEqual(TextSpacing.FromPercent(Ratio.FromPercent(70)), paragraph.GetEffective().LineSpacing);
            Assert.AreEqual(ConversionLossKind.Approximated, losses.Single(static loss => loss.Feature == "text.autofit").Kind);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-352")]
    public void LevelsAboveTheFifth_AreIndentedFurtherAfterPpt()
    {
        (Presentation source, _) = Create();
        using (source)
        {
            using Presentation converted = Convert(source, DocumentFormat.Ppt);
            ListStyle levels = converted.DefaultTextStyle;
            for (int level = 5; level < 9; level++)
            {
                Assert.AreEqual(levels.GetLevel(level - 1)!.MarginLeft!.Value + Length.FromInches(0.5), levels.GetLevel(level)!.MarginLeft);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    public void ALineInsideTheOutline_StaysInsideInPpt()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            shape.Format.Line = new LineProperties(width: Length.FromPoints(6), alignment: PenAlignment.Inset, fill: new SolidFill(s_red));
            using Presentation converted = Convert(source, DocumentFormat.Ppt);
            Assert.AreEqual(PenAlignment.Inset, FirstShape(converted).GetEffectiveFormat().Line.Alignment.Value);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-350")]
    public void WhatPptCannotHold_IsReported()
    {
        AssertReports(DocumentFormat.Ppt, "text.anchor", static shape => shape.TextBody!.Properties.Anchor = TextAnchor.Justified);
        AssertReports(DocumentFormat.Ppt, "text.vertical", static shape => shape.TextBody!.Properties.VerticalType = VerticalTextKind.MongolianVertical);
        AssertReports(DocumentFormat.Ppt, "text.upright", static shape => shape.TextBody!.Properties.Upright = true);
        AssertReports(DocumentFormat.Ppt, "text.overflow", static shape => shape.TextBody!.Properties.VerticalOverflow = TextVerticalOverflow.Ellipsis);
        AssertReports(DocumentFormat.Ppt, "fill.picture.crop", static shape => shape.Format.Fill = Picture(shape));
        AssertReports(DocumentFormat.Ppt, "fill.picture.crop", static shape => shape.Presentation!.Slides[0].Background.SetFill(Picture(shape)));
        AssertReports(DocumentFormat.Ppt, "fill.picture.tile", static shape => shape.Format.Fill = Picture(shape) with
        {
            SourceRect = null,
            Mode = TileMode.Default with { ScaleX = Ratio.FromPercent(50) },
        });

        static PictureFill Picture(Shape shape)
        {
            PresentationImage image = shape.Presentation!.Images.Add(SmartArtDeck.Png(4));
            return new PictureFill(new Blip(image.Reference), sourceRect: new RelativeRect(Ratio.FromPercent(10), Ratio.Zero, Ratio.Zero, Ratio.Zero));
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-404")]
    public void WhatOdpCannotHold_IsReported()
    {
        AssertReports(DocumentFormat.Odp, "text.outline", static shape => FirstRun(shape).Outline = new LineProperties(width: Length.FromPoints(1), fill: new SolidFill(s_red)));
        AssertReports(DocumentFormat.Odp, "text.effects", static shape => FirstRun(shape).Effects = new EffectList(Glow: new Glow(s_red, Length.FromPoints(3))));
        AssertReports(DocumentFormat.Odp, "text.anchor", static shape => shape.TextBody!.Properties.Anchor = TextAnchor.Justified);
        AssertReports(DocumentFormat.Odp, "text.overflow", static shape => shape.TextBody!.Properties.VerticalOverflow = TextVerticalOverflow.Ellipsis);
        AssertReports(DocumentFormat.Odp, "graphicFrame.Control", static shape => ((Slide)shape.Tree!.Parent!).Controls.AddWindowsMediaPlayer(Box, new Uri("https://example.com/film.wmv")));

        static RunProperties FirstRun(VectorShape shape)
        {
            return ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties;
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-400")]
    public void ThePictureOfAControl_IsWrittenToOdp()
    {
        (Presentation source, _) = Create();
        using (source)
        {
            _ = source.Slides[0].Controls.AddWindowsMediaPlayer(Box, new Uri("https://example.com/film.wmv"));
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            Assert.HasCount(1, converted.Slides[0].Shapes.Shapes.OfType<PictureShape>().ToList());
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-380")]
    public void ThePictureOfABullet_IsACharacterInOdpAndReported()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            PresentationImage image = source.Images.Add(SmartArtDeck.Png(4));
            shape.TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.Picture(image.Reference);
            var losses = new List<ConversionLoss>();
            using Presentation converted = Convert(source, DocumentFormat.Odp, losses);
            Assert.AreEqual(BulletKind.Character, FirstShape(converted).TextBody!.Paragraphs[0].GetEffective().Bullet.Kind);
            Assert.Contains("outline.bullet.picture", losses.Select(static loss => loss.Feature).ToList());
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-380")]
    public void ALevelWithoutABullet_IsKeptInOdp()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            shape.TextBody!.Paragraphs[0].Properties.Level = 2;
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            Paragraph paragraph = FirstShape(converted).TextBody!.Paragraphs[0];
            Assert.AreEqual(2, paragraph.Properties.Level);
            Assert.AreEqual(BulletKind.None, paragraph.GetEffective().Bullet.Kind);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(8)]
    [DataRow(12)]
    [Requirement("FR-ODP-380")]
    public void TheFormatOfADate_IsKeptInOdp(int format)
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            _ = shape.TextBody!.Paragraphs[0].AppendField(TextFieldKind.DateTimeFormat(format));
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            Assert.AreEqual(format, FirstShape(converted).TextBody!.Paragraphs[0].Items.OfType<TextField>().Single().Type.DateTimeFormatNumber);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-380")]
    public void ANumberThatBeginsAgain_IsKeptInOdp()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            TextBody body = shape.TextBody!;
            int[] starts = [1, 2, 3, 1];
            for (int i = 0; i < starts.Length; i++)
            {
                Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
                _ = i == 0 ? null : paragraph.AppendRun("Another line");
                paragraph.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, starts[i]);
            }

            string?[] before = [.. body.Paragraphs.Select(static paragraph => paragraph.GetEffectiveBullet().Label)];
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            Assert.AreSequenceEqual(before, [.. FirstShape(converted).TextBody!.Paragraphs.Select(static paragraph => paragraph.GetEffectiveBullet().Label)]);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-380")]
    public void EmptyParagraphs_DoNotCountInTheNumbersOfOdp()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            TextBody body = shape.TextBody!;
            string[] texts = ["First line", string.Empty, string.Empty, "Fourth line", "Fifth line"];
            for (int i = 0; i < texts.Length; i++)
            {
                Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
                if (i > 0 && texts[i].Length > 0)
                {
                    _ = paragraph.AppendRun(texts[i]);
                }

                paragraph.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
            }

            using Presentation converted = Convert(source, DocumentFormat.Odp);
            IReadOnlyList<Paragraph> read = FirstShape(converted).TextBody!.Paragraphs;
            Assert.AreEqual("1.", read[0].GetEffectiveBullet().Label);
            Assert.AreEqual("2.", read[3].GetEffectiveBullet().Label);
            Assert.AreEqual("3.", read[4].GetEffectiveBullet().Label);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-378")]
    public void TheLettersOfWordArt_KeepTheirFillAndOutlineInOdp()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            shape.Format.Fill = Fill.None;
            shape.TextBody!.Properties.Warp = new TextWarp(TextWarpPreset.Wave1);
            shape.TextBody.Properties.FromWordArt = true;
            RunProperties letters = ((Run)shape.TextBody.Paragraphs[0].Items[0]).Properties;
            letters.Fill = new SolidFill(s_red);
            letters.Outline = new LineProperties(width: Length.FromPoints(2), fill: new SolidFill(ColorSpec.FromSrgb(0, 0, 255)));
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            EffectiveRunProperties read = ((Run)FirstShape(converted).TextBody!.Paragraphs[0].Items[0]).GetEffective();
            Assert.AreEqual(new SolidFill(s_red), read.Fill);
            Assert.AreEqual(Length.FromPoints(2), read.Outline!.Width);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-401")]
    public void APresetShadow_ThatOnlyMoves_IsAnOuterShadowInOdp()
    {
        (Presentation source, VectorShape shape) = Create();
        using (source)
        {
            shape.Format.Fill = new SolidFill(s_red);
            shape.Format.Effects = new EffectList(PresetShadow: new PresetShadow(PresetShadowKind.Shadow1, ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(6), Angle.FromDegrees(45)));
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            var effects = (EffectList)FirstShape(converted).GetEffectiveFormat().Effects.Value!;
            Assert.AreEqual(Length.FromPoints(6).Emu, effects.OuterShadow!.Distance.Emu, 400);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-145")]
    public void ADeclaredAnchor_IsWrittenToPptWhenTheMasterHasNoSuchPlaceholder()
    {
        using var source = Presentation.Create();
        SlideMaster master = source.Masters[0];
        Slide slide = source.Slides.Add(master.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.SingleObject));
        _ = master.Shapes.Shapes.Remove(master.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderRole.Body));
        VectorShape content = slide.Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.Placeholder?.Type is PlaceholderRole.Object or PlaceholderRole.Body);
        TextBody body = content.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("Content");
        body.Properties.Anchor = TextAnchor.Top;
        using Presentation converted = Convert(source, DocumentFormat.Ppt);
        Assert.AreEqual(TextAnchor.Top, converted.Slides[0].Shapes.Shapes.OfType<VectorShape>().Single(static shape => shape.TextBody?.GetPlainText() == "Content").TextBody!.Properties.Anchor);
    }

    [TestMethod]
    [Requirement("FR-ODP-089")]
    public void TheFormatOfTheDateOfAPlaceholder_IsKeptInOdp()
    {
        using var source = Presentation.Create();
        Slide slide = source.Slides.Add(source.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.TitleOnly));
        slide.HeaderFooter.DateTime = DateTimeItem.Auto(TextFieldKind.DateTimeFormat(4));
        using Presentation converted = Convert(source, DocumentFormat.Odp);
        Assert.AreEqual(4, converted.Slides[0].HeaderFooter.DateTime!.Field!.Value.DateTimeFormatNumber);
    }

    [TestMethod]
    [Requirement("FR-ODP-387")]
    public void TheLevelsOfTheNotes_HaveTheirSizeAndMarginInOdp()
    {
        (Presentation source, _) = Create();
        using (source)
        {
            Paragraph before = ThirdLevel(source.EnsureNotesMaster());
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            Paragraph after = ThirdLevel(converted.NotesMaster!);
            Assert.AreEqual(before.GetEffective().MarginLeft, after.GetEffective().MarginLeft);
            Assert.AreEqual(((Run)before.Items[0]).GetEffective().Size, ((Run)after.Items[0]).GetEffective().Size);
        }

        static Paragraph ThirdLevel(NotesMaster master)
        {
            return master.Shapes.Shapes.OfType<VectorShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderRole.Body).TextBody!.Paragraphs[2];
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-375")]
    public void TheFirstSlideNumber_IsKeptInOdp()
    {
        (Presentation source, _) = Create();
        using (source)
        {
            source.FirstSlideNumber = 7;
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            Assert.AreEqual(7, converted.FirstSlideNumber);
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-199")]
    public void ASubtitle_HasNoBulletAfterOdp()
    {
        using var source = Presentation.Create();
        Slide slide = source.Slides.Add(source.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Title));
        VectorShape subtitle = slide.Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.Placeholder?.Type == PlaceholderRole.Subtitle);
        _ = subtitle.EnsureTextBody().Paragraphs[0].AppendRun("The subtitle");
        using Presentation converted = Convert(source, DocumentFormat.Odp);
        VectorShape read = converted.Slides[0].Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.TextBody?.GetPlainText() == "The subtitle");
        Assert.AreEqual(BulletKind.None, read.TextBody!.Paragraphs[0].GetEffective().Bullet.Kind);
    }

    [TestMethod]
    [Requirement("FR-ODP-387")]
    public void TheLookOfTheHandoutNumber_IsKeptInOdp()
    {
        (Presentation source, _) = Create();
        using (source)
        {
            VectorShape before = NumberOf(source.EnsureHandoutMaster());
            using Presentation converted = Convert(source, DocumentFormat.Odp);
            VectorShape after = NumberOf(converted.HandoutMaster!);
            Assert.AreEqual(Alignment(before), Alignment(after));
            Assert.AreEqual(Size(before), Size(after));
            Assert.AreEqual(before.TextBody!.GetEffective().Anchor, after.TextBody!.GetEffective().Anchor);
        }

        static VectorShape NumberOf(HandoutMaster master)
        {
            return master.Shapes.Shapes.OfType<VectorShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderRole.SlideNumber);
        }

        static ParagraphAlignment Alignment(VectorShape shape)
        {
            return shape.TextBody!.Paragraphs[0].GetEffective().Alignment;
        }

        static Length Size(VectorShape shape)
        {
            return ((TextField)shape.TextBody!.Paragraphs[0].Items[0]).GetEffective().Size;
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    public void ASolidLine_OnAPlaceholderWithADashedMaster_StaysSolidInPpt()
    {
        using var source = Presentation.Create();
        VectorShape master = source.Masters[0].Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.Placeholder?.Type == PlaceholderRole.Title);
        master.Format.Line = new LineProperties(width: Length.FromPoints(3), cap: LineCap.Round, fill: new SolidFill(s_red), dash: LineDash.Preset(PresetLineDash.Dash));
        Slide slide = source.Slides.Add(source.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.TitleOnly));
        VectorShape title = slide.Shapes.Shapes.OfType<VectorShape>().First(static shape => shape.Placeholder?.Type == PlaceholderRole.Title);
        _ = title.EnsureTextBody().Paragraphs[0].AppendRun("Title");
        title.Format.Line = new LineProperties(width: new Length(9525), cap: LineCap.Flat, fill: new SolidFill(s_red), dash: LineDash.Solid);
        using Presentation converted = Convert(source, DocumentFormat.Ppt);
        EffectiveLine line = FirstShape(converted).GetEffectiveFormat().Line;
        Assert.AreEqual(LineDash.Solid, line.Dash.Value);
        Assert.AreEqual(LineCap.Flat, line.Cap.Value);
        Assert.AreEqual(new Length(9525), line.Width.Value);
    }
}
