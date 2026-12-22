// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Export.Pdf.Tests.Options;

/// <summary>T27.03.02: the presets and the text form of the compliance (IR-PDF-003, FR-PDF-443).</summary>
[TestClass]
public sealed class PdfStandardTests
{
    private static readonly (string Token, PdfStandard Preset, PdfVersion Version)[] s_presets =
    [
        ("pdf-1.4", PdfStandard.Pdf14, PdfVersion.Pdf14),
        ("pdf-1.5", PdfStandard.Pdf15, PdfVersion.Pdf15),
        ("pdf-1.6", PdfStandard.Pdf16, PdfVersion.Pdf16),
        ("pdf-1.7", PdfStandard.Pdf17, PdfVersion.Pdf17),
        ("pdf-2.0", PdfStandard.Pdf20, PdfVersion.Pdf20),
        ("pdfa-1a", PdfStandard.PdfA1a, PdfVersion.Pdf14),
        ("pdfa-1b", PdfStandard.PdfA1b, PdfVersion.Pdf14),
        ("pdfa-2a", PdfStandard.PdfA2a, PdfVersion.Pdf17),
        ("pdfa-2b", PdfStandard.PdfA2b, PdfVersion.Pdf17),
        ("pdfa-2u", PdfStandard.PdfA2u, PdfVersion.Pdf17),
        ("pdfa-3a", PdfStandard.PdfA3a, PdfVersion.Pdf17),
        ("pdfa-3b", PdfStandard.PdfA3b, PdfVersion.Pdf17),
        ("pdfa-3u", PdfStandard.PdfA3u, PdfVersion.Pdf17),
        ("pdfa-4", PdfStandard.PdfA4, PdfVersion.Pdf20),
        ("pdfa-4f", PdfStandard.PdfA4f, PdfVersion.Pdf20),
        ("pdfa-4e", PdfStandard.PdfA4e, PdfVersion.Pdf20),
        ("pdfua-1", PdfStandard.PdfUa1, PdfVersion.Pdf17),
        ("pdfua-2+wtpdf-accessibility", PdfStandard.PdfUa2, PdfVersion.Pdf20),
    ];

    [TestMethod]
    public void Presets_RoundTrip()
    {
        foreach ((string token, PdfStandard preset, PdfVersion version) in s_presets)
        {
            Assert.AreEqual(version, preset.Version, token);
            Assert.AreEqual(token, preset.ToString());
            Assert.AreEqual(preset, PdfStandard.Parse(token));
            Assert.AreEqual(preset, PdfStandard.Parse(" " + token.ToUpperInvariant() + " "));
        }
    }

    [TestMethod]
    public void Combinations_RoundTrip()
    {
        var tokens = new List<string> { "pdfua-2", "pdfua-2+wtpdf-reuse", "pdfua-2+wtpdf-accessibility+wtpdf-reuse" };
        foreach (string part in (string[])["pdfa-2a", "pdfa-2b", "pdfa-2u", "pdfa-3a", "pdfa-3b", "pdfa-3u"])
        {
            tokens.Add(part + "+pdfua-1");
        }

        foreach (string part in (string[])["pdfa-4", "pdfa-4f", "pdfa-4e"])
        {
            tokens.Add(part + "+pdfua-2");
            tokens.Add(part + "+pdfua-2+wtpdf-accessibility");
            tokens.Add(part + "+pdfua-2+wtpdf-reuse");
            tokens.Add(part + "+pdfua-2+wtpdf-accessibility+wtpdf-reuse");
        }

        foreach (string token in tokens)
        {
            Assert.AreEqual(token, PdfStandard.Parse(token).ToString());
        }

        Assert.AreEqual(
            new PdfStandard(PdfVersion.Pdf20, PdfAPart.A4, PdfUaPart.Ua2, WtpdfConformance.Accessibility),
            PdfStandard.Parse("wtpdf-accessibility + PDFUA-2 + PdfA-4"));
    }

    [TestMethod]
    public void AVersionThatTheStandardDoesNotImply_IsKept()
    {
        var odd = new PdfStandard(PdfVersion.Pdf20, PdfAPart.A2b);
        Assert.AreEqual("pdf-2.0+pdfa-2b", odd.ToString());
        Assert.AreEqual(odd, PdfStandard.Parse("pdf-2.0+pdfa-2b"));
        Assert.AreEqual("pdfa-2b", PdfStandard.Parse("pdf-1.7+pdfa-2b").ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("pdf-1.3")]
    [DataRow("pdfa-2b+")]
    [DataRow("pdfa-2b+pdfa-3b")]
    [DataRow("pdf-1.7+pdf-1.7")]
    [DataRow("pdfua-1+pdfua-2")]
    [DataRow("wtpdf-reuse+wtpdf-reuse")]
    [DataRow("wtpdf-reuse+wtpdf-accessibility+wtpdf-reuse")]
    public void OtherText_FailsWithTheTokens(string text)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => PdfStandard.Parse(text));
        foreach ((string token, _, _) in s_presets)
        {
            Assert.Contains(token.Split('+')[0], exception.Message);
        }

        Assert.Contains("wtpdf-accessibility", exception.Message);
        Assert.Contains("wtpdf-reuse", exception.Message);
    }

    [TestMethod]
    public void Null_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PdfStandard.Parse(null!));
    }
}
