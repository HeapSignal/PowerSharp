// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <content>The factory of 3D models (spec 15 FR-MED-206, IR-MED-003).</content>
public sealed partial class ShapeList
{
    // The two overloads differ in the type of the first parameter, so no call is ambiguous (IR-MED-004).
#pragma warning disable RS0026

    /// <summary>
    /// Adds a 3D model in front of the other shapes, seen from the front with the camera and the lights that PowerPoint gives a new model. The file has the model in <c>mc:AlternateContent</c> with a picture for
    /// applications that do not show 3D models: the poster, or a placeholder drawing of a cube. The renderer of
    /// <see cref="PowerSharp.Presentation.Model3DPosterRenderer"/>, when there is one, draws the model in place of the placeholder at the next save.
    /// </summary>
    /// <param name="glb">A binary glTF 2.0 file.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="poster">A picture of the model, or <see langword="null"/> for the placeholder.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The data is not a binary glTF 2.0 file.</exception>
    /// <exception cref="InvalidOperationException">The collection is not part of a presentation.</exception>
    public Model3DShape AddModel3D(Stream glb, Rect2D bounds, PictureFill? poster = null)
    {
        ArgumentNullException.ThrowIfNull(glb);
        return AddModel3D(presentation => Model3DShape.StoreModel(presentation, glb, nameof(glb)), bounds, poster);
    }

    /// <summary>Adds a 3D model from bytes in memory; see <see cref="AddModel3D(Stream, Rect2D, PictureFill?)"/>.</summary>
    /// <param name="glb">The bytes of a binary glTF 2.0 file.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="poster">A picture of the model, or <see langword="null"/> for the placeholder.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentException">The data is not a binary glTF 2.0 file.</exception>
    /// <exception cref="InvalidOperationException">The collection is not part of a presentation.</exception>
    public Model3DShape AddModel3D(ReadOnlyMemory<byte> glb, Rect2D bounds, PictureFill? poster = null)
    {
        return AddModel3D(presentation => Model3DShape.StoreModel(presentation, new MemoryStream(glb.ToArray(), writable: false), nameof(glb)), bounds, poster);
    }

#pragma warning restore RS0026

    private Model3DShape AddModel3D(Func<Presentation, BlobId> store, Rect2D bounds, PictureFill? poster)
    {
        DeclaredTransform transform = CreateFrame(bounds, null, null, nameof(bounds));
        Presentation presentation = FindPresentation() ?? throw new InvalidOperationException("The collection is not part of a presentation, so there is no store for the model.");
        BlobId model = store(presentation);
        Box3D? box;
        using (Stream content = presentation.Blobs.Get(model).OpenRead())
        {
            box = Model3DInfoReader.Read(content, out _).Bounds;
        }

        (Model3DView view, Primitives.Length viewport) = Model3DDefaults.View(box, new Size2D(bounds.Width, bounds.Height));
        bool hasPlaceholder = poster is null;
        poster ??= new PictureFill(new Blip(presentation.Images.Add(Model3DDefaults.Placeholder()).Reference), null, new StretchMode(null));
        var frame = new Model3DShape(() => model, view, Model3DDefaults.Lights) { Poster = poster, HasPlaceholder = hasPlaceholder, ViewportSize = viewport, DeclaredTransform = transform };
        return InsertNew(Count, frame, "3D Model");
    }
}
