// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Formats;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Benchmarks.Load;
using PowerSharp.Benchmarks.Memory;
using PowerSharp.CorpusGen;
using PowerSharp.Security;

namespace PowerSharp.Benchmarks.Odf;

/// <summary>
/// T23.26.02: an ODP file of 20 MB with 50 slides: loading it and the memory that this takes (NFR-ODP-001, 002), saving it (NFR-ODP-003), and loading a file of about 20 entries with and
/// without a password (NFR-ODP-004). The figure <c>addedPercent</c> compares the medians of loads that take turns.
/// </summary>
internal static class OdfBenchmarks
{
    private const int Entries = 20;
    private const int Turns = 21;

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Built(TwentyMegabyteDeck.Id + ".odp", "none", static () => TwentyMegabyteDeck.Save(DocumentFormat.Odp));
        yield return new Case<byte[]>(
            () => deck.Describe("odp.load.20MB", "load", "NFR-ODP-001", "NFR-ODP-002"),
            () => deck.Bytes,
            static bytes => PptxLoadBenchmarks.Load(bytes, DocumentFormat.Odp))
        {
            Figures = static bytes =>
            {
                Dictionary<string, double> figures = LoadMemory.Measure(bytes, DocumentFormat.Odp);
                figures["contentAndStylesBytes"] = Entry(bytes, static entry => entry.FullName is "content.xml" or "styles.xml" ? entry.Length : 0);
                return figures;
            },
        };
        yield return new Case<Tuple<Presentation, MemoryStream>>(
            () => deck.Describe("odp.save.20MB", "save", "NFR-ODP-003"),
            () => Tuple.Create(Presentation.Load(deck.Bytes), new MemoryStream()),
            static state => state.Item1.Save(state.Item2, DocumentFormat.Odp),
            before: static state => state.Item2.SetLength(0));
        yield return new Case<Encrypted>(
            static () => Micro.Describe("odp.load.encrypted.20entries", "load", "NFR-ODP-004"),
            static () => new Encrypted(),
            static state => state.Load())
        {
            Figures = static state => state.Compare(),
        };
    }

    private static double Entry(byte[] file, Func<ZipArchiveEntry, long> measure)
    {
        using var package = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
        return package.Entries.Sum(measure);
    }

    /// <summary>A deck whose pictures make the package one of 20 entries, once in the open and once with a password.</summary>
    private sealed class Encrypted : IDisposable
    {
        private readonly SecretValue _password = SecretValue.FromChars("benchmark");
        private readonly byte[] _open;
        private readonly byte[] _encrypted;

        public Encrypted()
        {
            using Presentation presentation = CorpusGenerator.CreateEmpty(1);
            var random = new CorpusRandom(1);
            _open = CorpusGenerator.Save(presentation, DocumentFormat.Odp);
            while (Entry(_open, static _ => 1) < Entries)
            {
                Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
                TypicalSlide.Fill(
                    slide,
                    random,
                    [presentation.Images.Add(CorpusGenerator.Jpeg(random.NextUInt64(), 1632, 1224, 40)).Reference, presentation.Images.Add(CorpusGenerator.Jpeg(random.NextUInt64(), 1632, 1224, 40)).Reference],
                    new SlideContent(Table: false, Chart: false));
                _open = CorpusGenerator.Save(presentation, DocumentFormat.Odp);
            }

            presentation.Security.SetPassword(_password);
            _encrypted = CorpusGenerator.Save(presentation, DocumentFormat.Odp);
        }

        public void Load()
        {
            Load(_encrypted, _password);
        }

        public Dictionary<string, double> Compare()
        {
            double[] open = new double[Turns];
            double[] encrypted = new double[Turns];
            for (int i = 0; i < Turns; i++)
            {
                open[i] = Timing.Milliseconds(() => Load(_open, null));
                encrypted[i] = Timing.Milliseconds(Load);
            }

            double plain = Timing.Median(open);
            double secret = Timing.Median(encrypted);
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                ["openMs"] = plain,
                ["encryptedMs"] = secret,
                ["addedPercent"] = 100 * ((secret / plain) - 1),
                ["entries"] = Entry(_open, static _ => 1),
            };
        }

        public void Dispose()
        {
            _password.Dispose();
        }

        private static void Load(byte[] file, SecretValue? password)
        {
            using var presentation = Presentation.Load(file, new LoadOptions { Format = DocumentFormat.Odp, Password = password });
        }
    }
}
