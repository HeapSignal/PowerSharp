// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Http;

namespace PowerSharp.AgentServer.Api;

/// <summary>The threads of a workspace. Their messages come from runs only: no endpoint takes one.</summary>
internal sealed class ThreadEndpoints(IThreadCatalog threads, IArtifactCatalog files)
{
    internal static void Map(IEndpointRouteBuilder api, ApiServices services)
    {
        var endpoints = new ThreadEndpoints(services.Host.Threads, services.Host.Artifacts);
        _ = api.MapGet("/workspaces/{id}/threads", (RequestDelegate)endpoints.ListAsync).WithRules(new EndpointRules());
        _ = api.MapPost("/workspaces/{id}/threads", (RequestDelegate)endpoints.CreateAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Write, Effect = DeckEffect.Surroundings });
        _ = api.MapGet("/workspaces/{id}/threads/{threadId}", (RequestDelegate)endpoints.GetAsync).WithRules(new EndpointRules());
        _ = api.MapDelete("/workspaces/{id}/threads/{threadId}", (RequestDelegate)endpoints.DeleteAsync)
            .WithRules(new EndpointRules { Access = AccessGroups.Write, Effect = DeckEffect.Surroundings });
    }

    private async Task ListAsync(HttpContext context)
    {
        IReadOnlyList<ThreadInfo> list = await threads.ListAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), context.RequestAborted);
        await ApiServices.WriteAsync(context, StatusCodes.Status200OK, new ThreadList([.. list.Select(ThreadResource.Of)]), ApiJsonContext.Default.ThreadList);
    }

    private async Task CreateAsync(HttpContext context)
    {
        ThreadInfo info = await threads.CreateAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), cancellationToken: context.RequestAborted);
        await ApiServices.CreatedAsync(
            context, "/api/v1/workspaces/" + info.WorkspaceId + "/threads/" + info.Id, ThreadResource.Of(info), ApiJsonContext.Default.ThreadResource);
    }

    private async Task GetAsync(HttpContext context)
    {
        Principal principal = ApiServices.PrincipalOf(context);
        string workspace = ApiServices.WorkspaceOf(context);
        AgentThread thread = await threads.GetAsync(principal, workspace, ApiServices.RouteText(context, "threadId"), context.RequestAborted);
        var named = new HashSet<string>(thread.Messages.OfType<UserMessage>().SelectMany(static message => message.Uploads), StringComparer.Ordinal);
        ThreadFileResource[] names = named.Count == 0
            ? []
            : [.. (await files.ListUploadsAsync(principal, workspace, context.RequestAborted)).Where(file => named.Contains(file.Id)).Select(static file => new ThreadFileResource(file.Id, file.Name))];
        await ApiServices.WriteAsync(
            context, StatusCodes.Status200OK, new ThreadContent(ThreadResource.Of(thread.Info), thread.Messages, names), ApiJsonContext.Default.ThreadContent);
    }

    private async Task DeleteAsync(HttpContext context)
    {
        await threads.DeleteAsync(ApiServices.PrincipalOf(context), ApiServices.WorkspaceOf(context), ApiServices.RouteText(context, "threadId"), context.RequestAborted);
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
