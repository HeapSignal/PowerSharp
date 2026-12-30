// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Benchmarks.Native;

/// <summary>A page and a surface of its size, to call the drawing step of an engine without the rest of the pipeline.</summary>
internal sealed class NativePage : IDisposable
{
    private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
    private readonly IRasterEngine _engine;
    private readonly IRasterSurface _surface;
    private readonly RasterDrawParameters _parameters;
    private readonly DisplayList _page;

    /// <param name="engine">Draws the page. It is disposed with the page.</param>
    /// <param name="page">The commands.</param>
    /// <param name="width">The width in points and pixels.</param>
    /// <param name="height">The height in points and pixels.</param>
    public NativePage(IRasterEngine engine, DisplayList page, int width, int height)
    {
        _engine = engine;
        _page = page;
        _surface = engine.RentSurface(width, height, _budget);
        _parameters = new RasterDrawParameters { Budget = _budget };
    }

    /// <summary>A page without a command.</summary>
    public static DisplayList Empty(int width, int height)
    {
        return new DisplayListBuilder(new SizeF(width, height)).Build();
    }

    /// <summary>A page that one opaque rectangle covers.</summary>
    public static DisplayList Filled(int width, int height)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height));
        builder.FillPath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(width, 0f)).LineTo(new Vector2(width, height)).LineTo(new Vector2(0f, height)).Close().ToPath()),
            builder.AddPaint(new SolidPaint(new ColorF(0f, 0.2f, 0.6f, 1f))),
            FillRule.NonZero);
        return builder.Build();
    }

    /// <summary>Fills the surface as the pipeline does before it draws a page.</summary>
    public void Begin()
    {
        ((IFillableSurface)_surface).Fill(uint.MaxValue);
    }

    public void Draw()
    {
        _engine.Draw(_page, _surface, _parameters, CancellationToken.None);
    }

    public void Dispose()
    {
        _surface.Dispose();
        _engine.Dispose();
        _budget.Dispose();
    }
}
