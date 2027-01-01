// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The fields of spec 15 section 12.1 (FR-MED-440 to FR-MED-442): media, OLE objects, ActiveX controls, zooms, ink, 3D models, legacy
/// diagrams and camera feeds. Names, targets, labels and caption text are text of the document and go into data fields only. Nothing of an
/// embedded object is opened or run, no bytes are written, and describing creates nothing in the model.
/// </summary>
internal static class MediaObjectDescriber
{
    internal static IDeckViewContributor[] All { get; } = [new ShapeContributor(), new PageControlsContributor()];

    private static KeyValuePair<string, DeckViewValue> Member(string name, DeckViewValue value)
    {
        return new(name, value);
    }

    private static DeckViewValue Object(List<KeyValuePair<string, DeckViewValue>> members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static void Text(List<KeyValuePair<string, DeckViewValue>> members, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            members.Add(Member(name, DeckViewValue.FromText(value)));
        }
    }

    private static void Flag(List<KeyValuePair<string, DeckViewValue>> members, string name, bool value)
    {
        if (value)
        {
            members.Add(Member(name, DeckViewValue.FromBoolean(true)));
        }
    }

    private static DeckViewValue Seconds(TimeSpan value)
    {
        return DeckViewValue.FromNumber(value.TotalSeconds);
    }

    private static string CamelCase(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static DeckViewValue Token<T>(T value)
        where T : struct, Enum
    {
        return DeckViewValue.FromToken(CamelCase(value.ToString()));
    }

    private static DeckViewValue Media(MediaShape frame, bool captionText)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            Member("kind", Token(frame.MediaKind)),
        };
        switch (frame.Source)
        {
            case EmbeddedMedia embedded:
                members.Add(Member("source", DeckViewValue.FromToken("embedded")));
                Asset(members, embedded.Asset);
                break;
            case EmbeddedWave wave:
                members.Add(Member("source", DeckViewValue.FromToken("embedded")));
                Asset(members, wave.Asset);
                Text(members, "soundName", wave.Name);
                break;
            case LinkedMedia linked:
                members.Add(Member("source", DeckViewValue.FromToken("linked")));
                Text(members, "target", linked.Target.OriginalString);
                break;
            case CdAudio cd:
                members.Add(Member("source", DeckViewValue.FromToken("cd")));
                members.Add(Member("startTrack", DeckViewValue.FromInteger(cd.Range.StartTrack)));
                members.Add(Member("endTrack", DeckViewValue.FromInteger(cd.Range.EndTrack)));
                break;
            case MissingMedia missing:
                members.Add(Member("source", DeckViewValue.FromToken("missing")));
                Text(members, "target", missing.Target);
                break;
            default:
                break;
        }

        if (frame is VideoShape { Captions.Count: > 0 } video)
        {
            members.Add(Member("captions", DeckViewValue.FromArray(video.Captions.Select(track => Caption(track, captionText)))));
        }

        if (frame.Bookmarks.Count > 0)
        {
            members.Add(Member("bookmarks", DeckViewValue.FromArray(frame.Bookmarks.Select(static bookmark => DeckViewValue.FromText(bookmark.Name)))));
        }

