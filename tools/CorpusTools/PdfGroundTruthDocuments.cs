// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Export.Pdf;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.CorpusTools;

/// <summary>A document of an office suite: a flat OpenDocument file and the filter that exports it.</summary>
/// <param name="Extension">The extension of the file.</param>
/// <param name="Content">The file.</param>
/// <param name="Filter">The export filter with its options.</param>
internal sealed record OfficeDocument(string Extension, string Content, string Filter);

/// <summary>A file of the corpus.</summary>
/// <param name="Name">The name without extension.</param>
/// <param name="Category">The category of TR-IMP-007.</param>
/// <param name="License">The licence of the text and of the fonts in the file.</param>
/// <param name="Pages">The paragraphs of each page in the order in which they are read.</param>
internal sealed record CorpusDocument(string Name, string Category, string License, string[][] Pages)
{
    public OfficeDocument? Office { get; init; }

    public Func<byte[]>? Pdf { get; init; }

    public string? Password { get; init; }

    /// <summary>Gets a value that tells whether the pages are pictures, whose text only a person can read.</summary>
    public bool IsScan { get; init; }
}

/// <summary>The documents of the corpus of the PDF import. All texts are written for it.</summary>
internal static class PdfGroundTruthDocuments
{
    private const string Liberation = "MIT; the pages hold subsets of the fonts Liberation Serif and Liberation Sans (SIL Open Font License 1.1)";
    private const string Noto = "MIT; the pages hold subsets of the Noto fonts (SIL Open Font License 1.1)";

    // Sentences of different lengths. A paragraph takes some that follow each other, so that no two are the same.
    private static readonly string[] s_sentences =
    [
        "The survey began in the last week of March, when the snow had left the lower fields.",
        "Two teams walked the river from the bridge to the old mill.",
        "They counted birds, measured the water and noted every place where the bank had moved.",
        "Most of the changes are small, but three of them need work before autumn.",
        "The first is the footpath behind the school, which is under water after each heavy rain.",
        "A drain of forty meters would solve this at a cost of about 12,500 euros.",
        "The second is the row of willows near the weir: seven of the nineteen trees are hollow.",
        "They can stay if their crowns are cut back by a third.",
        "The third is the weir itself, whose gate has not closed fully since 2019.",
        "Nobody noticed, because the level of the pond only fell by a hand's width.",
        "The town has asked two companies for an offer, and both have visited the site.",
        "Their prices differ by less than five percent (see the table of the annex).",
        "We recommend the one that can start in June, as the work must end before the fish return.",
        "Volunteers planted 240 shrubs along the northern bank; 212 of them have grown leaves.",
        "The loss is lower than in other years, which we put down to the wet spring.",
        "Children from the school painted signs with the names of the plants.",
        "Each sign has a number that leads to a page with more about the plant.",
        "The pages were read 1,904 times in the first month.",
        "Next year the survey will add insects, for which a method is still being chosen.",
        "Anyone who wants to help can write to the office or come to the meeting on the first Monday of the month.",
    ];

    private static readonly string[] s_chinese =
    [
        "河流调查于三月最后一周开始,当时低处田野的积雪已经融化。",
        "两个小组从桥边一直走到旧磨坊,记录了水位、鸟类和河岸的变化。",
        "大多数变化很小,但有三处需要在秋天之前维修。",
        "学校后面的小路在每次大雨之后都会被水淹没。",
        "志愿者沿着北岸种植了240株灌木,其中212株已经长出叶子。",
    ];

    private static readonly string[] s_arabic =
    [
        "بدأ مسح النهر في الأسبوع الأخير من شهر مارس بعد ذوبان الثلج في الحقول المنخفضة.",
        "سار فريقان من الجسر إلى الطاحونة القديمة وسجلا مستوى الماء وأنواع الطيور.",
        "معظم التغييرات صغيرة لكن ثلاثة منها تحتاج إلى عمل قبل الخريف.",
        "الطريق خلف المدرسة يغمره الماء بعد كل مطر غزير.",
    ];

    private static readonly string[] s_hebrew =
    [
        "סקר הנהר התחיל בשבוע האחרון של חודש מרץ כאשר השלג נמס בשדות הנמוכים.",
        "שני צוותים הלכו מן הגשר עד הטחנה הישנה ורשמו את מפלס המים ואת מיני הציפורים.",
        "רוב השינויים קטנים אבל שלושה מהם דורשים עבודה לפני הסתיו.",
        "השביל מאחורי בית הספר מוצף אחרי כל גשם חזק.",
    ];

