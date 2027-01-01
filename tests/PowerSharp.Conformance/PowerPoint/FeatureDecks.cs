// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Conformance.Conversion;
using PowerSharp.Conformance.Provenance;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Themes;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Small decks for the open check in PowerPoint, one for each feature that the library writes (TR-PPTX-003). Every deck is made through the API, so a repair names the feature that causes it. The decks
/// are named after the feature; <c>docs/testing/manual/powerpoint-acceptance.md</c> has the runs.
/// </summary>
internal static class FeatureDecks
{
    private static readonly DateTimeOffset s_time = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private static readonly SortedDictionary<string, Func<byte[]>> s_decks = new(StringComparer.Ordinal)
    {
        ["layouts"] = static () => Save(Layouts),
        ["layouts-dark"] = static () => Save(static deck => { DarkTheme(deck); Layouts(deck); }),
        ["shapes-presets"] = static () => Save(PresetShapes),
        ["shapes-formatting"] = static () => Save(ShapeFormatting),
        ["shapes-effects"] = static () => Save(ShapeEffects),
        ["shapes-groups-connectors"] = static () => Save(GroupsAndConnectors),
        ["shapes-freeform"] = static () => Save(Freeform),
        ["text-runs"] = static () => Save(TextRuns),
        ["text-paragraphs"] = static () => Save(TextParagraphs),
        ["text-bodies"] = static () => Save(TextBodies),
        ["text-warps"] = static () => Save(TextWarps),
        ["equations"] = static () => Save(EquationsOnSlides),
        ["links"] = static () => Save(Links),
        ["tables-styles"] = static () => Save(TableStyles),
        ["tables-cells"] = static () => Save(TableCells),
        ["pictures"] = static () => Save(PicturesOnSlides),
        ["backgrounds"] = static () => Save(Backgrounds),
        ["comments-legacy"] = static () => Save(static deck => Comments(deck, CommentStorage.Legacy)),
        ["comments-modern"] = static () => Save(static deck => Comments(deck, CommentStorage.Modern)),
        ["notes-handouts"] = static () => Save(NotesAndHandouts),
        ["sections-shows"] = static () => Save(SectionsAndShows),
        ["charts-classic-1"] = static () => Save(static deck => ChartsOf(deck, ChartTypes.All.Where(static type => !IsExtended(type)).Take(MaxSlides))),
        ["charts-classic-2"] = static () => Save(static deck => ChartsOf(deck, ChartTypes.All.Where(static type => !IsExtended(type)).Skip(MaxSlides))),
        ["charts-extended"] = static () => Save(static deck => ChartsOf(deck, ChartTypes.All.Where(static type => IsExtended(type) && type != ChartVariant.RegionMap))),
        ["charts-region-map"] = static () => Save(static deck => ChartsOf(deck, [ChartVariant.RegionMap])), // Alone: PowerPoint asks an online service for the map.
        ["charts-details"] = static () => Save(ChartDetails),
        ["charts-strict"] = static () => Save(ChartPercentages, OoxmlConformance.Strict),
        ["transitions-1"] = static () => Save(static deck => TransitionsOnSlides(deck, 0)),
        ["transitions-2"] = static () => Save(static deck => TransitionsOnSlides(deck, 1)),
        ["animations-entrance"] = static () => Save(static deck => Effects(deck, EffectClass.Entrance)),
        ["animations-exit"] = static () => Save(static deck => Effects(deck, EffectClass.Exit)),
        ["animations-emphasis"] = static () => Save(static deck => Effects(deck, EffectClass.Emphasis)),
        ["animations-paths"] = static () => Save(static deck => Effects(deck, EffectClass.MotionRoute)),
        ["animations-builds"] = static () => Save(Builds),
        ["smartart-layouts-1"] = static () => Save(static deck => SmartArts(deck, 0)),
        ["smartart-layouts-2"] = static () => Save(static deck => SmartArts(deck, 1)),
        ["smartart-styles"] = static () => Save(SmartArtStyles),
        ["media"] = static () => Save(MediaOnSlides),
        ["zooms"] = static () => Save(Zooms),
        ["ink"] = static () => Save(Ink),
        ["model3d"] = static () => Save(Model3D),
        ["custom-data"] = static () => Save(CustomDataInDeck),
        ["ole-package"] = static () => Save(OlePackage),
        ["ole-workbook"] = static () => Save(OleWorkbook),
        ["provenance-part"] = static () => WithProvenance(Save(Layouts)),
        ["signature-rsa"] = static () => Save(static deck => Sign(deck, RSA.Create(2048))),
        ["signature-ecdsa"] = static () => Save(static deck => Sign(deck, ECDsa.Create(ECCurve.NamedCurves.nistP256))),
    };

    // PowerPoint for macOS stopped after it closed a deck of 90 slides, so a deck stays below that by far.
    private const int MaxSlides = 40;

    /// <summary>Gets the names of the decks.</summary>
    public static IReadOnlyCollection<string> Names => s_decks.Keys;

    /// <summary>Makes a deck.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The package.</returns>
    public static byte[] Build(string name)
    {
        return s_decks[name]();
    }

