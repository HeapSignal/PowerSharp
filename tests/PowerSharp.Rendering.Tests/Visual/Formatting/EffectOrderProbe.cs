// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Draws the shapes of a deck with their effects composed in another order than that of spec 10 section 6.12. It exists for <see cref="EffectCompositionStudy"/> alone.</summary>
/// <remarks>
/// Neighbours that keep their order share the layers that <see cref="EffectLayerPlanner"/> gives them, so the usual order gives the usual picture; an effect that comes too early gets a layer of its own
/// inside of the others. The inner shadow and the overlay work on the fill alone as long as no effect of the whole shape comes before them.
/// </remarks>
/// <param name="orders">The names of the effects of each shape in the order in which they compose.</param>
/// <param name="effects">The effects of each shape.</param>
internal sealed class EffectOrderProbe(IReadOnlyDictionary<string, string[]> orders, IReadOnlyDictionary<string, EffectList> effects) : IElementWrapper, IElementPart
{
    /// <summary>The order of spec 10 section 6.12.</summary>
    internal static readonly string[] Usual = ["overlay", "inner", "soft", "blur", "glow", "outer", "reflection"];

    // Half of the line of the shapes.
    private const float Outset = 2;

    internal RgbaImage Render(Presentation deck, int page, int width)
    {
        foreach (VectorShape shape in VisualFixture.Shapes(deck, page).Cast<VectorShape>())
        {
            // The usual parts draw what works on the fill, in their order.
            string[] front = GetFront(shape.Name);
            shape.Format.Effects = Pick(shape.Name, front is ["inner", "overlay"] ? ["inner"] : front);
        }

        var image = new RasterOptions { Width = width };
        var builder = new SceneBuilder(SceneComponents.Default with { Effects = this, Fill = this });
        using var session = RenderSession.Create(deck, new RenderOptions { Fonts = InstalledFonts.Options, Time = new TestClock(), ChartImage = image }, null, builder);
        ScenePage scene = session.BuildPage(session.GetPages(PageSelection.AllSlides)[page - 1]);
        using RenderedImage drawn = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = session.ImageMaterializer }).Render(scene.DisplayList, image);
        return ManagedRasterVisualRenderer.Copy(drawn.Pixels);
    }

    /// <inheritdoc/>
    public void Open(ElementContext element)
    {
        if (!orders.TryGetValue(element.Shape.Name, out string[]? order))
        {
            return;
        }

        var runs = new List<List<string>>();
        foreach (string name in order.Skip(GetFront(element.Shape.Name).Length))
        {
            if (runs.Count == 0 || Array.IndexOf(Usual, runs[^1][^1]) > Array.IndexOf(Usual, name))
            {
                runs.Add([]);
            }

            runs[^1].Add(name);
        }

        EffectList[] lists = [.. runs.Select(run => EffectLayerPlanner.Plan(Pick(element.Shape.Name, run))).SelectMany(static plan => plan.Outer.Prepend(plan.Inner))];
        if (lists.Length > 0)
        {
            Push(element, lists, Outset);
        }
    }

    /// <inheritdoc/>
    public void Emit(ElementContext element)
    {
        using var layer = EmissionScope.Open(element.Builder);
        if (orders.ContainsKey(element.Shape.Name) && GetFront(element.Shape.Name) is ["inner", "overlay"])
        {
            Push(element, [Pick(element.Shape.Name, ["overlay"])], 0);
        }

        SceneComponents.Default.Fill!.Emit(element);
    }

    private static void Push(ElementContext element, EffectList[] lists, float outset)
    {
        var scope = new EffectScope(element.Page, new EffectPlacement(element.Transform, element.Size, outset), () => element.Outline.Boundary, element.Ref);
        foreach (LayerParams? layer in Enumerable.Reverse(scope.GetLayers(new EffectLayers(lists[0], lists[1..]), hasBounds: true)))
        {
            if (layer is { } visible)
            {
                element.Builder.PushLayer(visible);
            }
        }
    }

    private string[] GetFront(string shape)
    {
        return [.. orders[shape].TakeWhile(static name => name is "inner" or "overlay")];
    }

    private EffectList Pick(string shape, IReadOnlyCollection<string> names)
    {
        EffectList all = effects[shape];
        return new EffectList(
            names.Contains("blur") ? all.Blur : null,
            names.Contains("overlay") ? all.FillOverlay : null,
            names.Contains("glow") ? all.Glow : null,
            names.Contains("inner") ? all.InnerShadow : null,
            names.Contains("outer") ? all.OuterShadow : null,
            null,
            names.Contains("reflection") ? all.Reflection : null,
            names.Contains("soft") ? all.SoftEdge : null);
    }
}
