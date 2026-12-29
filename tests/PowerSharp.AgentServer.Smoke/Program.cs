// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.AgentServer.Smoke;

/// <summary>
/// Starts the published agent server, and checks that it is healthy and completes a run (T41.17.04). With a web app beside the server, as in the archive
/// of a release, the first page and its script must load too (T41.17.05).
/// </summary>
internal static class Program
{
    private const string Title = "Made by the smoke test";

    private static async Task<int> Main(string[] args)
    {
        if (args is not [var executable] || !File.Exists(executable))
        {
            await Console.Error.WriteLineAsync("usage: PowerSharp.AgentServer.Smoke <path of the published PowerSharp.AgentServer>");
            return 2;
        }

        DirectoryInfo folder = Directory.CreateTempSubdirectory("powersharp-server-smoke-");
        try
        {
            using var recording = new StreamReader(Open("chat-completions.sse"), Encoding.UTF8);
            await using ModelStub model = await ModelStub.StartAsync(await recording.ReadToEndAsync());
            using var server = new ServerProcess(Path.GetFullPath(executable), Path.Combine(folder.FullName, "data"), model.Address);
            using var client = new HttpClient { Timeout = ServerProcess.Patience };
            string workspace = string.Empty;
            bool hasPage = File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, "wwwroot", "index.html"));
            var page = new SmokeStep("server-page", host =>
            {
                string html = Send(client, HttpMethod.Get, "/");
                Check(html, "<div id=\"app\">", server);
                Match script = Regex.Match(html, "<script[^>]* src=\"([^\"]+)\"");
                SmokeFailureException.ThrowUnless(script.Success, "the page has no script: " + Shorten(html));
                SmokeFailureException.ThrowUnless(Send(client, HttpMethod.Get, script.Groups[1].Value).Length > 0, "the script of the page is empty");
            });
            var scenario = new SmokeScenario(
            [
                new SmokeStep("server-start", host =>
                {
                    (Uri address, string token) = server.Start();
                    client.BaseAddress = address;
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }),
                new SmokeStep("server-health", host =>
                {
                    Check(Send(client, HttpMethod.Get, "/healthz"), "\"ok\"", server);
                    _ = Send(client, HttpMethod.Get, "/readyz");
                }),
                .. hasPage ? [page] : Array.Empty<SmokeStep>(),
                new SmokeStep("server-workspace", host =>
                {
                    using var created = JsonDocument.Parse(Send(client, HttpMethod.Post, "/api/v1/workspaces", """{"title":"Smoke"}""", HttpStatusCode.Created));
                    workspace = created.RootElement.GetProperty("id").GetString()!;
                }),
                new SmokeStep("server-run", host =>
                {
                    string input = $$$$$"""{"protocolVersion":"1.0","threadId":"smoke-thread","runId":"smoke-run","messages":[{"id":"m1","role":"user","content":"Add a slide."}],"forwardedProps":{"powersharp":{"workspaceId":"{{{{{workspace}}}}}"}}}""";
                    string stream = Send(client, HttpMethod.Post, "/agui", input);
                    Check(stream, "\"RUN_STARTED\"", server);
                    Check(stream, "\"TOOL_CALL_RESULT\"", server);
                    Check(stream, "is there.", server);
                    Check(stream, "\"RUN_FINISHED\"", server);
                    SmokeFailureException.ThrowUnless(model.Requests == model.Streams, "the model got " + model.Requests + " requests");
                    Check(Send(client, HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/state"), Title, server);
                }),
                new SmokeStep("server-image", host =>
                {
                    // The renderer and the encoder are in the image of the server too.
                    using var state = JsonDocument.Parse(Send(client, HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/state"));
                    string slide = state.RootElement.GetProperty("slides")[0].GetProperty("ref").GetString()!["slide:".Length..];
                    string image = Send(client, HttpMethod.Get, "/api/v1/workspaces/" + workspace + "/slides/" + slide + "/image");
                    SmokeFailureException.ThrowUnless(image.Length > 100, "the image of the slide has " + image.Length + " characters");
                }),
            ]);
            return scenario.Run(new ConsoleHost(folder.FullName)) ? 0 : 1;
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A leftover temporary directory must not change the result of the run.
            }
        }
    }

    private static string Send(HttpClient client, HttpMethod method, string path, string? json = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, path) { Content = json is null ? null : new StringContent(json, Encoding.UTF8, "application/json") };
        if (path == "/agui")
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        }

        using HttpResponseMessage response = client.Send(request);
        using var reader = new StreamReader(response.Content.ReadAsStream(), Encoding.UTF8);
        string text = reader.ReadToEnd();
        SmokeFailureException.ThrowUnless(response.StatusCode == expected, method + " " + path + " answered " + (int)response.StatusCode + ": " + Shorten(text));
        return text;
    }

    private static void Check(string text, string part, ServerProcess server)
    {
        SmokeFailureException.ThrowUnless(text.Contains(part, StringComparison.Ordinal), part + " is not in " + Shorten(text) + " and the server wrote " + Shorten(server.Log()));
    }

    private static string Shorten(string text)
    {
        string line = text.ReplaceLineEndings(" ");
        return line.Length <= 2000 ? line : line[..500] + " ... " + line[^1500..];
    }

    private static Stream Open(string name)
    {
        return typeof(Program).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException("The embedded file does not exist.", name);
    }

    private sealed class ConsoleHost(string temporaryDirectory) : ISmokeHost
    {
        public string TemporaryDirectory => temporaryDirectory;

        public void WriteLine(string line)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }

        public Stream OpenAsset(string name)
        {
            return Open(name);
        }
    }
}
