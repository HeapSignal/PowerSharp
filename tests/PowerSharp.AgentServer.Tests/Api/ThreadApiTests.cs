// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
public sealed class ThreadApiTests
{
    [TestMethod]
    public async Task Thread_CreateRunReadDelete()
    {
        await using TestServer server = await TestServer.StartAsync(new ChatScript().Respond("Hello.").CreateClient());
        string workspace = await server.CreateWorkspaceAsync();
        string threads = "/api/v1/workspaces/" + workspace + "/threads";
        string thread = await server.CreateThreadAsync(workspace);
        using (HttpResponseMessage run = await server.StartRunAsync(thread))
        {
            _ = await run.Content.ReadAsStringAsync();
        }

        Assert.AreEqual(2, (await server.CallAsync(HttpMethod.Get, threads)).GetProperty("threads").EnumerateArray().Single().GetProperty("messageCount").GetInt32());
        JsonElement messages = (await server.CallAsync(HttpMethod.Get, threads + "/" + thread)).GetProperty("messages");
        Assert.AreEqual("user", messages[0].GetProperty("role").GetString());
        Assert.AreEqual("Go on.", messages[0].GetProperty("text").GetString());
        Assert.AreEqual("assistant", messages[1].GetProperty("role").GetString());
        Assert.AreEqual("Hello.", messages[1].GetProperty("text").GetString());

        using HttpResponseMessage deleted = await server.SendAsync(HttpMethod.Delete, threads + "/" + thread);
        Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode);
        using HttpResponseMessage gone = await server.SendAsync(HttpMethod.Get, threads + "/" + thread);
        _ = await TestServer.ProblemAsync(gone, HttpStatusCode.NotFound, "PSA4101");
    }

    [TestMethod]
    public async Task Thread_NamesTheFilesOfItsMessages()
    {
        await using TestServer server = await TestServer.StartAsync(new ChatScript().Respond("Read.").CreateClient());
        string workspace = await server.CreateWorkspaceAsync();
        string path = "/api/v1/workspaces/" + workspace;
        var ids = new List<string>();
        foreach (string name in new[] { "sent.txt", "not sent.txt" })
        {
            using HttpResponseMessage upload = await server.SendAsync(HttpMethod.Post, path + "/files", TestServer.File("Notes"u8.ToArray(), name));
            ids.Add((await TestServer.ReadAsync(upload, HttpStatusCode.Created)).GetProperty("id").GetString()!);
        }

        string thread = await server.CreateThreadAsync(workspace);
        string input = $$$"""
            {"threadId":"{{{thread}}}","runId":"r","state":{},"tools":[],"context":[],"forwardedProps":{},"messages":[{"id":"m","role":"user","content":[
              {"type":"text","text":"Read it."},{"type":"document","source":{"type":"file","provider":"powersharp","value":"{{{ids[0]}}}"}}]}]}
            """;
        using (HttpResponseMessage run = await server.SendAsync(HttpMethod.Post, "/agui", TestServer.Json(input)))
        {
            Assert.AreEqual(HttpStatusCode.OK, run.StatusCode, await run.Content.ReadAsStringAsync());
        }

        JsonElement file = (await server.CallAsync(HttpMethod.Get, path + "/threads/" + thread)).GetProperty("files").EnumerateArray().Single();
        Assert.AreEqual((ids[0], "sent.txt"), (file.GetProperty("id").GetString(), file.GetProperty("name").GetString()));
    }

    [TestMethod]
    public async Task Cancel_EndsTheRun()
    {
        await using TestServer server = await TestServer.StartAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient());
        string workspace = await server.CreateWorkspaceAsync();
        using HttpResponseMessage run = await server.StartRunAsync(await server.CreateThreadAsync(workspace));
        string id = (await server.StateAsync(workspace)).GetProperty("run").GetProperty("id").GetString()!;

        using HttpResponseMessage foreign = await server.SendAsync(HttpMethod.Post, "/api/v1/runs/" + id + "/cancel", token: TestServer.Bob);
        _ = await TestServer.ProblemAsync(foreign, HttpStatusCode.NotFound, "PSA4101");
        using HttpResponseMessage cancelled = await server.SendAsync(HttpMethod.Post, "/api/v1/runs/" + id + "/cancel");
        Assert.AreEqual(HttpStatusCode.NoContent, cancelled.StatusCode);
        _ = await run.Content.ReadAsStringAsync();
    }

    [TestMethod]
    public async Task Delete_WhileARunOfItGoesOn_IsRefused()
    {
        await using TestServer server = await TestServer.StartAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()).CreateClient());
        string workspace = await server.CreateWorkspaceAsync();
        string thread = await server.CreateThreadAsync(workspace);
        using HttpResponseMessage run = await server.StartRunAsync(thread);
        using HttpResponseMessage refused = await server.SendAsync(HttpMethod.Delete, "/api/v1/workspaces/" + workspace + "/threads/" + thread);
        _ = await TestServer.ProblemAsync(refused, HttpStatusCode.Conflict, "PSA4102");
    }
}
