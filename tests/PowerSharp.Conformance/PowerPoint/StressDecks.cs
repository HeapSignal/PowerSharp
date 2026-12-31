// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;
using PowerSharp.Transitions;
using static PowerSharp.Conformance.PowerPoint.FeatureDecks;

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Decks with odd content that a person can make through the API: charts without data or with 5,000 points, names with characters that XML has no place for, targets that are no URI, edits after edits.
/// <see cref="StressDeckTests"/> checks what no schema says; <c>docs/testing/manual/powerpoint-acceptance.md</c> has the runs in PowerPoint.
/// </summary>
internal static class StressDecks
{
    private const string Odd = "Ünï <&\"'> 漢字 עברית \U0001F600 _x0041_ %41";

    private const string Forbidden = "\u0001\u001F\uFFFE \uD83D";

    private static readonly ChartVariant[] s_classic = [.. ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown) && !ChartTypes.GetTraits(type).IsExtended)];

    private static readonly ChartVariant[] s_extended = [.. ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown or ChartVariant.RegionMap) && ChartTypes.GetTraits(type).IsExtended)];

    private static readonly SortedDictionary<string, Action<Presentation>> s_decks = new(StringComparer.Ordinal)
    {
        ["charts-empty"] = static deck => Charts(deck, s_classic, static _ => new NewChartData([], [new("No value", [], [])])),
        ["charts-empty-series"] = static deck => Charts(deck, s_classic, static _ => new NewChartData(["A", "B"], [new("No value", [null, null], [null, null]), new("Short", [], [])])),
        ["charts-one-point"] = static deck => Charts(deck, s_classic, static _ => new NewChartData(["Only"], [new("One", [5], [2])])),
        ["charts-odd-numbers"] = static deck => Charts(deck, s_classic, static _ => new NewChartData(["A", null, "", "D", "E"], [new("Odd", [-1e300, double.Epsilon, 1e300, -1e-300, null], [1, 1e10, 0, -3, null]), new("", [0, 0, 0, 0, 0], [0, 0, 0, 0, 0])])),
        ["charts-negative"] = static deck => Charts(deck, s_classic, static _ => new NewChartData(["A", "B", "C"], [new("First", [-5, 3, -1], [-1, 2, 3]), new("Second", [4, -6, -2], [1, 2, 3]), new("Third", [-1, -1, -1], [1, 1, 1])])),
        ["charts-odd-names"] = static deck => Charts(deck, s_classic, static _ => new NewChartData([Odd, new string('x', 400), "=1+1", "'quoted", "line\nbreak"], [new(Odd, [1, 2, 3, 4, 5], [1, 2, 3, 4, 5]), new(new string('y', 400), [1, 2, 3, 4, 5], [1, 2, 3, 4, 5]), new("Same", [1, 1, 1, 1, 1], [1, 1, 1, 1, 1]), new("Same", [1, 1, 1, 1, 1], [1, 1, 1, 1, 1])])),
        ["charts-extended-odd"] = static deck =>
        {
            Charts(deck, s_extended, static _ => new NewChartData(["Only"], [new("One", [5], [2])]));
            Charts(deck, s_extended, static _ => new NewChartData(["A", null, "C"], [new(Odd, [1e-300, -4, null], [1, 2, 3])]));
        },
        ["charts-extended-empty"] = static deck => Charts(deck, s_extended, static _ => new NewChartData([], [new("No value", [], [])])),
        ["charts-large"] = LargeCharts,
        ["charts-axes"] = ChartAxes,
        ["charts-edits"] = ChartEdits,
        ["charts-types-changed"] = ChartTypesChanged,
        ["charts-parts"] = ChartParts,
        ["names"] = OddNames,
        ["links-odd"] = OddLinks,
        ["shapes-odd"] = OddShapes,
        ["guides-odd"] = OddGuides,
        ["coordinates-odd"] = OddCoordinates,
        ["tables-odd"] = OddTables,
        ["text-odd"] = OddText,
        ["media-shared"] = SharedMedia,
        ["animations-odd"] = OddAnimations,
        ["transitions-odd"] = OddTransitions,
        ["structure-edits"] = StructureEdits,
        ["masters"] = ManyMasters,
        ["masters-notes"] = NotesMasters,
        ["comments-edits"] = CommentEdits,
        ["comments-places"] = CommentPlaces,
        ["ink-odd"] = OddInk,
        ["equations-odd"] = OddEquations,
        ["right-to-left"] = RightToLeft,
        ["zooms-edits"] = ZoomEdits,
        ["settings"] = OddSettings,
        ["settings-dates"] = static deck => OddDates(deck, CommentStorage.Modern),
        ["settings-dates-legacy"] = static deck => OddDates(deck, CommentStorage.Legacy),
        ["size-banner"] = static deck => Sized(deck, DeckSize.FromPreset(SlideSizePreset.Banner)),
        ["size-smallest"] = static deck => Sized(deck, new DeckSize(Length.FromInches(1), Length.FromInches(1))),
        ["size-largest"] = static deck => Sized(deck, new DeckSize(Length.FromInches(56), Length.FromInches(56))),
        ["size-portrait-a4"] = static deck => Sized(deck, DeckSize.FromPreset(SlideSizePreset.A4, PageOrientation.Portrait)),
        ["history"] = static _ => { }, // BuildHistory: a history has to be asked for when a deck is made.
        ["merged-decks"] = MergedDecks,
    };

    /// <summary>Gets the names of the decks.</summary>
    public static IReadOnlyCollection<string> Names => s_decks.Keys;

    /// <summary>Makes a deck.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The package.</returns>
    public static byte[] Build(string name)
    {
        return name == "history" ? BuildHistory() : Save(s_decks[name]);
    }

    private static void Charts(Presentation deck, ChartVariant[] types, Func<ChartVariant, NewChartData> data)
    {
        Slide slide = null!;
        for (int i = 0; i < types.Length; i++)
        {
            slide = i % 6 == 0 ? Blank(deck) : slide;
            ChartShape frame = slide.Shapes.Shapes.AddChart(types[i], Cell(i % 6, 3, 2), Fit(types[i], data(types[i])));
            frame.Name = types[i].ToString();
            _ = frame.Chart.SetTitle(types[i].ToString());
        }
    }

    // The data in the form that a type wants: X values instead of names, sizes only for bubbles, and as many series as it needs.
    private static NewChartData Fit(ChartVariant type, NewChartData data)
    {
        ChartTypeTraits traits = ChartTypes.GetTraits(type);
        List<NewChartSeries> series = [.. data.Series.Select(one => traits.UsesBubbleSizes ? one : one with { Sizes = null })];
        while (series.Count < traits.MinSeries)
        {
            series.Add(series[^1] with { Name = "Added " + series.Count.ToString(CultureInfo.InvariantCulture) });
        }

        NewChartData fitted = data with { Series = [.. series.Take(traits.MaxSeries)] };
        return traits.UsesXValues ? new NewChartData(fitted.Series) { XValues = [.. Enumerable.Range(0, data.Levels![0].Count).Select(static i => 2.5 - i)] } : fitted;
    }

    private static Chart Chart(Presentation deck, ChartVariant type, NewChartData? data = null)
    {
        return Blank(deck).Shapes.Shapes.AddChart(type, Box(1, 0.5, 11, 6.5), data is null ? null : Fit(type, data)).Chart;
    }

    private static void LargeCharts(Presentation deck)
    {
        double?[] values = [.. Enumerable.Range(0, 5000).Select(static i => (double?)((i * 7919 % 1000) - 300))];
        string[] names = [.. Enumerable.Range(1, 5000).Select(static i => "C" + i.ToString(CultureInfo.InvariantCulture))];
        foreach (ChartVariant type in new[] { ChartVariant.Line, ChartVariant.ClusteredColumn, ChartVariant.ScatterWithMarkers, ChartVariant.StackedArea })
        {
            _ = Chart(deck, type, new NewChartData(names, [new("Many", values), new("More", values)]));
        }

        _ = Chart(deck, ChartVariant.ClusteredColumn, new NewChartData(["A", "B"], [.. Enumerable.Range(1, 255).Select(static i => new NewChartSeries("S" + i.ToString(CultureInfo.InvariantCulture), [i, -i]))]));
        Chart dates = Chart(deck, ChartVariant.Line, new NewChartData(names.Take(2000).ToArray(), [new("Days", values.Take(2000).ToArray())]));
        dates.Data.Categories.SetDates([.. Enumerable.Range(0, 2000).Select(static i => new DateOnly(1999, 12, 1).AddDays(i))]);
    }

    private static void ChartAxes(Presentation deck)
    {
        Chart early = Chart(deck, ChartVariant.ClusteredColumn);
        early.Data.Categories.SetDates([new(1900, 1, 1), new(1900, 2, 28), new(1900, 3, 1), new(9999, 12, 31)]);
        Chart mac = Chart(deck, ChartVariant.Line);
        mac.Data.Categories.SetDates([new(2020, 2, 29), new(2020, 1, 1), new(2020, 2, 29), new(2021, 1, 1)], "yyyy\\-mm\\-dd;@");
        mac.Date1904 = true;
        Chart numbers = Chart(deck, ChartVariant.ClusteredColumn);
        numbers.Data.Categories.SetNumbers([1.5, -2, 0, 1e15], "0.00");
        Chart levels = Chart(deck, ChartVariant.ClusteredColumn);
        levels.Data.Categories.Set([["Q1", "Q2", "Q1", "Q2"], ["2025", null, "2026", null], ["All", null, null, null]]);
        Chart log = Chart(deck, ChartVariant.ScatterWithStraightLinesAndMarkers);
        foreach (ChartAxis axis in log.PlotArea.Axes)
        {
            axis.Scaling = new AxisScaling(AxisOrientation.MaxMin, 0.1, 1000, 10);
            axis.NumberFormat = new AxisNumberFormat("[Red]#,##0.00 \"€\";-0;\"<none>\"", SourceLinked: false);
            axis.SetGridlines(major: true, minor: true);
            _ = axis.SetTitle(Odd);
            axis.DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Trillions, showLabel: true);
        }

        Chart hidden = Chart(deck, ChartVariant.ClusteredColumn);
        foreach (ChartAxis axis in hidden.PlotArea.Axes)
        {
            axis.IsDeleted = true;
        }

        Chart second = Chart(deck, ChartVariant.ClusteredColumn);
        second.Series[1].SetAxisGroup(AxisGroup.Secondary);
        second.Series[2].SetType(ChartVariant.Area, AxisGroup.Secondary);
        Chart back = Chart(deck, ChartVariant.ClusteredColumn);
        back.Series[1].SetAxisGroup(AxisGroup.Secondary);
        back.Series[1].SetAxisGroup(AxisGroup.Primary);
        Chart all = Chart(deck, ChartVariant.ClusteredColumn);
        foreach (DataSeries series in all.Series)
        {
            Try(() => series.SetAxisGroup(AxisGroup.Secondary));
        }

        Chart mixed = Chart(deck, ChartVariant.ClusteredColumn);
        Try(() => mixed.Series[0].SetType(ChartVariant.Pie, AxisGroup.Primary));
        Chart mixedScatter = Chart(deck, ChartVariant.ClusteredColumn);
        Try(() => mixedScatter.Series[1].SetType(ChartVariant.ScatterWithStraightLines, AxisGroup.Secondary));
    }

    private static void ChartEdits(Presentation deck)
    {
        Chart none = Chart(deck, ChartVariant.ClusteredColumn);
        for (int i = none.Series.Count; i > 0; i--)
        {
            none.Data.RemoveSeries(none.Series[0]);
        }

        foreach (ChartVariant type in new[] { ChartVariant.Line, ChartVariant.Pie, ChartVariant.Bubble, ChartVariant.HighLowClose, ChartVariant.Contour })
        {
            Chart emptied = Chart(deck, type);
            for (int i = emptied.Series.Count; i > 0; i--)
            {
                emptied.Data.RemoveSeries(emptied.Series[0]);
            }

            if (type != ChartVariant.Bubble)
            {
                _ = emptied.Data.AddSeries("After all", [3, 4, 5]);
            }
        }

        Chart cleared = Chart(deck, ChartVariant.Pie);
        cleared.Data.ClearData();
        Chart gone = Chart(deck, ChartVariant.Line);
        for (int i = gone.Data.Categories.Count; i > 0; i--)
        {
            gone.Data.Categories.RemoveAt(0);
        }

        Chart swapped = Chart(deck, ChartVariant.StackedColumn);
        swapped.Data.SwapRowsAndColumns();
        swapped.Data.MoveSeries(swapped.Series[2], 0);
        _ = swapped.Data.InsertSeries(1, "Between", [1, null, 3], ChartVariant.Line);
        Chart again = Chart(deck, ChartVariant.ClusteredColumn);
        DataSeries first = again.Series[0];
        _ = first.GetOrCreatePointFormat(3).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
        first.GetOrCreateDataLabels().GetOrCreateLabel(3).ShowValue = true;
        again.Data.Categories.RemoveAt(3); // The point with a format of its own is gone.
        again.Data.RemoveSeries(again.Series[1], clearCells: true);
        _ = again.Data.AddSeries("New", [1, 2, 3, 4, 5, 6, 7]);
        Chart filtered = Chart(deck, ChartVariant.ClusteredColumn);
        filtered.Series[1].SetFiltered(true);
        Chart allFiltered = Chart(deck, ChartVariant.ClusteredColumn);
        foreach (DataSeries series in allFiltered.Series.ToArray())
        {
            series.SetFiltered(true);
        }

        Chart workbook = Chart(deck, ChartVariant.ClusteredColumn);
        workbook.Data.GetWorkbook().GetCell("B2").SetValue(17d);
        _ = workbook.Data.Refresh();
        Slide slide = Blank(deck);
        ChartShape frame = slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 1, 5, 4));
        Slide copy = deck.Slides.AddCopy(slide);
        ((ChartShape)copy.Shapes.Shapes[0]).Chart.Series[0].SetValues([9, 9, 9, 9]);
        Remove(frame);
        _ = slide.Shapes.Shapes.AddTextBox(Box(1, 1, 5, 1), "The chart is on the next slide only");
    }

    private static void ChartTypesChanged(Presentation deck)
    {
        ChartVariant[] from = [ChartVariant.ClusteredColumn, ChartVariant.Pie, ChartVariant.Bubble, ChartVariant.HighLowClose, ChartVariant.Surface3D, ChartVariant.ScatterWithStraightLines];
        for (int i = 0; i < from.Length; i++)
        {
            Slide slide = null!;
            ChartVariant[] to = [ChartVariant.Line, ChartVariant.Doughnut, ChartVariant.Bubble, ChartVariant.HighLowClose, ChartVariant.Surface3D, ChartVariant.ScatterWithMarkers, ChartVariant.Radar, ChartVariant.ClusteredColumn3D, ChartVariant.PieOfPie, ChartVariant.PercentStackedBar, ChartVariant.Funnel, ChartVariant.Treemap];
            for (int k = 0; k < to.Length; k++)
            {
                slide = k % 6 == 0 ? Blank(deck) : slide;
                ChartShape frame = slide.Shapes.Shapes.AddChart(from[i], Cell(k % 6, 3, 2));
                ChartVariant type = to[k];
                Try(() => _ = frame.Chart.SetType(type));
            }
        }
    }

    private static void ChartParts(Presentation deck)
    {
        Chart lines = Chart(deck, ChartVariant.LineWithMarkers);
        foreach (TrendlineKind type in Enum.GetValues<TrendlineKind>())
        {
            Trendline trendline = lines.Series[0].AddTrendline(type);
            trendline.DisplayEquation = trendline.DisplayRSquared = true;
            trendline.Name = Odd;
            if (type is not TrendlineKind.MovingAverage)
            {
                (trendline.Forward, trendline.Backward) = (2.5, 0.5);
            }
        }

        foreach (ErrorAmountKind type in Enum.GetValues<ErrorAmountKind>().Where(static type => type != ErrorAmountKind.Custom))
        {
            Chart chart = Chart(deck, ChartVariant.ScatterWithMarkers);
            _ = chart.Series[0].SetErrorBars(ErrorBarDirection.X, type, 5);
            _ = chart.Series[0].SetErrorBars(ErrorBarDirection.Y, type, 5);
        }

        Chart custom = Chart(deck, ChartVariant.ClusteredColumn);
        custom.Series[0].SetErrorBars(ErrorBarDirection.Y, ErrorAmountKind.Fixed, 1).SetCustomValues([1, null, 2], null);
        Chart table = Chart(deck, ChartVariant.ClusteredColumn);
        _ = table.PlotArea.ShowDataTable();
        table.Protection = new ChartProtection(ChartObject: true, Data: true);
        table.RoundedCorners = true;
        table.ShowLegend(LegendPosition.TopRight).HideEntry(1);
        ChartUserShapes user = table.GetOrCreateUserShapes();
        _ = user.Shapes.AddTextBox(Box(1, 1, 2, 1), "In the chart");
        _ = user.Shapes.AddPicture(deck.Images.Add(Png()).Reference, Box(3, 1, 1, 1));
        Chart picture = Chart(deck, ChartVariant.ClusteredColumn);
        picture.PlotArea.Format.Fill = Fill.Picture(deck.Images.Add(Png()).Reference);
        picture.Series[0].Format.Fill = Fill.Picture(deck.Images.Add(Png(20, 20)).Reference);
        Chart labels = Chart(deck, ChartVariant.Pie);
        DataLabelSettings settings = labels.Series[0].GetOrCreateDataLabels();
        settings.ShowValue = settings.ShowPercentage = settings.ShowCategoryName = settings.ShowSeriesName = true;
        settings.Separator = Odd;
        _ = settings.GetOrCreateLeaderLines();
        settings.GetOrCreateLabel(2).IsDeleted = true;
        Chart empty = Chart(deck, ChartVariant.ClusteredColumn);
        _ = empty.SetTitle("");
        _ = empty.GetOrCreateUserShapes();
        Chart automatic = Chart(deck, ChartVariant.ClusteredColumn);
        _ = automatic.ShowAutomaticTitle();
        automatic.HideLegend();
    }

    private static void OddNames(Presentation deck)
    {
        Slide slide = Blank(deck);
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 4, 1), Odd);
        shape.Name = Odd;
        shape.AltText = Odd + "\r\n\t" + new string('a', 5000);
        shape.AltTextTitle = Odd;
        slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 3, 4, 1)).Name = "";
        slide.Shapes.Shapes.AddTable(2, 2, BuiltInTableStyle.MediumStyle2Accent1).SetText(0, 0, Odd);
        slide.Name = Odd;
        VectorShape forbidden = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 5, 4, 1), "Forbidden");
        Action[] refusable =
        [
            () => forbidden.Name = Forbidden, () => forbidden.AltText = Forbidden, () => forbidden.AltTextTitle = Forbidden, () => slide.AppData.Tags["FORBIDDEN"] = Forbidden, () => slide.AppData.Tags[Forbidden] = "x", () => slide.AppData.Tags[Odd] = "x",
            () => deck.Properties.Core.Subject = Forbidden, () => deck.Properties.Custom.Set("Forbidden", PropertyValue.From(Forbidden)), () => deck.Properties.Custom.Set(Forbidden, PropertyValue.From(1)), () => deck.Sections.Append(Forbidden), () => deck.CustomShows.Add(Forbidden, [slide]),
            () => deck.Commenters.Add(Forbidden, Forbidden), () => slide.Comments.Add(deck.Commenters.Add("Someone", "S"), Forbidden), () => slide.EnsureNotes().Text = Forbidden, () => deck.Masters[0].Theme.Fonts.Major.Latin = new ThemeFont(Forbidden), () => forbidden.ClickAction = Hyperlink.ToUrl("https://example.org/") with { Tooltip = Forbidden },
            () => slide.Shapes.Shapes.AddChart(ChartVariant.Pie, Box(6, 6, 2, 1), new NewChartData([Forbidden], [new(Forbidden, [1])])), () => deck.TableStyles.AddCustom(Forbidden), () => deck.Masters[0].Layouts.Add(SlideLayoutKind.Blank, Forbidden), () => deck.Masters[0].Theme.Name = Forbidden,
            () => forbidden.EnsureTextBody().Paragraphs[0].AppendRun("Font", new RunProperties { Latin = new TextFont(Forbidden), EastAsian = new TextFont("Arial", Forbidden) }), () => forbidden.TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.Character(Forbidden),
            () => forbidden.TextBody!.Paragraphs[0].AppendField(new TextFieldKind(Forbidden)), () => deck.Masters[0].Theme.Colors.Name = Forbidden, () => deck.Masters[0].Theme.Fonts.Name = Forbidden, () => deck.Kinsoku = new KinsokuSettings { Language = Forbidden, InvalidLineEndChars = Forbidden, InvalidLineStartChars = Forbidden },
            () => forbidden.ClickAction = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav(Forbidden, Wave()), TargetFrame = Forbidden }, () => slide.GetOrCreateTransition().Sound = new StartTransitionSound(deck.Media.Add(Wave(), "audio/wav").Data, Forbidden),
            () => slide.Shapes.Shapes.AddAudio(Wave(), Box(9, 6, 1, 1), "audio/wav").AddBookmark(Forbidden, TimeSpan.FromMilliseconds(10)), () => slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("x"u8.ToArray(), Forbidden + ".txt"), Box(11, 6, 1, 1), new PictureFill(new Blip(deck.Images.Add(Png()).Reference))),
            () => slide.Shapes.Shapes.AddSmartArt(Box(9, 1, 3, 2), SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new(Forbidden)] }), () => slide.GetOrCreateTiming().MainSequence.AddEffect(forbidden, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick, new EffectOptions { Sound = new StartEffectSound(deck.Media.Add(Wave(), "audio/wav").Data, Forbidden), FontName = Forbidden }),
            () => slide.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(9, 3, 2, 2)).Chart.PlotArea.Axes[1].NumberFormat = new AxisNumberFormat(Forbidden, SourceLinked: false),
        ];
        foreach (Action edit in refusable)
        {
            Try(edit);
        }

        slide.EnsureNotes().Text = Odd;
        slide.AppData.Tags["ODD TAG"] = Odd;
        _ = deck.Sections.Add(Odd, slide);
        _ = deck.CustomShows.Add(Odd, [slide]);
        _ = deck.CustomShows.Add("Twice", [slide, slide]);
        deck.Properties.Core.Title = Odd;
        deck.Properties.Core.Keywords = Odd;
        _ = deck.Properties.Custom.Set("Odd " + Odd, PropertyValue.From(Odd));
        SlideLayout layout = deck.Masters[0].Layouts.Add(SlideLayoutKind.Blank, Odd);
        layout.MatchingName = Odd;
        _ = deck.Slides.Add(layout);
        deck.Masters[0].Theme.Name = Odd;
        TableStyle style = deck.TableStyles.AddCustom(Odd);
        slide.Shapes.Shapes.AddTable(2, 2, Box(6, 4, 3, 1), new AddTableOptions { Style = new TableStyleIdReference(style.StyleId) }).SetText(0, 0, "Custom style");
        Commenter author = deck.Commenters.Add(Odd, "Ö&");
        _ = slide.Comments.Add(author, Odd);
        deck.HeaderFooter.Apply(new HeaderFooterSettings { FooterText = Odd, FooterVisible = true });
    }

    private static void OddLinks(Presentation deck)
    {
        string[] targets =
        [
            "https://example.org/ä ö/漢字?q=a b&c=\"d\"", "https://example.org/100%", "https://example.org/a#b#c", "http://bücher.example/", "mailto:a@example.org?subject=Grüße & more", "file:///C:/My Files/a b.docx",
            "C:\\My Files\\a b.docx", "\\\\server\\share\\a b.docx", "../other deck.pptx", "other.docx#Bookmark 1", "https://example.org/{id}|^`<x>", "https://[::1]:8080/a", "ftp://example.org/x", "tel:+49 30 123", "https://example.org/" + new string('a', 2000), "https://example.org/a\u0001b",
        ];
        Slide slide = Blank(deck);
        for (int i = 0; i < targets.Length; i++)
        {
            VectorShape shape = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i, 6, 4), "Link " + i.ToString(CultureInfo.InvariantCulture));
            Hyperlink link;
            try
            {
                link = Hyperlink.ToUrl(targets[i]) with { Tooltip = Odd };
            }
            catch (Exception exception) when (exception is PowerSharpException or ArgumentException)
            {
                continue; // Refused where it is made: it cannot reach a file.
            }

            shape.ClickAction = link;
            shape.TextBody!.Paragraphs[0].Items.OfType<Run>().First().Properties.ClickHyperlink = link;
        }

        Slide target = Blank(deck);
        slide.Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(target);
        VectorShape second = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(20, 6, 4), "To a slide that is deleted");
        second.ClickAction = Hyperlink.ToSlide(target);
        second.TextBody!.Paragraphs[0].Items.OfType<Run>().First().Properties.ClickHyperlink = Hyperlink.ToSlide(target);
        CustomShow show = deck.CustomShows.Add("Deleted", [target]);
        slide.Shapes.Shapes[1].ClickAction = Hyperlink.ToCustomShow(show, returnAfter: false);
        CustomShow removed = deck.CustomShows.Add("Removed", [slide]);
        slide.Shapes.Shapes[2].ClickAction = Hyperlink.ToCustomShow(removed, returnAfter: false);
        _ = deck.CustomShows.Remove(removed);
        deck.Slides.Remove(target);
    }

    private static void OddShapes(Presentation deck)
    {
        Slide slide = Blank(deck);
        ShapeTree tree = slide.Shapes;
        _ = tree.Shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(default, default, default, default), "No size");
        _ = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(-500, -500, 1000, 1000)).Format.Fill = new NoFill();
        VectorShape turned = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "Turned");
        turned.Transform = new DeclaredTransform(new Point2D(Length.FromInches(1), Length.FromInches(1)), new Size2D(Length.FromInches(2), Length.FromInches(1)), Angle.FromDegrees(-725.5), flipHorizontal: true, flipVertical: true);
        VectorShape free = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(4, 1, 2, 1));
        free.Geometry = CustomGeometry.FromSvgPathData("M 0 0");
        VectorShape far = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(7, 1, 2, 1));
        far.Geometry = CustomGeometry.FromSvgPathData("M -10 -10 L 1e6 5 C 1 1 2 2 3 3 Z M 0.001 0.002 L 0.003 0.004");
        VectorShape thick = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 3, 2, 1));
        thick.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), Length.FromPoints(1584));
        thick.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(359.99), new GradientStop(Ratio.FromPercent(50), ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(Ratio.FromPercent(50), ColorSpec.FromSrgb(0, 0, 0)));
        Remove(thick);
        VectorShape stops = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(4, 3, 2, 1));
        stops.Format.Fill = Fill.LinearGradient(Angle.FromDegrees(330), [.. Enumerable.Range(0, 20).Select(static i => new GradientStop(Ratio.FromPercent(100 - (i * 5)), ColorSpec.FromSrgb((byte)(i * 12), 0, 0)))]);

        VectorShape start = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 5, 1, 1), "Start");
        VectorShape end = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(4, 5, 1, 1), "End");
        _ = tree.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(start, 3), ConnectorEndpoint.To(end, 1));
        Remove(end);
        Shape nested = tree.Shapes.AddGeometry(PresetShape.Rectangle, Box(9, 5, 1, 1), "Nested");
        for (int i = 0; i < 12; i++)
        {
            nested = tree.Group([nested, tree.Shapes.AddGeometry(PresetShape.Ellipse, Box(9 + (i * 0.1), 5, 0.5, 0.5))]);
        }

        ShapeGroup emptied = tree.Group([tree.Shapes.AddGeometry(PresetShape.Ellipse, Box(7, 5, 0.5, 0.5)), tree.Shapes.AddGeometry(PresetShape.Ellipse, Box(8, 5, 0.5, 0.5))]);
        emptied.Shapes.Clear();
        PresetShape[] presets = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown).Distinct()];
        Slide adjusted = null!;
        for (int i = 0; i < presets.Length; i++)
        {
            adjusted = i % 48 == 0 ? Blank(deck) : adjusted;
            VectorShape shape = adjusted.Shapes.Shapes.AddGeometry(presets[i], Cell(i % 48, 8, 6));
            shape.Geometry = shape.Geometry is PresetGeometry ? new PresetGeometry(presets[i], [.. Enumerable.Range(1, 8).Select(k => new GeometryGuide(i % 2 == 0 && k == 1 ? "adj" : "adj" + k.ToString(CultureInfo.InvariantCulture), GuideFormula.Parse("val " + ((k * 37777) - 150000).ToString(CultureInfo.InvariantCulture))))]) : shape.Geometry;
        }

        Slide solids = Blank(deck);
        VectorShape deep = solids.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(3, 2, 3, 3), "Deep");
        deep.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.PerspectiveFront, Angle.FromDegrees(180), Ratio.FromPercent(1000), new Rotation3D(Angle.FromDegrees(359), Angle.FromDegrees(1), Angle.FromDegrees(300))), new LightRig3D(LightRigType.Flood, LightRigDirection.BottomRight, null), null);
        deep.Format.Shape3D = new Shape3D(Length.FromPoints(-100), Length.FromPoints(1584), Length.FromPoints(100), PresetMaterial.Metal, new Bevel3D(Length.FromPoints(500), default, BevelPreset.Divot), new Bevel3D(default, default, BevelPreset.Circle), ColorSpec.FromSrgb(0, 0, 1), ColorSpec.FromSrgb(0, 0, 0));
    }

    // Presets and text warps with some of their guides, in another order, and with a name that they do not have.
    private static void OddGuides(Presentation deck)
    {
        Slide slide = Blank(deck);
        GeometryGuide[][] lists = [[Guide("adj2", 20_000)], [Guide("adj2", 20_000), Guide("adj1", 10_000)], [Guide("adj1", 10_000)], [Guide("extra", 1)], [Guide("extra", 1), Guide("adj2", 20_000)], []];
        for (int i = 0; i < lists.Length; i++)
        {
            slide.Shapes.Shapes.AddGeometry(PresetShape.Round2SameRectangle, Cell(i, 6, 3), "Shape").Geometry = new PresetGeometry(PresetShape.Round2SameRectangle, lists[i]);
            TextBody body = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Cell(i + 6, 6, 3), "Warp").TextBody!;
            body.Properties.Warp = new TextWarp(TextWarpPreset.DoubleWave1, [.. lists[i].Select(static guide => Guide(guide.Name, 5_000))]);
        }

        _ = slide.Shapes.Shapes.AddTextBox(Box(5, 6, 3, 0.5), "Middle");

        static GeometryGuide Guide(string name, long value)
        {
            return new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(value)));
        }
    }

    // Lengths beyond 32 bits, each on a slide behind the first.
    private static void OddCoordinates(Presentation deck)
    {
        _ = Blank(deck).Shapes.Shapes.AddTextBox(Box(5, 3, 3, 1), "Middle");
        var large = new Length(5_000_000_000);
        VectorShape far = Blank(deck).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "Far");
        far.Transform = new DeclaredTransform(new Point2D(large, new Length(-5_000_000_000)), new Size2D(large, large), null, null, null);
        VectorShape effects = Blank(deck).Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "Effects");
        effects.Format.Shape3D = new Shape3D(large, default, default, PresetMaterial.Metal, null, null, null, null);
        Table table = Blank(deck).Shapes.Shapes.AddTable(2, 2, Box(1, 1, 4, 1));
        table.Columns[0].Width = large;
        table.Rows[0].Height = large;
    }

    private static void OddTables(Presentation deck)
    {
        Slide slide = Blank(deck);
        _ = slide.Shapes.Shapes.AddTable(1, 1, Box(0.5, 0.5, 1, 0.5));
        Table merged = slide.Shapes.Shapes.AddTable(4, 4, Box(2, 0.5, 4, 2));
        _ = merged.MergeCells(new TableRange(0, 0, 4, 4));
        Table cut = slide.Shapes.Shapes.AddTable(5, 5, Box(7, 0.5, 5, 2));
        _ = cut.MergeCells(new TableRange(1, 1, 3, 3));
        cut.DeleteRows(2, 1);
        cut.DeleteColumns(1, 1);
        _ = cut.InsertRows(2, 1);
        _ = cut.InsertColumns(2, 1);
        _ = cut.CloneRows(1, 1, 0);
        _ = cut.CloneColumns(1, 1, 4);
        Table split = slide.Shapes.Shapes.AddTable(3, 3, Box(0.5, 4, 5, 2));
        _ = split.SplitCell(1, 1, 3, 3);
        _ = split.SplitCell(0, 0, 2, 1);
        _ = split.UnmergeCells(0, 1);
        _ = split.InsertRows(0, 2);
        split.DeleteRows(0, 1);
        Table first = slide.Shapes.Shapes.AddTable(3, 3, Box(7, 4, 5, 2));
        _ = first.MergeCells(new TableRange(0, 0, 2, 1));
        _ = first.MergeCells(new TableRange(0, 1, 1, 2));
        first.DeleteRows(0, 1);
        first.DeleteColumns(1, 1);
        Slide large = Blank(deck);
        Table big = large.Shapes.Shapes.AddTable(75, 75, Box(0.2, 0.2, 13, 7));
        big.SetText(74, 74, "Last");
        Slide data = Blank(deck);
        _ = data.Shapes.Shapes.AddTableFromData([["A", null, "C"], ["1"], ["1", "2", "3", "4"]]);
        Table row = data.Shapes.Shapes.AddTable(2, 2, Box(1, 4, 5, 1));
        row.Rows[0].Height = default;
        row.Columns[0].Width = default;
        row[0, 0].EnsureTextBody().SetText("");
        foreach (int kind in Enumerable.Range(0, 3))
        {
            Table styled = data.Shapes.Shapes.AddTable(2, 2, Box(7, 1 + (kind * 2), 4, 1));
            styled.Style = kind switch { 0 => new NoTableStyle(), 1 => new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1), _ => new TableStyleIdReference(Guid.Parse("6f1b1c60-6a0b-4a43-9a55-1b7a5b7f0c11")) };
        }
    }

    private static void OddText(Presentation deck)
    {
        TextBody body = Blank(deck).Shapes.Shapes.AddTextBox(Box(0.5, 0.3, 12, 7)).EnsureTextBody();
        Paragraph paragraph = body.Paragraphs[0];
        RunProperties[] all =
        [
            new() { Size = Length.FromPoints(1) }, new() { Size = Length.FromPoints(4000) }, new() { Size = Length.FromPoints(10.04) }, new() { Spacing = Length.FromPoints(-20) }, new() { KerningMinSize = default(Length) }, new() { Baseline = Ratio.FromPercent(-100) },
            new() { Latin = new TextFont("") }, new() { Latin = new TextFont(Odd) }, new() { Latin = new TextFont("+mn-lt") }, new() { Language = "x-none" }, new() { Language = "de" }, new() { Outline = LineProperties.Solid(ColorSpec.FromSrgb(0, 0, 0), default) },
        ];
        for (int i = 0; i < all.Length; i++)
        {
            _ = paragraph.AppendRun("Run " + i.ToString(CultureInfo.InvariantCulture) + " ", all[i]);
        }

        _ = paragraph.AppendRun("");
        _ = paragraph.AppendRun(Odd);
        _ = paragraph.AppendRun("\t\tTabs");
        _ = paragraph.AppendRun(new string('w', 40_000), new RunProperties { Size = Length.FromPoints(2) });
        for (int level = 0; level < 9; level++)
        {
            Paragraph next = body.AddParagraph("Level " + level.ToString(CultureInfo.InvariantCulture));
            next.Level = level;
            next.Properties.MarginLeft = Length.FromInches(level * 7);
            next.Properties.Indent = Length.FromInches(-level * 7);
            next.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, level == 0 ? 1 : 32767);
            next.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(level * 1650));
            next.Properties.SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(level * 198));
            next.Properties.SetTabStops([.. Enumerable.Range(1, 32).Select(static i => new TabStop(Length.FromInches(i), TabStopAlignment.Left))]);
        }

        TextBody columns = Blank(deck).Shapes.Shapes.AddTextBox(Box(0.5, 0.3, 12, 3), "Columns").EnsureTextBody();
        columns.Properties.ColumnCount = 16;
        columns.Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(1), Ratio.FromPercent(100));
        VectorShape empty = Blank(deck).Shapes.Shapes.AddTextBox(Box(0.5, 0.3, 12, 3), "x");
        empty.TextBody!.RemoveParagraphAt(0);
    }

    private static void SharedMedia(Presentation deck)
    {
        ImageReference poster = deck.Images.Add(Png()).Reference;
        byte[] film = Resource("tiny.mp4");
        Slide first = Blank(deck);
        VideoShape one = first.Shapes.Shapes.AddVideo(film, Box(1, 1, 4, 3), "video/mp4", poster);
        VideoShape two = first.Shapes.Shapes.AddVideo(film, Box(6, 1, 4, 3), "video/mp4", poster);
        one.Playback = one.Playback with { Start = MediaStart.Automatically, Loop = true, Volume = new MediaVolume(default, Muted: true) };
        two.Playback = two.Playback with { Start = MediaStart.WhenClicked, FullScreen = true, Rewind = true };
        Slide copy = deck.Slides.AddCopy(first);
        Remove(one);
        Slide sound = Blank(deck);
        AudioShape audio = sound.Shapes.Shapes.AddAudio(Wave(), Box(1, 1, 1, 1), "audio/wav");
        audio.Name = "Ton ä.wav";
        sound.GetOrCreateTransition().Set(TransitionKind.Fade);
        sound.Transition!.Sound = new StartTransitionSound(deck.Media.Add(Wave(), "audio/wav").Data, Odd);
        VectorShape click = sound.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(4, 1, 2, 1), "Sound");
        click.ClickAction = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav(Odd, Wave()) };
        AnimationEffect effect = sound.GetOrCreateTiming().MainSequence.AddEffect(click, EffectPresets.Resolve(AnimationPreset.Fade), EffectTrigger.OnClick);
        effect.Sound = new StartEffectSound(deck.Media.Add(Wave(), "audio/wav").Data, "effect.wav");
        Slide both = Blank(deck);
        PictureShape picture = both.Shapes.Shapes.AddPicture(poster, Box(1, 1, 3, 2));
        both.Shapes.Shapes.AddPicture(poster, Box(5, 1, 3, 2)).Format.Fill = Fill.Picture(poster);
        both.Background.SetPicture(deck.Images.Add(Png()));
        Remove(picture);
        PresentationImage vector = deck.Images.Add(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 60 40\"><rect width=\"60\" height=\"40\" fill=\"#246\"/></svg>"));
        PictureShape drawn = both.Shapes.Shapes.AddPicture(vector.Reference, Box(1, 4, 3, 2));
        _ = deck.Slides.AddCopy(both);
        drawn.ReplaceImage(poster);
        both.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(5, 4, 3, 2)).Format.Fill = Fill.Picture(vector.Reference);
        copy.Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(both);
    }

    private static void OddAnimations(Presentation deck)
    {
        EffectPresetKey fade = EffectPresets.Resolve(AnimationPreset.Fade);
        Slide slide = Blank(deck);
        VectorShape list = slide.Shapes.Shapes.AddTextBox(Box(1, 1, 6, 3), "One\nTwo\nThree\nFour");
        AnimationSequence main = slide.GetOrCreateTiming().MainSequence;
        foreach (Paragraph paragraph in list.TextBody!.Paragraphs)
        {
            _ = main.AddEffect(paragraph, fade, EffectTrigger.OnClick);
        }

        list.TextBody.RemoveParagraphAt(3); // Its effect points to a paragraph that is gone.
        _ = list.TextBody.InsertParagraph(0, "Zero");
        VectorShape gone = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(8, 1, 2, 1), "Gone");
        _ = main.AddEffect(gone, fade, EffectTrigger.WithPrevious);
        _ = slide.Timing!.AddInteractiveSequence(gone).AddEffect(list, fade, EffectTrigger.OnClick);
        Remove(gone);
        Slide copy = deck.Slides.AddCopy(slide);
        copy.Shapes.Shapes.RemoveAt(0);
        Slide grouped = Blank(deck);
        VectorShape a = grouped.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "A");
        VectorShape b = grouped.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(4, 1, 2, 1), "B");
        _ = grouped.GetOrCreateTiming().MainSequence.AddEffect(a, fade, EffectTrigger.OnClick);
        ShapeGroup group = grouped.Shapes.Group([a, b]);
        _ = grouped.Timing!.MainSequence.AddEffect(group, fade, EffectTrigger.OnClick);
        _ = grouped.Shapes.Ungroup(group);
        Slide values = Blank(deck);
        VectorShape shape = values.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "Values");
        AnimationSequence sequence = values.GetOrCreateTiming().MainSequence;
        AnimationEffect long_ = sequence.AddEffect(shape, fade, EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromHours(2), Delay = TimeSpan.FromHours(1), AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(1, 2, 3)) });
        long_.Timing.Accelerate = Ratio.FromPercent(100);
        AnimationEffect none = sequence.AddEffect(shape, fade, EffectTrigger.AfterPrevious, new EffectOptions { Duration = TimeSpan.FromMilliseconds(1), AfterAnimation = AfterAnimation.HideOnNextClick });
        none.TextIteration = new TextIteration(IterationUnit.Word, backwards: true, Ratio.FromPercent(1000));
        _ = sequence.AddEffect(shape, EffectPresets.All.First(static preset => preset.Key.Class == EffectClass.MotionRoute && preset.Template is not null).Key, EffectTrigger.OnClick, new EffectOptions { Path = MotionRoute.Parse("M 0 0 L 0.25 -1.5 C 0.1 0.1 0.2 0.2 0.3 0.3 Z E") });
        for (int i = 0; i < 100; i++)
        {
            _ = sequence.AddEffect(shape, fade, i % 2 == 0 ? EffectTrigger.OnClick : EffectTrigger.AfterPrevious);
        }

        Slide cleared = Blank(deck);
        VectorShape only = cleared.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "Cleared");
        _ = cleared.GetOrCreateTiming().MainSequence.AddEffect(only, fade, EffectTrigger.OnClick);
        cleared.Timing!.MainSequence.Clear();
        _ = Blank(deck).GetOrCreateTiming();
        Slide chart = Blank(deck);
        ChartShape frame = chart.Shapes.Shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 1, 8, 5));
        _ = chart.GetOrCreateTiming().MainSequence.AddEffects(frame, ChartBuildKind.Series, fade, EffectTrigger.OnClick);
        frame.Chart.Data.RemoveSeries(frame.Chart.Series[0]);
        Slide table = Blank(deck);
        Shape grid = table.Shapes.Shapes.AddTable(2, 2, BuiltInTableStyle.MediumStyle2Accent1);
        _ = table.GetOrCreateTiming().MainSequence.AddEffect(grid, fade, EffectTrigger.OnClick);
        AnimationSequence layout = deck.Layouts[0].GetOrCreateTiming().MainSequence;
        _ = layout.AddEffect(deck.Layouts[0].Shapes.Shapes[0], fade, EffectTrigger.OnClick);
    }

    private static void OddTransitions(Presentation deck)
    {
        TransitionKind[] kinds = [.. Enum.GetValues<TransitionKind>().Where(static kind => kind is not (TransitionKind.None or TransitionKind.Unknown)).Distinct()];
        for (int i = 0; i < 12; i++)
        {
            SlideTransition transition = Blank(deck).GetOrCreateTransition();
            transition.Set(kinds[i * 4]);
            transition.Duration = i % 3 == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(i * 5);
            transition.AdvanceAfter = i % 2 == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(80_000);
            transition.AdvanceOnClick = false;
        }

        SlideTransition none = Blank(deck).GetOrCreateTransition();
        none.Set(TransitionKind.None);
        none.AdvanceAfter = TimeSpan.FromSeconds(1);
        _ = Blank(deck).GetOrCreateTransition();
        Blank(deck).GetOrCreateTransition().Set(TransitionKind.Morph);
        deck.Layouts[0].GetOrCreateTransition().Set(TransitionKind.Vortex);
        deck.Masters[0].GetOrCreateTransition().Set(TransitionKind.Fade);
    }

    private static void StructureEdits(Presentation deck)
    {
        Slide[] slides = [.. Enumerable.Range(0, 8).Select(i =>
        {
            Slide slide = Blank(deck);
            _ = slide.Shapes.Shapes.AddTextBox(Box(1, 1, 6, 1), "Slide " + i.ToString(CultureInfo.InvariantCulture));
            slide.EnsureNotes().Text = "Notes " + i.ToString(CultureInfo.InvariantCulture);
            return slide;
        })];
        Section one = deck.Sections.Add("One", slides[0]);
        Section two = deck.Sections.Add("Two", slides[3]);
        Section three = deck.Sections.Add("Three", slides[6]);
        CustomShow show = deck.CustomShows.Add("Show", [slides[7], slides[1], slides[3]]);
        deck.SlideShow.Range = SlideShowRange.FromCustomShow(show);
        slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(slides[7]);
        deck.Slides.Move(slides[7], 0);
        deck.Slides.Remove(slides[3]);
        deck.Sections.MoveSlides([slides[1]], three);
        deck.Sections.Remove(two);
        _ = deck.Slides.InsertCopy(2, slides[0], new CloneOptions { TargetSection = one });
        slides[4].RemoveNotes();
        deck.Slides.Remove(slides[7]);
        _ = deck.CustomShows.Remove(show);
        SlideLayout title = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Title);
        slides[5].ApplyLayout(title);
        slides[6].ApplyLayout(deck.Masters[0].Layouts.AddCopy(title));
        deck.Masters[0].Layouts.Remove(title, deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutKind.Blank));
        _ = deck.Masters[0].Layouts.RemoveUnused();
    }

    private static void ManyMasters(Presentation deck)
    {
        SlideMaster first = deck.Masters[0];
        for (int i = 0; i < 5; i++)
        {
            SlideMaster master = deck.Masters.AddCopy(first);
            master.Theme.Name = "Theme " + i.ToString(CultureInfo.InvariantCulture);
            master.Theme.Colors.Accent1 = ColorSpec.FromSrgb((byte)(i * 40), 100, 100);
            Slide slide = deck.Slides.Add(master.Layouts[i % master.Layouts.Count]);
            _ = slide.Shapes.Shapes.AddTextBox(Box(1, 6, 6, 1), "Master " + i.ToString(CultureInfo.InvariantCulture));
        }

        deck.Masters.Remove(deck.Masters[2], deck.Masters[1]);
        deck.Masters.Remove(first, deck.Masters[1]);
        deck.Masters[0].Layouts[1].MoveToMaster(deck.Masters[1]);
        SlideLayout added = deck.Masters[0].Layouts.Add(SlideLayoutKind.Custom, "Own");
        foreach (PlaceholderKind kind in Enum.GetValues<PlaceholderKind>())
        {
            _ = added.AddPlaceholder(kind, Cell((int)kind, 4, 3), "Prompt " + kind);
        }

        _ = deck.Slides.Add(added);
        _ = deck.Masters[0].Guides.Add(DrawingGuideOrientation.Horizontal, Length.FromInches(2));
        deck.Masters[1].ColorMap.Background1 = ThemeColorSlot.Dark1;
        deck.Masters[1].ColorMap.Text1 = ThemeColorSlot.Light1;
        deck.Masters[1].HeaderFooter = new HeaderFooterFlags(SlideNumber: false);
    }

    private static void NotesMasters(Presentation deck)
    {
        Slide slide = Blank(deck);
        slide.EnsureNotes().Text = "Notes";
        slide.Notes!.Shapes.Shapes.AddPicture(deck.Images.Add(Png()).Reference, Box(1, 1, 2, 2)).ClickAction = Hyperlink.ToUrl("https://example.org/");
        _ = slide.Notes.Shapes.Shapes.AddChart(ChartVariant.Pie, Box(1, 4, 3, 3));
        _ = slide.Notes.Shapes.Shapes.AddTable(2, 2, Box(4, 4, 3, 1));
        deck.EnsureHandoutMaster().Theme.Name = "Handout";
        deck.NotesMaster!.Theme.Name = "Notes";
        _ = deck.NotesMaster.Shapes.Shapes.AddPicture(deck.Images.Add(Png()).Reference, Box(0, 0, 1, 1));
        Slide second = Blank(deck);
        _ = second.EnsureNotes();
        _ = deck.Slides.AddCopy(slide);
        deck.NotesSize = new Size2D(Length.FromInches(11), Length.FromInches(8.5));
    }

    private static void CommentEdits(Presentation deck)
    {
        deck.CommentStorage = CommentStorage.Modern;
        Commenter author = deck.Commenters.Add("Author", "A");
        Commenter unused = deck.Commenters.Add("Unused", "");
        _ = deck.Commenters.Add("Author", "A");
        Slide slide = Blank(deck);
        VectorShape shape = slide.Shapes.Shapes.AddTextBox(Box(1, 1, 5, 1), "Commented text");
        Comment first = slide.Comments.Add(author, "On a shape");
        first.Anchor = new ShapeAnchor(shape.Id, null);
        _ = first.AddReply(unused, "");
        Comment text = slide.Comments.Add(author, "Line one\nLine two\n\n" + Odd);
        text.Position = new Point2D(Length.FromInches(-3), Length.FromInches(900));
        Comment removed = slide.Comments.Add(author, "Removed");
        removed.Remove();
        Remove(shape);
        _ = deck.Slides.AddCopy(slide, new CloneOptions { IncludeComments = true });
        Slide none = Blank(deck);
        none.Comments.Add(author, "Only").Remove();
    }

    // Times before 1601, among them the default value of the type, and after 9999 in UTC.
    private static void OddDates(Presentation deck, CommentStorage storage)
    {
        DateTimeOffset none = default;
        deck.Properties.Core.Created = none;
        deck.Properties.Core.Modified = none;
        deck.Properties.Core.LastPrinted = new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.FromHours(14));
        _ = deck.Properties.Custom.Set("Default", PropertyValue.From(none));
        _ = deck.Properties.Custom.Set("Old", PropertyValue.From(new DateTimeOffset(1582, 10, 15, 0, 0, 0, TimeSpan.Zero)));
        deck.CommentStorage = storage;
        Commenter author = deck.Commenters.Add("Author", "A");
        _ = Blank(deck).Comments.Add(author, "Without a time", new CommentOptions { Storage = storage, Created = none }).AddReply(author, "A reply", none);
    }

    private static void OddSettings(Presentation deck)
    {
        _ = Blank(deck);
        deck.FirstSlideNumber = 9999;
        deck.Settings.RightToLeft = true;
        deck.Settings.RemovePersonalInfoOnSave = true;
        deck.Settings.EmbedTrueTypeFonts = true;
        deck.Settings.SaveSubsetFonts = true;
        deck.Settings.StrictFirstAndLastChars = false;
        deck.Settings.ServerZoom = Ratio.FromPercent(70);
        deck.Settings.CompatibilityMode = false;
        deck.PhotoAlbum = new PhotoAlbumSettings { Layout = PhotoAlbumLayout.FitToSlide, ShowCaptions = true, BlackAndWhite = false };
        deck.Kinsoku = new KinsokuSettings { Language = "ja-JP", InvalidLineStartChars = "!%),.:;?]}", InvalidLineEndChars = "$([\\{" };
        deck.ViewSettings.LastView = EditorView.SlideSorter;
        deck.ViewSettings.ShowComments = false;
        deck.ViewSettings.GridSpacing = new Size2D(new Length(1), new Length(1));
        deck.SlideShow.Range = SlideShowRange.FromSlides(1, 1);
        deck.SlideShow.Mode = SlideShowMode.Browsed;
        deck.Print.What = PrintWhat.Outline;
        deck.Print.ColorMode = PrintColorMode.Grayscale;
        deck.Properties.Core.Revision = "0";
        deck.Properties.Core.Created = new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.FromHours(14));
        deck.Properties.Core.Modified = DateTimeOffset.MaxValue;
        deck.Properties.Core.Category = "";
        _ = deck.CustomXmlParts.Add("<a/>");
        _ = deck.CustomXmlParts.Add("<?xml version=\"1.0\" encoding=\"utf-16\"?><b xmlns=\"urn:ä b\">ä</b>");
        _ = deck.Properties.Custom.Set("Date", PropertyValue.From(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        _ = deck.Properties.Custom.Set("Number", PropertyValue.From(double.NaN));
        _ = deck.Properties.Custom.Set("Flag", PropertyValue.From(true));
        _ = deck.Properties.Custom.Set("flag", PropertyValue.From(false));
    }

    private static void Sized(Presentation deck, DeckSize size)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        _ = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(1, 1, 2, 1), "Shape");
        _ = slide.Shapes.Shapes.AddTable(2, 2, BuiltInTableStyle.MediumStyle2Accent1);
        slide.EnsureNotes().Text = "Notes";
        deck.ResizeSlides(size, SlideResizeMode.Scale);
        _ = deck.Slides.Add(deck.Layouts[0]);
    }

    // Everything that is put in is taken back, and some of it done again.
    private static byte[] BuildHistory()
    {
        using var deck = Presentation.Create(new CreateOptions { EnableHistory = true });
        PresentationHistory history = deck.History!;
        Action<Presentation>[] edits =
        [
            static deck => _ = Blank(deck), ChartEdits, OddTables, SharedMedia, static deck => deck.Slides.RemoveAt(1), OddAnimations, static deck => _ = deck.Slides.AddCopy(deck.Slides[2]), NotesMasters, StructureEdits, static deck => deck.Slides.Move(deck.Slides[^1], 0), CommentEdits,
            static deck => deck.Slides.RemoveAt(3), ManyMasters,
        ];
        foreach (Action<Presentation> edit in edits)
        {
            using (history.BeginChangeSet())
            {
                edit(deck);
            }

            Try(() =>
            {
                _ = history.Undo();
                _ = history.Redo();
            });
        }

        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = PowerSharp.Rendering.RenderingLayoutServices.Default });
        return output.ToArray();
    }

    // PowerPoint repairs a file whose comment names the groups around a shape; it opens old and new comments side by side.
    private static void CommentPlaces(Presentation deck)
    {
        deck.CommentStorage = CommentStorage.AsLoaded;
        Commenter author = deck.Commenters.Add(Odd, "A");
        Slide slide = Blank(deck);
        VectorShape inside = slide.Shapes.Shapes.AddTextBox(Box(1, 1, 5, 1), "Text in a group");
        VectorShape other = slide.Shapes.Shapes.AddGeometry(PresetShape.Rectangle, Box(7, 1, 2, 1));
        _ = slide.Shapes.Group([slide.Shapes.Group([inside, other]), slide.Shapes.Shapes.AddGeometry(PresetShape.Ellipse, Box(10, 1, 2, 1))]);
        Table table = slide.Shapes.Shapes.AddTable(2, 2, Box(1, 3, 5, 2));
        var modern = new CommentOptions { Storage = CommentStorage.Modern };
        slide.Comments.Add(author, "On a shape in groups", modern).Anchor = new ShapeAnchor(other.Id, null);
        slide.Comments.Add(author, "On a text in groups", modern).Anchor = new TextRangeAnchor(inside.Id, null, 5, 2);
        slide.Comments.Add(author, "On a table", modern).Anchor = new ShapeAnchor(table.Id, null);
        _ = slide.Comments.Add(author, "Old", new CommentOptions { Storage = CommentStorage.Legacy });
        _ = Blank(deck).Comments.Add(author, "Only old", new CommentOptions { Storage = CommentStorage.Legacy });
    }

    private static void OddInk(Presentation deck)
    {
        ShapeList shapes = Blank(deck).Shapes.Shapes;
        var pen = new InkPen(null, ColorSpec.FromSrgb(200, 0, 0), Length.FromPoints(2), Length.FromPoints(2), InkTip.Ellipse, Ratio.Zero, false, true, false, true, InkEffect.None, null);
        _ = shapes.AddInk([Trace(pen, (1, 1))]);
        _ = shapes.AddInk([Trace(pen, (2, 1), (4, 1))]);
        _ = shapes.AddInk([Trace(pen, (5, 1), (5, 3))]);
        _ = shapes.AddInk([Trace(pen with { Width = Length.Zero, Height = Length.Zero }, (6, 1), (7, 2))]);
        _ = shapes.AddInk([Trace(pen with { Effect = InkEffect.Galaxy, IgnorePressure = false }, (8, 1), (9, 2), (9, 3))]);
        _ = shapes.AddInk([Trace(pen with { Transparency = Ratio.One }, (10, 1), (11, 2))]);
        _ = shapes.AddInk([Trace(pen with { Id = "9 b&<", IsHighlighter = true, Tip = InkTip.Rectangle }, (-2, -1), (-1, 0)), Trace(pen with { Id = "9 b&<", FitToCurve = true }, (-3, -1), (-1, 3), (0, 0))], Box(6, 4, 3, 2));

        static InkStroke Trace(InkPen brush, params (double X, double Y)[] points)
        {
            return new InkStroke("1 " + Odd, brush, [.. points.Select(static (point, i) => new InkPoint(Length.FromInches(point.X), Length.FromInches(point.Y), i / 4f, TimeSpan.FromMilliseconds(12.5 * i)))], TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        }
    }

    private static void OddEquations(Presentation deck)
    {
        const string Latex = @"\sum_{k=1}^{n}\frac{a}{b}";
        Slide slide = Blank(deck);
        ShapeList shapes = slide.Shapes.Shapes;
        shapes.AddTextBox(Box(1, 1, 3, 1), string.Empty).TextBody!.Paragraphs[0].InsertMath(0, EquationItem.FromLatex(Latex));
        TextBody list = shapes.AddTextBox(Box(5, 1, 3, 2), "After").TextBody!;
        list.InsertMathParagraph(0, EquationItem.FromLatex(Latex, true));
        list.Paragraphs[0].Properties.Bullet = new Bullet.Character("\u2022");
        list.Paragraphs[1].InsertMath(2, EquationItem.FromLatex(Latex));
        shapes.AddTable(1, 2, Box(1, 4, 6, 1))[0, 0].TextBody!.Paragraphs[0].InsertMath(0, EquationItem.FromLatex(Latex));
        VectorShape grouped = shapes.AddTextBox(Box(8, 4, 3, 1), "x");
        grouped.TextBody!.Paragraphs[0].InsertMath(1, EquationItem.FromLatex(@"\frac{}{}"));
        _ = slide.Shapes.Group([grouped, shapes.AddGeometry(PresetShape.Rectangle, Box(8, 6, 1, 1))]);
        slide.EnsureNotes().NotesText?.InsertMathParagraph(0, EquationItem.FromLatex(Latex, true));
        _ = Blank(deck).Shapes.Shapes.InsertCopy(0, shapes[0]);
        ((VectorShape)shapes[1]).TextBody!.Paragraphs[0].Text = "No equation";
    }

    private static void RightToLeft(Presentation deck)
    {
        const string Hebrew = "\u05E9\u05DC\u05D5\u05DD, version 2.0 (beta)!";
        const string Arabic = "\u0645\u0631\u062D\u0628\u0627 (2026) test 50%";
        deck.Settings.RightToLeft = true;
        Slide slide = Blank(deck);
        ShapeList shapes = slide.Shapes.Shapes;
        TextBody list = shapes.AddTextBox(Box(1, 1, 5, 3), Arabic).TextBody!;
        foreach (AutoNumberScheme scheme in new[] { AutoNumberScheme.Arabic1Minus, AutoNumberScheme.Hebrew2Minus, AutoNumberScheme.AlphaLcParenBoth })
        {
            ParagraphProperties item = list.AddParagraph(Hebrew).Properties;
            item.RightToLeft = true;
            item.Bullet = new Bullet.AutoNumber(scheme);
            item.MarginLeft = Length.FromInches(0.5);
            item.Indent = Length.FromInches(-0.5);
        }

        list.Properties.ColumnCount = 2;
        list.Properties.RightToLeftColumns = true;
        Table table = shapes.AddTable(2, 2, Box(7, 1, 5, 1));
        table.Options = table.Options with { RightToLeft = true };
        table[0, 0].TextBody!.Paragraphs[0].Text = Hebrew;
        table[0, 0].TextBody!.Paragraphs[0].Properties.RightToLeft = true;
        Chart chart = shapes.AddChart(ChartVariant.ClusteredColumn, Box(1, 4, 5, 3), new NewChartData([Hebrew, "A"], [new(Arabic, [1, 2])])).Chart;
        _ = chart.SetTitle(Hebrew);
        _ = shapes.AddSmartArt(Box(7, 4, 5, 3), SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Reversed = true, Nodes = [new(Hebrew), new(Arabic)] });
    }

    // The slide of one zoom and the section of another go, and a new slide comes.
    private static void ZoomEdits(Presentation deck)
    {
        deck.ZoomImageRenderer = PowerSharp.Rendering.ZoomImageRenderer.Instance;
        Slide home = Blank(deck);
        Slide[] slides = [.. Enumerable.Range(0, 4).Select(_ => Blank(deck))];
        Section first = deck.Sections.Add("First", slides[0]);
        Section second = deck.Sections.Add("Second", slides[2]);
        ShapeList shapes = home.Shapes.Shapes;
        shapes.AddSlideZoom(home, Box(1, 1, 3, 2)).RefreshImage();
        shapes.AddSlideZoom(slides[3], Box(5, 1, 3, 2)).RefreshImage();
        shapes.AddSectionZoom(second, Box(9, 1, 3, 2)).RefreshImage();
        foreach (SummaryZoomItem item in shapes.AddSummaryZoom([first, second], Box(1, 4, 7, 3)).Items)
        {
            item.RefreshImage();
        }

        _ = deck.Slides.AddCopy(home);
        deck.Sections.Remove(second, SectionRemoval.DeleteSlides);
        _ = Blank(deck);
    }

    // What the API refuses cannot reach a file, and the deck stays as it was.
    private static void Try(Action edit)
    {
        try
        {
            edit();
        }
        catch (Exception exception) when (exception is PowerSharpException or ArgumentException or InvalidOperationException)
        {
        }
    }

    private static void Remove(Shape shape)
    {
        _ = shape.ParentCollection!.Remove(shape);
    }

    private static void MergedDecks(Presentation deck)
    {
        _ = Blank(deck).Shapes.Shapes.AddTextBox(Box(1, 1, 5, 1), "Own slide");
        foreach (string name in new[] { "masters", "media-shared", "charts-edits", "structure-edits", "comments-edits", "names", "animations-odd", "masters-notes" })
        {
            using var other = Presentation.Load(Build(name));
            _ = deck.Importer.ImportSlides(other, [.. other.Slides.Take(3)], deck.Slides.Count, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting, IncludeComments = true });
            _ = deck.Importer.ImportSlides(other, [other.Slides[0]], 0, new CloneOptions { Layout = ImportLayoutPolicy.MatchDestination, ReplaceNotesMaster = true });
        }
    }
}
