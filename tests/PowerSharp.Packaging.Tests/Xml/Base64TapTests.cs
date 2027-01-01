// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// The tap for base64 content (NFR-NFR-010, NFR-NFR-071, FR-PKG-382): a document gives the same nodes, positions, bytes and failures with <see cref="SafeXmlReaderOptions.Base64Element"/> and without it, whatever
/// surrounds the content and however the bytes arrive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-010")]
[Requirement("FR-PKG-382")]
public sealed class Base64TapTests
{
    private static readonly string[] s_pieces =
    [
        "<p:data>", "<p:data>", "<p:data>", "</p:data>", "</p:data>", "<data>", "</data>", "<p:data a='1'>", "<p:data/>", "<p:data >", "<x>", "</x>", "<x data='data>'/>",
        "QUJD", "QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo=", "QUI=", "QQ==", "QU", "JD", "\n", "\r\n", "\r", "  ", "QUJD\r\nQUJD\n", "&#10;", "&#81;", "&amp;", "!", "\u00E9", "\u0001", "data", "=",
        "<!-- <p:data>QUJD</p:data> -->", "<![CDATA[QUJD]]>", "<![CDATA[<p:data>]]>", "<?data data>?>", "]]>",
    ];

    [TestMethod]
    [DataRow("<r xmlns:p='u'><p:data>QUJD</p:data></r>", 1)]
    [DataRow("<r xmlns:p='u'>\n <p:data>\r\nQUJD\r\nREVG\r\n</p:data><x/><p:data>QUI=</p:data></r>", 2)]
    [DataRow("<r xmlns:p='u'><p:data>QU&#74;D</p:data></r>", 1)]
    [DataRow("<r xmlns:p='u'><p:data>QU<!-- x -->JD</p:data></r>", 1)]
    [DataRow("<r xmlns:p='u'><p:data a='1'>QUJD</p:data><p:data>QUJD</p:data></r>", 0)]
    [DataRow("<r xmlns='u'><data>QUJD</data></r>", 1)]
    public void Read_KnownDocument_TakesTheContentAndReadsTheSame(string document, int taken)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(document);
        (string expected, int none) = Trace(bytes, tap: false, recover: false, null);
        (string actual, int count) = Trace(bytes, tap: true, recover: false, null);

