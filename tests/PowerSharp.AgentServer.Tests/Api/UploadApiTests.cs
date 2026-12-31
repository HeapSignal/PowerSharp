// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Api;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-351")]
[Requirement("FR-AGT-357")]
public sealed class UploadApiTests
{
    [TestMethod]
    public async Task Text_IsTakenAndItsNameIsPlain()
    {
        await using TestServer server = await TestServer.StartAsync();
        string files = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync() + "/files";
        using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Post, files, TestServer.File("Notes of the meeting"u8.ToArray(), "../../etc/notes.txt"));
        JsonElement upload = await TestServer.ReadAsync(answer, HttpStatusCode.Created);
        Assert.AreEqual("notes.txt", upload.GetProperty("name").GetString());
        Assert.AreEqual("text", upload.GetProperty("type").GetString());
        Assert.AreEqual(20, upload.GetProperty("size").GetInt32());

        using HttpResponseMessage unnamed = await server.SendAsync(HttpMethod.Post, files, new ByteArrayContent("Notes"u8.ToArray()));
        _ = await TestServer.ReadAsync(unnamed, HttpStatusCode.Created);
    }

    [TestMethod]
    [DataRow("image/svg+xml", "logo.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [DataRow("text/html", "page.html", "<!doctype html><html><script>alert(1)</script></html>")]
    [DataRow("application/xml", "data.xml", "<?xml version=\"1.0\"?><x/>")]
    [DataRow("image/png", "picture.png", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    public async Task Markup_IsNeverGivenBackAsADocument(string mediaType, string name, string text)
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync();
        using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Post, workspace + "/files", TestServer.File(Encoding.UTF8.GetBytes(text), name, mediaType));
        string id = "u_00000000000000000000000000000000";
        if (answer.StatusCode == HttpStatusCode.Created)
        {
            var upload = JsonElement.Parse(await answer.Content.ReadAsStringAsync());
            id = upload.GetProperty("id").GetString()!;
        }
        else
        {
            _ = await TestServer.ProblemAsync(answer, HttpStatusCode.UnsupportedMediaType, "PSA4112");
        }

        foreach (string path in new[] { "/files/" + id, "/files", "/artifacts/" + id })
        {
            using HttpResponseMessage back = await server.SendAsync(HttpMethod.Get, workspace + path);
            Assert.IsFalse(back.IsSuccessStatusCode, path);
            Assert.DoesNotContain("<", await back.Content.ReadAsStringAsync());
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-358")]
    public async Task Upload_IsReadAsAStreamAndStopsAtItsLimit()
    {
        await using TestServer server = await TestServer.StartAsync(
            configure: options => options with { HostLimits = options.HostLimits with { MaxFileUploadBytes = 100_000, MaxDeckUploadBytes = 200_000 } });
        string files = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync() + "/files";
        using HttpResponseMessage whole = await server.SendAsync(HttpMethod.Post, files, TestServer.File(TextOf(100_000), "a.txt"));
        Assert.AreEqual(HttpStatusCode.Created, whole.StatusCode);
        using HttpResponseMessage more = await server.SendAsync(HttpMethod.Post, files, TestServer.File(TextOf(100_001), "a.txt"));
        _ = await TestServer.ProblemAsync(more, HttpStatusCode.RequestEntityTooLarge, "PSA4112");

        // It announces no length, and the server stops to read soon after the limit.
        var endless = new CountingStream();
        using HttpResponseMessage stream = await server.SendAsync(HttpMethod.Post, files, new StreamContent(endless));
        _ = await TestServer.ProblemAsync(stream, HttpStatusCode.RequestEntityTooLarge, "PSA4112");
        Assert.IsLessThan(2_000_000, endless.Count);
    }

    [TestMethod]
    [Requirement("FR-AGT-164")]
    public async Task Upload_Deleted_GivesItsPlaceBack()
    {
        await using TestServer server = await TestServer.StartAsync(configure: options => options with { HostLimits = options.HostLimits with { MaxUploadsPerWorkspace = 1 } });
        string files = "/api/v1/workspaces/" + await server.CreateWorkspaceAsync() + "/files";
        string id = await UploadAsync(server, files, "one.txt");
        using HttpResponseMessage full = await server.SendAsync(HttpMethod.Post, files, TestServer.File("Two"u8.ToArray(), "two.txt"));
        _ = await TestServer.ProblemAsync(full, HttpStatusCode.RequestEntityTooLarge, "PSA4112");
        using HttpResponseMessage foreign = await server.SendAsync(HttpMethod.Delete, files + "/" + id, token: TestServer.Bob);
        _ = await TestServer.ProblemAsync(foreign, HttpStatusCode.NotFound, "PSA4101");

        using HttpResponseMessage deleted = await server.SendAsync(HttpMethod.Delete, files + "/" + id);
        Assert.AreEqual(HttpStatusCode.NoContent, deleted.StatusCode);
        _ = await UploadAsync(server, files, "two.txt");
        using HttpResponseMessage gone = await server.SendAsync(HttpMethod.Delete, files + "/" + id);
        Assert.AreEqual(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [TestMethod]
    [Requirement("FR-AGT-164")]
    public async Task DamagedDeck_IsTakenAndSaysSo()
    {
        await using TestServer server = await TestServer.StartAsync();
        string workspace = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(workspace);
        using HttpResponseMessage deck = await server.SendAsync(HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/deck");
        byte[] whole = await deck.Content.ReadAsByteArrayAsync();
        foreach (string path in new[] { "/api/v1/workspaces", "/api/v1/workspaces/" + workspace + "/files" })
        {
            using HttpResponseMessage damaged = await server.SendAsync(HttpMethod.Post, path, TestServer.File(whole[..(whole.Length / 2)], "half.pptx"));
            Assert.IsTrue((await TestServer.ReadAsync(damaged, HttpStatusCode.Created)).GetProperty("wasRepaired").GetBoolean(), path);
            using HttpResponseMessage sound = await server.SendAsync(HttpMethod.Post, path, TestServer.File(whole, "whole.pptx"));
            Assert.IsFalse((await TestServer.ReadAsync(sound, HttpStatusCode.Created)).TryGetProperty("wasRepaired", out _), path);
        }
    }

    private static async Task<string> UploadAsync(TestServer server, string files, string name)
    {
        using HttpResponseMessage answer = await server.SendAsync(HttpMethod.Post, files, TestServer.File("Notes"u8.ToArray(), name));
        return (await TestServer.ReadAsync(answer, HttpStatusCode.Created)).GetProperty("id").GetString()!;
    }

    private static byte[] TextOf(int length)
    {
        byte[] text = new byte[length];
        text.AsSpan().Fill((byte)'a');
        return text;
    }

    private sealed class CountingStream : Stream
    {
        internal long Count { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            buffer.AsSpan(offset, count).Fill((byte)'a');
            Count += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
