// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media.Captions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-060")]
[Requirement("FR-MED-067")]
public sealed class CaptionTrackListTests
{
    private const string Vtt = "WEBVTT\n\n00:00.000 --> 00:01.000\n<i>Hi</i>\n";

    private static MemoryStream Stream(string text)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(text));
    }

    private static CaptionTrackList Captions()
    {
        return new VideoShape(new LinkedMedia(new Uri("v.mp4", UriKind.Relative))).Captions;
    }

    [TestMethod]
    public void AddWebVtt_KeepsBytesLabelLanguageAndText()
    {
        CaptionTrackList captions = Captions();

        CaptionTrack first = captions.AddWebVtt(Stream(Vtt), "English", "en-US");
        CaptionTrack second = captions.AddSrt(Stream("1\n00:00:00,000 --> 00:00:01,000\nHallo\n"), "Deutsch");

        Assert.HasCount(2, captions);
        Assert.AreNotEqual(first.Id, second.Id);
        Assert.AreEqual(BlobId.Compute(Encoding.UTF8.GetBytes(Vtt)), first.Data);
        Assert.AreEqual(Vtt, new StreamReader(first.OpenRead()).ReadToEnd());
        Assert.AreEqual(("English", "en-US"), (first.Label, first.Language));
        Assert.AreEqual("Hi", first.GetPlainText());
        Assert.AreEqual("Hallo", second.GetPlainText());
        Assert.AreEqual(first.Id, Captions().AddWebVtt(Stream(Vtt), "English", "en-US").Id);
    }

    [TestMethod]
    public void AddWebVtt_InvalidFileOrLanguage_Throws()
    {
        CaptionTrackList captions = Captions();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => captions.AddWebVtt(Stream("WEBVTT\n\nbad\n"), "x"));
        Assert.Contains("Line 3", error.Message);
        _ = Assert.ThrowsExactly<ArgumentException>(() => captions.AddWebVtt(Stream(Vtt), "x", "not a tag"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => captions.AddWebVtt(Stream(Vtt), string.Empty));
        Assert.HasCount(0, captions);
    }

    [TestMethod]
    public void Remove_DropsTheTrack_AndRefusesAForeignOne()
    {
        CaptionTrackList captions = Captions();
        CaptionTrack track = captions.AddWebVtt(Stream(Vtt), "x");

        captions.Remove(track);

        Assert.HasCount(0, captions);
        _ = Assert.ThrowsExactly<ArgumentException>(() => captions.Remove(track));
    }

    [TestMethod]
    public void CloneOfTheFrame_CopiesTheTracks()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        MediaAsset asset = presentation.Media.Add(new byte[] { 1, 2, 3 }, "video/mp4");
        var frame = new VideoShape(new EmbeddedMedia(asset));
        _ = frame.Captions.AddWebVtt(Stream(Vtt), "English", "en");

        var copy = (VideoShape)((PowerSharp.Shapes.IDetachedCopy)frame).CopyContent();

        Assert.AreEqual(frame.Captions[0].Data, copy.Captions.Single().Data);
        Assert.AreEqual("English", copy.Captions[0].Label);
    }

    [TestMethod]
    public void BytesInMemory_GiveTheTracksOfAStream()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        VideoShape video = presentation.Slides[0].Shapes.Shapes.AddVideo(new byte[] { 1 }, new Rect2D(Length.Zero, Length.Zero, new Length(1), new Length(1)), "video/mp4");
        byte[] vtt = "WEBVTT\n\n00:01.000 --> 00:02.000\nHello\n"u8.ToArray();
        byte[] srt = "1\n00:00:01,000 --> 00:00:02,000\nHello\n"u8.ToArray();

        CaptionTrack first = video.Captions.AddWebVtt(vtt, "A", "en");
        CaptionTrack second = video.Captions.AddSrt(srt, "B");

        Assert.AreEqual("A,B", string.Join(',', video.Captions.Select(static track => track.Label)));
        Assert.AreEqual("en", first.Language);
        Assert.IsNull(second.Language);
        _ = Assert.ThrowsExactly<ArgumentException>(() => video.Captions.AddWebVtt(srt, "C"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => video.Captions.AddWebVtt(vtt, "a\u0001"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => first.Label = "a\u0001");
    }
}
