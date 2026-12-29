// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.Serialization;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>The JSON form of <see cref="TiffExportOptions"/> (FR-RAS-400). A member that is missing keeps its default, and members with their default are not written.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class TiffOptionsContract
{
    private static readonly TiffExportOptions s_defaults = new();

    public RasterOptionsContract? Raster { get; set; }

    public RenderOptionsContract? Render { get; set; }

    public EnumText<TiffOutputCompression>? Compression { get; set; }

    public RasterPixelFormat? PixelFormat { get; set; }

    public EnumText<BlackWhiteConversion>? BlackWhite { get; set; }

    public bool? WritePageNames { get; set; }

    internal static TiffOptionsContract From(TiffExportOptions options)
    {
        return new TiffOptionsContract
        {
            Raster = options.Raster with { BackendOptions = null } == s_defaults.Raster ? null : RasterOptionsContract.From(options.Raster, s_defaults.Raster),
            Render = RenderOptionsContract.From(options.Render),
            Compression = ContractValues.Set(options.Compression, s_defaults.Compression),
            PixelFormat = ContractValues.Set(options.PixelFormat, s_defaults.PixelFormat),
            BlackWhite = ContractValues.Set(options.BlackWhite, s_defaults.BlackWhite),
            WritePageNames = ContractValues.Set(options.WritePageNames, s_defaults.WritePageNames),
        };
    }

    internal TiffExportOptions ToOptions()
    {
        return new TiffExportOptions
        {
            Raster = Raster?.ToOptions(s_defaults.Raster) ?? s_defaults.Raster,
            Render = Render?.ToOptions() ?? s_defaults.Render,
            Compression = Compression ?? s_defaults.Compression,
            PixelFormat = PixelFormat ?? s_defaults.PixelFormat,
            BlackWhite = BlackWhite ?? s_defaults.BlackWhite,
            WritePageNames = WritePageNames ?? s_defaults.WritePageNames,
        };
    }
}
