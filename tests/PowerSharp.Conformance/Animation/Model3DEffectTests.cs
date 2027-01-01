// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Animation;

/// <summary>
/// The effects of 3D models in decks that PowerPoint for Microsoft 365 wrote, a slide for each direction with each intensity or amount, around both centers
/// (T20.15.07, corpus/animation/presets/New-Model3DDecks.ps1). A slide has the name of its options, for example arrive-right-moderate-viewcenter.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-ANI-182")]
[Requirement("SR-ANI-218")]
public sealed class Model3DEffectTests
{
    private static readonly Dictionary<string, AnimationVariant> s_view = new(StringComparer.Ordinal)
    {
        ["left"] = AnimationVariant.Left,
        ["right"] = AnimationVariant.Right,
        ["up"] = AnimationVariant.Up,
        ["down"] = AnimationVariant.Down,
        ["clockwise"] = AnimationVariant.Clockwise,
        ["counterclockwise"] = AnimationVariant.Counterclockwise,
    };

    private static readonly Dictionary<string, AnimationVariant> s_object = new(StringComparer.Ordinal)
    {
        ["left"] = AnimationVariant.ObjectLeft,
        ["right"] = AnimationVariant.ObjectRight,
        ["back"] = AnimationVariant.ObjectBack,
        ["front"] = AnimationVariant.ObjectFront,
        ["clockwise"] = AnimationVariant.ObjectClockwise,
        ["counterclockwise"] = AnimationVariant.ObjectCounterclockwise,
    };

    [TestMethod]
    [DataRow("arrive")]
    [DataRow("leave")]
    [DataRow("turntable")]
    [DataRow("swing")]
    [DataRow("jump")]
    public void TheTiming_RoundTrips(string deck)
    {
        byte[] package = PresetDecks.ReadAllBytes("animations-model3d-" + deck);
        using Presentation presentation = TimingParts.Load(package);

        // Slides that nobody changed keep their bytes; written again from the model they say the same.
        byte[] saved = TimingParts.Save(presentation);
        byte[] rewritten = TimingParts.Save(presentation, rewrite: true);
        SortedDictionary<string, XElement> expected = TimingParts.Read(package);
        SortedDictionary<string, XElement> actual = TimingParts.Read(rewritten);

        Assert.HasCount(presentation.Slides.Count, expected);
        foreach (string part in expected.Keys)
        {
            Assert.AreEqual(TimingText(package, part), TimingText(saved, part), part);
            PresetDecks.WithFloats(expected[part]);
            PresetDecks.WithFloats(actual[part]);
            Assert.IsTrue(XNode.DeepEquals(expected[part], actual[part]), part + ": " + PresetDecks.FirstDifference(expected[part], actual[part]));
        }
    }

