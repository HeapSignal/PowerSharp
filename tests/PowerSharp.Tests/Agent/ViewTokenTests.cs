// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent;

/// <summary>
/// A token that a <c>DeckView</c> shows is the token that the operation takes which sets it, so that an agent can copy a value from the view into an operation (IR-AIX-006). Each row names a place of the
/// view, the tokens the view can write there and an operation with <c>%</c> where the token goes. The operation must not refuse a token the way it refuses a word that is no token.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-110")]
public sealed partial class ViewTokenTests
{
    private const string Graph = "\"target\": \"@Graph/chart";
    private const string Effect = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, """;
    private const string TextEffect = """{ "op": "setAnimation", "target": "@Text", "effect": "fade", "class": "entrance" }, """;
    private const string Box = """{ "x": 0, "y": 0, "width": 914400, "height": 914400 }""";

    // Every image effect but the one that an effect container modulates, which setImageEffects refuses to edit (PSA1009).
    private static readonly IEnumerable<string> s_imageEffects =
        ImageEffectTypes([new AlphaBiLevelEffect(default), new AlphaCeilingEffect(), new AlphaFloorEffect(), new AlphaInverseEffect(), new AlphaReplaceEffect(default), new BiLevelEffect(default), new BlurImageEffect(), new GrayscaleEffect(), new HslEffect(), new LuminanceEffect(), new TintEffect()])
            .Concat(["alphaModulateFixed", "colorChange", "colorReplace", "duotone", "fillOverlay"]);

    private static readonly Dictionary<string, Row> s_rows = new(StringComparer.Ordinal)
    {
        ["deck.slideSize.preset"] = new(Names<SlideSizePreset>(), """{ "op": "setSlideSize", "preset": "%" }"""),
        ["deck.slideSize.orientation"] = new(["landscape", "portrait"], """{ "op": "setSlideSize", "preset": "a4", "orientation": "%" }"""),
        ["slideShow.mode"] = new([.. Enum.GetValues<SlideShowMode>().Select(static mode => Camel(PresentationPartOps.ModeOf(mode)))], """{ "op": "setSlideShowSettings", "mode": "%" }"""),
        ["viewSettings.lastView"] = new(Names(EditorView.NotDefined), """{ "op": "setViewProperties", "lastView": "%" }"""),
        ["viewSettings.slideGuides.orientation"] = new(Names<DrawingGuideOrientation>(), """{ "op": "setViewProperties", "guides": { "view": "slide", "add": [ { "orientation": "%", "position": "3in" } ] } }"""),
        ["print.what"] = new(Names<PrintWhat>(), """{ "op": "setPresentationSettings", "print": { "what": "%" } }"""),
        ["print.colorMode"] = new(Names<PrintColorMode>(), """{ "op": "setPresentationSettings", "print": { "colorMode": "%" } }"""),
        ["photoAlbum.layout"] = new(Names<PhotoAlbumLayout>(), """{ "op": "setPresentationSettings", "photoAlbum": { "layout": "%" } }"""),
        ["photoAlbum.frameShape"] = new(Names<PhotoAlbumFrameShape>(), """{ "op": "setPresentationSettings", "photoAlbum": { "frameShape": "%" } }"""),
        ["customProperties.type"] = new(
            [.. new[] { PropertyValueKind.String, PropertyValueKind.Int32, PropertyValueKind.Int64, PropertyValueKind.Double, PropertyValueKind.Boolean, PropertyValueKind.DateTime }.Select(DocumentModelViewBuilder.TypeOf)],
            """{ "op": "setProperties", "custom": { "X": { "type": "%", "value": "x" } } }"""),

        ["shape.blackWhiteMode"] = new(Names<GrayscaleMode>(), """{ "op": "setBlackWhiteMode", "targets": [ "@A" ], "mode": "%" }"""),
        ["shape.geometry"] = new([.. Enum.GetValues<PresetShape>().Where(static shape => shape != PresetShape.Unknown).Select(static shape => PresetShapeTokens.ToToken(shape))], """{ "op": "setGeometry", "target": "@A", "preset": "%" }"""),
        ["connector.routing"] = new(["straight", "elbow", "curved"], """{ "op": "addShape", "parent": "@S1", "kind": "connector", "routing": "%", "bounds": """ + Box + " }"),
        ["fill.type"] = new(["none", "solid", "gradient", "pattern", "picture", "group"], """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "%" } }"""),
        ["fill.kind"] = new(["linear", "radial", "rectangle", "path"], """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "%", "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "accent2" } ] } }"""),
        ["fill.focus"] = new(["topLeft", "topRight", "bottomLeft", "bottomRight"], """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "kind": "radial", "focus": "%", "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "accent2" } ] } }"""),
        ["fill.flip"] = new(["x", "y", "xy"], """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "gradient", "flip": "%", "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "accent2" } ] } }"""),
        ["fill.preset"] = new([.. Known<PresetPattern>().Select(static pattern => PresetPatternTokens.GetToken(pattern))], """{ "op": "setFill", "targets": [ "@A" ], "fill": { "type": "pattern", "preset": "%" } }"""),
        ["line.dash"] = new(Table<PresetLineDash>(static value => LineRequest.Dashes.FindName(value)), """{ "op": "setLine", "targets": [ "@A" ], "line": { "dash": "%" } }"""),
        ["line.cap"] = new(Table<LineCap>(static value => LineRequest.Caps.FindName(value)), """{ "op": "setLine", "targets": [ "@A" ], "line": { "cap": "%" } }"""),
        ["line.compound"] = new(Table<CompoundLine>(static value => LineRequest.Compounds.FindName(value)), """{ "op": "setLine", "targets": [ "@A" ], "line": { "compound": "%" } }"""),
        ["line.head"] = new(Table<LineEndType>(static value => LineRequest.EndTypes.FindName(value)), """{ "op": "setLine", "targets": [ "@A" ], "line": { "head": { "type": "%" } } }"""),
        ["line.sketch"] = new(Table<SketchedLineStyle>(static value => LineRequest.Sketches.FindName(value)), """{ "op": "setLine", "targets": [ "@A" ], "line": { "sketch": "%" } }"""),
        ["effects.type"] = new(["outerShadow", "innerShadow", "presetShadow", "glow", "softEdge", "reflection", "blur", "fillOverlay"], """{ "op": "setEffects", "targets": [ "@A" ], "effects": { "%": null } }"""),
        ["threeD.camera"] = new([.. Known<PresetCamera>().Select(static camera => PresetCameraTokens.GetToken(camera))], """{ "op": "set3D", "targets": [ "@A" ], "scene": { "camera": { "preset": "%" } } }"""),
        ["threeD.bevelTop"] = new([.. Known<BevelPreset>().Select(static bevel => BevelPresetTokens.GetToken(bevel))], """{ "op": "set3D", "targets": [ "@A" ], "shape": { "bevelTop": { "preset": "%" } } }"""),
        ["threeD.material"] = new([.. Known<PresetMaterial>().Select(static material => PresetMaterialTokens.GetToken(material))], """{ "op": "set3D", "targets": [ "@A" ], "shape": { "material": "%" } }"""),
        ["picture.effects.type"] = new([.. s_imageEffects], """{ "op": "setImageEffects", "targets": [ "@Photo" ], "effects": { "type": "%" } }"""),
        ["hyperlink.action"] = new(
            [.. Enum.GetValues<LinkAction>().Where(static action => action != LinkAction.Unknown).Select(ContentContributor.ActionToken)], """{ "op": "setHyperlink", "target": "@A", "event": "click", "link": { "action": "%" } }"""),

        ["text.anchor"] = new(Names<TextAnchor>(), Body("anchor")),
        ["text.wrap"] = new(Names<TextWrapping>(), Body("wrap")),
        ["text.verticalType"] = new(Names<VerticalTextKind>(), Body("verticalType")),
        ["text.verticalOverflow"] = new(Names<TextVerticalOverflow>(), Body("verticalOverflow")),
        ["text.horizontalOverflow"] = new(Names<TextHorizontalOverflow>(), Body("horizontalOverflow")),
        ["text.warp.preset"] = new(Names<TextWarpPreset>(), """{ "op": "setTextBodyFormat", "target": "@Text", "warp": { "preset": "%" } }"""),
        ["text.autofit.mode"] = new(["none", "normal", "shape"], """{ "op": "setAutofit", "target": "@Text", "mode": "%" }"""),
        ["paragraph.alignment"] = new(Names<ParagraphAlignment>(), """{ "op": "setParagraphFormat", "target": "@Text/text", "format": { "alignment": "%" } }"""),
        ["paragraph.bullet.kind"] = new(["character", "number", "picture"], """{ "op": "setBullets", "target": "@Text/text", "bullet": { "kind": "%" } }"""),
        ["paragraph.bullet.scheme"] = new(Names<AutoNumberScheme>(), """{ "op": "setBullets", "target": "@Text/text", "bullet": { "kind": "number", "scheme": "%" } }"""),
        ["run.underline"] = new(Names<TextUnderline>(), Run("underline")),
        ["run.strike"] = new(Names<TextStrike>(), Run("strike")),
        ["run.caps"] = new(Names<TextCaps>(), Run("caps")),
        ["math.justification"] = new(Names<EquationJustification>(), """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "setMathFormat", "target": "$eq", "justification": "%" }"""),

        ["media.start"] = new(Names(MediaStart.Custom), """{ "op": "setMediaPlayback", "target": "@Sound", "start": "%" }"""),
        ["zoom.kind"] = new(["slide", "section", "summary"], """{ "op": "addZoom", "parent": "@S1", "target": "@S2", "kind": "%", "bounds": """ + Box + " }"),
        ["zoom.imageKind"] = new(Names<ZoomImageKind>(), """{ "op": "setZoomOptions", "target": "@Zoom", "imageKind": "%" }"""),
        ["zoom.layout"] = new(Names<SummaryZoomLayout>(), """{ "op": "addZoom", "parent": "@S1", "kind": "summary", "target": [ "section:1", "section:2" ], "layout": "%", "bounds": """ + Box + " }"),
        ["ink.brush.tip"] = new(Names<InkTip>(), """{ "op": "setInkBrush", "target": "@Ink", "brush": { "tip": "%" } }"""),
        ["ink.brush.effect"] = new(Names<InkEffect>(), """{ "op": "setInkBrush", "target": "@Ink", "brush": { "effect": "%" } }"""),
        ["smartArt.colorStyle"] = new(PascalNames<SmartArtColorStyle>(), """{ "op": "setSmartArtStyle", "target": "@Diagram", "colorStyle": "%" }"""),
        ["smartArt.quickStyle"] = new(PascalNames<SmartArtQuickStyle>(), """{ "op": "setSmartArtStyle", "target": "@Diagram", "quickStyle": "%" }"""),
        ["smartArt.layout"] = new([.. PascalNames<SmartArtLayout>().Where(static name => name != "Custom")], """{ "op": "setSmartArtLayout", "target": "@Diagram", "layout": "%" }"""),

        ["animation.class"] = new([.. Known<EffectClass>().Select(AnimationOperationSupport.ClassName)], """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "%" }"""),
        // The ones left out belong to presets without a template, which setAnimation cannot make.
        ["animation.subtype"] = new(
            Names(AnimationVariant.None, AnimationVariant.GradualAndCycleClockwise, AnimationVariant.GradualAndCycleCounterClockwise, AnimationVariant.FontItalic, AnimationVariant.FontUnderline, AnimationVariant.Instant),
            """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance", "subtype": "%" }"""),
        ["animation.trigger"] = new(Names<EffectTrigger>(), Effect + """{ "op": "setAnimationTiming", "effect": "@S1/timing/main/effect:0", "trigger": "%" }"""),
        ["animation.repeat"] = new(["untilNextClick", "untilEndOfSlide"], Effect + """{ "op": "setAnimationTiming", "effect": "@S1/timing/main/effect:0", "repeat": "%" }"""),
        ["animation.restart"] = new(Names<TimeNodeRestart>(), Effect + """{ "op": "setAnimationTiming", "effect": "@S1/timing/main/effect:0", "restart": "%" }"""),
        ["animation.afterAnimation.kind"] = new([.. Known(AfterAnimationKind.Dim).Select(AnimationOperationSupport.AfterName)], """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance", "afterAnimation": { "kind": "%" } }"""),
        ["animation.afterAnimation.kind (with a color)"] = new([AnimationOperationSupport.AfterName(AfterAnimationKind.Dim)], """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance", "afterAnimation": { "kind": "%", "color": "accent1" } }"""),
        ["animation.textBuild.build"] = new([.. Known(TextBuildKind.Custom).Select(AnimationOperationSupport.BuildName)], TextEffect + """{ "op": "setTextBuild", "effect": "@S1/timing/main/effect:0", "build": "%" }"""),
        ["animation.textBuild.unit"] = new(Names<IterationUnit>(), TextEffect + """{ "op": "setTextBuild", "effect": "@S1/timing/main/effect:0", "unit": "%" }"""),
        ["transition.kind"] = new(Names(TransitionKind.None), """{ "op": "setTransition", "slides": "all", "kind": "%" }"""),
        ["transition.speed"] = new(Names<TransitionPace>(), """{ "op": "setTransition", "slides": "all", "kind": "fade", "speed": "%" }"""),
        ["transition.options.orientation"] = new(Names<TransitionOrientation>(), Option("split", "orientation")),
        ["transition.options.direction (in, out)"] = new(Names<InOutDirection>(), Option("split", "direction")),
        ["transition.options.direction (sides)"] = new(Names<SideDirection>(), Option("push", "direction")),
        ["transition.options.direction (corners)"] = new(Names<CornerDirection>(), Option("strips", "direction")),
        ["transition.options.direction (eight)"] = new(Names<EightDirection>(), Option("cover", "direction")),
        ["transition.options.direction (left, right)"] = new(Names<LeftRightDirection>(), Option("reveal", "direction")),
        ["transition.options.direction (ripple)"] = new(Names<RippleOrigin>(), Option("ripple", "direction")),
        ["transition.options.pattern (glitter)"] = new(Names<GlitterPattern>(), Option("glitter", "pattern")),
        ["transition.options.pattern (shred)"] = new(Names<ShredPattern>(), Option("shred", "pattern")),
        ["transition.options.granularity"] = new(Names<MorphGranularity>(), Option("morph", "granularity")),

        // A combination comes from setSeriesType, which gives one series another type.
        ["chart.type"] = new(Names(ChartVariant.Combination), "{ \"op\": \"setChartType\", " + Graph + "\", \"type\": \"%\" }"),
        ["chart.series.axisGroup"] = new(Names<AxisGroup>(), "{ \"op\": \"setSeriesType\", " + Graph + "/series:0\", \"type\": \"line\", \"axisGroup\": \"%\" }"),
        ["chart.legend.position"] = new(Names<LegendPosition>(), "{ \"op\": \"setLegend\", " + Graph + "\", \"position\": \"%\" }"),
        ["chart.plotArea.layout.target"] = new(Names<LayoutTarget>(), "{ \"op\": \"setChartLayout\", " + Graph + "/plotArea\", \"layout\": { \"x\": 0.1, \"y\": 0.1, \"target\": \"%\" } }"),
        ["chart.plotArea.layout.xMode"] = new(Names<LayoutMode>(), "{ \"op\": \"setChartLayout\", " + Graph + "/plotArea\", \"layout\": { \"x\": 0.1, \"y\": 0.1, \"xMode\": \"%\" } }"),
        ["chart.plotArea.layout.yMode"] = new(Names<LayoutMode>(), "{ \"op\": \"setChartLayout\", " + Graph + "/plotArea\", \"layout\": { \"x\": 0.1, \"y\": 0.1, \"yMode\": \"%\" } }"),
        ["chart.plotArea.layout.widthMode"] = new(Names<LayoutMode>(), "{ \"op\": \"setChartLayout\", " + Graph + "/plotArea\", \"layout\": { \"x\": 0.1, \"y\": 0.1, \"widthMode\": \"%\" } }"),
        ["chart.plotArea.layout.heightMode"] = new(Names<LayoutMode>(), "{ \"op\": \"setChartLayout\", " + Graph + "/plotArea\", \"layout\": { \"x\": 0.1, \"y\": 0.1, \"heightMode\": \"%\" } }"),
        ["chart.titlePlace.sidePosition"] = new(Names<ChartSidePosition>(), "{ \"op\": \"setChartTitle\", " + Graph + "\", \"sidePosition\": \"%\" }"),
        ["chart.titlePlace.sideAlignment"] = new(Names<ChartSideAlignment>(), "{ \"op\": \"setChartTitle\", " + Graph + "\", \"sideAlignment\": \"%\" }"),
        ["chart.legend.sideAlignment"] = new(Names<ChartSideAlignment>(), "{ \"op\": \"setLegend\", " + Graph + "\", \"sideAlignment\": \"%\" }"),
        ["chart.axis.crosses"] = new([.. Enum.GetValues<AxisCrosses>().Where(static crosses => crosses != AxisCrosses.Value).Select(SetAxisOperations.CrossesName)], Axis("crosses")),
        ["chart.axis.displayUnits"] = new(Names<BuiltInDisplayUnit>(), Axis("displayUnits")),
        ["chart.axis.tickLabelPosition"] = new(Names<TickLabelPosition>(), Axis("tickLabelPosition")),
        ["chart.axis.majorTickMark"] = new(Names<TickMark>(), Axis("majorTickMark")),
        ["chart.axis.minorTickMark"] = new(Names<TickMark>(), Axis("minorTickMark")),
        ["chart.axis.baseTimeUnit"] = new(Names<TimeUnit>(), Axis("baseTimeUnit")),
        ["chart.axis.majorTimeUnit"] = new(Names<TimeUnit>(), Axis("majorTimeUnit")),
        ["chart.axis.minorTimeUnit"] = new(Names<TimeUnit>(), Axis("minorTimeUnit")),
        ["chart.axis.crossBetween"] = new(Names<CrossBetween>(), Axis("crossBetween")),
        ["chart.axis.labelAlignment"] = new(Names<LabelAlignment>(), Axis("labelAlignment")),
        ["chart.axis.position"] = new(Names<AxisPosition>(), Axis("position")),
        ["chart.emptyCellsAs"] = new(Names<BlanksDisplay>(), Options("emptyCellsAs", "\"%\"")),
        ["chart.sizeRepresents"] = new(Names<BubbleSizeRepresents>(), Options("sizeRepresents", "\"%\"")),
        ["chart.radarStyle"] = new(Names<RadarStyle>(), Options("radarStyle", "\"%\"")),
        ["chart.scatterStyle"] = new(Names<ScatterStyle>(), Options("scatterStyle", "\"%\"")),
        ["chart.ofPie.type"] = new(Names<OfPieType>(), Options("ofPie", "{ \"type\": \"%\" }")),
        ["chart.ofPie.splitType"] = new(Names<OfPieSplitType>(), Options("ofPie", "{ \"splitType\": \"%\" }")),
        ["chart.series.marker.symbol"] = new(Names<MarkerSymbol>(), "{ \"op\": \"setSeriesFormat\", " + Graph + "/series:0\", \"marker\": { \"symbol\": \"%\" } }"),
        ["chart.series.shape"] = new(Names<BarShape>(), "{ \"op\": \"setSeriesFormat\", " + Graph + "/series:0\", \"shape\": \"%\" }"),
        ["chart.series.pictureOptions.format"] = new(Names<PictureFormat>(), "{ \"op\": \"setSeriesFormat\", " + Graph + "/series:0\", \"pictureOptions\": { \"format\": \"%\" } }"),
        ["chart.series.dataLabels.calloutShape"] = new([.. Known<PresetShape>().Select(PresetShapeTokens.ToToken)], "{ \"op\": \"setDataLabels\", " + Graph + "/series:0\", \"calloutShape\": \"%\" }"),
        ["chart.series.dataLabels.position"] = new(Names<DataLabelPosition>(), "{ \"op\": \"setDataLabels\", " + Graph + "/series:0\", \"position\": \"%\" }"),
        ["chart.series.trendlines.type"] = new(Names<TrendlineKind>(), "{ \"op\": \"addTrendline\", " + Graph + "/series:0\", \"type\": \"%\" }"),
        ["chart.series.errorBars.type"] = new(Names<ErrorBarSides>(), "{ \"op\": \"setErrorBars\", " + Graph + "/series:0\", \"valueType\": \"fixed\", \"value\": 1, \"type\": \"%\" }"),
        ["chart.series.errorBars.direction"] = new(Names<ErrorBarDirection>(), "{ \"op\": \"setErrorBars\", " + Graph + "/series:0\", \"valueType\": \"fixed\", \"value\": 1, \"direction\": \"%\" }"),
        ["chart.series.errorBars.valueType"] = new(Names<ErrorAmountKind>(), "{ \"op\": \"setErrorBars\", " + Graph + "/series:0\", \"value\": 1, \"valueType\": \"%\" }"),
        ["chart.extended.binning.mode"] = new(Names<HistogramBinMode>(), Extended("binning", "{ \"mode\": \"%\" }")),
        ["chart.extended.binning.intervalClosed"] = new(Names<BinIntervalClosure>(), Extended("binning", "{ \"mode\": \"automatic\", \"intervalClosed\": \"%\" }")),
        ["chart.extended.valueColors.minPosition.kind"] = new(Names<ColorScalePositionKind>(), Extended("valueColors", "{ \"min\": \"#FFFFFF\", \"max\": \"#000000\", \"minPosition\": { \"kind\": \"%\" } }")),
        ["chart.extended.quartileMethod"] = new(Names<QuartileMethod>(), Extended("quartileMethod", "\"%\"")),
        ["chart.extended.parentLabelLayout"] = new(Names<ParentLabelLayout>(), Extended("parentLabelLayout", "\"%\"")),
        ["chart.extended.projection"] = new(Names<RegionMapProjection>(), Extended("projection", "\"%\"")),
        ["chart.extended.regionLabels"] = new(Names<RegionLabelLayout>(), Extended("regionLabels", "\"%\"")),
        ["chart.extended.area"] = new(Names<RegionMapArea>(), Extended("area", "\"%\"")),
    };

    // Members with a token that no operation takes: what the token says about is read-only, or the value is another kind of value (a ref, a color, a name), which has tests of its own.
    private static readonly HashSet<string> s_notSettable = new(StringComparer.Ordinal)
    {
        // Identities, references, versions and times.
        "id", "ref", "code", "image", "created", "classId", "version", "thumbprint", "signingTime", "siteId", "value", "member",

        // Colors, and how a color was made.
        "color", "theme", "spec", "hex", "nearest", "transform",

        // What the library found in the file or worked out.
        "severity", "highestSeverity", "sourceFormat", "conformance", "feature", "format", "compression", "validity", "cipher", "xadesLevel", "method", "reason", "step", "category", "hiddenReason", "drawing",
        "source", "origin", "dataKind", "fallbackKind", "bindingRule", "targetKind", "part", "trend", "dataSource", "role", "size", "name",

        // The status of a comment: resolveComment takes a flag.
        "status",

        // The collection of the font of a theme style.
        "font",
    };

    // Members whose row has another last name than the code that writes them.
    private static readonly Dictionary<string, string> s_sameAs = new(StringComparer.Ordinal)
    {
        ["blackWhite"] = "blackWhiteMode",
        ["build"] = "build",
        ["TransitionField"] = "kind",
        ["class"] = "class",
    };

    public static IEnumerable<object[]> Rows => s_rows.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Rows))]
    [Timeout(TestTimeouts.Slow)]
    public void ATokenOfTheView_IsAcceptedByTheOperation(string name)
    {
        Row row = s_rows[name];
        Assert.IsNotEmpty(row.Tokens);
        using Presentation deck = DryRunSaveTests.Load();
        HashSet<string> refusal = Errors(deck, row.Operation, "noSuchToken");
        Assert.IsNotEmpty(refusal, "The operation accepts any word, so the row proves nothing.");

        string[] refused = [.. row.Tokens.Where(token => Errors(deck, row.Operation, token).Overlaps(refusal))];

        Assert.IsEmpty(refused, "The view writes tokens that the operation refuses: " + string.Join(", ", refused));
    }

    [TestMethod]
    public void EveryTokenOfTheView_HasARowOrAReason()
    {
        HashSet<string> known = [.. s_rows.Keys.Select(static name => name.Split(" (")[0].Split('.')[^1]), .. s_notSettable];
        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string folder in (string[])["src/PowerSharp/Agent/Views", "src/PowerSharp/Agent/DeckView"])
        {
            foreach (string file in Directory.EnumerateFiles(RepositoryFiles.Path(folder), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match match in TokenMember().Matches(File.ReadAllText(file)))
                {
                    string member = match.Groups["name"].Value;
                    member = s_sameAs.GetValueOrDefault(member, member);
                    if (!known.Contains(member))
                    {
                        _ = unknown.Add(Path.GetFileNameWithoutExtension(file) + ": " + member);
                    }
                }
            }
        }

        Assert.IsEmpty(unknown, "Add a row with the operation that takes the token, or name the member as not settable: " + string.Join(", ", unknown));
    }

    // A literal name before a token: new("dash", Token(…)), Token("mode", …) and builder.Set(s_status, DeckViewValue.FromToken(…)).
    [GeneratedRegex("""(?:"(?<name>\w+)",\s*|\((?:s_|AnimationViewContracts\.)(?<name>\w+),\s*)(?:DeckViewValue\.)?(?:FromToken|Token|TokenOf)(?:<\w+>)?\(|\bToken(?:<\w+>)?\("(?<name>\w+)",""", RegexOptions.CultureInvariant)]
    private static partial Regex TokenMember();

    private static HashSet<string> Errors(Presentation deck, string operation, string token)
    {
        string batch = DryRunSaveTests.Resolve(deck, operation.Replace("%", token, StringComparison.Ordinal));
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + batch + " ] }", OperationRegistry.Core, null);
        return read.Request is null
            ? [.. read.Errors.Select(static error => error.Code + " " + error.JsonPointer)]
            : [.. DryRunSaveTests.Apply(deck, batch, dryRun: true).Errors.Select(static error => error.Code + " " + error.JsonPointer)];
    }

    private static IEnumerable<string> ImageEffectTypes(ImageEffect[] effects)
    {
        return effects.Select(ImageEffectRequest.TypeOf);
    }

    private static string Camel<T>(T value)
        where T : struct, Enum
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }

    private static IEnumerable<T> Known<T>(params T[] notSettable)
        where T : struct, Enum
    {
        return Enum.GetValues<T>().Where(value => value.ToString() != "Unknown" && !notSettable.Contains(value)).Distinct();
    }

    private static string[] Names<T>(params T[] notSettable)
        where T : struct, Enum
    {
        return [.. Known(notSettable).Select(Camel)];
    }

    private static string[] PascalNames<T>()
        where T : struct, Enum
    {
        return [.. Known<T>().Select(static value => value.ToString())];
    }

    private static string[] Table<T>(Func<T, string?> nameOf)
        where T : struct, Enum
    {
        return [.. Known<T>().Select(value => nameOf(value) ?? Camel(value))];
    }

    private static string Body(string member)
    {
        return "{ \"op\": \"setTextBodyFormat\", \"target\": \"@Text\", \"" + member + "\": \"%\" }";
    }

    private static string Run(string member)
    {
        return "{ \"op\": \"formatText\", \"target\": \"@Text/text\", \"format\": { \"" + member + "\": \"%\" } }";
    }

    private static string Option(string kind, string member)
    {
        return "{ \"op\": \"setTransition\", \"slides\": \"all\", \"kind\": \"" + kind + "\", \"options\": { \"" + member + "\": \"%\" } }";
    }

    private static string Axis(string member)
    {
        return "{ \"op\": \"setAxis\", " + Graph + "/axis:value\", \"" + member + "\": \"%\" }";
    }

    private static string Options(string member, string value)
    {
        return "{ \"op\": \"setChartOptions\", " + Graph + "\", \"" + member + "\": " + value + " }";
    }

    private static string Extended(string member, string value)
    {
        return "{ \"op\": \"setChartExOptions\", " + Graph + "\", \"" + member + "\": " + value + " }";
    }

    private sealed record Row(string[] Tokens, string Operation);
}
