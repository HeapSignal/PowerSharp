// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.DocsSite;

// SmartArt and ink.
internal static partial class OperationsWriter
{
    private sealed partial class Batch
    {
        private JsonObject MakerOf(DiagramShape frame)
        {
            SmartArtDiagram diagram = frame.Diagram;
            JsonObject op = Common(frame, ("op", "addSmartArt"), ("target", ""), ("as", ""), ("layout", diagram.Layout.ToString()));
            Append(
                op, ("nodes", diagram.Nodes.Select(NodeOf)), ("colorStyle", diagram.ColorStyle is { } color && color != SmartArtColorStyle.ColoredFillAccent1 ? color.ToString() : null),
                ("quickStyle", diagram.QuickStyle is { } quick && quick != SmartArtQuickStyle.SimpleFill ? quick.ToString() : null), ("reversed", diagram.IsReversed ? true : null));
            return op;

            static JsonNode? NodeOf(SmartArtItem node)
            {
                return Obj(
                    ("text", PlainOf(node.Text) ?? ""), ("isAssistant", node.IsAssistant ? true : null), ("children", node.Children.Count == 0 ? null : node.Children.Select(NodeOf)));
            }
        }

        private void AddSmartArtLook(DiagramShape frame, DiagramShape own, string target, Entry entry)
        {
            IReadOnlyList<SmartArtItem> nodes = frame.Diagram.GetAllNodes(), made = own.Diagram.GetAllNodes();
            var texts = new List<(TextBody, TextBody, string)>();
            // The keys of the nodes are the same each time only because the workbench makes its decks so.
            for (int i = 0; i < Math.Min(nodes.Count, made.Count); i++)
            {
                string at = Say($"{target}/node:{made[i].Key.Value}");
                texts.Add((nodes[i].Text, made[i].Text, at));
                if (nodes[i].Picture?.Image is { } picture && deck.Images.Find(picture.Id) is { } image)
                {
                    entry.Own.Add(Obj(("op", "setSmartArtNodePicture"), ("target", at), ("image", Obj(("image", image.Ref)))));
                }

                if (nodes[i].BranchStyle is { } branch && branch != made[i].BranchStyle)
                {
                    entry.Own.Add(Obj(("op", "setOrgChartBranch"), ("target", at), ("style", Camel(branch))));
                }

                foreach (SmartArtShapeFormat shape in nodes[i].Format.Shapes)
                {
                    JsonObject look = Obj(("fill", shape.Fill is { } fill ? FillOf(fill) : null), ("line", shape.Line is { } line ? LineOf(line, null) : null), ("effects", shape.Effects is { } effects ? EffectsOf(effects) : null));
                    if (look.Count > 0)
                    {
                        AddOwn(entry, Obj(("op", "setSmartArtNodeFormat"), ("target", at), ("shape", shape.PresentationName == nodes[i].Format.Primary.PresentationName ? null : shape.PresentationName)), look);
                    }

                    if (shape.Shape3D is not null || shape.Scene3D is not null)
                    {
                        Miss("the 3D of a node (setSmartArtNodeFormat has none)");
                    }
                }
            }

            SmartArtBackground background = frame.Diagram.Background;
            AddOwn(entry, Obj(("op", "setSmartArtBackground"), ("target", target)), Obj(
                ("fill", background.Fill is { } ground ? FillOf(ground) : null), ("line", background.Line is { } edge ? LineOf(edge, null) : null), ("effects", background.Effects is { } glow ? EffectsOf(glow) : null)));
            AddTexts(texts, entry);
        }

        private JsonObject? MakerOf(MediaShape media)
        {
            JsonObject? source = media.Source switch
            {
                EmbeddedMedia own => Obj(("dataUri", $"data:{own.Asset.ContentType};base64,{DataOf(own.Asset)}")),
                LinkedMedia link => Obj(("link", link.Target.ToString())),
                _ => null,
            };
            if (source is null)
            {
                Miss("a sound or a film of another kind than a file (addMedia has only files and links)");
                return null;
            }

            JsonObject op = Common(media, ("op", "addMedia"), ("parent", ""), ("kind", Camel(media.MediaKind)), ("as", ""), ("source", source));
            MediaPlayback play = media.Playback, usual = MediaPlayback.Default;
            JsonObject playback = Obj(
                ("start", play.Start == usual.Start ? null : Camel(play.Start)), ("volume", play.Volume == usual.Volume ? null : play.Volume.Muted ? "mute" : Part(play.Volume.Level)), ("loop", play.Loop ? true : null), ("rewind", play.Rewind ? true : null),
                ("hideWhenNotPlaying", play.HideWhenNotPlaying ? true : null), ("playAcrossSlides", play.PlayAcrossSlides == usual.PlayAcrossSlides ? null : play.PlayAcrossSlides), ("fullScreen", play.FullScreen ? true : null));
            JsonObject trim = Obj(("start", Time(media.Trim.Start)), ("end", Time(media.Trim.End))), fade = Obj(("in", Time(media.Fade.In)), ("out", Time(media.Fade.Out)));
            Append(op, ("playback", playback.Count == 0 ? null : playback), ("trim", trim.Count == 0 ? null : trim), ("fade", fade.Count == 0 ? null : fade));
            return op;

            static string DataOf(MediaAsset asset)
            {
                using Stream stream = asset.OpenRead();
                byte[] data = new byte[asset.Length];
                stream.ReadExactly(data);
                return Convert.ToBase64String(data);
            }

            static JsonNode? Time(TimeSpan time)
            {
                return time == TimeSpan.Zero ? null : (long)time.TotalMilliseconds;
            }
        }

        private static JsonObject MakerOf(InkShape ink)
        {
            JsonNode?[] brushes = [.. ink.Traces.Select(static t => (JsonNode?)BrushOf(t.Brush))];
            return Obj(
                ("op", "addInk"), ("parent", ""), ("as", ""), ("units", "px"),
                ("traces", ink.Traces.Select((t, i) => (JsonNode?)Obj(("brush", brushes[i]), ("points", t.Points.Select(static p => PointOf(p)))))));

            static JsonNode? PointOf(InkPoint point)
            {
                var place = new JsonArray(Math.Round(point.X.ToPixels(), 2), Math.Round(point.Y.ToPixels(), 2));
                if (point.Pressure is { } pressure)
                {
                    place.Add(Math.Round(pressure / 32767.0, 3));
                }

                return place;
            }

            static JsonObject BrushOf(InkPen brush)
            {
                return Obj(
                    ("color", ColorOf(brush.Color)), ("width", Size(brush.Width)), ("height", brush.Height == brush.Width ? null : Size(brush.Height)), ("tip", brush.Tip == InkTip.Ellipse ? null : Camel(brush.Tip)),
                    ("transparency", brush.Transparency == Ratio.Zero ? null : Part(brush.Transparency)), ("highlighter", brush.IsHighlighter ? true : null), ("effect", brush.Effect == InkEffect.None ? null : Camel(brush.Effect)));
            }
        }
    }
}