    [TestMethod]
    [DataRow("arrive", AnimationPreset.Arrive, 36)]
    [DataRow("leave", AnimationPreset.Leave, 36)]
    [DataRow("turntable", AnimationPreset.Turntable, 36)]
    [DataRow("swing", AnimationPreset.Swing, 40)]
    [DataRow("jump", AnimationPreset.JumpAndTurn, 36)]
    public void EveryOption_IsReadAsItsPreset_AndCreatedAsPowerPointDoes(string deck, AnimationPreset type, int count)
    {
        byte[] package = PresetDecks.ReadAllBytes("animations-model3d-" + deck);
        using Presentation presentation = TimingParts.Load(package);
        var problems = new List<string>();
        Assert.HasCount(count, presentation.Slides);
        foreach (Slide slide in presentation.Slides)
        {
            string[] name = slide.Name!.Split('-');
            AnimationVariant option = (name[^1] == "objectcenter" ? s_object : s_view)[name[1]];
            MainSequence sequence = slide.Timing!.MainSequence;
            AnimationEffect effect = sequence.Effects.Single();
            EffectPresetKey key = EffectPresets.Resolve(type, option);
            if (effect.Preset != key || !effect.MatchesTemplate)
            {
                problems.Add(slide.Name + ": read as " + effect.Preset + (effect.MatchesTemplate ? string.Empty : ", and it does not match the template"));
            }

            // Continuous and Twice are the repeat of the effect, not options of its own.
            EffectRepeat repeat = name.Contains("continuous") ? EffectRepeat.UntilEndOfSlide : name.Contains("twice") ? EffectRepeat.Count(2) : EffectRepeat.None;
            Assert.AreEqual(repeat, effect.Timing.Repeat, slide.Name);
            (Ratio? accelerate, Ratio? decelerate, EffectTrigger trigger) = (effect.Node.Timing.Accelerate, effect.Node.Timing.Decelerate, effect.Trigger);
            var model = (Model3DShape)slide.Shapes.FindById(((ShapeTarget)effect.Target!).ShapeId)!;
            sequence.Clear();
            AnimationEffect created = sequence.AddEffect(model, key, trigger, OptionsOf(type, name[2]));

            // PowerPoint adds Turntable and Swing with a soft start and end, and takes these away when somebody chooses another direction or intensity, or more than one turn.
            (created.Node.Timing.Accelerate, created.Node.Timing.Decelerate) = (accelerate, decelerate);
            created.Timing.Repeat = repeat;
        }

        SortedDictionary<string, XElement> written = TimingParts.Read(package);
        SortedDictionary<string, XElement> saved = TimingParts.Read(TimingParts.Save(presentation));
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            string part = "ppt/slides/slide" + (i + 1) + ".xml";
            (XElement expected, XElement actual) = (written[part], saved[part]);
            foreach (XElement timing in new[] { expected, actual })
            {
                PresetDecks.WithoutIds(timing);
                PresetDecks.WithFloats(timing);
            }

            if (!XNode.DeepEquals(expected, actual))
            {
                problems.Add(presentation.Slides[i].Name + ": " + PresetDecks.FirstDifference(expected, actual));
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
    }

    // A new element inside an effect of a model, as a later PowerPoint could write it.
    [TestMethod]
    public void UnknownMarkupInAnEffect_StaysWhenAnotherOneIsAdded()
    {
        const string Unknown = "<u:more xmlns:u=\"urn:test:unknown\" degrees=\"45\"><u:part /></u:more>";
        byte[] package = Edited(PresetDecks.ReadAllBytes("animations-model3d-turntable"), "ppt/slides/slide1.xml", "</p:animRot>", Unknown + "</p:animRot>");
        using Presentation presentation = TimingParts.Load(package);
        Slide slide = presentation.Slides[0];
        Assert.AreEqual(EffectPresets.Resolve(AnimationPreset.Turntable), slide.Timing!.MainSequence.Effects.Single().Preset);
        _ = slide.Timing.MainSequence.AddEffect(slide.Shapes.Shapes.OfType<Model3DShape>().Single(), EffectPresets.Resolve(AnimationPreset.Swing), EffectTrigger.AfterPrevious);

        XElement before = TimingParts.Read(package)["ppt/slides/slide1.xml"].Descendants(TimingParts.P + "animRot").Single();
        XElement after = TimingParts.Read(TimingParts.Save(presentation))["ppt/slides/slide1.xml"].Descendants(TimingParts.P + "animRot").Single();
        Assert.IsTrue(XNode.DeepEquals(before, after), after.ToString());
        Assert.IsNotNull(after.Element(XNamespace.Get("urn:test:unknown") + "more"));
    }

    private static EffectOptions OptionsOf(AnimationPreset type, string strength)
    {
        return type switch
        {
            AnimationPreset.Turntable => new EffectOptions { Angle = Angle.FromDegrees(strength == "halfspin" ? 180 : 360) },
            AnimationPreset.JumpAndTurn => new EffectOptions { Amount = Ratio.FromPercent(strength switch { "subtle" => 50, "strong" => 200, _ => 100 }) },
            _ => new EffectOptions { Angle = Angle.FromDegrees(strength switch { "subtle" => 10, "strong" => 40, _ => 20 }) },
        };
    }

    private static string TimingText(byte[] package, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using var reader = new StreamReader(zip.GetEntry(part)!.Open());
        string text = reader.ReadToEnd();
        return text[text.IndexOf("<p:timing", StringComparison.Ordinal)..text.IndexOf("</p:timing>", StringComparison.Ordinal)];
    }

    private static byte[] Edited(byte[] package, string part, string old, string replacement)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(part)!;
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(part).Open());
            writer.Write(text.Replace(old, replacement, StringComparison.Ordinal));
        }

        return stream.ToArray();
    }
}