    public static IEnumerable<CorpusDocument> All()
    {
        string[][] report =
        [
            ["River survey", "What was done", Paragraph(0, 3), Paragraph(3, 2), "What was found", Paragraph(5, 4), Paragraph(9, 2), Paragraph(11, 3)],
            ["The planting", Paragraph(13, 3), Paragraph(16, 2), "Outlook", Paragraph(18, 2), Paragraph(4, 1)],
        ];
        yield return Writer("office-report", "office", report, isTagged: false);
        yield return Writer(
            "office-list",
            "office",
            [["Things to bring", Paragraph(2, 2), "• Boots that keep the water out", "• A pencil and the printed form", "• Something to eat for the whole day, because there is no shop near the river", "Things to leave", Paragraph(15, 2)]],
            isTagged: false);
        yield return Impress("office-slides", [
            ["River survey", "Two teams, nine days", "Three places need work", "The report is due in June"],
            ["What it costs", "A drain of forty meters: 12,500 euros", "Care for seven trees: 1,900 euros", "A new gate for the weir: 31,000 euros"],
            ["What comes next", "The meeting of the first Monday decides about the offers", "Work begins in June and ends before the fish return"],
        ]);
        yield return Writer("tagged-report", "tagged", report, isTagged: true);
        yield return Exported("tagged-slides", "tagged", Liberation.Replace("fonts Liberation Serif and Liberation Sans", "font Noto Sans", StringComparison.Ordinal), isTagged: true, [
            ["What was measured", "The level of the water on nine days", "The width of the river at each bridge", "The number of birds in every section"],
            ["Who took part", "Twelve volunteers of the town", "Two teachers and their classes"],
        ]);
        yield return Columns("columns-two", 2, isBroken: false, 6);
        yield return Columns("columns-two-breaks", 2, isBroken: true, 7);
        yield return Columns("columns-three", 3, isBroken: true, 7);
        yield return Drawings();
        yield return Exported("cjk-slides", "cjk", Noto, isTagged: false, [
            ["河流调查", s_chinese[0], s_chinese[1]],
            ["结果", s_chinese[2], s_chinese[3], s_chinese[4]],
        ]);
        yield return RightToLeft("rtl-arabic", "Noto Sans Arabic", "ar", [["مسح النهر", .. s_arabic]]);
        yield return RightToLeft("rtl-hebrew", "Noto Sans Hebrew", "he", [["סקר הנהר", .. s_hebrew]]);
        yield return Scan();
        yield return Writer("encrypted-report", "encrypted", report[..1], isTagged: false) with { Password = "river" };
    }

    private static string Paragraph(int first, int count)
    {
        return string.Join(' ', Enumerable.Range(first, count).Select(static i => s_sentences[i % s_sentences.Length]));
    }

    // The first paragraph of a page is its title, short ones are headings.
    private static CorpusDocument Writer(string name, string category, string[][] pages, bool isTagged)
    {
        var body = new StringBuilder();
        for (int page = 0; page < pages.Length; page++)
        {
            for (int i = 0; i < pages[page].Length; i++)
            {
                string text = WebUtility.HtmlEncode(pages[page][i]);
                bool isHeading = pages[page][i].Length < 30 && !text.StartsWith('•');
                _ = body.Append(isHeading
                    ? $"<text:h text:style-name=\"{(i == 0 ? page == 0 ? "Title1" : "TitleBreak" : "Head")}\" text:outline-level=\"{(i == 0 ? 1 : 2)}\">{text}</text:h>"
                    : $"<text:p text:style-name=\"{(text.StartsWith('•') ? "Item" : "Body")}\">{text.Replace("• ", "•<text:tab/>", StringComparison.Ordinal)}</text:p>");
            }
        }

        return new CorpusDocument(name, category, Liberation, pages) { Office = Text(body.ToString(), isTagged) };
    }

    // Pages with a title over columns. Text flows from column to column, or each column begins with a paragraph of its own.
    private static CorpusDocument Columns(string name, int columns, bool isBroken, int pageCount)
    {
        var body = new StringBuilder();
        List<string[]> pages = [];
        for (int page = 0; page < pageCount; page++)
        {
            string title = string.Create(CultureInfo.InvariantCulture, $"News of the river, part {page + 1}");
            List<string> texts = [title];
            _ = body.Append(CultureInfo.InvariantCulture, $"<text:h text:style-name=\"{(page == 0 ? "Title1" : "TitleBreak")}\" text:outline-level=\"1\">{title}</text:h><text:section text:style-name=\"Columns{columns}\" text:name=\"S{page}\">");
            int paragraphs = isBroken ? columns * 3 : 7;
            for (int i = 0; i < paragraphs; i++)
            {
                string text = Paragraph((page * 7) + (i * 3), 2 + ((page + i) % 3));
                texts.Add(text);
                _ = body.Append(CultureInfo.InvariantCulture, $"<text:p text:style-name=\"{(isBroken && i > 0 && i % 3 == 0 ? "BodyColumn" : "Body")}\">{WebUtility.HtmlEncode(text)}</text:p>");
            }

            _ = body.Append("</text:section>");
            pages.Add([.. texts]);
        }

        return new CorpusDocument(name, "multi-column", Liberation, [.. pages]) { Office = Text(body.ToString(), isTagged: false) };
    }