        Assert.AreEqual(expected, actual);
        Assert.AreEqual(0, none);
        Assert.AreEqual(taken, count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)] // Twelve thousand documents, each read twice.
    [DataRow(true)]
    [DataRow(false)]
    public void Read_RandomDocuments_GivesTheSameNodesPositionsAndFailures(bool recover)
    {
        var random = new Random(20261228);
        int taken = 0;
        int forbidden = 0;
        for (int i = 0; i < 12_000; i++)
        {
            byte[] document = Encoding.UTF8.GetBytes(NewDocument(random));
            (string expected, _) = Trace(document, tap: false, recover, null);
            (string actual, int count) = Trace(document, tap: true, recover, new Random(i));
            string name = "Document " + i.ToString(CultureInfo.InvariantCulture) + ": " + Encoding.UTF8.GetString(document);
            int failure = expected.IndexOf("XmlException ", StringComparison.Ordinal);
            if (expected != actual && failure >= 0 && document.Contains((byte)1))
            {
                // ReadValueChunk does not recover from a forbidden character and Read does. Behind the tap the text begins later, so that Read finds the character: all before it is the same, it is reported,
                // and the content is not valid.
                Assert.StartsWith(expected[..failure], actual, name);
                Assert.Contains("PS0692", actual, name);
                Assert.IsFalse(actual[failure..].StartsWith("content True", StringComparison.Ordinal), name);
                forbidden++;
            }
            else
            {
                Assert.AreEqual(expected, actual, name);
            }

            taken += count;
        }

        Assert.IsGreaterThan(1_000, taken);
        Assert.IsLessThan(300, forbidden);
    }

    [TestMethod]
    public void Read_ContentLongerThanTheBuffers_IsTakenWhole()
    {
        byte[] content = new byte[400_000];
        new Random(5).NextBytes(content);
        string text = Convert.ToBase64String(content, Base64FormattingOptions.InsertLineBreaks);
        for (int shift = 0; shift < 40; shift++)
        {
            byte[] document = Encoding.UTF8.GetBytes("<r xmlns:p='u'><x>" + new string('y', 65_500 + shift) + "</x><p:data>" + text + "</p:data><x/></r>");
            (string expected, _) = Trace(document, tap: false, recover: false, null);
            (string actual, int count) = Trace(document, tap: true, recover: false, null);
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(1, count);
        }
    }

    [TestMethod]
    [DataRow("\n")]
    [DataRow("\r\n")]
    [DataRow("\r")]
    [DataRow("\n \r\r\n\r\n\n\r")]
    public void Read_LongContentWithAnyLineEnds_GivesTheSamePositions(string end)
    {
        byte[] content = new byte[120_000];
        new Random(7).NextBytes(content);
        string text = Convert.ToBase64String(content);
        foreach (int length in new[] { 4, 64, 76, 77, 1000 })
        {
            var lines = new StringBuilder(end);
            for (int i = 0; i < text.Length; i += length)
            {
                // A line of another length now and then.
                _ = lines.Append(text, i, Math.Min(length, text.Length - i)).Append(i % 13 == 5 ? " " : string.Empty).Append(end);
            }

            byte[] document = Encoding.UTF8.GetBytes("<r xmlns:p='u'><p:data>" + lines + "</p:data><x/></r>");
            (string expected, _) = Trace(document, tap: false, recover: false, null);
            (string actual, int count) = Trace(document, tap: true, recover: false, null);
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(1, count);
        }
    }

    // A document that is well formed about half of the time: pieces that close what is open, and some that do not.
    private static string NewDocument(Random random)
    {
        var text = new StringBuilder(random.Next(4) == 0 ? "\uFEFF" : string.Empty);
        _ = text.Append(random.Next(2) == 0 ? "<?xml version='1.0' encoding='UTF-8'?>\n<r xmlns:p='u'>" : "<r xmlns:p='u'>");
        var open = new Stack<string>();
        bool strict = random.Next(4) != 0;
        for (int i = random.Next(20); i > 0; i--)
        {
            string piece = s_pieces[random.Next(s_pieces.Length)];
            if (strict)
            {
                if (piece[0] == '<' && piece[1] == '/')
                {
                    piece = open.Count > 0 ? open.Pop() : string.Empty;
                }
                else if (piece[0] == '<' && piece[1] is not ('!' or '?') && !piece.EndsWith("/>", StringComparison.Ordinal))
                {
                    open.Push("</" + piece[1..].Split(' ', '>')[0] + ">");
                }
                else if (piece is "]]>" or "\u0001")
                {
                    piece = string.Empty;
                }
            }

            _ = text.Append(piece);
        }

        while (open.Count > 0)
        {
            _ = text.Append(open.Pop());
        }

        return text.Append("</r>").ToString();
    }

    // Reads a document as the readers of the flat formats do, and writes down everything they can see.
    private static (string Trace, int Taken) Trace(byte[] document, bool tap, bool recover, Random? chunks)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var options = new SafeXmlReaderOptions(XmlDtdPolicy.Prohibit, recover) { Base64Element = tap ? "data" : null };
        var trace = new StringBuilder();
        int taken = 0;
        using var stream = new ChunkedStream(document, chunks);
        try
        {
            using XmlReader reader = SafeXml.CreateReader(stream, options, scope);
            var info = (IXmlLineInfo)reader;
            while (reader.Read())
            {
                _ = trace.Append(CultureInfo.InvariantCulture, $"{reader.NodeType} {reader.Name} {reader.Value} {reader.Depth} at {info.LineNumber}:{info.LinePosition}\n");
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "data" && !reader.IsEmptyElement)
                {
                    ReadContent(reader, trace, ref taken);
                }
            }
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            // The message of the framework names positions of its own only where a tag does not match its start.
            _ = trace.Append(exception.GetType().Name);
            _ = exception is XmlException xml ? trace.Append(CultureInfo.InvariantCulture, $" {xml.LineNumber}:{xml.LinePosition}") : trace.Append(exception.Message);
        }

        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            _ = trace.Append('\n').Append(diagnostic.Code).Append(diagnostic.Message);
        }

        return (trace.ToString(), taken);
    }

    private static void ReadContent(XmlReader reader, StringBuilder trace, ref int taken)
    {
        Base64Decoder decoder = default;
        var info = (IXmlLineInfo)reader;
        using var content = new MemoryStream();
        byte[] bytes = new byte[700];
        char[] chars = new char[500];
        int depth = reader.Depth;
        bool valid = true;
        bool any = false;
        while (valid && SafeXml.ReadBase64(reader, ref decoder, bytes, out valid) is { } count)
        {
            content.Write(bytes, 0, count);
            any = true;
        }

        taken += any ? 1 : 0;
        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                valid = false;
            }

            if (valid && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                int read;
                while (valid && (read = reader.ReadValueChunk(chars, 0, chars.Length)) > 0)
                {
                    valid = decoder.Decode(chars.AsSpan(0, read), bytes, false, out _, out int written) == OperationStatus.Done;
                    content.Write(bytes, 0, written);
                }
            }
        }

        valid &= decoder.IsComplete;
        _ = trace.Append(CultureInfo.InvariantCulture, $"content {valid} {(valid ? Convert.ToHexString(content.ToArray()) : string.Empty)} to {reader.NodeType} at {info.LineNumber}:{info.LinePosition}\n");
    }

    // A stream that gives its bytes in pieces of random lengths.
    private sealed class ChunkedStream(byte[] bytes, Random? chunks) : MemoryStream(bytes)
    {
        // MemoryStream reads a span through the array overload when it is derived from, so the array overload is the one that reads.
        public override int Read(Span<byte> buffer)
        {
            byte[] copy = new byte[buffer.Length];
            int read = Read(copy, 0, copy.Length);
            copy.AsSpan(0, read).CopyTo(buffer);
            return read;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return base.Read(buffer, offset, chunks is null ? count : Math.Min(count, chunks.Next(1, 40)));
        }
    }
}
