// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary>What only an extension of the renderer needs is marked for advanced use (API11, D-164, T24.20.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-004")]
public sealed class AdvancedApiTests
{
    [TestMethod]
    public void TheRenderersOfTheContributors_TheirContextAndTheMaterializer_AreAdvanced()
    {
        Type[] renderers = [.. typeof(SceneContributors).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.PropertyType).Where(static type => type.Name.EndsWith("Renderer", StringComparison.Ordinal)).Distinct()];

        Assert.HasCount(5, renderers);
        foreach (MemberInfo member in renderers.Append<MemberInfo>(typeof(SceneContext)).Append(typeof(RenderSession).GetProperty(nameof(RenderSession.ImageMaterializer))!))
        {
            Assert.AreEqual(EditorBrowsableState.Advanced, member.GetCustomAttribute<EditorBrowsableAttribute>()?.State, member.Name);
        }

        Assert.IsNull(typeof(ISceneOverlay).GetCustomAttribute<EditorBrowsableAttribute>(), "a watermark needs it");
    }
}