    private static CorpusDocument RightToLeft(string name, string font, string language, string[][] pages)
    {
        string body = string.Concat(pages.SelectMany(static page => page).Select(static (text, i) => $"<text:p text:style-name=\"{(i == 0 ? "RightTitle" : "RightBody")}\">{text}</text:p>"));
        return new CorpusDocument(name, "rtl", Noto, pages) { Office = Text(body, isTagged: false, font, language) };
    }

    private static OfficeDocument Text(string body, bool isTagged, string complexFont = "Liberation Sans", string language = "none")
    {
        string columns = string.Concat(Enumerable.Range(2, 2).Select(static count => string.Create(
            CultureInfo.InvariantCulture,
            $"<style:style style:name=\"Columns{count}\" style:family=\"section\"><style:section-properties text:dont-balance-text-columns=\"false\"><style:columns fo:column-count=\"{count}\" fo:column-gap=\"0.6cm\"/></style:section-properties></style:style>")));
        string content = Open("text") + "<office:styles/><office:automatic-styles>"
            + "<style:page-layout style:name=\"PM\"><style:page-layout-properties fo:page-width=\"21cm\" fo:page-height=\"29.7cm\" fo:margin=\"2.2cm\"/></style:page-layout>" + columns
            + Style("Title1", "18pt", "0cm", "0.5cm", " fo:font-weight=\"bold\"") + Style("TitleBreak", "18pt", "0cm", "0.5cm", " fo:font-weight=\"bold\"", " fo:break-before=\"page\"")
            + Style("Head", "13pt", "0.4cm", "0.2cm", " fo:font-weight=\"bold\"") + Style("Body", "11pt", "0cm", "0.25cm", string.Empty, " fo:line-height=\"115%\"", "Liberation Serif")
            + Style("BodyColumn", "11pt", "0cm", "0.25cm", string.Empty, " fo:line-height=\"115%\" fo:break-before=\"column\"", "Liberation Serif")
            + Style("Item", "11pt", "0cm", "0.1cm", string.Empty, " fo:margin-left=\"1cm\" fo:text-indent=\"-0.6cm\"", "Liberation Serif", "<style:tab-stops><style:tab-stop style:position=\"0cm\"/></style:tab-stops>")
            + Right("RightTitle", "18pt", " style:font-weight-complex=\"bold\"") + Right("RightBody", "12pt", string.Empty)
            + "</office:automatic-styles><office:master-styles><style:master-page style:name=\"Standard\" style:page-layout-name=\"PM\"/></office:master-styles>"
            + "<office:body><office:text>" + body + "</office:text></office:body></office:document>";
        return new OfficeDocument("fodt", content, "writer_pdf_Export:" + Options(isTagged));

        string Right(string name, string size, string text)
        {
            return $"<style:style style:name=\"{name}\" style:family=\"paragraph\"><style:paragraph-properties style:writing-mode=\"rl-tb\" fo:text-align=\"start\" fo:margin-bottom=\"0.4cm\" fo:line-height=\"130%\"/>"
                + $"<style:text-properties style:font-size-complex=\"{size}\" style:font-family-complex=\"'{complexFont}'\" style:language-complex=\"{language}\" style:country-complex=\"none\"{text}/></style:style>";
        }
    }

    private static string Style(string name, string size, string above, string below, string text, string paragraph = "", string font = "Liberation Sans", string children = "")
    {
        return $"<style:style style:name=\"{name}\" style:family=\"paragraph\"><style:paragraph-properties fo:margin-top=\"{above}\" fo:margin-bottom=\"{below}\" fo:orphans=\"2\" fo:widows=\"2\"{paragraph}>{children}</style:paragraph-properties>"
            + $"<style:text-properties fo:font-size=\"{size}\" fo:font-family=\"'{font}'\" fo:language=\"en\" fo:country=\"US\"{text}/></style:style>";
    }

