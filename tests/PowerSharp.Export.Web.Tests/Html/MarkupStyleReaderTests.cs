// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Web.Html;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html;

/// <summary>Tests of <see cref="MarkupStyleReader"/> and <see cref="PooledTextWriter"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MarkupStyleReaderTests
{
    [TestMethod]
    [DataRow("<svg style=\"fill:red\"><style>a{b:c}</style><g style='x'/></svg>")]
    [DataRow("<svg style=\"a&amp;b&#10;&#x41;&lt;&gt;&quot;&apos;\"><style>a&gt;b &amp; c</style></svg>")]
    [DataRow("<svg style = \"a\tb\r\nc\rd\ne\"><style>a\r\nb\rc\td</style></svg>")]
    [DataRow("<svg><style><![CDATA[a>b{c:\"<d>\"}]]></style><style/><style></style><style>  \n </style><style type='t'>x</style></svg>")]
    [DataRow("<svg><!-- <g style=\"no\"> --><?pi <g style=\"no\"/>?><text>style=\"no\" &lt;g&gt;</text><g title=\"<\" style=\"yes\"/></svg>", true)]
    [DataRow("<svg xmlns:xlink=\"l\"><image href=\"data:image/png;base64,AAAA\"/><image xlink:href='data:x'/><a href=\"https://data:\"/><a href=\" data:x\"/><a data-href=\"data:x\"/></svg>")]
    [DataRow("<svg><image href=\"&#100;ata:image/png;base64,AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"/></svg>")]
    [DataRow("<?xml version=\"1.0\"?>\n<p:svg xmlns:p=\"u\" p:style=\"no\"><p:style>in</p:style><g   style=\"a\"   style2=\"b\"  /></p:svg>\n")]
    public void Read_Markup_FindsWhatAnXmlReaderFinds(string markup, bool hasOpenAngle = false)
    {
        // An XML reader refuses '<' in a value; the scanner has no need to.
        CollectionAssert.AreEqual(ReadAsXml(hasOpenAngle ? markup.Replace("\"<\"", "\"&lt;\"", StringComparison.Ordinal) : markup), ReadAll(markup));
    }

    [TestMethod]
    [DataRow("<svg style=\"a")]
    [DataRow("<svg style")]
    [DataRow("<svg><!-- a")]
    [DataRow("<svg style=\"&other;\"/>")]
    [DataRow("<!DOCTYPE svg><svg/>")]
    public void Read_MalformedMarkup_Throws(string markup)
    {
        _ = Assert.ThrowsExactly<XmlException>(() => ReadAll(markup));
    }

    [TestMethod]
    public void PooledTextWriter_MoreThanItsFirstArray_KeepsTheText()
    {
        using var writer = new PooledTextWriter();
        using var expected = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        for (int i = 0; i < 3000; i++)
        {
            foreach (TextWriter target in (TextWriter[])[writer, expected])
            {
                target.Write('a');
                target.Write(i);
                target.Write(new string('b', i % 50));
                target.Write("cde".ToCharArray(), 1, 2);
                target.WriteLine("f".AsSpan());
            }
        }

        Assert.AreEqual(expected.ToString(), writer.ToString());
    }

    private static List<string> ReadAll(string markup)
    {
        var found = new List<string>();
        var reader = new MarkupStyleReader(markup);
        for (MarkupStyleKind kind = reader.Read(); kind != MarkupStyleKind.None; kind = reader.Read())
        {
            found.Add(kind == MarkupStyleKind.DataReference ? "data" : kind + ":" + reader.Value.ToString());
        }

        return found;
    }

    private static List<string> ReadAsXml(string markup)
    {
        var found = new List<string>();
        using var reader = XmlReader.Create(new StringReader(markup), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            bool isStyle = reader.LocalName == "style";
            while (reader.MoveToNextAttribute())
            {
                if (reader.Name == "style")
                {
                    found.Add("Attribute:" + reader.Value);
                }
                else if (reader.LocalName == "href" && reader.Value.StartsWith("data:", StringComparison.Ordinal))
                {
                    found.Add("data");
                }
            }

            _ = reader.MoveToElement();
            if (isStyle && !reader.IsEmptyElement && reader.Read() && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                found.Add("Element:" + reader.Value);
            }
        }

        return found;
    }
}
