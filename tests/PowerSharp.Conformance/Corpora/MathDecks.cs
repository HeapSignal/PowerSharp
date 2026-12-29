// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.RichText;

namespace PowerSharp.Conformance.Corpora;

/// <summary>
/// The corpus of the math chapter (T19.20.01, T19.20.02, TR-MTH-002): the decks with equations of the store, and an equation deck that is made here with every structure, every property with every value, inline
/// and display math, and math in tables, groups and notes. It is written from ECMA-376-1 section 22.1 and the storage notes in <c>docs/research/math/powerpoint-math-storage.md</c>; no program made it.
/// </summary>
internal static class MathDecks
{
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Font = "<a:rPr lang=\"en-US\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr>";
    private const string Control = "<m:ctrlPr>" + Font + "</m:ctrlPr>";

    // The run properties are those of chapter 11, and m:mathPr belongs to WordprocessingML.
    private static readonly HashSet<string> s_stops = new(["a:rPr", "m:mathPr"], StringComparer.Ordinal);

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "math",
        Generator = "tests/PowerSharp.Conformance/Corpora/MathDecks.cs",
        SchemaCases = static () => SchemaCases.Walk(["m:oMathPara CT_OMathPara", "m:oMath CT_OMath"], s_stops),
        Cases = ["a14:m", "math:inline", "math:display", "math:in-a-table", "math:in-a-group", "math:in-notes", "math:picture-fallback", "math:text-fallback", "math:empty-fallback"],
        Scan = static (part, root, tokens) =>
        {
            foreach (System.Xml.Linq.XElement math in root.Descendants().Where(static element => element.Name.LocalName == "m" && element.Name.NamespaceName == A14))
            {
                tokens.Add(math.Elements().Any(static element => element.Name.LocalName == "oMathPara") ? "math:display" : "math:inline");
                string[] around = [.. math.Ancestors().Select(static element => MarkupTokens.Name(element.Name))];
                if (around.Contains("a:tbl"))
                {
                    tokens.Add("math:in-a-table");
                }

                if (around.Contains("p:grpSp"))
                {
                    tokens.Add("math:in-a-group");
                }

                if (part.StartsWith("ppt/notesSlides/", StringComparison.Ordinal))
                {
                    tokens.Add("math:in-notes");
                }

                System.Xml.Linq.XElement? block = math.Ancestors().FirstOrDefault(static element => MarkupTokens.Name(element.Name) == "mc:AlternateContent");
                System.Xml.Linq.XElement? fallback = block?.Elements().FirstOrDefault(static element => MarkupTokens.Name(element.Name) == "mc:Fallback");
                tokens.Add(
                    block is null ? "math:no-block"
                    : fallback is not { HasElements: true } ? "math:empty-fallback"
                    : fallback.Descendants().Any(static element => MarkupTokens.Name(element.Name) == "a:blip") ? "math:picture-fallback" : "math:text-fallback");
            }
        },
    }
        .With("math-notes", Notes)
        .With("math-places", Places)
        .With("math-structures", Structures);

    /// <summary>Builds the deck with every structure and property: one slide for each group of structures, with the equations as display math.</summary>
    public static byte[] Structures()
    {
        var deck = new FixtureDeck();
        foreach (string[] group in Groups())
        {
            var shapes = new StringBuilder();
            for (int i = 0; i < group.Length; i++)
            {
                shapes.Append(Block(Shape(i + 2, Zone(Display(group[i]))), PictureFallback(i + 2)));
            }

            deck.Slide(shapes.ToString());
        }

        return deck.Build();
    }

    /// <summary>Gets the equations of <see cref="Structures"/>, each the content of <c>m:oMath</c>, by the slide that they stand on.</summary>
    public static IEnumerable<string[]> Groups()
    {
        yield return [.. Values(["bar", "skw", "lin", "noBar"], static type => "<m:f><m:fPr>" + Val("type", type) + Control + "</m:fPr>" + Arg("num", "a") + Arg("den", "b") + "</m:f>"), "<m:f>" + Arg("num", "a") + Arg("den", "b") + "</m:f>"];
        yield return
        [
            "<m:sSup><m:sSupPr>" + Control + "</m:sSupPr>" + Arg("e", "x") + Arg("sup", "2") + "</m:sSup>",
            "<m:sSub><m:sSubPr>" + Control + "</m:sSubPr>" + Arg("e", "x") + Arg("sub", "i") + "</m:sSub>",
            "<m:sSubSup><m:sSubSupPr>" + Val("alnScr", "1") + Control + "</m:sSubSupPr>" + Arg("e", "x") + Arg("sub", "i") + Arg("sup", "2") + "</m:sSubSup>",
            "<m:sPre><m:sPrePr>" + Control + "</m:sPrePr>" + Arg("sub", "2") + Arg("sup", "4") + Arg("e", "X") + "</m:sPre>",
            "<m:sSup><m:e><m:argPr>" + Val("argSz", "-2") + "</m:argPr>" + Run("x") + Control + "</m:e><m:sup><m:argPr>" + Val("argSz", "2") + "</m:argPr>" + Run("y") + "</m:sup></m:sSup>",
        ];
        yield return
        [
            "<m:rad><m:radPr>" + Val("degHide", "1") + Control + "</m:radPr><m:deg/>" + Arg("e", "x") + "</m:rad>",
            "<m:rad><m:radPr>" + Val("degHide", "0") + Control + "</m:radPr>" + Arg("deg", "3") + Arg("e", "x") + "</m:rad>",
            .. Values(["undOvr", "subSup"], static place => "<m:nary><m:naryPr>" + Val("chr", "\u2211") + Val("limLoc", place) + Val("grow", "1") + Val("subHide", "0") + Val("supHide", "0") + Control + "</m:naryPr>"
                + Arg("sub", "i=0") + Arg("sup", "n") + Arg("e", "i") + "</m:nary>"),
            "<m:nary><m:naryPr>" + Val("chr", "\u222C") + Val("limLoc", "subSup") + Val("subHide", "1") + Val("supHide", "1") + "</m:naryPr><m:sub/><m:sup/>" + Arg("e", "x") + "</m:nary>",
            "<m:func><m:funcPr>" + Control + "</m:funcPr><m:fName><m:r><m:rPr>" + Val("sty", "p") + "</m:rPr>" + Font + "<m:t>sin</m:t></m:r></m:fName>" + Arg("e", "x") + "</m:func>",
        ];
        yield return
        [
            .. Values(["centered", "match"], static shape => "<m:d><m:dPr>" + Val("begChr", "[") + Val("sepChr", ";") + Val("endChr", ")") + Val("grow", "1") + Val("shp", shape) + Control + "</m:dPr>" + Arg("e", "a") + Arg("e", "b") + "</m:d>"),
            "<m:d>" + Arg("e", "a+b") + "</m:d>",
            "<m:limLow><m:limLowPr>" + Control + "</m:limLowPr>" + Arg("e", "lim") + Arg("lim", "n\u2192\u221E") + "</m:limLow>",
            "<m:limUpp><m:limUppPr>" + Control + "</m:limUppPr>" + Arg("e", "=") + Arg("lim", "def") + "</m:limUpp>",
        ];
        yield return
        [
            "<m:acc><m:accPr>" + Val("chr", "\u0303") + Control + "</m:accPr>" + Arg("e", "a") + "</m:acc>",
            .. Values(["top", "bot"], static place => "<m:bar><m:barPr>" + Val("pos", place) + Control + "</m:barPr>" + Arg("e", "a+b") + "</m:bar>"),
            "<m:groupChr><m:groupChrPr>" + Val("chr", "\u23DE") + Val("pos", "top") + Val("vertJc", "bot") + Control + "</m:groupChrPr>" + Arg("e", "a+b") + "</m:groupChr>",
            "<m:groupChr><m:groupChrPr>" + Val("chr", "\u23DF") + Val("pos", "bot") + Val("vertJc", "top") + Control + "</m:groupChrPr>" + Arg("e", "a+b") + "</m:groupChr>",
        ];
        yield return
        [
            "<m:borderBox><m:borderBoxPr>" + Val("hideTop", "1") + Val("hideBot", "0") + Val("hideLeft", "1") + Val("hideRight", "0") + Val("strikeH", "1") + Val("strikeV", "0") + Val("strikeBLTR", "1") + Val("strikeTLBR", "0")
                + Control + "</m:borderBoxPr>" + Arg("e", "a") + "</m:borderBox>",
            "<m:box><m:boxPr>" + Val("opEmu", "1") + Val("noBreak", "1") + Val("diff", "1") + "<m:brk m:alnAt=\"2\"/>" + Val("aln", "1") + Control + "</m:boxPr>" + Arg("e", "==") + "</m:box>",
            "<m:phant><m:phantPr>" + Val("show", "0") + Val("zeroWid", "1") + Val("zeroAsc", "1") + Val("zeroDesc", "1") + Val("transp", "1") + Control + "</m:phantPr>" + Arg("e", "a") + "</m:phant>",
        ];
        yield return
        [
            .. Values(["inline", "top", "center", "bottom", "inside", "outside"], static place => "<m:eqArr><m:eqArrPr>" + Val("baseJc", place) + Val("maxDist", "1") + Val("objDist", "1") + Val("rSpRule", "3") + Val("rSp", "120") + Control
                + "</m:eqArrPr>" + Arg("e", "a&=b") + Arg("e", "c&=d") + "</m:eqArr>"),
        ];
        yield return
        [
            .. Values(["inline", "top", "center", "bottom", "inside", "outside"], static place => Matrix(place, "center")),
            .. Values(["left", "right", "inside", "outside"], static column => Matrix("center", column)),
        ];
        yield return
        [
            .. Values(["roman", "script", "fraktur", "double-struck", "sans-serif", "monospace"], static script => Styled(Val("scr", script) + Val("sty", "p"))),
            .. Values(["p", "b", "i", "bi"], static style => Styled(Val("sty", style))),
            Styled(Val("lit", "1") + Val("nor", "1") + "<m:brk m:alnAt=\"1\"/>" + Val("aln", "1")),
        ];
    }

    // Where math can stand and what can be around it.
    private static byte[] Places()
    {
        const string Text = "<a:r><a:rPr lang=\"en-US\"/><a:t>with </a:t></a:r>";
        string inline = Zone("<m:oMath>" + Fraction + "</m:oMath>");
        var deck = new FixtureDeck();
        deck.Slide(
            Block(Shape(2, Text + inline + Text + inline), PictureFallback(2)) + Block(Shape(3, inline), FixtureDeck.Shape(3, text: Body("<a:r><a:rPr lang=\"en-US\"/><a:t>a/b</a:t></a:r>"))) + Block(Shape(4, inline), string.Empty));
        var justified = new StringBuilder();
        foreach (string place in (string[])["left", "right", "center", "centerGroup"])
        {
            justified.Append(Block(Shape(justified.Length == 0 ? 2 : 2 + Array.IndexOf(["left", "right", "center", "centerGroup"], place), Zone(Display(Fraction, place, "<m:oMath>" + Run("x") + "</m:oMath>"))), string.Empty));
        }

        deck.Slide(justified.ToString());
        deck.Slide(Block(Table(inline), string.Empty));
        deck.Slide("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9000000\" cy=\"5000000\"/><a:chOff x=\"0\" y=\"0\"/>"
            + "<a:chExt cx=\"9000000\" cy=\"5000000\"/></a:xfrm></p:grpSpPr>" + Block(Shape(3, inline), PictureFallback(3)) + "</p:grpSp>");
        return deck.Build();
    }

    // Notes need a notes master, which the library makes.
    private static byte[] Notes()
    {
        using var deck = Presentation.Load(Places());
        NotesPage notes = deck.Slides[0].EnsureNotes();
        notes.Text = "See ";
        notes.NotesText!.Paragraphs[0].InsertItem(1, EquationItem.FromLatex("\\frac{a}{b}"));
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private const string Fraction = "<m:f><m:num><m:r><m:t xml:space=\"default\">a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f>";

    private static string Matrix(string baseline, string column)
    {
        return "<m:m><m:mPr>" + Val("baseJc", baseline) + Val("plcHide", "1") + Val("rSpRule", "4") + Val("cGpRule", "3") + Val("rSp", "2") + Val("cSp", "240") + Val("cGp", "360") + "<m:mcs><m:mc><m:mcPr>" + Val("count", "2")
            + Val("mcJc", column) + "</m:mcPr></m:mc></m:mcs>" + Control + "</m:mPr><m:mr>" + Arg("e", "1") + Arg("e", "2") + "</m:mr><m:mr>" + Arg("e", "3") + "<m:e/></m:mr></m:m>";
    }

    private static string Styled(string properties)
    {
        return "<m:r><m:rPr>" + properties + "</m:rPr>" + Font + "<m:t xml:space=\"preserve\"> R </m:t></m:r>";
    }

    private static string Display(string math, string justification = "center", string more = "")
    {
        return "<m:oMathPara><m:oMathParaPr>" + Val("jc", justification) + "</m:oMathParaPr><m:oMath>" + math + "</m:oMath>" + more + "</m:oMathPara>";
    }

    private static string Zone(string math)
    {
        return "<a14:m xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + M + "\">" + math + "</a14:m>";
    }

    private static string Block(string choice, string fallback)
    {
        return "<mc:AlternateContent xmlns:mc=\"" + Compatibility + "\"><mc:Choice xmlns:a14=\"" + A14 + "\" Requires=\"a14\">" + choice + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>";
    }

    // The form of PowerPoint: a shape without visible text, filled with the picture of the equation.
    private static string PictureFallback(int id)
    {
        return FixtureDeck.Shape(id, "<a:blipFill><a:blip r:embed=\"" + FixtureDeck.Picture + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>", text: Body("<a:r><a:rPr lang=\"en-US\"><a:noFill/></a:rPr><a:t> </a:t></a:r>"));
    }

    private static string Shape(int id, string paragraph)
    {
        return FixtureDeck.Shape(id, text: Body(paragraph));
    }

    private static string Body(string paragraph)
    {
        return "<p:txBody><a:bodyPr/><a:lstStyle/><a:p>" + paragraph + "</a:p></p:txBody>";
    }

    private static string Table(string paragraph)
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"Table\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"635000\" y=\"1905000\"/>"
            + "<a:ext cx=\"5080000\" cy=\"762000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"5080000\"/></a:tblGrid><a:tr h=\"762000\"><a:tc>"
            + "<a:txBody><a:bodyPr/><a:lstStyle/><a:p>" + paragraph + "</a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
    }

    private static string Val(string name, string value)
    {
        return "<m:" + name + " m:val=\"" + value + "\"/>";
    }

    private static string Arg(string name, string text)
    {
        return "<m:" + name + ">" + Run(text) + "</m:" + name + ">";
    }

    private static string Run(string text)
    {
        return "<m:r>" + Font + "<m:t>" + text.Replace("&", "&amp;", StringComparison.Ordinal) + "</m:t></m:r>";
    }

    private static IEnumerable<string> Values(string[] values, Func<string, string> build)
    {
        return values.Select(build);
    }
}
