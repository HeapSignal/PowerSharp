// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <content>The effects of 3D models (RR-ANI-016).</content>
internal sealed partial class AnimatedSceneBuilder
{
    // The names that PowerPoint 16.0 (build 20729) writes for Arrive, Turntable, Swing, Jump and Turn, and Leave. A jump around the center of the view has the names with view. The turns of the model are left out: only its picture is drawn.
    private const string ModelPrefix = "3d.";
    private const string ScaleX = "3d.object.scale.x";
    private const string ScaleY = "3d.object.scale.y";
    private const string ViewScaleX = "3d.view.scale.x";
    private const string ViewScaleY = "3d.view.scale.y";

    /// <summary>Reports every running effect that turns a 3D model once: the picture of the frame does not turn.</summary>
    internal void ReportModelEffects(ElementContext element, TargetAnimationState? state)
    {
        if (element.Shape.Kind != ShapeKind.Model3D || state?.OtherAttributes.Keys.Any(static name => name.StartsWith(ModelPrefix, StringComparison.OrdinalIgnoreCase)) != true)
        {
            return;
        }

        bool isReported = false;
        foreach (RunningEffect effect in _overrides.RunningEffects.Where(effect => effect.ShapeId == element.Shape.Id))
        {
            Report(effect.Effect?.ToString() ?? string.Create(CultureInfo.InvariantCulture, $"{element.Ref} {effect.TimeNodeId}"));
        }

        if (!isReported)
        {
            // An effect that is over holds its last values.
            Report(element.Ref);
        }

        void Report(string subject)
        {
            isReported = true;
            _page.ReportOnce(DiagnosticDescriptors.ThreeDModelOrInkEffect, subject, element.Ref);
        }
    }

    // Arrive and Leave change the size of the model, from and to 80 %. Jump and Turn squeezes it as it lands.
    private static (double ScaleX, double ScaleY) GetModelScale(AnimatedState state)
    {
        return state.OtherAttributes.Count == 0 ? (1, 1) : (Get(ScaleX) * Get(ViewScaleX), Get(ScaleY) * Get(ViewScaleY));

        double Get(string name)
        {
            return state.OtherAttributes.TryGetValue(name, out AnimatedValue value) && value.Number is { } number && double.IsFinite(number) ? number : 1;
        }
    }
}
