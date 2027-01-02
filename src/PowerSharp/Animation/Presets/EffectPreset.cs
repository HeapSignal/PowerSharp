// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Animation;

/// <summary>Where the values of a preset come from (FR-ANI-175).</summary>
/// <param name="Source">The deck of the corpus group <c>team-authored</c>, or the section of a specification. It is empty when each option has its own; see <see cref="EffectSubtypeInfo.Source"/>.</param>
/// <param name="Application">The application that made the decks, with its build.</param>
/// <param name="Date">The day on which they were made.</param>
/// <param name="Author">Who made them.</param>
public sealed record PresetProvenance(string Source, string Application, DateOnly Date, string Author);

/// <summary>An option of a preset, for example a direction.</summary>
public sealed class EffectSubtypeInfo
{
    internal EffectSubtypeInfo(int id, AnimationVariant name, string source, bool hasTemplate)
    {
        Id = id;
        Name = name;
        Source = source;
        HasTemplate = hasTemplate;
    }

    /// <summary>Gets the number that <c>presetSubtype</c> has for it.</summary>
    public int Id { get; }

    /// <summary>Gets its name.</summary>
    public AnimationVariant Name { get; }

    /// <summary>Gets the deck of the corpus, or the section of a specification, that it is taken from.</summary>
    public string Source { get; }

    /// <summary>Gets whether an effect with this option can be created.</summary>
    public bool HasTemplate { get; }

    // The values of the variables of the template.
    internal TemplateValue[] Values { get; init; } = [];

    // Reads the options that tools/PresetCompiler wrote, one on a line: the number, the name, the source and, when the template serves it, the word template and the values. See
    // TemplateBehavior.Read for the reason.
    internal static EffectSubtypeInfo[] Read(ReadOnlySpan<byte> text)
    {
        string[] lines = Encoding.UTF8.GetString(text).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return Array.ConvertAll(lines, static line =>
        {
            string[] parts = line.Split(" | ");
            bool hasTemplate = parts.Length > 3;
            return new EffectSubtypeInfo(int.Parse(parts[0], CultureInfo.InvariantCulture), Enum.Parse<AnimationVariant>(parts[1]), string.Intern(parts[2]), hasTemplate)
            {
                Values = hasTemplate ? Array.ConvertAll(parts[4..], static value => value == "-" ? default : TemplateValue.Parse(value)) : [],
            };
        });
    }
}

/// <summary>An entry of the catalog of effects (FR-ANI-170).</summary>
public sealed class EffectPreset
{
    internal EffectPreset(EffectClass effectClass, int id, string name, string displayName, string[] aliases, AnimationPreset[] types, int defaultSubtype, TimeValue? defaultDuration, PresetProvenance provenance)
    {
        Key = new EffectPresetKey(effectClass, id, defaultSubtype);
        Name = name;
        DisplayName = displayName;
        Aliases = Array.AsReadOnly(aliases);
        Types = types;
        DefaultDuration = defaultDuration;
        Provenance = provenance;
    }

    /// <summary>Gets the key with the option that the preset has by default.</summary>
    public EffectPresetKey Key { get; }

    /// <summary>Gets the name, unique in its class, for example <c>fly</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the name for people.</summary>
    public string DisplayName { get; }

    /// <summary>Gets other names that <see cref="EffectPresets.FindByName"/> finds it by.</summary>
    public IReadOnlyList<string> Aliases { get; }

    /// <summary>Gets the options. A preset without options has one, with the number 0.</summary>
    public IReadOnlyList<EffectSubtypeInfo> Subtypes { get; internal init; } = [];

    /// <summary>Gets how long it takes by default; indefinite when it has no end, and <see langword="null"/> when that is not known.</summary>
    public TimeValue? DefaultDuration { get; }

    /// <summary>Gets what the effect consists of, or <see langword="null"/> when the catalog knows the preset by name only, so that no effect with it can be created yet.</summary>
    public PresetTemplate? Template { get; internal init; }

    /// <summary>Gets whether the effect turns, moves or sizes a 3D model, so that only a <see cref="Objects.Model3DShape"/> can have it (FR-ANI-182).</summary>
    public bool IsFor3DModel { get; internal init; }

    /// <summary>Gets where the values come from.</summary>
    public PresetProvenance Provenance { get; }

    internal AnimationPreset[] Types { get; }

    /// <summary>Gets an option by its number.</summary>
    /// <param name="subtype">The number.</param>
    /// <returns>The option, or <see langword="null"/>.</returns>
    public EffectSubtypeInfo? FindSubtype(int subtype)
    {
        return Subtypes.FirstOrDefault(info => info.Id == subtype);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return DisplayName;
    }
}
