// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Ai;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;
using PowerSharp.Conversion.Export;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Gate;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;

namespace PowerSharp.Rendering.Native.Tests.Agent;

/// <summary>A deck in a session with the tools of an agent, whose host offers a native backend.</summary>
internal sealed class ToolHost : IDisposable, IExportOutputResolver, IExportSecretResolver
{
    private const string Outline = """
        {"title":"Plan","slides":[{"kind":"title","title":"Plan 2027","subtitle":"Draft"},{"kind":"bullets","title":"Goals","bullets":[{"text":"Grow"},{"text":"Learn"}]}]}
        """;

    private readonly PresentationSession _session = new();
    private readonly IReadOnlyList<AIFunction> _tools;

    private ToolHost(IRasterBackendFactory? factory)
    {
        _tools = PowerSharpTools.Create(new ToolsetOptions
        {
            Session = _session,
            RasterBackend = factory is null ? null : new RasterBackendOptions { Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) },
            Exporter = ExportOperations.Default,
            ExportHost = new ExportHostServices(this, this),
        });
    }

    /// <summary>Gets the bytes of the last exported file.</summary>
    internal byte[] Exported { get; private set; } = [];

    internal static async Task<ToolHost> CreateAsync(IRasterBackendFactory? factory)
    {
        var host = new ToolHost(factory);
        _ = await host._session.BuildAsync(DeckOutline.FromJson(Outline));
        return host;
    }

    /// <summary>Creates a factory whose library is a stub.</summary>
    /// <param name="api">The functions, or <see langword="null"/> when there is no library.</param>
    /// <param name="negotiated">What the library says of its interface.</param>
    /// <param name="mode">The mode of the core.</param>
    internal static NativeRasterBackendFactory Factory(INativeRenderApi? api, PsStatus negotiated = PsStatus.Ok, NativeMode mode = NativeMode.Prefer)
    {
        NativeLoadResult loaded = api is not null || negotiated != PsStatus.Ok
            ? new NativeLoadResult(1, [], null)
            : new NativeLoadResult(0, [], new Diagnostic
            {
                Code = DiagnosticCode.Parse("PS2601"),
                Severity = DiagnosticSeverity.Info,
                Category = DiagnosticCategory.UnexpectedContent,
                Message = "No library here.",
            });
        var host = new NativeCoreHost(_ => loaded, () => new NativeNegotiation(negotiated, Api: api), Array.Empty<GateEntry>(), "win-x64");
        return new NativeRasterBackendFactory(host, new NativeBackendOptions(mode));
    }

    /// <summary>Calls a tool.</summary>
    /// <returns>The result as JSON and the image, if there is one.</returns>
    internal async Task<(JsonElement Json, byte[] Image)> CallAsync(string name, string arguments)
    {
        var values = new AIFunctionArguments();
        foreach (JsonProperty member in JsonElement.Parse(arguments).EnumerateObject())
        {
            values[member.Name] = member.Value;
        }

        object? result = await _tools.Single(tool => tool.Name == name).InvokeAsync(values);
        var contents = result as AIContent[];
        var json = JsonElement.Parse(result as string ?? contents!.OfType<TextContent>().Single().Text);
        Assert.IsFalse(json.TryGetProperty("error", out _), json.ToString());
        return (json, contents?.OfType<DataContent>().FirstOrDefault()?.Data.ToArray() ?? []);
    }

    /// <summary>Gets the codes of a list of diagnostics in a result.</summary>
    internal static string[] Codes(JsonElement result, string member)
    {
        return result.TryGetProperty(member, out JsonElement list) ? [.. list.EnumerateArray().Select(static item => item.GetProperty("code").GetString()!)] : [];
    }

    public void Dispose()
    {
        _session.Dispose();
    }

    public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
    {
        return ValueTask.FromResult<ExportOutputTarget?>(new Target(this));
    }

    public PowerSharp.Security.SecretValue? Resolve(string reference)
    {
        return null;
    }

    private sealed class Target(ToolHost host) : ExportOutputTarget
    {
        private readonly MemoryStream _stream = new();

        public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
        {
            return ValueTask.FromResult<Stream>(_stream);
        }

        public override ValueTask CommitAsync(CancellationToken ct)
        {
            host.Exported = _stream.ToArray();
            return ValueTask.CompletedTask;
        }
    }
}
