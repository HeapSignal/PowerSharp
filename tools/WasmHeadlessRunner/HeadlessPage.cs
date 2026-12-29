// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace PowerSharp.Tools.WasmHeadlessRunner;

/// <summary>
/// A folder on a server of 127.0.0.1 and a page in a headless Chromium, driven by the Chrome DevTools Protocol. The .NET twin of tests/PowerSharp.Smoke.Browser/headless.mjs, for checks
/// that compare the page with the library.
/// </summary>
internal sealed class HeadlessPage : IAsyncDisposable
{
    private static readonly TimeSpan s_startLimit = TimeSpan.FromSeconds(60);

    private readonly HttpListener _server;
    private readonly DirectoryInfo _profile;
    private readonly Process _browser;
    private readonly ClientWebSocket _socket = new();
    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode>> _answers = new();
    private readonly Channel<string> _console = Channel.CreateUnbounded<string>();
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly CancellationTokenSource _closing = new();
    private int _lastId;

    private HeadlessPage(HttpListener server, string origin, DirectoryInfo profile, Process browser)
    {
        _server = server;
        Origin = origin;
        _profile = profile;
        _browser = browser;
    }

    /// <summary>Gets the address of the server, with a slash at the end.</summary>
    public string Origin { get; }

    /// <summary>Gets the addresses that the page has asked for, without those that stay in the browser (<c>blob:</c> and <c>data:</c>).</summary>
    public IReadOnlyList<string> Requests => [.. _requests.Where(static url => !url.StartsWith("blob:", StringComparison.Ordinal) && !url.StartsWith("data:", StringComparison.Ordinal))];

    /// <summary>Starts the server and the browser with an empty page.</summary>
    /// <param name="browser">The program of the browser.</param>
    /// <param name="folder">The folder to serve.</param>
    /// <param name="hasSandbox">Whether the browser keeps its sandbox.</param>
    /// <param name="cancellationToken">Ends the start.</param>
    public static async Task<HeadlessPage> StartAsync(string browser, string folder, bool hasSandbox, CancellationToken cancellationToken)
    {
        (HttpListener server, string origin) = Listen();
        DirectoryInfo profile = Directory.CreateTempSubdirectory("powersharp-headless-");
        var start = new ProcessStartInfo(browser) { RedirectStandardError = true, UseShellExecute = false };
        string[] arguments =
        [
            "--headless", "--remote-debugging-port=0", "--user-data-dir=" + profile.FullName, "--disable-gpu", "--disable-extensions", "--disable-background-networking",
            "--disable-component-update", "--no-first-run", "--no-default-browser-check", "--mute-audio", .. hasSandbox ? (string[])[] : ["--no-sandbox"], "about:blank",
        ];
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var page = new HeadlessPage(server, origin, profile, Process.Start(start)!);
        try
        {
            _ = page.ServeAsync(Path.GetFullPath(folder));
            await page.ConnectAsync(cancellationToken);
            return page;
        }
        catch
        {
            await page.DisposeAsync();
            throw;
        }
    }

    /// <summary>Loads a page whose program writes <c>DONE</c> at its end, and gives the lines of its console.</summary>
    /// <param name="address">The address below <see cref="Origin"/>.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <exception cref="InvalidDataException">The program ended in another way.</exception>
    public async Task<IReadOnlyList<string>> RunAsync(string address, CancellationToken cancellationToken)
    {
        await OpenAsync(address, cancellationToken);
        var lines = new List<string>();
        await foreach (string line in _console.Reader.ReadAllAsync(cancellationToken))
        {
            if (line == "DONE")
            {
                return lines;
            }

            lines.Add(line);
            if (line.StartsWith("FAILED ", StringComparison.Ordinal))
            {
                break;
            }
        }

        throw new InvalidDataException("the page did not end well: " + string.Join(" | ", lines.TakeLast(5)));
    }

    /// <summary>Loads a page.</summary>
    /// <param name="address">The address below <see cref="Origin"/>.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    public Task OpenAsync(string address, CancellationToken cancellationToken)
    {
        return SendAsync("Page.navigate", new JsonObject { ["url"] = Origin + address }, cancellationToken);
    }

