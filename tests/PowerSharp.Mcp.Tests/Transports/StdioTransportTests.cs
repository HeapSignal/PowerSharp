// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Transports;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Transports;

[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize]
[Requirement("FR-AIS-120")]
public sealed class StdioTransportTests
{
    [TestMethod]
    public async Task Run_WritesOnlyMessages_AndEndsWithTheInput()
    {
        TextWriter output = Console.Out;
        TextWriter errors = Console.Error;
        using var console = new StringWriter();
        using var diagnostics = new StringWriter();
        Console.SetOut(console);
        Console.SetError(diagnostics);
        try
        {
            AIFunction noisy = AIFunctionFactory.Create(
                static () =>
                {
                    Console.WriteLine("NOISE");
                    return "done";
                },
                "noisy",
                "Writes to the console.");
            using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [noisy] } });
            string call = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"noisy\",\"arguments\":{}," + TestClient.Meta + "}}\n";
            var input = new Pipe();
            var written = new Pipe();
            using var reader = new StreamReader(written.Reader.AsStream());
            Task run = StdioTransport.RunAsync(
                (from, to, stop) => server.RunAsync(from, to, cancellationToken: stop), input.Reader.AsStream(), written.Writer.AsStream(), CancellationToken.None);
            _ = await input.Writer.WriteAsync(Encoding.UTF8.GetBytes(call));
            var lines = new List<string> { (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)))! };

            // The client closes the input, and the run ends by itself.
            await input.Writer.CompleteAsync();
            await run.WaitAsync(TimeSpan.FromSeconds(60));
            await written.Writer.CompleteAsync();
            while (await reader.ReadLineAsync() is { } more)
            {
                lines.Add(more);
            }

            foreach (string line in lines)
            {
                Assert.AreEqual("2.0", JsonElement.Parse(line).GetProperty("jsonrpc").GetString());
            }

            Assert.HasCount(1, lines);
            Assert.AreEqual(string.Empty, console.ToString());
            Assert.Contains("NOISE", diagnostics.ToString());
            Console.Write("back");
            Assert.AreEqual("back", console.ToString());
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(errors);
        }
    }

    [TestMethod]
    [DataRow("\n", DisplayName = "A line break after the last request")]
    [DataRow("", DisplayName = "No line break after the last request")]
    public async Task Run_AnswersWhatItWasAskedBeforeTheInputClosed(string end)
    {
        using var slow = new SlowTool();
        using var server = new PowerSharpMcpServer(slow.Options);
        var output = new MemoryStream();
        string lines = Request(1, "subscriptions/listen", "\"notifications\":{\"toolsListChanged\":true}") + "\n" + Call(2) + "\n" + Call(3) + "\n" + Request(4, "tools/call", "\"name\":\"nothing\"") + end;
        Task run = server.RunAsync(new MemoryStream(Encoding.UTF8.GetBytes(lines)), output);
        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(await slow.Started.WaitAsync(TimeSpan.FromSeconds(60)));
        }

        Assert.IsFalse(run.IsCompleted);
        _ = slow.Go.Release(2);
        await run.WaitAsync(TimeSpan.FromSeconds(60));
        int[] answered = [.. Encoding.UTF8.GetString(output.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => JsonElement.Parse(line))
            .Where(static message => message.TryGetProperty("id", out _) && (message.TryGetProperty("result", out _) || message.TryGetProperty("error", out _)))
            .Select(static message => message.GetProperty("id").GetInt32()).Where(static id => id != 1).Order()];
        Assert.AreEqual("2 3 4", string.Join(' ', answered));
    }

    [TestMethod]
    public async Task Run_WhenTheTimeForTheLastAnswersIsOver_EndsWithoutThem()
    {
        using var slow = new SlowTool();
        using var server = new PowerSharpMcpServer(slow.Options, new SdkServerCore(TimeSpan.FromMilliseconds(50)));
        var output = new MemoryStream();
        await server.RunAsync(new MemoryStream(Encoding.UTF8.GetBytes(Call(1) + "\n")), output).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.IsTrue(await slow.Stopped.WaitAsync(TimeSpan.FromSeconds(60)), "The tool was told to stop.");
        Assert.AreEqual(0, output.ToArray().Length);
    }

    [TestMethod]
    public async Task Run_WhenItIsCancelled_StopsAtOnceAlsoAfterTheInputClosed()
    {
        using var slow = new SlowTool();
        using var server = new PowerSharpMcpServer(slow.Options, new SdkServerCore(TimeSpan.FromHours(1)));
        using var stop = new CancellationTokenSource();
        Task run = server.RunAsync(new MemoryStream(Encoding.UTF8.GetBytes(Call(1) + "\n")), new MemoryStream(), cancellationToken: stop.Token);
        Assert.IsTrue(await slow.Started.WaitAsync(TimeSpan.FromSeconds(60)));
        await stop.CancelAsync();
        try
        {
            await run.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (OperationCanceledException)
        {
            // How a stopped server ends.
        }

        Assert.IsTrue(await slow.Stopped.WaitAsync(TimeSpan.FromSeconds(60)));
    }

    private static string Call(int id)
    {
        return Request(id, "tools/call", "\"name\":\"slow\",\"arguments\":{}");
    }

    private static string Request(int id, string method, string parameters)
    {
        return "{\"jsonrpc\":\"2.0\",\"id\":" + id.ToString(CultureInfo.InvariantCulture) + ",\"method\":\"" + method + "\",\"params\":{" + parameters + "," + TestClient.Meta + "}}";
    }

    /// <summary>A tool that ends when the test lets it go or its call is cancelled.</summary>
    private sealed class SlowTool : IDisposable
    {
        internal SlowTool()
        {
            AIFunction tool = AIFunctionFactory.Create(WaitAsync, "slow", "Waits.");
            Options = new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [tool] } };
        }

        internal SemaphoreSlim Go { get; } = new(0);

        internal PowerSharpMcpServerOptions Options { get; }

        internal SemaphoreSlim Started { get; } = new(0);

        internal SemaphoreSlim Stopped { get; } = new(0);

        public void Dispose()
        {
            Go.Dispose();
            Started.Dispose();
            Stopped.Dispose();
        }

        private async Task<string> WaitAsync(CancellationToken cancellationToken)
        {
            _ = Started.Release();
            try
            {
                await Go.WaitAsync(cancellationToken);
                return "done";
            }
            catch (OperationCanceledException)
            {
                _ = Stopped.Release();
                throw;
            }
        }
    }
}
