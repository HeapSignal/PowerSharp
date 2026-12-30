// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Smoke.Scenarios.Steps;

namespace PowerSharp.Smoke.Scenarios;

/// <content>The steps. They are apart from the runner, which PowerSharp.Rendering.Native.Smoke uses with steps of its own.</content>
public sealed partial class SmokeScenario
{
    /// <summary>Creates the scenario of the current milestone: the <c>assemblies</c>, <c>create</c>, <c>units</c>, <c>operations</c>, <c>pptx</c>, <c>imaging</c>, <c>load</c>, <c>edit</c>, <c>save</c>, <c>reload</c>, <c>render</c>, <c>scene</c> and <c>pdf</c> steps, those of <see cref="AgentSteps"/>, and <c>parallel</c>; later steps are appended here.</summary>
    /// <param name="withNativeCore">Whether the host has the native core, so that the step <c>native-render</c> (T26.17.05) runs at the end.</param>
    /// <returns>The default scenario.</returns>
    public static SmokeScenario CreateDefault(bool withNativeCore = false)
    {
        var deck = new DocumentState();
        return new SmokeScenario(
        [
            AssembliesStep.Create(), .. CoreSteps.CreateAll(), OperationSteps.Create(), PptxSteps.Create(), ImagingStep.Create(), .. DocumentSteps.CreateAll(deck), RenderSteps.Create(deck),
            SceneSteps.Create(deck), PdfSteps.Create(deck), .. AgentSteps.CreateAll(), ParallelStep.Create(),
            .. withNativeCore ? [NativeRenderStep.Create(deck, NativeCoreUse.Needed)] : Array.Empty<SmokeStep>(),
        ]);
    }
}