    /// <summary>Runs JavaScript in the page, waits for its promise and gives the value.</summary>
    /// <param name="expression">The expression.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <exception cref="InvalidDataException">It threw an error.</exception>
    public async Task<JsonNode?> EvaluateAsync(string expression, CancellationToken cancellationToken)
    {
        JsonNode answer = await SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["returnByValue"] = true, ["awaitPromise"] = true }, cancellationToken);
        return answer["exceptionDetails"] is { } error
            ? throw new InvalidDataException("the page threw an error: " + (error["exception"]?["description"] ?? error["text"]))
            : answer["result"]!["value"];
    }

    /// <summary>Asks the page ten times a second until an expression is true.</summary>
    /// <param name="expression">The expression.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    public async Task WaitAsync(string expression, CancellationToken cancellationToken)
    {
        while ((await EvaluateAsync($"Boolean({expression})", cancellationToken))?.GetValue<bool>() != true)
        {
            await Task.Delay(100, cancellationToken);
        }
    }

    /// <summary>Sends a command of the protocol.</summary>
    /// <param name="method">Its name.</param>
    /// <param name="parameters">Its parameters.</param>
    /// <param name="cancellationToken">Ends the wait for the answer.</param>
    /// <exception cref="InvalidDataException">The browser refused it.</exception>
    public async Task<JsonNode> SendAsync(string method, JsonObject parameters, CancellationToken cancellationToken)
    {
        int id = Interlocked.Increment(ref _lastId);
        var answer = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers[id] = answer;
        byte[] message = Encoding.UTF8.GetBytes(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters }.ToJsonString());
        await _sending.WaitAsync(cancellationToken);
        try
        {
            await _socket.SendAsync(message, WebSocketMessageType.Text, true, cancellationToken);
        }
        finally
        {
            _ = _sending.Release();
        }

        JsonNode result = await answer.Task.WaitAsync(cancellationToken);
        return result["error"] is { } error ? throw new InvalidDataException($"{method}: {error["message"]}") : result["result"]!;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        _socket.Dispose();
        if (!_browser.HasExited)
        {
            _browser.Kill(entireProcessTree: true);
            await _browser.WaitForExitAsync();
        }

        _browser.Dispose();
        _server.Close();
        try
        {
            _profile.Delete(recursive: true);
        }
        catch (IOException)
        {
            // The browser may still hold files for a moment; a folder that stays must not change the result.
        }

        _sending.Dispose();
        _closing.Dispose();
    }

    // HttpListener cannot choose a free port itself, and another program may take the port that was free a moment ago.
    private static (HttpListener Server, string Origin) Listen()
    {
        for (int attempt = 0; ; attempt++)
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            string origin = $"http://127.0.0.1:{port}/";
            var server = new HttpListener();
            server.Prefixes.Add(origin);
            try
            {
                server.Start();
                return (server, origin);
            }
            catch (HttpListenerException) when (attempt < 10)
            {
                server.Close();
            }
        }
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        string endpoint = await ReadEndpointAsync(cancellationToken).WaitAsync(s_startLimit, cancellationToken);
        using var client = new HttpClient();
        JsonNode targets = JsonNode.Parse(await client.GetStringAsync(new Uri($"http://{endpoint}/json/list"), cancellationToken))!;
        string address = targets.AsArray().First(static target => (string?)target!["type"] == "page")!["webSocketDebuggerUrl"]!.GetValue<string>();
        await _socket.ConnectAsync(new Uri(address), cancellationToken);
        _ = ReceiveAsync();
        foreach (string domain in (string[])["Runtime", "Network", "Page", "Log"])
        {
            _ = await SendAsync(domain + ".enable", [], cancellationToken);
        }
    }

    // The browser writes "DevTools listening on ws://127.0.0.1:<port>/..." once it is ready. Later lines are read too, or the browser would wait when the pipe is full.
    private Task<string> ReadEndpointAsync(CancellationToken cancellationToken)
    {
        const string Ready = "DevTools listening on ws://";
        var endpoint = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new StringBuilder();
        _browser.ErrorDataReceived += (_, line) =>
        {
            if (line.Data is null)
            {
                _ = endpoint.TrySetException(new InvalidDataException("the browser ended before it was ready: " + log));
            }
            else if (line.Data.StartsWith(Ready, StringComparison.Ordinal))
            {
                _ = endpoint.TrySetResult(line.Data[Ready.Length..].Split('/')[0]);
            }
            else if (!endpoint.Task.IsCompleted)
            {
                _ = log.AppendLine(line.Data);
            }
        };
        _browser.BeginErrorReadLine();
        return endpoint.Task.WaitAsync(cancellationToken);
    }

    private async Task ReceiveAsync()
    {
        byte[] buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        try
        {
            while (true)
            {
                WebSocketReceiveResult part = await _socket.ReceiveAsync(buffer, _closing.Token);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    throw new WebSocketException("the browser closed the connection");
                }

                message.Write(buffer, 0, part.Count);
                if (part.EndOfMessage)
                {
                    Take(JsonNode.Parse(message.GetBuffer().AsSpan(0, (int)message.Length))!);
                    message.SetLength(0);
                }
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            // Nobody may wait for an answer that cannot come any more.
            var ended = new InvalidDataException("the browser ended: " + error.Message);
            _ = _console.Writer.TryComplete(ended);
            foreach (TaskCompletionSource<JsonNode> answer in _answers.Values)
            {
                _ = answer.TrySetException(ended);
            }
        }
    }

    private void Take(JsonNode message)
    {
        if (message["id"] is { } id)
        {
            if (_answers.TryRemove(id.GetValue<int>(), out TaskCompletionSource<JsonNode>? answer))
            {
                answer.SetResult(message);
            }

            return;
        }

        JsonNode parameters = message["params"]!;
        switch ((string?)message["method"])
        {
            case "Runtime.consoleAPICalled":
                string text = string.Join(' ', parameters["args"]!.AsArray().Select(static argument => (argument!["value"] ?? argument["description"])?.ToString()));
                foreach (string line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    _ = _console.Writer.TryWrite(line);
                }

                break;
            case "Runtime.exceptionThrown":
                JsonNode details = parameters["exceptionDetails"]!;
                _ = _console.Writer.TryWrite("FAILED " + (details["exception"]?["description"] ?? details["text"]));
                break;
            case "Log.entryAdded" when (string?)parameters["entry"]!["level"] == "error":
                _ = _console.Writer.TryWrite($"ERROR {parameters["entry"]!["text"]} {parameters["entry"]!["url"]}");
                break;
            case "Network.requestWillBeSent":
                _requests.Enqueue(parameters["request"]!["url"]!.GetValue<string>());
                break;
            default:
                break;
        }
    }

    private async Task ServeAsync(string folder)
    {
        while (_server.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _server.GetContextAsync();
            }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            _ = AnswerAsync(context, folder);
        }
    }

    private static async Task AnswerAsync(HttpListenerContext context, string folder)
    {
        try
        {
            using HttpListenerResponse response = context.Response;
            string path = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(context.Request.Url!.AbsolutePath).TrimStart('/')));
            if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path))
            {
                response.StatusCode = (int)HttpStatusCode.NotFound;
                return;
            }

            byte[] content = await File.ReadAllBytesAsync(path);
            response.ContentType = Path.GetExtension(path) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" or ".mjs" => "text/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".json" or ".map" => "application/json; charset=utf-8",
                ".wasm" => "application/wasm",
                _ => "application/octet-stream",
            };
            response.Headers[HttpResponseHeader.CacheControl] = "no-store";
            response.ContentLength64 = content.Length;
            await response.OutputStream.WriteAsync(content);
        }
        catch (Exception error) when (error is HttpListenerException or IOException or ObjectDisposedException)
        {
            // The browser has gone, or did not want the rest.
        }
    }
}
