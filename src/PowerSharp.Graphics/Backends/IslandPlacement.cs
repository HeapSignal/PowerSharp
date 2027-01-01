// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Backends;

/// <summary>An island of a page: it takes the place of a command, or of a layer with everything in it.</summary>
/// <param name="Backdrop">Whether the island holds what is below it on the page, because its content acts on that.</param>
/// <param name="Capabilities">The missing capabilities that it stands in for.</param>
internal readonly record struct PlacedIsland(bool Backdrop, BackendCapabilities Capabilities);

/// <summary>
/// Chooses which commands of a page become raster islands when some of them have no form in the output (spec 03 FR-DLS-073, FR-DLS-076).
/// </summary>
/// <remarks>
/// A layer that blends or composites acts on what is below it. Inside a group, which composites its content before the page sees it, that
/// is the content of the group and not the page, so the whole group becomes the island. A group is a layer that is isolated, that acts
/// on its backdrop itself, or that has effects.
/// </remarks>
internal sealed class IslandPlacement
{
    private readonly DisplayList _page;
    private readonly byte[] _exposures;
    private readonly Dictionary<int, PlacedIsland> _islands = [];

    private IslandPlacement(DisplayList page)
    {
        _page = page;
        _exposures = new byte[page.Resources.SubListCount];
    }

    /// <summary>Chooses the islands of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="need">Gives the missing capabilities that the command at an index of the page needs an island for; for a layer without those of its content.</param>
    /// <returns>The islands by the index of the command that they replace. An island can lie inside another one.</returns>
    public static Dictionary<int, PlacedIsland> Place(DisplayList page, Func<int, BackendCapabilities> need)
    {
        var placement = new IslandPlacement(page);
        placement.Run(need);
        return placement._islands;
    }

    private void Run(Func<int, BackendCapabilities> need)
    {
        ReadOnlySpan<Command> commands = _page.Commands;
        var layers = new Stack<Layer>();
        for (int i = 0; i < commands.Length; i++)
        {
            Command command = commands[i];
            switch (command.Opcode)
            {
                case Opcode.PushLayer:
                    layers.Push(new Layer(i, command.AsPushLayer(_page.Payloads).Parameters) { Need = need(i) });
                    break;
                case Opcode.PopLayer:
                    if (layers.TryPop(out Layer? closed))
                    {
                        Place(layers, closed.Index, closed.Need, closed.ActsOnBackdrop || (closed.Exposes && !closed.IsIsolated));
                    }

                    break;
                case Opcode.DrawList:
                    Place(layers, i, need(i), Exposes(command.AsDrawList(_page.Payloads).SubList));
                    break;
                case Opcode.DrawImage:
                    Place(layers, i, need(i), ExposesContent(command.AsDrawImage(_page.Payloads).Image));
                    break;
                case Opcode.FillPath:
                case Opcode.StrokePath:
                case Opcode.DrawGlyphRun:
                    Place(layers, i, need(i), false);
                    break;
                default:
                    break;
            }
        }
    }

    private void Place(Stack<Layer> layers, int index, BackendCapabilities need, bool actsOnBackdrop)
    {
        if (actsOnBackdrop && layers.TryPeek(out Layer? parent))
        {
            parent.Exposes = true;
            if (need != BackendCapabilities.None)
            {
                foreach (Layer layer in layers)
                {
                    if (layer.IsGroup)
                    {
                        layer.Need |= need;
                        return;
                    }
                }
            }
        }

        if (need != BackendCapabilities.None)
        {
            _islands[index] = new PlacedIsland(actsOnBackdrop, need);
        }
    }

    private static bool ActsOnBackdrop(in LayerParams layer)
    {
        return layer.Blend != BlendMode.Normal || layer.Composite != CompositeOperator.SourceOver;
    }

    // Whether a layer of a sub-list, or of one that it draws, acts on what is below the sub-list. A sub-list refers to lower IDs only.
    private bool Exposes(SubListId id)
    {
        const byte Unknown = 0;
        const byte Closed = 1;
        const byte Exposed = 2;
        if ((uint)id.Index >= (uint)_exposures.Length)
        {
            return false;
        }

        if (_exposures[id.Index] != Unknown)
        {
            return _exposures[id.Index] == Exposed;
        }

        _exposures[id.Index] = Closed;
        SubList subList = _page.Resources.SubLists[id];
        var isolated = new Stack<bool>();
        int isolatedCount = 0;
        bool exposes = false;
        foreach (Command command in subList.Commands)
        {
            if (command.Opcode == Opcode.PushLayer)
            {
                LayerParams layer = command.AsPushLayer(subList.Payloads).Parameters;
                exposes = isolatedCount == 0 && ActsOnBackdrop(layer);
                isolated.Push(layer.Isolated);
                isolatedCount += layer.Isolated ? 1 : 0;
            }
            else if (command.Opcode == Opcode.PopLayer && isolated.TryPop(out bool wasIsolated))
            {
                isolatedCount -= wasIsolated ? 1 : 0;
            }
            else if (isolatedCount == 0)
            {
                exposes = (command.Opcode == Opcode.DrawList && Exposes(command.AsDrawList(subList.Payloads).SubList))
                    || (command.Opcode == Opcode.DrawImage && ExposesContent(command.AsDrawImage(subList.Payloads).Image));
            }

            if (exposes)
            {
                _exposures[id.Index] = Exposed;
                return true;
            }
        }

        return false;
    }

    // A vector image is drawn like a sub-list, unless its effects make it a picture first.
    private bool ExposesContent(ImageId id)
    {
        return _page.Resources.Images.TryGet(id, out object image) && image is ImageResource { VectorContent: { } content, Effects.IsEmpty: true } && Exposes(content);
    }

    // A layer of the page that is open.
    private sealed class Layer(int index, LayerParams parameters)
    {
        public int Index { get; } = index;

        public bool ActsOnBackdrop { get; } = IslandPlacement.ActsOnBackdrop(parameters);

        public bool IsIsolated { get; } = parameters.Isolated;

        public bool IsGroup { get; } = parameters.Isolated || IslandPlacement.ActsOnBackdrop(parameters) || parameters.Effects is { IsEmpty: false };

        public BackendCapabilities Need { get; set; }

        public bool Exposes { get; set; }
    }
}