    internal static byte[] Save(Action<Presentation> fill, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        using var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        fill(deck);
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default, Pptx = new PptxSaveOptions { Conformance = conformance } });
        return output.ToArray();
    }

    private static byte[] WithProvenance(byte[] deck)
    {
        using var output = new MemoryStream();
        ProvenancePart.Embed(new MemoryStream(deck, writable: false), output, C2paOutputs.Manifest, C2paOutputs.Signer);
        return output.ToArray();
    }

    // The certificate is made for the run and nobody trusts it, as it is with the first signature of a person.
    private static void Sign(Presentation deck, AsymmetricAlgorithm key)
    {
        Layouts(deck);
        var subject = new X500DistinguishedName("CN=PowerSharp test signer, O=PowerSharp tests");
        CertificateRequest request = key is RSA rsa
            ? new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            : new CertificateRequest(subject, (ECDsa)key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        deck.Security.Signatures.Add(new SignatureRequest(request.CreateSelfSigned(now.AddDays(-1), now.AddDays(30))));
    }

    internal static Rect2D Box(double x, double y, double width, double height)
    {
        return ConversionDecks.Box(x, y, width, height);
    }

    // The boxes of a grid that fills a slide of 13.33 by 7.5 inches.
    internal static Rect2D Cell(int index, int columns, int rows)
    {
        double width = 12.6 / columns;
        double height = 6.9 / rows;
        return Box(0.35 + (index % columns * width), 0.3 + (index / columns % rows * height), width * 0.85, height * 0.8);
    }

    internal static Slide Blank(Presentation deck)
    {
        return deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Blank));
    }

    internal static byte[] Png(int width = 80, int height = 60, bool isGlass = false)
    {
        var image = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                image[x, y] = ((byte)(x * 255 / width), (byte)(y * 255 / height), 120, isGlass ? (byte)(255 - x) : (byte)255);
            }
        }

        return TestPng.Write(image);
    }

    private static void DarkTheme(Presentation deck)
    {
        Theme theme = deck.Masters[0].Theme;
        theme.ApplyColorVariant(theme.ExtraColorSchemes.Single());
    }

    private static void Layouts(Presentation deck)
    {
        foreach (SlideLayout layout in deck.Layouts)
        {
            Slide slide = deck.Slides.Add(layout);
            foreach (VectorShape shape in slide.Shapes.Shapes.OfType<VectorShape>().Where(static shape => shape.Placeholder is { Type: PlaceholderRole.Title or PlaceholderRole.CenteredTitle or PlaceholderRole.Body or PlaceholderRole.Object or PlaceholderRole.Subtitle }))
            {
                shape.EnsureTextBody().SetText(layout.Name + "\nSecond line");
            }
        }

        deck.HeaderFooter.Apply(new HeaderFooterSettings { FooterText = "Footer", FooterVisible = true, SlideNumberVisible = true, DateTimeVisible = true });
    }

    private static void PresetShapes(Presentation deck)
    {
        PresetShape[] presets = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown).Distinct()];
        Slide slide = Blank(deck);
        for (int i = 0; i < presets.Length; i++)
        {
            if (i > 0 && i % 48 == 0)
            {
                slide = Blank(deck);
            }

            slide.Shapes.Shapes.AddGeometry(presets[i], Cell(i % 48, 8, 6)).AltText = presets[i].ToString();
        }
    }

    private static void ShapeFormatting(Presentation deck)
    {
        ImageReference picture = deck.Images.Add(Png()).Reference;
        var red = ColorSpec.FromSrgb(200, 30, 40);
        var accent = ColorSpec.FromScheme(ThemeColorName.Accent2);
        Fill[] fills =
        [
            Fill.Solid(red), Fill.Solid(ColorSpec.FromHsl(Angle.FromDegrees(200), Ratio.FromPercent(80), Ratio.FromPercent(40))), Fill.Solid(ColorSpec.FromScRgb(Ratio.FromPercent(10), Ratio.FromPercent(60), Ratio.FromPercent(20))),
            Fill.Solid(ColorSpec.FromPreset(NamedColor.Coral)), Fill.Solid(ColorSpec.FromSystem(WindowsColor.Highlight)),
            Fill.LinearGradient(Angle.FromDegrees(45), new GradientStop(Ratio.FromPercent(0), red), new GradientStop(Ratio.FromPercent(50), accent), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(255, 255, 255))),
            Fill.PathGradient(PathShadeKind.Circle, new RelativeRect(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50)), new GradientStop(Ratio.FromPercent(0), red), new GradientStop(Ratio.FromPercent(100), accent)),
            Fill.ThemeGradient(ThemeColorName.Accent1, Angle.FromDegrees(90)),
            Fill.Picture(picture),
            .. Enum.GetValues<PresetPattern>().Where(static pattern => pattern != PresetPattern.Unknown).Take(12).Select(pattern => Fill.Pattern(pattern, red, accent)),
        ];
        Slide slide = Blank(deck);
        for (int i = 0; i < fills.Length; i++)
        {
            slide.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Cell(i, 7, 4), "Fill").Format.Fill = fills[i];
        }

        Slide lines = Blank(deck);
        var line = LineProperties.Solid(red, Length.FromPoints(4));
        LineProperties[] styles =
        [
            line with { Cap = LineCap.Round, Join = LineJoin.Round }, line with { Cap = LineCap.Square, Join = LineJoin.Bevel }, line with { Join = LineJoin.Miter(Ratio.FromPercent(800)) },
            line with { Compound = CompoundLine.Double }, line with { Compound = CompoundLine.ThickThin }, line with { Alignment = PenAlignment.Inset },
            line with { Head = new LineEnd(LineEndType.Triangle), Tail = new LineEnd(LineEndType.Oval, LineEndSize.Large, LineEndSize.Small) },
            line with { Fill = Fill.LinearGradient(Angle.FromDegrees(0), new GradientStop(Ratio.FromPercent(0), red), new GradientStop(Ratio.FromPercent(100), accent)) },
            line with { Dash = LineDash.Custom([new DashStop(Ratio.FromPercent(300), Ratio.FromPercent(100)), new DashStop(Ratio.FromPercent(100), Ratio.FromPercent(100))]) },
        ];
        for (int i = 0; i < styles.Length; i++)
        {
            lines.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i, 4, 3)).Format.Line = styles[i];
        }
    }

    private static void ShapeEffects(Presentation deck)
    {
        var red = ColorSpec.FromSrgb(200, 30, 40);
        var full = Ratio.FromPercent(100);
        var shadow = new OuterShadow(red, Length.FromPoints(6), Length.FromPoints(5), Angle.FromDegrees(45), full, full, default, default, RectAlignment.TopLeft, RotateWithShape: false);
        EffectList[] effects =
        [
            new(OuterShadow: shadow), new(InnerShadow: new InnerShadow(red, Length.FromPoints(5), Length.FromPoints(3), Angle.FromDegrees(225))), new(Glow: new Glow(red, Length.FromPoints(10))),
            new(SoftEdge: new SoftEdge(Length.FromPoints(5))), new(Blur: new Blur(Length.FromPoints(4))), new(PresetShadow: new PresetShadow(PresetShadowKind.Shadow3, red, Length.FromPoints(5), Angle.FromDegrees(45))),
            new(Reflection: new Reflection(Length.FromPoints(1), Ratio.FromPercent(50), default, default, Ratio.FromPercent(60), Length.FromPoints(2), Angle.FromDegrees(90), Angle.FromDegrees(90), full, Ratio.FromPercent(-100), default, default, RectAlignment.BottomLeft, RotateWithShape: false)),
            new(FillOverlay: new FillOverlay(Fill.Solid(ColorSpec.FromSrgb(0, 200, 0)), BlendMode.Multiply)),
        ];
        Slide slide = Blank(deck);
        for (int i = 0; i < effects.Length; i++)
        {
            slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i, 4, 2), "Effect").Format.Effects = effects[i];
        }

        Slide solids = Blank(deck);
        BevelPreset[] bevels = [.. Enum.GetValues<BevelPreset>().Where(static bevel => bevel != BevelPreset.Unknown)];
        PresetMaterial[] materials = [.. Enum.GetValues<PresetMaterial>().Where(static material => material != PresetMaterial.Unknown)];
        PresetCamera[] cameras = [.. Enum.GetValues<PresetCamera>().Where(static camera => camera != PresetCamera.Unknown)];
        LightRigType[] rigs = [.. Enum.GetValues<LightRigType>().Where(static rig => rig != LightRigType.Unknown)];
        for (int i = 0; i < 64; i++)
        {
            ShapeFormat format = solids.Shapes.Shapes.AddGeometry(PresetShape.RoundRectangle, Cell(i, 10, 7)).Format;
            format.Scene3D = new Scene3D(new Camera3D(cameras[i % cameras.Length], null, null, null), new LightRig3D(rigs[i % rigs.Length], LightRigDirection.Top, null), null);
            format.Shape3D = new Shape3D(null, Length.FromPoints(10), Length.FromPoints(1), materials[i % materials.Length], new Bevel3D(Length.FromPoints(6), Length.FromPoints(6), bevels[i % bevels.Length]), null, red, ColorSpec.FromSrgb(0, 0, 0));
        }
    }

    private static void GroupsAndConnectors(Presentation deck)
    {
        ShapeTree tree = Blank(deck).Shapes;
        VectorShape first = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "One");
        VectorShape second = tree.Shapes.AddGeometry(PresetShape.Ellipse, Box(5, 3, 2, 1), "Two");
        foreach (ConnectorRouting routing in new[] { ConnectorRouting.Straight, ConnectorRouting.Elbow, ConnectorRouting.Curved })
        {
            _ = tree.Shapes.AddConnector(routing, ConnectorEndpoint.To(first, 3), ConnectorEndpoint.To(second, 0));
        }

        _ = tree.Shapes.AddLine(new Point2D(Length.FromInches(1), Length.FromInches(5)), new Point2D(Length.FromInches(5), Length.FromInches(5)));
        VectorShape[] members = [tree.Shapes.AddGeometry(PresetShape.Star5, Box(8, 1, 1, 1)), tree.Shapes.AddGeometry(PresetShape.Heart, Box(9.5, 1, 1, 1)), tree.Shapes.AddGeometry(PresetShape.Cube, Box(8, 3, 1, 1), "Inside")];
        ShapeGroup inner = tree.Group([members[0], members[1]]);
        ShapeGroup outer = tree.Group([inner, members[2]]);
        outer.Format.Fill = Fill.Solid(ColorSpec.FromScheme(ThemeColorName.Accent4));
        outer.Name = "Outer group";
        members[2].Locks = ShapeLockFlags.Move | ShapeLockFlags.Resize;
        first.AltText = "A rectangle";
        first.AltTextTitle = "Title";
        first.GrayscaleMode = GrayscaleMode.Gray;
    }

    private static void Freeform(Presentation deck)
    {
        ShapeTree tree = Blank(deck).Shapes;
        string[] paths = ["M 50 0 C 80 45 100 70 100 95 A 50 50 0 0 1 0 95 C 0 70 20 45 50 0 Z", "M 50 0 A 50 50 0 1 1 50 100 A 50 50 0 1 1 50 0 Z M 50 25 A 25 25 0 1 0 50 75 A 25 25 0 1 0 50 25 Z", "M 0 0 L 100 50 Q 50 100 0 50"];
        for (int i = 0; i < paths.Length; i++)
        {
            VectorShape shape = tree.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i, 3, 1), "Freeform");
            shape.Geometry = CustomGeometry.FromSvgPathData(paths[i]);
            shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(68, 114, 196));
        }
    }

    private static void TextRuns(Presentation deck)
    {
        TextBody body = Blank(deck).Shapes.Shapes.AddTextBox(Box(0.5, 0.3, 12, 7)).EnsureTextBody();
        var red = ColorSpec.FromSrgb(200, 30, 40);
        Action<RunProperties>[] edits =
        [
            static run => run.Bold = true, static run => run.Italic = true, static run => run.Size = Length.FromPoints(28), static run => run.Latin = new TextFont("Arial"),
            static run => run.EastAsian = new TextFont("Meiryo"), static run => run.ComplexScript = new TextFont("Times New Roman"), static run => run.Symbol = new TextFont("Wingdings"),
            static run => run.Baseline = Ratio.FromPercent(30), static run => run.Baseline = Ratio.FromPercent(-25), static run => run.Spacing = Length.FromPoints(3), static run => run.KerningMinSize = Length.FromPoints(12),
            run => run.Highlight = red, run => run.Fill = Fill.Solid(red), run => run.Outline = LineProperties.Solid(red, Length.FromPoints(0.5)), static run => run.Language = "de-DE", static run => run.NoProof = true,
            run => run.Effects = new EffectList(Glow: new Glow(red, Length.FromPoints(5))),
            static run => run.Fill = Fill.LinearGradient(Angle.FromDegrees(0), new GradientStop(default, ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(0, 0, 255))),
            .. Enum.GetValues<TextCaps>().Where(static value => value.ToString() != "Unknown").Select(static value => (Action<RunProperties>)(run => run.Caps = value)),
            .. Enum.GetValues<TextStrike>().Where(static value => value.ToString() != "Unknown").Select(static value => (Action<RunProperties>)(run => run.Strike = value)),
            .. Enum.GetValues<TextUnderline>().Where(static value => value.ToString() != "Unknown").Select(static value => (Action<RunProperties>)(run => run.Underline = value)),
        ];
        Paragraph paragraph = body.Paragraphs[0];
        for (int i = 0; i < edits.Length; i++)
        {
            var properties = new RunProperties { Size = Length.FromPoints(14) };
            edits[i](properties);
            _ = paragraph.AppendRun("Run " + i.ToString(CultureInfo.InvariantCulture) + " äß 漢字 עברית ", properties);
        }

        _ = paragraph.AppendLineBreak();
        foreach (TextFieldKind type in new[] { TextFieldKind.SlideNumber, TextFieldKind.DateTime, TextFieldKind.DateTimeFormat(1), TextFieldKind.DateTimeFormat(13), TextFieldKind.Footer })
        {
            _ = paragraph.AppendField(type);
        }
    }

    private static void TextParagraphs(Presentation deck)
    {
        ImageReference picture = deck.Images.Add(Png(16, 16)).Reference;
        TextBody body = Blank(deck).Shapes.Shapes.AddTextBox(Box(0.5, 0.3, 6, 7)).EnsureTextBody();
        body.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(62.5), Ratio.FromPercent(20));
        AutoNumberScheme[] schemes = [.. Enum.GetValues<AutoNumberScheme>().Where(static scheme => scheme.ToString() != "Unknown")];
        body.SetText(string.Join('\n', Enumerable.Range(1, 18).Select(static i => string.Create(CultureInfo.InvariantCulture, $"Paragraph {i}\twith a tab"))));
        ParagraphProperties[] all = [.. body.Paragraphs.Select(static paragraph => paragraph.Properties)];
        all[0].Alignment = ParagraphAlignment.Center;
        all[1].Alignment = ParagraphAlignment.Justify;
        all[2].Alignment = ParagraphAlignment.Distributed;
        all[3].LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(150));
        all[4].LineSpacing = TextSpacing.FromPoints(Length.FromPoints(30));
        all[5].SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(12));
        all[6].SpaceAfter = TextSpacing.FromPercent(Ratio.FromPercent(50));
        all[7].Bullet = new Bullet.Character("•");
        all[7].BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(200, 0, 0));
        all[7].BulletSize = new BulletSize.Percent(Ratio.FromPercent(150));
        all[7].BulletFont = new BulletTypeface.Explicit(new TextFont("Arial"));
        all[8].Bullet = new Bullet.Picture(picture);
        all[9].Bullet = new Bullet.None();
        all[10].RightToLeft = true;
        all[11].SetTabStops([new TabStop(Length.FromInches(2), TextTabAlignment(0)), new TabStop(Length.FromInches(3), TextTabAlignment(1)), new TabStop(Length.FromInches(4), TextTabAlignment(2))]);
        all[12].MarginLeft = Length.FromInches(0.5);
        all[12].Indent = Length.FromInches(-0.25);
        all[13].DefaultTabSize = Length.FromInches(0.7);
        all[14].EastAsianLineBreak = false;
        all[15].HangingPunctuation = true;
        body.Paragraphs[16].Level = 4;
        body.Paragraphs[17].Level = 8;

        TextBody numbers = deck.Slides[0].Shapes.Shapes.AddTextBox(Box(7, 0.3, 6, 7)).EnsureTextBody();
        numbers.SetText(string.Join('\n', schemes.Select(static scheme => scheme.ToString())));
        numbers.Properties.ColumnCount = 2;
        numbers.Properties.ColumnSpacing = Length.FromInches(0.2);
        for (int i = 0; i < schemes.Length; i++)
        {
            numbers.Paragraphs[i].Properties.Bullet = new Bullet.AutoNumber(schemes[i], (i % 3) + 1);
            numbers.Paragraphs[i].ApplyDefaultIndents();
        }
    }

    private static TabStopAlignment TextTabAlignment(int index)
    {
        return Enum.GetValues<TabStopAlignment>().Where(static value => value.ToString() != "Unknown").ElementAt(index);
    }

    private static void TextBodies(Presentation deck)
    {
        Slide slide = Blank(deck);
        int next = 0;
        foreach (VerticalTextKind kind in Enum.GetValues<VerticalTextKind>().Where(static kind => kind.ToString() != "Unknown"))
        {
            Add(properties => properties.VerticalType = kind);
        }

        foreach (TextAnchor anchor in Enum.GetValues<TextAnchor>().Where(static anchor => anchor.ToString() != "Unknown"))
        {
            Add(properties => properties.Anchor = anchor);
        }

        Add(static properties => properties.AnchorCenter = true);
        Add(static properties => properties.Autofit = new Autofit.Shape());
        Add(static properties => properties.Autofit = new Autofit.None());
        Add(static properties => properties.Wrap = TextWrapping.None);
        Add(static properties => properties.Rotation = Angle.FromDegrees(30));
        Add(static properties => properties.Upright = true);
        Add(static properties => { properties.InsetLeft = Length.FromPoints(20); properties.InsetTop = default(Length); });
        Add(static properties => properties.RightToLeftColumns = true);
        Add(static properties => properties.VerticalOverflow = Enum.GetValues<TextVerticalOverflow>()[1]);
        Add(static properties => properties.Text3D = new Text3DSpec.Extruded(new Shape3D(null, Length.FromPoints(4), null, PresetMaterial.Metal, new Bevel3D(Length.FromPoints(2), Length.FromPoints(2), BevelPreset.Circle), null, null, null)));

        void Add(Action<TextBodyProperties> edit)
        {
            TextBody body = slide.Shapes.Shapes.AddTextBox(Cell(next++, 6, 5), "Text of a body").EnsureTextBody();
            edit(body.Properties);
        }
    }

    private static void TextWarps(Presentation deck)
    {
        Slide slide = Blank(deck);
        TextWarpPreset[] warps = [.. Enum.GetValues<TextWarpPreset>().Where(static warp => warp != TextWarpPreset.Unknown)];
        for (int i = 0; i < warps.Length; i++)
        {
            slide.Shapes.Shapes.AddTextBox(Cell(i, 7, 6), warps[i].ToString()).TextBody!.Properties.Warp = new TextWarp(warps[i]);
        }
    }

    private static void EquationsOnSlides(Presentation deck)
    {
        string[] sources =
        [
            @"x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}", @"\sum_{k=1}^{n} k = \frac{n(n+1)}{2}", @"\int_{0}^{\infty} e^{-x^2} dx = \frac{\sqrt{\pi}}{2}", @"\begin{pmatrix} a & b \\ c & d \end{pmatrix}",
            @"f(x) = \begin{cases} 1 & x > 0 \\ 0 & x \le 0 \end{cases}", @"\sqrt[3]{x} + \overline{ab} + \hat{y} + \vec{v}", @"\lim_{n \to \infty} \left( 1 + \frac{1}{n} \right)^n = e", @"\underbrace{a + b}_{n} \Rightarrow \binom{n}{k}",
        ];
        VectorShape box = Blank(deck).Shapes.Shapes.AddTextBox(Box(1, 0.5, 11, 6.5), "Equations");
        foreach (string latex in sources)
        {
            _ = box.TextBody!.InsertMathParagraph(box.TextBody.Paragraphs.Count, EquationItem.FromLatex(latex, display: true));
        }

        VectorShape inline = Blank(deck).Shapes.Shapes.AddTextBox(Box(1, 1, 8, 1), "The area is ");
        inline.TextBody!.Paragraphs[0].InsertMath(12, EquationItem.FromLatex(@"\pi r^2", display: false));
    }

    private static void Links(Presentation deck)
    {
        Slide first = Blank(deck);
        Slide second = Blank(deck);
        CustomShow show = deck.CustomShows.Add("Short", [second]);
        HyperlinkSound sound = Sound();
        Hyperlink[] links =
        [
            Hyperlink.ToUrl("https://example.org/a?b=c&d=e") with { Tooltip = "An example" }, Hyperlink.ToUrl("mailto:someone@example.org"), Hyperlink.ToSlide(second), Hyperlink.FirstSlide, Hyperlink.LastSlide,
            Hyperlink.NextSlide, Hyperlink.PreviousSlide, Hyperlink.EndShow, Hyperlink.LastViewedSlide, Hyperlink.None with { Sound = sound }, Hyperlink.ToCustomShow(show, returnAfter: true), Hyperlink.ToSlide(second) with { FlashesOnClick = true, History = false },
        ];
        for (int i = 0; i < links.Length; i++)
        {
            VectorShape shape = first.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i, 6, 4), "Link");
            shape.ClickAction = links[i];
            VectorShape hover = first.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i + 12, 6, 4), "Text");
            hover.HoverAction = links[i];
            _ = second.Shapes.Shapes.AddTextBox(Cell(i, 4, 4)).EnsureTextBody().Paragraphs[0].AppendRun("Linked text", new RunProperties { ClickHyperlink = links[i] });
        }
    }

    private static HyperlinkSound Sound()
    {
        return HyperlinkSound.FromWav("beep.wav", Wave());
    }

    private static void TableStyles(Presentation deck)
    {
        BuiltInTableStyle[] styles = Enum.GetValues<BuiltInTableStyle>();
        for (int i = 0; i < styles.Length; i++)
        {
            if (i % 12 == 0)
            {
                _ = Blank(deck);
            }

            Table table = deck.Slides[^1].Shapes.Shapes.AddTable(3, 3, Cell(i % 12, 4, 3), new AddTableOptions { Style = new BuiltInTableStyleReference(styles[i]), Options = new TableOptions(FirstRow: true, FirstColumn: i % 2 == 0, LastRow: i % 3 == 0, LastColumn: i % 5 == 0, BandedRows: true, BandedColumns: i % 7 == 0, RightToLeft: i % 11 == 0) });
            table.SetText(0, 0, styles[i].ToString());
        }
    }

    private static void TableCells(Presentation deck)
    {
        Table table = Blank(deck).Shapes.Shapes.AddTable(6, 6, BuiltInTableStyle.MediumStyle2Accent1);
        for (int row = 0; row < 6; row++)
        {
            for (int column = 0; column < 6; column++)
            {
                table.SetText(row, column, string.Create(CultureInfo.InvariantCulture, $"R{row + 1}C{column + 1}"));
            }
        }

        _ = table.MergeCells(new TableRange(1, 1, 2, 2));
        _ = table.MergeCells(new TableRange(4, 0, 1, 3));
        _ = table.SplitCell(3, 4, 2, 2);
        CellAppearance format = table[0, 5].Format;
        var line = LineProperties.Solid(ColorSpec.FromSrgb(200, 0, 0), Length.FromPoints(3));
        format.BorderLeft = format.BorderRight = format.BorderTop = format.BorderBottom = format.BorderDiagonalDown = format.BorderDiagonalUp = line;
        format.Fill = Fill.LinearGradient(Angle.FromDegrees(90), new GradientStop(default, ColorSpec.FromSrgb(255, 255, 0)), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromSrgb(255, 255, 255)));
        table[2, 5].Format.Vertical = VerticalTextKind.Vertical270;
        table[2, 5].Format.Anchor = TextAnchor.Center;
        table[2, 5].Format.MarginLeft = Length.FromPoints(1);
        table[5, 5].Format.Fill = Fill.Picture(deck.Images.Add(Png()).Reference);
        _ = table.InsertRows(5, 1);
        _ = table.InsertColumns(1, 1);
    }

    private static void PicturesOnSlides(Presentation deck)
    {
        PresentationImage image = deck.Images.Add(Png());
        Slide slide = Blank(deck);
        slide.Shapes.Shapes.AddPicture(image.Reference, Cell(0, 4, 2), PictureFit.Stretch).AltText = "Stretched";
        slide.Shapes.Shapes.AddPicture(image.Reference, Cell(1, 4, 2), PictureFit.Cover).CropToShape(PresetShape.Ellipse);
        slide.Shapes.Shapes.AddPicture(image.Reference, Cell(2, 4, 2), PictureFit.Contain).Name = "Contained";
        PresentationImage vector = deck.Images.Add(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"60\" height=\"40\" viewBox=\"0 0 60 40\"><rect width=\"60\" height=\"40\" fill=\"#246\"/><circle cx=\"30\" cy=\"20\" r=\"12\" fill=\"#fa0\"/></svg>"));
        _ = slide.Shapes.Shapes.AddPicture(vector.Reference, Cell(3, 4, 2));

        SlideLayout layout = deck.Layouts.First(static one => one.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type == PlaceholderRole.Picture));
        Slide withPlaceholder = deck.Slides.Add(layout);
        _ = withPlaceholder.Shapes.Shapes.InsertPicture(withPlaceholder.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderRole.Picture), image.Reference);
    }

    private static void Backgrounds(Presentation deck)
    {
        Blank(deck).Background.SetFill(Fill.Solid(ColorSpec.FromSrgb(20, 40, 60)));
        Blank(deck).Background.SetFill(Fill.LinearGradient(Angle.FromDegrees(90), new GradientStop(default, ColorSpec.FromScheme(ThemeColorName.Accent1)), new GradientStop(Ratio.FromPercent(100), ColorSpec.FromScheme(ThemeColorName.Background1))));
        Blank(deck).Background.SetPicture(deck.Images.Add(Png()));
        Blank(deck).Background.SetThemeStyle(1002, ColorSpec.FromScheme(ThemeColorName.Accent2));
        Slide changed = Blank(deck);
        changed.ThemeOverride = new ThemeOverride();
        changed.ThemeOverride.InitializeFromInherited(ThemeComponents.All);
        changed.DrawsMasterShapes = false;
    }

    private static void Comments(Presentation deck, CommentStorage storage)
    {
        deck.CommentStorage = storage;
        Commenter reviewer = deck.Commenters.Add("Reviewer", "R");
        Commenter author = deck.Commenters.Add("Author", "A");
        for (int i = 0; i < 3; i++)
        {
            Slide slide = Blank(deck);
            Comment comment = slide.Comments.Add(reviewer, "Is this figure final? " + i.ToString(CultureInfo.InvariantCulture), new CommentOptions { Created = s_time.ToOffset(TimeSpan.FromHours(-5)), Storage = storage, Position = new Point2D(Length.FromInches(i), Length.FromInches(1)) });
            _ = comment.AddReply(author, "Yes, as of January.", s_time.AddHours(1).ToOffset(TimeSpan.FromMinutes(330)));
            if (storage == CommentStorage.Modern && i == 1)
            {
                comment.Status = CommentStatus.Resolved;
            }
        }
    }

    private static void NotesAndHandouts(Presentation deck)
    {
        for (int i = 0; i < 2; i++)
        {
            Slide slide = Blank(deck);
            slide.EnsureNotes().Text = "Notes of the slide\nSecond line " + i.ToString(CultureInfo.InvariantCulture);
        }

        _ = deck.EnsureHandoutMaster();
        deck.Slides[1].Hidden = true;
    }

    private static void SectionsAndShows(Presentation deck)
    {
        Slide[] slides = [.. Enumerable.Range(0, 6).Select(_ => Blank(deck))];
        _ = deck.Sections.Add("Begin", slides[0]);
        _ = deck.Sections.Add("Middle & end", slides[2]);
        _ = deck.Sections.Append("Empty");
        _ = deck.CustomShows.Add("Odd", [slides[0], slides[2], slides[4]]);
        CustomShow even = deck.CustomShows.Add("Even", [slides[1], slides[3]]);
        deck.SlideShow.Mode = SlideShowMode.Kiosk;
        deck.SlideShow.Loop = true;
        deck.SlideShow.Range = SlideShowRange.FromCustomShow(even);
        deck.SlideShow.PenColor = ColorSpec.FromSrgb(0, 0, 255);
        deck.Print.What = PrintWhat.Handouts6;
        deck.Print.FrameSlides = true;
        deck.ViewSettings.GridSpacing = new Size2D(Length.FromInches(0.1), Length.FromInches(0.1));
        deck.FirstSlideNumber = 5;
        deck.Properties.Core.Title = "Title & more";
        deck.Properties.Core.Keywords = "a, b";
    }

    private static bool IsExtended(ChartVariant type)
    {
        return ChartTypes.GetTraits(type).IsExtended;
    }

    private static void ChartsOf(Presentation deck, IEnumerable<ChartVariant> types)
    {
        foreach (ChartVariant type in types.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown)))
        {
            ChartShape frame = Blank(deck).Shapes.Shapes.AddChart(type, Box(1, 0.5, 11, 6.5));
            frame.Name = type.ToString();
            _ = frame.Chart.SetTitle(type.ToString());
        }
    }

    private static void ChartDetails(Presentation deck)
    {
        Chart columns = Blank(deck).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 0.5, 11, 6.5)).Chart;
        _ = columns.SetTitle("Details");
        _ = columns.ShowLegend(LegendPosition.Bottom);
        columns.Series[0].GetOrCreateDataLabels().ShowValue = true;
        _ = columns.Series[0].AddTrendline(TrendlineKind.Linear);
        _ = columns.Series[1].SetErrorBars(ErrorBarDirection.Y, ErrorAmountKind.Percentage, 10);
        columns.Series[1].SetName("Renamed");
        columns.Series[2].SetType(ChartVariant.Line, AxisGroup.Secondary);
        columns.Series[0].GetOrCreatePointFormat(1).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 0, 0));

        Chart lines = Blank(deck).Shapes.Shapes.AddChart(ChartVariant.LineWithMarkers, Box(1, 0.5, 11, 6.5)).Chart;
        _ = lines.Series[0].AddTrendline(TrendlineKind.Polynomial);
        _ = lines.Series[1].AddTrendline(TrendlineKind.MovingAverage);
        lines.Series[0].SetValues([1, null, 3, 4.5]);
        lines.HideLegend();

        Chart changed = Blank(deck).Shapes.Shapes.AddChart(ChartVariant.ClusteredBar, Box(1, 0.5, 11, 6.5)).Chart;
        _ = changed.SetType(ChartVariant.StackedArea);
        _ = changed.Series[0].AddPoint("More", 3);
        Chart pie = Blank(deck).Shapes.Shapes.AddChart(ChartVariant.Pie, Box(1, 0.5, 11, 6.5)).Chart;
        DataLabelSettings labels = pie.Series[0].GetOrCreateDataLabels();
        labels.ShowPercentage = true;
        labels.ShowCategoryName = true;
    }

    // All ten percentages of charts, one chart on each slide: PowerPoint refuses the form that the Strict schema has for them.
    private static void ChartPercentages(Presentation deck)
    {
        Chart columns = Blank(deck).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 0.5, 11, 6.5)).Chart;
        var bars = (BarChartGroup)columns.PlotArea.Groups[0];
        (bars.GapWidth, bars.Overlap) = (80, -20);
        columns.PlotArea.Axes[0].LabelOffset = 200;

        Chart solid = Blank(deck).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn3D, Box(1, 0.5, 11, 6.5)).Chart;
        ((BarChartGroup)solid.PlotArea.Groups[0]).GapDepth = 120;
        (solid.View3D.HeightPercent, solid.View3D.DepthPercent) = (60, 150);
        solid.Floor.Thickness = 10;

        ((BubbleChartGroup)Blank(deck).Shapes.Shapes.AddChart(ChartVariant.Bubble, Box(1, 0.5, 11, 6.5)).Chart.PlotArea.Groups[0]).BubbleScale = 60;
        ((DoughnutChartGroup)Blank(deck).Shapes.Shapes.AddChart(ChartVariant.Doughnut, Box(1, 0.5, 11, 6.5)).Chart.PlotArea.Groups[0]).HoleSize = 40;
        var parts = (OfPieChartGroup)Blank(deck).Shapes.Shapes.AddChart(ChartVariant.PieOfPie, Box(1, 0.5, 11, 6.5)).Chart.PlotArea.Groups[0];
        (parts.GapWidth, parts.SecondPieSize) = (70, 50);
    }

    private static void TransitionsOnSlides(Presentation deck, int part)
    {
        foreach (TransitionKind kind in Enum.GetValues<TransitionKind>().Where(static kind => kind is not (TransitionKind.None or TransitionKind.Unknown)).Skip(part * MaxSlides).Take(MaxSlides))
        {
            Slide slide = Blank(deck);
            _ = slide.Shapes.Shapes.AddTextBox(Box(1, 1, 8, 1), kind.ToString());
            SlideTransition transition = slide.GetOrCreateTransition();
            transition.Set(kind);
            transition.Duration = TimeSpan.FromMilliseconds(700);
            transition.AdvanceAfter = TimeSpan.FromSeconds(5);
        }
    }

    // One slide for every ten effects, each on a shape of its own.
    private static void Effects(Presentation deck, EffectClass kind)
    {
        EffectPreset[] presets = [.. EffectPresets.All.Where(preset => preset.Key.Class == kind && preset.Template is not null)];
        for (int i = 0; i < presets.Length; i++)
        {
            if (i % 10 == 0)
            {
                _ = Blank(deck);
            }

            Slide slide = deck.Slides[^1];
            Shape shape = presets[i].IsFor3DModel
                ? slide.Shapes.Shapes.AddModel3D(new MemoryStream(Cube()), Cell(i % 10, 5, 2), new PictureFill(new Blip(deck.Images.Add(Png()).Reference)))
                : slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i % 10, 5, 2), presets[i].Name);
            EffectTrigger trigger = (i % 3) switch { 0 => EffectTrigger.OnClick, 1 => EffectTrigger.WithPrevious, _ => EffectTrigger.AfterPrevious };
            AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, presets[i].Key, trigger);
            effect.Timing.Delay = TimeSpan.FromMilliseconds(100 * (i % 4));
        }
    }

    private static void Builds(Presentation deck)
    {
        EffectPresetKey fade = EffectPresets.Resolve(AnimationPreset.Fade);
        Slide text = Blank(deck);
        VectorShape list = text.Shapes.Shapes.AddTextBox(Box(1, 1, 6, 3), "Plan\nBuild\nMeasure");
        AnimationEffect effect = text.GetOrCreateTiming().MainSequence.AddEffect(list, fade, EffectTrigger.OnClick);
        effect.TextBuild!.ShowByLevel();
        VectorShape letters = text.Shapes.Shapes.AddTextBox(Box(1, 5, 6, 1), "By letter");
        AnimationEffect byLetter = text.Timing!.MainSequence.AddEffect(letters, EffectPresets.Resolve(AnimationPreset.Fly, AnimationVariant.Bottom), EffectTrigger.AfterPrevious);
        byLetter.TextIteration = new TextIteration(IterationUnit.Letter, backwards: false, Ratio.FromPercent(10));
        VectorShape trigger = text.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(9, 1, 2, 1), "Trigger");
        _ = text.Timing.AddInteractiveSequence(trigger).AddEffect(letters, EffectPresets.Resolve(AnimationPreset.Spin), EffectTrigger.OnClick);

        Slide chart = Blank(deck);
        ChartShape frame = chart.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 1, 8, 5));
        _ = chart.GetOrCreateTiming().MainSequence.AddEffects(frame, ChartBuildKind.Series, EffectPresets.Resolve(AnimationPreset.Wipe, AnimationVariant.Bottom), EffectTrigger.OnClick);
        Slide categories = Blank(deck);
        ChartShape second = categories.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 1, 8, 5));
        _ = categories.GetOrCreateTiming().MainSequence.AddEffects(second, ChartBuildKind.CategoryElement, fade, EffectTrigger.OnClick);

        Slide diagram = Blank(deck);
        DiagramShape graphic = diagram.Shapes.Shapes.AddSmartArt(Box(1, 1, 8, 5), SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new("One"), new("Two"), new("Three")] });
        _ = diagram.GetOrCreateTiming().MainSequence.AddEffects(graphic, Enum.GetValues<DiagramBuildKind>()[1], fade, EffectTrigger.OnClick);
    }

    private static void SmartArts(Presentation deck, int part)
    {
        SmartArtLayout[] layouts = [.. SmartArtLibrary.BuiltIn.Layouts.Where(static layout => layout.IsAvailable).Select(static layout => layout.Layout)];
        foreach (SmartArtLayout layout in layouts.Chunk((layouts.Length + 1) / 2).ElementAt(part))
        {
            DiagramShape frame = Blank(deck).Shapes.Shapes.AddSmartArt(Box(1, 0.5, 11, 6.5), layout, new SmartArtCreateOptions { Nodes = [new("Alpha"), new("Beta", [new("Beta one"), new("Beta two")]), new("Gamma")] });
            frame.Name = layout.ToString();
        }
    }

    private static void SmartArtStyles(Presentation deck)
    {
        SmartArtQuickStyle[] styles = [.. Enum.GetValues<SmartArtQuickStyle>().Where(static style => SmartArtLibrary.BuiltIn.TryGetQuickStyle(style, out _))];
        SmartArtColorStyle[] colors = Enum.GetValues<SmartArtColorStyle>();
        for (int i = 0; i < colors.Length; i++)
        {
            if (i % 6 == 0)
            {
                _ = Blank(deck);
            }

            _ = deck.Slides[^1].Shapes.Shapes.AddSmartArt(Cell(i % 6, 3, 2), SmartArtLayout.BasicProcess, new SmartArtCreateOptions { QuickStyle = styles[i % styles.Length], ColorStyle = colors[i], Nodes = [new(colors[i].ToString()), new("Two")] });
        }
    }

    private static void MediaOnSlides(Presentation deck)
    {
        ImageReference poster = deck.Images.Add(Png()).Reference;
        Slide slide = Blank(deck);
        VideoShape video = slide.Shapes.Shapes.AddVideo(Resource("tiny.mp4"), Box(1, 1, 6, 4.5), "video/mp4", poster);
        video.Trim = new MediaTrim(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(300));
        video.Fade = new MediaFade(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100));
        _ = video.AddBookmark("Middle", TimeSpan.FromSeconds(1));
        _ = video.Captions.AddWebVtt(new MemoryStream("WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n"u8.ToArray()), "English", "en");

        Slide sounds = Blank(deck);
        AudioShape audio = sounds.Shapes.Shapes.AddAudio(Resource("tiny.mp3"), Box(1, 1, 1, 1), "audio/mpeg");
        audio.Playback = audio.Playback with { Start = MediaStart.Automatically, PlayAcrossSlides = 3, Loop = true, HideWhenNotPlaying = true };
        _ = sounds.Shapes.Shapes.AddAudio(Wave(), Box(4, 1, 1, 1), "audio/wav");

        Slide transition = Blank(deck);
        transition.GetOrCreateTransition().Set(TransitionKind.Fade);
        transition.Transition!.Sound = new StartTransitionSound(deck.Media.Add(Wave(), "audio/wav").Data, "beep.wav");
    }

    private static void Zooms(Presentation deck)
    {
        deck.ZoomImageRenderer = ZoomImageRenderer.Instance;
        Slide overview = Blank(deck);
        Slide[] slides = [.. Enumerable.Range(0, 4).Select(_ => Blank(deck))];
        for (int i = 0; i < slides.Length; i++)
        {
            _ = slides[i].Shapes.Shapes.AddTextBox(Box(1, 1, 5, 1), "Target " + i.ToString(CultureInfo.InvariantCulture));
        }

        _ = deck.Sections.Add("Overview", overview);
        Section one = deck.Sections.Add("One", slides[0]);
        Section two = deck.Sections.Add("Two", slides[2]);
        SlideZoomShape slideZoom = overview.Shapes.Shapes.AddSlideZoom(slides[1], Box(0.5, 0.5, 4, 2.25));
        slideZoom.ReturnToParent = true;
        slideZoom.RefreshImage();
        overview.Shapes.Shapes.AddSectionZoom(one, Box(5, 0.5, 4, 2.25)).RefreshImage();
        foreach (SummaryZoomItem item in overview.Shapes.Shapes.AddSummaryZoom([one, two], Box(0.5, 3.5, 9, 3.5)).Items)
        {
            item.RefreshImage();
        }
    }

    private static void Ink(Presentation deck)
    {
        InkPen pen = new("br0", ColorSpec.FromSrgb(200, 0, 0), Length.FromMillimeters(0.5), Length.FromMillimeters(0.5), InkTip.Ellipse, default, IsHighlighter: false, IgnorePressure: false, FitToCurve: true, AntiAliased: true, InkEffect.None, null);
        InkPen marker = pen with { Id = "br1", Color = ColorSpec.FromSrgb(255, 255, 0), Width = Length.FromMillimeters(6), Height = Length.FromMillimeters(6), IsHighlighter = true, Transparency = Ratio.FromPercent(50), IgnorePressure = true };
        InkPoint[] Wave(double top, bool pressure)
        {
            return [.. Enumerable.Range(0, 40).Select(i => new InkPoint(Length.FromInches(1 + (i * 0.1)), Length.FromInches(top + (i % 8 * 0.05)), pressure ? 0.2f + (i % 5 * 0.1f) : null, null))];
        }

        _ = Blank(deck).Shapes.Shapes.AddInk([new InkStroke(null, pen, Wave(1, pressure: true), null, null), new InkStroke(null, marker, Wave(2, pressure: false), null, null)]);
    }

    private static void Model3D(Presentation deck)
    {
        _ = Blank(deck).Shapes.Shapes.AddModel3D(new MemoryStream(Cube()), Box(2, 1, 5, 5), new PictureFill(new Blip(deck.Images.Add(Png()).Reference)));
    }

    private static void CustomDataInDeck(Presentation deck)
    {
        CustomXmlItem part = deck.CustomXmlParts.Add(Guid.Parse("6f1b1c60-6a0b-4a43-9a55-1b7a5b7f0c11"), "<facts xmlns=\"urn:example:facts\"><fact>1</fact></facts>");
        Slide slide = Blank(deck);
        slide.AppData.AddPart(part);
        slide.AppData.Tags["SOURCE"] = "slide & more";
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 3, 1), "Tagged");
        shape.AppData.Tags["KIND"] = "shape";
        deck.AppData.Tags["DECK"] = "deck";
        _ = deck.Properties.Custom.Set("Project", PropertyValue.From("Example"));
    }

    private static void OlePackage(Presentation deck)
    {
        _ = Blank(deck).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("Hello from a text file.\r\n"u8.ToArray(), "readme.txt"), Box(1, 1, 3, 2), new PictureFill(new Blip(deck.Images.Add(Png()).Reference)));
    }

    private static void OleWorkbook(Presentation deck)
    {
        _ = Blank(deck).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(Workbook(), "budget.xlsx"), Box(1, 1, 6, 3), new PictureFill(new Blip(deck.Images.Add(Png()).Reference)));
    }

    /// <summary>The workbook of a chart, which is a file of its own.</summary>
    internal static byte[] Workbook()
    {
        using var other = Presentation.Create();
        Chart chart = Blank(other).Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 1, 5, 4)).Chart;
        _ = chart.SetTitle("Budget");
        using var package = new ZipArchive(new MemoryStream(ConversionDecks.Save(other, DocumentFormat.Pptx)));
        using var workbook = new MemoryStream();
        using (Stream content = package.Entries.Single(static entry => entry.FullName.EndsWith(".xlsx", StringComparison.Ordinal)).Open())
        {
            content.CopyTo(workbook);
        }

        return workbook.ToArray();
    }

    /// <summary>A sound of a quarter of a second: 8 kHz, 8 bits, one channel.</summary>
    internal static byte[] Wave()
    {
        byte[] samples = [.. Enumerable.Range(0, 2000).Select(static i => (byte)(i / 9 % 2 == 0 ? 100 : 156))];
        return
        [
            .. "RIFF"u8, .. BitConverter.GetBytes(36 + samples.Length), .. "WAVEfmt "u8, .. BitConverter.GetBytes(16), .. BitConverter.GetBytes((short)1), .. BitConverter.GetBytes((short)1),
            .. BitConverter.GetBytes(8000), .. BitConverter.GetBytes(8000), .. BitConverter.GetBytes((short)1), .. BitConverter.GetBytes((short)8), .. "data"u8, .. BitConverter.GetBytes(samples.Length), .. samples,
        ];
    }

    internal static byte[] Resource(string name)
    {
        using Stream stream = typeof(FeatureDecks).Assembly.GetManifestResourceStream("PowerPoint/" + name)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // A cube in binary glTF.
    internal static byte[] Cube()
    {
        float[] corners = [-1, -1, -1, 1, -1, -1, 1, 1, -1, -1, 1, -1, -1, -1, 1, 1, -1, 1, 1, 1, 1, -1, 1, 1];
        ushort[] sides = [4, 5, 6, 4, 6, 7, 1, 0, 3, 1, 3, 2, 0, 4, 7, 0, 7, 3, 5, 1, 2, 5, 2, 6, 7, 6, 2, 7, 2, 3, 0, 1, 5, 0, 5, 4];
        byte[] data = [.. corners.SelectMany(BitConverter.GetBytes), .. sides.SelectMany(BitConverter.GetBytes)];
        string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],\"materials\":[{\"pbrMetallicRoughness\":{\"baseColorFactor\":[0.2,0.4,0.8,1]}}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0},\"indices\":1,\"material\":0}]}],\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":8,\"type\":\"VEC3\",\"min\":[-1,-1,-1],\"max\":[1,1,1]},{\"bufferView\":1,\"componentType\":5123,\"count\":36,\"type\":\"SCALAR\"}],\"bufferViews\":[{\"buffer\":0,\"byteLength\":96},{\"buffer\":0,\"byteOffset\":96,\"byteLength\":72}],\"buffers\":[{\"byteLength\":168}]}";
        byte[] text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        return [.. "glTF"u8, .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(28 + text.Length + data.Length), .. BitConverter.GetBytes(text.Length), .. "JSON"u8, .. text, .. BitConverter.GetBytes(data.Length), .. "BIN\0"u8, .. data];
    }
}
