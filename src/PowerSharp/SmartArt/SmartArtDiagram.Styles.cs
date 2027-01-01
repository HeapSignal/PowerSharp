// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

// Spec 18 section 3.2 fixes both overloads with an optional parameter; their first parameters are unrelated types, so no call is ambiguous.
#pragma warning disable RS0026

/// <summary>Changing the layout, colors and quick style (spec 18 section 6.2, FR-SMA-054 to FR-SMA-056).</summary>
public sealed partial class SmartArtDiagram
{
    /// <summary>Changes the layout to one of the library. No node is deleted; nodes that the layout cannot show are hidden.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the layout; the diagram is unchanged.</exception>
    public void SetLayout(SmartArtLayout layout, LayoutChangeOptions? options = null)
    {
        ChangeLayout(SmartArtLibraryEntries.Layout(options?.Library ?? SmartArtLibrary.BuiltIn, layout), options);
    }

    /// <summary>Changes the layout to a definition of the caller.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    public void SetLayout(LayoutDefinition definition, LayoutChangeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ChangeLayout(definition, options);
    }

    /// <summary>Changes the layout to the one of the built-in library that is ranked first for the nodes of the diagram (FR-SMA-262).</summary>
    /// <param name="options">How the layout is chosen; <see langword="null"/> for the defaults.</param>
    /// <returns>The recommendation that was applied.</returns>
    /// <exception cref="FeatureNotSupportedException">The library has no layout of the category; the diagram is unchanged.</exception>
    public LayoutRecommendation SetLayoutAutomatically(LayoutRecommendationOptions? options = null)
    {
        options ??= new LayoutRecommendationOptions();
        LayoutRecommendation chosen = LayoutRecommender.First(LayoutRecommender.Recommend(SmartArtLibrary.BuiltIn, LayoutRecommender.FeaturesOf(this), options), options);
        SetLayout(chosen.Layout);
        return chosen;
    }

    /// <summary>Changes the color style to one of the library. As in PowerPoint, the colors take the place of the fills, lines, effects and text colors that nodes have of their own.</summary>
    /// <param name="style">The color style.</param>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the style; the diagram is unchanged.</exception>
    public void SetColorStyle(SmartArtColorStyle style)
    {
        SetColors(SmartArtLibraryEntries.Colors(SmartArtLibrary.BuiltIn, style));
    }

    /// <summary>Changes the colors to a definition of the caller, which takes the place of the fills, lines, effects and text colors that nodes have of their own.</summary>
    /// <param name="definition">The definition.</param>
    public void SetColors(ColorsDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        using var batch = ChangeBatch.Begin(this);
        ClearFormats(with3D: false);
        ChangeDefinitions(
            (Definitions ?? SmartArtDefinitions.None).WithColors(definition),
            SmartArtStaleReason.DiagramFormatting,
            set => (set.ColorsTypeId, set.ColorsCategoryId) = (definition.UniqueId, SmartArtBuilder.CategoryOf(definition.Categories)));
    }

    /// <summary>Changes the quick style to one of the library. As in PowerPoint, it takes the place of the fills, lines, effects, 3D and text colors that nodes have of their own.</summary>
    /// <param name="style">The quick style.</param>
    /// <exception cref="FeatureNotSupportedException">The library has no definition for the style; the diagram is unchanged.</exception>
    public void SetQuickStyle(SmartArtQuickStyle style)
    {
        SetQuickStyle(SmartArtLibraryEntries.QuickStyle(SmartArtLibrary.BuiltIn, style));
    }

    /// <summary>Changes the quick style to a definition of the caller, which takes the place of the fills, lines, effects, 3D and text colors that nodes have of their own.</summary>
    /// <param name="definition">The definition.</param>
    public void SetQuickStyle(QuickStyleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        using var batch = ChangeBatch.Begin(this);
        ClearFormats(with3D: true);
        ChangeDefinitions(
            (Definitions ?? SmartArtDefinitions.None).WithQuickStyle(definition),
            SmartArtStaleReason.DiagramFormatting,
            set => (set.QuickStyleTypeId, set.QuickStyleCategoryId) = (definition.UniqueId, SmartArtBuilder.CategoryOf(definition.Categories)));
    }

    private void ChangeLayout(LayoutDefinition definition, LayoutChangeOptions? options)
    {
        using var batch = ChangeBatch.Begin(this);
        bool isOther = Definitions?.Layout?.UniqueId != definition.UniqueId;
        ChangeDefinitions(
            (Definitions ?? SmartArtDefinitions.None).WithLayout(definition),
            SmartArtStaleReason.Definition,
            set => (set.LayoutTypeId, set.LayoutCategoryId) = (definition.UniqueId, SmartArtBuilder.CategoryOf(definition.Categories)));
        if (options is { KeepNodeFormatting: false })
        {
            foreach (SmartArtPoint point in Data.Points)
            {
                SmartArtShapeFormat.Clear(point);
            }
        }

        if (isOther)
        {
            // PowerPoint starts with new presentation points, also where a name of the new layout is that of an old one: a diagram does not stay reversed, and no shape keeps its place, size or
            // angle. What nodes have of their own stays with them.
            foreach (SmartArtPoint point in Data.Points.Where(static point => point.Type == PointType.Presentation))
            {
                SmartArtShapeFormat.Clear(point);
                point.PropertySet?.LayoutVariables = null;
            }
        }

        if (RebuildPresentation())
        {
            // The layout engine looks for the sign on the presentation points.
            foreach (SmartArtPoint point in Data.Points.Where(static point => point.IsNode && point.PropertySet?.CustomPlacement?.CustomText == true).ToList())
            {
                KeepFontSize(point);
            }
        }
    }

    // Takes the formats away that the colors or the quick style give. The sizes and the style of the text, the placement and the geometry stay.
    private void ClearFormats(bool with3D)
    {
        foreach (SmartArtPoint point in Data.Points)
        {
            SmartArtShapeFormat.ClearFormats(point, with3D);
            if (point.TextBody is { } text)
            {
                foreach (Run run in text.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Where(static run => run.Properties.Fill is not null))
                {
                    run.Properties.Fill = null;
                }
            }
        }
    }

    private void ChangeDefinitions(SmartArtDefinitions definitions, SmartArtStaleReason reason, Action<PointPropertySet> name)
    {
        SmartArtPoint document = Data.Points.FirstOrDefault(static point => point.Type == PointType.Document)
            ?? throw new InvalidOperationException("The data model of the diagram has no document point.");
        using var batch = ChangeBatch.Begin(this);

        // A rollback restores the member without its setter; the index forgets which nodes the layout shows either way.
        Data.OnIndexedChanging();
        _ = ModelProperty.Set(this, ref _definitions, definitions);
        name(document.PropertySet ??= new PointPropertySet());
        MarkStale(reason);
    }
}