    // A page for each slide: a title and a text box with a paragraph for each line.
    private static CorpusDocument Impress(string name, string[][] slides)
    {
        string pages = string.Concat(slides.Select(static (slide, i) =>
            $"<draw:page draw:name=\"P{i}\" draw:master-page-name=\"M\"><draw:frame draw:style-name=\"F\" svg:x=\"1.5cm\" svg:y=\"1cm\" svg:width=\"22cm\" svg:height=\"2cm\"><draw:text-box><text:p text:style-name=\"ST\">{WebUtility.HtmlEncode(slide[0])}</text:p></draw:text-box></draw:frame>"
            + "<draw:custom-shape draw:style-name=\"B\" svg:x=\"1.5cm\" svg:y=\"3.2cm\" svg:width=\"22cm\" svg:height=\"0.2cm\"><draw:enhanced-geometry svg:viewBox=\"0 0 100 100\" draw:enhanced-path=\"M 0 0 L 100 0 100 100 0 100 Z N\"/></draw:custom-shape>"
            + $"<draw:frame draw:style-name=\"F\" svg:x=\"1.5cm\" svg:y=\"4cm\" svg:width=\"22cm\" svg:height=\"8cm\"><draw:text-box>{string.Concat(slide.Skip(1).Select(static text => "<text:p text:style-name=\"SB\">" + WebUtility.HtmlEncode(text) + "</text:p>"))}</draw:text-box></draw:frame></draw:page>"));
        string content = Open("presentation") + "<office:styles/><office:automatic-styles>"
            + "<style:page-layout style:name=\"PM\"><style:page-layout-properties fo:page-width=\"25.4cm\" fo:page-height=\"14.288cm\" fo:margin=\"0cm\"/></style:page-layout>"
            + "<style:style style:name=\"F\" style:family=\"graphic\"><style:graphic-properties draw:stroke=\"none\" draw:fill=\"none\"/></style:style><style:style style:name=\"B\" style:family=\"graphic\"><style:graphic-properties draw:stroke=\"none\" draw:fill=\"solid\" draw:fill-color=\"#1F6F8B\"/></style:style>"
            + Style("ST", "32pt", "0cm", "0cm", " fo:font-weight=\"bold\"") + Style("SB", "20pt", "0cm", "0.4cm", string.Empty)
            + "</office:automatic-styles><office:master-styles><style:master-page style:name=\"M\" style:page-layout-name=\"PM\"/></office:master-styles><office:body><office:presentation>" + pages
            + "</office:presentation></office:body></office:document>";
        return new CorpusDocument(name, "office", Liberation, slides) { Office = new OfficeDocument("fodp", content, "impress_pdf_Export:" + Options(false)) };
    }

    private static string Open(string kind)
    {
        (string Prefix, string Name)[] names = [("office", "office"), ("style", "style"), ("text", "text"), ("table", "table"), ("draw", "drawing"), ("presentation", "presentation"), ("svg", "svg-compatible"), ("fo", "xsl-fo-compatible")];
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document " + string.Join(' ', names.Select(static name => $"xmlns:{name.Prefix}=\"urn:oasis:names:tc:opendocument:xmlns:{name.Name}:1.0\""))
            + $" office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.{kind}\">";
    }

    private static string Options(bool isTagged)
    {
        return "{\"UseTaggedPDF\":{\"type\":\"boolean\",\"value\":\"" + (isTagged ? "true" : "false") + "\"},\"ExportBookmarks\":{\"type\":\"boolean\",\"value\":\"false\"}}";
    }

    // Slides with a title and paragraphs, exported by the library.
    private static CorpusDocument Exported(string name, string category, string license, bool isTagged, string[][] slides)
    {
        return new CorpusDocument(name, category, license, slides)
        {
            Pdf = () =>
            {
                using Presentation deck = Deck();
                foreach (string[] texts in slides)
                {
                    Slide slide = deck.Slides.Add(deck.Layouts[^1]);
                    AddText(slide, new RectangleF(40, 24, 640, 60), 30, texts[..1]);
                    AddText(slide, new RectangleF(40, 110, 640, 260), 18, texts[1..]);
                }

                return Export(deck, isTagged);
            },
        };
    }

    // Charts, curves and many small shapes with a few words.
    private static CorpusDocument Drawings()
    {
        string[][] pages = [["Levels of nine days"], ["Shapes of the bank"], []];
        return new CorpusDocument("vector-drawings", "vector", Noto, pages)
        {
            Pdf = () =>
            {
                using Presentation deck = Deck();
                Slide lines = deck.Slides.Add(deck.Layouts[^1]);
                AddText(lines, new RectangleF(40, 16, 640, 50), 26, pages[0]);
                for (int i = 0; i < 9; i++)
                {
                    int height = 40 + (i * 37 % 190);
                    AddShape(lines, PresetShape.Rectangle, new RectangleF(60 + (i * 68), 360 - height, 44, height), ColorSpec.FromSrgb((byte)(40 + (i * 20)), 110, 150));
                    AddShape(lines, PresetShape.Ellipse, new RectangleF(74 + (i * 68), 340 - height, 16, 16), ColorSpec.FromSrgb(200, 90, 40));
                }

                Slide bank = deck.Slides.Add(deck.Layouts[^1]);
                AddText(bank, new RectangleF(40, 16, 640, 50), 26, pages[1]);
                PresetShape[] kinds = [PresetShape.Triangle, PresetShape.Hexagon, PresetShape.Star5, PresetShape.RoundRectangle, PresetShape.Ellipse, PresetShape.Diamond];
                for (int i = 0; i < 72; i++)
                {
                    AddShape(bank, kinds[i % kinds.Length], new RectangleF(50 + (i % 12 * 52), 80 + (i / 12 * 52), 40, 40), ColorSpec.FromSrgb((byte)(i * 3), (byte)(200 - (i * 2)), (byte)(80 + (i * 23 % 150))));
                }

                Slide spiral = deck.Slides.Add(deck.Layouts[^1]);
                for (int i = 0; i < 160; i++)
                {
                    int x = 30 + (i * 53 % 640);
                    int y = 20 + (i * 31 % 340);
                    AddShape(spiral, i % 3 == 0 ? PresetShape.Diamond : PresetShape.Ellipse, new RectangleF(x, y, 10 + (i % 5 * 6), 10 + (i % 4 * 6)), ColorSpec.FromSrgb((byte)(255 - i), (byte)(60 + i), (byte)(i * 7 % 256)));
                }

                return Export(deck, isTagged: false);
            },
        };
    }

    // A page that is one picture of text, as a scanner makes it.
    private static CorpusDocument Scan()
    {
        string[] texts = ["Minutes of the meeting", Paragraph(10, 3), Paragraph(13, 3)];
        return new CorpusDocument("scanned-page", "scanned", Noto, [texts])
        {
            IsScan = true,
            Pdf = () =>
            {
                using Presentation page = Deck();
                Slide text = page.Slides.Add(page.Layouts[^1]);
                AddText(text, new RectangleF(40, 24, 640, 60), 28, texts[..1]);
                AddText(text, new RectangleF(40, 100, 640, 280), 16, texts[1..]);
                using RenderedImage picture = text.RenderToImage(new RasterOptions { Dpi = 150 }, new RenderOptions { Fonts = TestFonts.Options });

                using Presentation deck = Deck();
                PresentationImage image = deck.Images.Add(picture.Encode().ToArray());
                _ = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.AddPicture(image.Reference, Box(new RectangleF(0, 0, 720, 405)), PictureFit.Stretch);
                return Export(deck, isTagged: false);
            },
        };
    }

    private static Presentation Deck()
    {
        var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        deck.SetSlideSize(new DeckSize(Length.FromPoints(720), Length.FromPoints(405)));
        return deck;
    }

    private static void AddText(Slide slide, RectangleF box, double size, string[] paragraphs)
    {
        VectorShape shape = slide.Shapes.Shapes.AddTextBox(Box(box), string.Join('\n', paragraphs));
        foreach (RichText.Run run in shape.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Size = Length.FromPoints(size);
            run.Properties.Latin = new RichText.TextFont("Noto Sans");
        }
    }

    private static void AddShape(Slide slide, PresetShape kind, RectangleF box, ColorSpec color)
    {
        VectorShape shape = slide.Shapes.Shapes.AddGeometry(kind, Box(box));
        shape.Format.Fill = Fill.Solid(color);
        shape.Format.Line = LineProperties.Solid(ColorSpec.FromSrgb(40, 40, 40), Length.FromPoints(1));
    }

    private static Rect2D Box(RectangleF box)
    {
        return new Rect2D(Length.FromPoints(box.X), Length.FromPoints(box.Y), Length.FromPoints(box.Width), Length.FromPoints(box.Height));
    }

    private static byte[] Export(Presentation deck, bool isTagged)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, new PdfExportOptions { Accessibility = new PdfAccessibilityOptions { Tagged = isTagged }, Rendering = new RenderOptions { Fonts = TestFonts.Options, Time = new TestClock() } });
        return output.ToArray();
    }
}