        return Object(members);
    }

    private static void Asset(List<KeyValuePair<string, DeckViewValue>> members, MediaAsset asset)
    {
        Text(members, "contentType", asset.ContentType);
        members.Add(Member("size", DeckViewValue.FromInteger(asset.Length)));
        if (asset.Duration is { } duration)
        {
            members.Add(Member("duration", Seconds(duration)));
        }
    }

    private static DeckViewValue Caption(CaptionTrack track, bool withText)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>> { Member("label", DeckViewValue.FromText(track.Label)) };
        if (track.Language is { } language)
        {
            members.Add(Member("language", DeckViewValue.FromText(language)));
        }

        if (withText)
        {
            members.Add(Member("text", DeckViewValue.FromText(CaptionText.Get(track))));
        }

        return Object(members);
    }

    private static DeckViewValue Playback(MediaShape frame)
    {
        MediaPlayback playback = frame.Playback;
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            Member("start", Token(playback.Start)),
            Member("volume", DeckViewValue.FromNumber((double)playback.Volume.Level.Units / Ratio.UnitsPerWhole)),
            Member("muted", DeckViewValue.FromBoolean(playback.Volume.Muted)),
            Member("loop", DeckViewValue.FromBoolean(playback.Loop)),
            Member("rewind", DeckViewValue.FromBoolean(playback.Rewind)),
            Member("hideWhenNotPlaying", DeckViewValue.FromBoolean(playback.HideWhenNotPlaying)),
            Member("playAcrossSlides", DeckViewValue.FromInteger(playback.PlayAcrossSlides)),
            Member("fullScreen", DeckViewValue.FromBoolean(playback.FullScreen)),
        };
        if (frame.Trim != default)
        {
            members.Add(Member("trimStart", Seconds(frame.Trim.Start)));
            members.Add(Member("trimEnd", Seconds(frame.Trim.End)));
        }

        if (frame.Fade != default)
        {
            members.Add(Member("fadeIn", Seconds(frame.Fade.In)));
            members.Add(Member("fadeOut", Seconds(frame.Fade.Out)));
        }

        if (frame.Bookmarks.Count > 0)
        {
            members.Add(Member("bookmarks", DeckViewValue.FromArray(frame.Bookmarks.Select(static bookmark =>
                Object([Member("name", DeckViewValue.FromText(bookmark.Name)), Member("time", Seconds(bookmark.Time))])))));
        }

        Flag(members, "narration", frame.IsNarration);
        members.Add(Member("origin", Token(frame.Origin)));
        return Object(members);
    }

    private static DeckViewValue Ole(EmbeddedObjectShape ole)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        Text(members, "progId", ole.ProgId);

        // What a .ppt file says about the object (FR-PPT-238); "another kind" says nothing.
        if (OleObjectMapper.GetKind(ole) is { } kind and not PptOleObjectKind.Default)
        {
            members.Add(Member("kind", Token(kind)));
        }

        members.Add(Member("displayAsIcon", DeckViewValue.FromBoolean(ole.DisplayAsIcon)));
        if (ole.Source is EmbeddedOle embedded)
        {
            Text(members, "fileName", embedded.Data.FileName);
        }
        else if (ole.Source is LinkedOle linked)
        {
            Text(members, "target", linked.Target.OriginalString);
        }

        return Object(members);
    }

    private static DeckViewValue? OleDetails(EmbeddedObjectShape ole)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        Text(members, "objectName", ole.ObjectName);
        if (ole.Source is EmbeddedOle { Data: { } data })
        {
            members.Add(Member("dataKind", Token(data.Kind)));
            if (data.ClassId is { } classId)
            {
                members.Add(Member("classId", DeckViewValue.FromToken(classId.ToString("D"))));
            }

            Text(members, "userType", data.UserType);
            if (data.Package is { } package)
            {
                Text(members, "label", package.Label);
                Text(members, "sourcePath", package.SourcePath);
                members.Add(Member("size", DeckViewValue.FromInteger(package.DataLength)));
            }
        }
        else if (ole.Source is LinkedOle linked)
        {
            members.Add(Member("updateAutomatically", DeckViewValue.FromBoolean(linked.UpdateAutomatically)));
        }

        Flag(members, "previewStale", ole.IsPreviewStale);
        return members.Count == 0 ? null : Object(members);
    }

    private static DeckViewValue Zoom(Shape shape, DeckViewNodeBuilder builder)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        switch (shape)
        {
            case SlideZoomShape zoom:
                members.Add(Member("kind", DeckViewValue.FromToken("slide")));
                Target(members, zoom.IsStale ? null : zoom.Target, builder);
                break;
            case SectionZoomShape zoom:
                members.Add(Member("kind", DeckViewValue.FromToken("section")));
                Target(members, zoom.IsStale ? null : zoom.Target, builder);
                break;
            case SummaryZoomShape summary:
                members.Add(Member("kind", DeckViewValue.FromToken("summary")));
                members.Add(Member("items", DeckViewValue.FromArray(summary.Items.Select(item =>
                {
                    var values = new List<KeyValuePair<string, DeckViewValue>>();
                    Target(values, item.IsStale ? null : item.Target, builder);
                    Text(values, "title", item.Title);
                    Text(values, "description", item.Description);
                    return Object(values);
                }))));
                break;
            default:
                break;
        }

        return Object(members);
    }

    private static void Target(List<KeyValuePair<string, DeckViewValue>> members, object? target, DeckViewNodeBuilder builder)
    {
        if (target is not null && builder.TryGetRef(target, out ElementRef? reference))
        {
            members.Add(Member("target", DeckViewValue.FromRef(reference)));
        }
        else
        {
            members.Add(Member("targetMissing", DeckViewValue.FromBoolean(true)));
        }
    }

    private static DeckViewValue ZoomOptions(ZoomShape zoom)
    {
        return Object(
        [
            Member("imageKind", Token(zoom.ImageKind)),
            Member("returnToParent", DeckViewValue.FromBoolean(zoom.ReturnToParent)),
            Member("showBackground", DeckViewValue.FromBoolean(zoom.ShowBackground)),
            Member("transitionDuration", Seconds(zoom.TransitionDuration)),
        ]);
    }

    private static DeckViewValue ZoomOptions(SummaryZoomShape summary)
    {
        return Object(
        [
            Member("layout", Token(summary.Layout)),
            Member("items", DeckViewValue.FromArray(summary.Items.Select(static item => Object(
            [
                Member("imageKind", Token(item.ImageKind)),
                Member("returnToParent", DeckViewValue.FromBoolean(item.ReturnToParent)),
                Member("showBackground", DeckViewValue.FromBoolean(item.ShowBackground)),
                Member("transitionDuration", Seconds(item.TransitionDuration)),
            ])))),
        ]);
    }

    // The images of the items, by the index that setZoomOptions takes; an item without an image is left out.
    private static DeckViewValue? ZoomImages(SummaryZoomShape summary)
    {
        var images = new List<DeckViewValue>();
        for (int i = 0; i < summary.Items.Count; i++)
        {
            if (summary.Items[i].Image?.Blip.Image is { IsDefault: false } used && summary.Presentation?.ImagesOrNull?.FindForUse(used) is { } found)
            {
                images.Add(Object([Member("item", DeckViewValue.FromInteger(i)), Member("image", DeckViewValue.FromToken(found.Ref))]));
            }
        }

        return images.Count == 0 ? null : DeckViewValue.FromArray(images);
    }

    private static DeckViewValue Ink(InkShape ink)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            Member("traces", DeckViewValue.FromInteger(ink.Traces.Count)),
            Member("colors", DeckViewValue.FromArray(ink.Brushes.Select(static brush => ColorText.Describe(brush.Color)).Distinct(StringComparer.Ordinal)
                .Select(static color => DeckViewValue.FromText(color)))),
        };
        Flag(members, "highlighter", ink.Brushes.Any(static brush => brush.IsHighlighter));
        return Object(members);
    }

    private static DeckViewValue Brushes(InkShape ink)
    {
        return DeckViewValue.FromArray(ink.Brushes.Select(static brush => Object(
        [
            Member("color", DeckViewValue.FromText(ColorText.Describe(brush.Color))),
            Member("width", TextStyleViewBuilder.PointsOf(brush.Width)),
            Member("height", TextStyleViewBuilder.PointsOf(brush.Height)),
            Member("tip", Token(brush.Tip)),
            Member("transparency", DeckViewValue.FromNumber(brush.Transparency.Units * 100.0 / Ratio.UnitsPerWhole)),
            Member("effect", Token(brush.Effect)),
        ])));
    }

    private static DeckViewValue Model(Model3DShape frame)
    {
        Model3DInfo info = frame.Info;
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        Text(members, "generator", info.Generator);
        members.Add(Member("meshes", DeckViewValue.FromInteger(info.Meshes)));
        if (info.Bounds is { } box)
        {
            members.Add(Member("size", DeckViewValue.FromArray(
                DeckViewValue.FromNumber(box.MaxX - box.MinX), DeckViewValue.FromNumber(box.MaxY - box.MinY), DeckViewValue.FromNumber(box.MaxZ - box.MinZ))));
        }

        return Object(members);
    }

    private static DeckViewValue ModelView(Model3DShape frame)
    {
        Model3DView view = frame.View;
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            Member("cameraPosition", Point(view.CameraPosition.X.Emu, view.CameraPosition.Y.Emu, view.CameraPosition.Z.Emu)),
            Member("lookAt", Point(view.LookAt.X.Emu, view.LookAt.Y.Emu, view.LookAt.Z.Emu)),
            Member("up", Point(view.CameraUp.Dx.Emu, view.CameraUp.Dy.Emu, view.CameraUp.Dz.Emu)),
            Member("rotation", Point(view.ModelRotation.Latitude.Degrees, view.ModelRotation.Longitude.Degrees, view.ModelRotation.Revolution.Degrees)),
            Member("scale", view.ModelScale.X == view.ModelScale.Y && view.ModelScale.Y == view.ModelScale.Z
                ? DeckViewValue.FromNumber(view.ModelScale.X)
                : Point(view.ModelScale.X, view.ModelScale.Y, view.ModelScale.Z)),
        };
        if (view.FieldOfView is { } field)
        {
            members.Add(Member("fieldOfView", DeckViewValue.FromNumber(field.Degrees)));
        }

        Flag(members, "posterStale", frame.IsPosterStale);
        return Object(members);
    }

    private static DeckViewValue Point(double x, double y, double z)
    {
        return Object([Member("x", DeckViewValue.FromNumber(x)), Member("y", DeckViewValue.FromNumber(y)), Member("z", DeckViewValue.FromNumber(z))]);
    }

    private sealed class ShapeContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_media = new("media", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_ole = new("ole", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_zoom = new("zoom", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_ink = new("ink", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_model = new("model3d", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_diagram = new("diagram", DetailLevel.Content);
        private static readonly DeckViewField s_cameraFeed = new("cameraFeed", DetailLevel.Content);
        private static readonly DeckViewField s_poster = new("posterImage", DetailLevel.Style);
        private static readonly DeckViewField s_preview = new("previewImage", DetailLevel.Style);
        private static readonly DeckViewField s_zoomImage = new("zoomImage", DetailLevel.Style);
        private static readonly DeckViewField s_zoomImages = new("zoomImages", DetailLevel.Style);
        private static readonly DeckViewField s_playback = new("mediaPlayback", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_oleDetails = new("oleDetails", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_zoomOptions = new("zoomOptions", DetailLevel.Full);
        private static readonly DeckViewField s_brushes = new("inkBrushes", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_modelView = new("modelView", DetailLevel.Full);

        public override IReadOnlyList<DeckViewField> Fields { get; } =
        [
            s_media, s_ole, s_zoom, s_ink, s_model, s_diagram, s_cameraFeed, s_poster, s_preview, s_zoomImage, s_zoomImages, s_playback, s_oleDetails, s_zoomOptions, s_brushes,
            s_modelView,
        ];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            switch (node)
            {
                case MediaShape media:
                    Set(builder, s_media, () => Media(media, builder.Options.IncludeNotes));
                    Image(builder, s_poster, media, media.Image);
                    Set(builder, s_playback, () => Playback(media));
                    break;
                case EmbeddedObjectShape ole:
                    Set(builder, s_ole, () => Ole(ole));
                    Image(builder, s_preview, ole, ole.Preview?.Blip.Image);
                    if (builder.Includes(s_oleDetails) && OleDetails(ole) is { } details)
                    {
                        _ = builder.Set(s_oleDetails, details);
                    }

                    break;
                case ZoomShape zoom:
                    Set(builder, s_zoom, () => Zoom(zoom, builder));
                    Image(builder, s_zoomImage, zoom, zoom.Image?.Blip.Image);
                    Set(builder, s_zoomOptions, () => ZoomOptions(zoom));
                    break;
                case SummaryZoomShape summary:
                    Set(builder, s_zoom, () => Zoom(summary, builder));
                    if (builder.Includes(s_zoomImages) && ZoomImages(summary) is { } images)
                    {
                        _ = builder.Set(s_zoomImages, images);
                    }

                    Set(builder, s_zoomOptions, () => ZoomOptions(summary));
                    break;
                case InkShape ink:
                    Set(builder, s_ink, () => Ink(ink));
                    Set(builder, s_brushes, () => Brushes(ink));
                    break;
                case Model3DShape model:
                    Set(builder, s_model, () => Model(model));
                    Image(builder, s_poster, model, model.Poster?.Blip.Image);
                    Set(builder, s_modelView, () => ModelView(model));
                    break;
                case LegacyDiagramShape diagram:
                    Set(builder, s_diagram, () => Object([Member("kind", Token(diagram.DiagramKind))]));
                    break;
                case CameraFeedShape:
                    Set(builder, s_cameraFeed, static () => DeckViewValue.FromBoolean(true));
                    break;
                default:
                    break;
            }
        }

        private static void Set(DeckViewNodeBuilder builder, DeckViewField field, Func<DeckViewValue> value)
        {
            if (builder.Includes(field))
            {
                _ = builder.Set(field, value());
            }
        }

        private static void Image(DeckViewNodeBuilder builder, DeckViewField field, Shape shape, ImageReference? image)
        {
            if (builder.Includes(field) && image is { IsDefault: false } used && shape.Presentation?.ImagesOrNull?.FindForUse(used) is { } found)
            {
                _ = builder.Set(field, DeckViewValue.FromToken(found.Ref));
            }
        }
    }

    // The controls of a page are not shapes of its tree.
    private sealed class PageControlsContributor : DeckViewContributor<SlideBase>
    {
        private static readonly DeckViewField s_controls = new("controls", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_properties = new("controlProperties", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_controls, s_properties];

        protected override void ContributeCore(SlideBase node, DeckViewNodeBuilder builder)
        {
            if (node.ControlsOrNull is not { Count: > 0 } controls)
            {
                return;
            }

            if (builder.Includes(s_controls))
            {
                _ = builder.Set(s_controls, DeckViewValue.FromArray(controls.Select((control, index) => Object(
                [
                    Member("ref", DeckViewValue.FromRef(builder.Ref.Append(RefStep.WithId(RefStepKind.Control, (uint)index + 1)))),
                    Member("name", DeckViewValue.FromText(control.Name)),
                    Member("classId", DeckViewValue.FromToken(control.ClassId.ToString("D"))),
                ]))));
            }

            if (builder.Includes(s_properties))
            {
                _ = builder.Set(s_properties, DeckViewValue.FromArray(controls.Select(static control =>
                    DeckViewValue.FromArray(control.Properties.Select(static property =>
                        Object([Member("name", DeckViewValue.FromText(property.Name)), Member("value", DeckViewValue.FromText(property.Value))]))))));
            }
        }
    }
}
