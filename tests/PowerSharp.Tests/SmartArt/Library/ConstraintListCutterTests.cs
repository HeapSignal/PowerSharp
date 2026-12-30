// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Resources;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The constraints that a definition of the library has several times are parsed once (T18.29.03).</summary>
[TestClass]
[Requirement("NFR-SMA-005")]
public sealed class ConstraintListCutterTests
{
    private const string First = "<dgm:constr type=\"w\" val=\"1\"/>";
    private const string Second = "<dgm:constr type=\"h\" val=\"2\"/>";

    /// <summary>The definition is the one that the reader of files gives, which knows nothing of the library.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Definitions_AreThoseOfTheFiles()
    {
        int count = 0;
        foreach (SmartArtLayout layout in Enum.GetValues<SmartArtLayout>())
        {
            if (!SmartArtLibrary.BuiltIn.TryGetLayout(layout, out LayoutDefinition? definition))
            {
                continue;
            }

            byte[] file = EmbeddedXml.Rent($"PowerSharp.SmartArt.Layouts.{layout}.xml", out int length);
            XElement expected = DefinitionXml.RoundTrip(Encoding.UTF8.GetString(file, 0, length));
            using var cutter = new ConstraintListCutter();
            string rest = Encoding.UTF8.GetString(file, 0, cutter.Cut(file.AsSpan(0, length)));
            ArrayPool<byte>.Shared.Return(file);

            // A constraint that declares a default, such as fact="1", would leave its list to the slow way.
            Assert.DoesNotContain("<dgm:constr ", rest, layout.ToString());

            Assert.AreEqual(expected.ToString(), DefinitionXml.Write(definition, LayoutDefinitionWriter.Write).ToString(), layout.ToString());
            count++;
        }

        Assert.IsGreaterThan(100, count);
    }

    [TestMethod]
    public void Cut_ReadsEveryDifferentConstraintOnce()
    {
        const string Kept = "<dgm:constrLst><dgm:constr type=\"w\"><x/></dgm:constr></dgm:constrLst>";
        byte[] part = Encoding.UTF8.GetBytes($"<a><dgm:constrLst>{First}{Second}</dgm:constrLst><b/>{Kept}<dgm:constrLst/><dgm:constrLst></dgm:constrLst><dgm:constrLst>{Second}{First}</dgm:constrLst><dgm:constrLst>{First}{Second}</dgm:constrLst></a>");
        using var cutter = new ConstraintListCutter();

        int length = cutter.Cut(part);

        const string Empty = "<dgm:constrLst></dgm:constrLst>";
        Assert.AreEqual($"<a>{Empty}<b/>{Kept}<dgm:constrLst/>{Empty}{Empty}{Empty}</a>", Encoding.UTF8.GetString(part, 0, length));
        var width = new Constraint(ConstraintType.Width, Value: 1);
        var height = new Constraint(ConstraintType.Height, Value: 2);
        IReadOnlyList<Constraint> first = cutter.Next()!;
        Assert.AreSequenceEqual([width, height], first);
        Assert.IsNull(cutter.Next());
        Assert.IsNull(cutter.Next());
        Assert.IsEmpty(cutter.Next()!);
        IReadOnlyList<Constraint> second = cutter.Next()!;
        Assert.AreSequenceEqual([height, width], second);
        Assert.AreSame(first[0], second[1]);
        Assert.AreSame(first, cutter.Next());
        Assert.IsNull(cutter.Next());
    }

    /// <summary>What the model does not express has to be kept as it is written, which only the reader does.</summary>
    [TestMethod]
    [DataRow("type=\"w\" val=\"0\"", DisplayName = "a declared default")]
    [DataRow("type=\"unheard\"", DisplayName = "an unknown token")]
    [DataRow("type=\"w\" more=\"1\"", DisplayName = "an unknown attribute")]
    [DataRow("type=\"w\" forName=\"a&amp;b\"", DisplayName = "a reference")]
    [DataRow("type=\"w\" forName=\"\"", DisplayName = "an empty name")]
    [DataRow("type='w'", DisplayName = "other quotes")]
    public void Cut_LeavesWhatIsNotPlain(string attributes)
    {
        string text = $"<a><dgm:constrLst>{First}<dgm:constr {attributes}/></dgm:constrLst></a>";
        byte[] part = Encoding.UTF8.GetBytes(text);
        using var cutter = new ConstraintListCutter();

        Assert.AreEqual(text, Encoding.UTF8.GetString(part, 0, cutter.Cut(part)));
        Assert.IsNull(cutter.Next());
    }

    /// <summary>The lists of a color definition share their colors, and labels with the same colors share the list.</summary>
    [TestMethod]
    public void ColorLists_AreShared()
    {
        const string List = "<dgm:fillClrLst meth=\"repeat\"><a:schemeClr val=\"accent1\"/></dgm:fillClrLst><dgm:linClrLst meth=\"cycle\"><a:schemeClr val=\"accent1\"/></dgm:linClrLst>";
        ColorsDefinition colors = DefinitionXml.ReadColors(DefinitionXml.Root("colorsDef", $"<dgm:styleLbl name=\"a\">{List}</dgm:styleLbl><dgm:styleLbl name=\"b\">{List}</dgm:styleLbl>"))!;

        Assert.AreSame(colors.Labels[0].Fill, colors.Labels[1].Fill);
        Assert.AreSame(colors.Labels[0].Line, colors.Labels[1].Line);
        Assert.AreNotSame(colors.Labels[0].Fill, colors.Labels[0].Line);
        Assert.AreSame(colors.Labels[0].Fill.Colors[0], colors.Labels[1].Line.Colors[0]);
    }
}
