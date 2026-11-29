using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace World.Tests;

/// <summary>
/// Stand-in for llama-server's streaming endpoint, for tests and the self-test without a GPU.
/// It does not run a model: <see cref="Responder"/> decides the answer text, which is streamed
/// in small pieces with configurable delays, ending with a llama-server style "timings" object.
/// </summary>
public sealed class FakeLlamaServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();

    public FakeLlamaServer(Func<string, string> responder)
    {
        Responder = responder;
        Url = $"http://127.0.0.1:{FreePort()}/";
        _listener.Prefixes.Add(Url);
        _listener.Start();
        _ = Task.Run(Loop);
    }

    public string Url { get; }
    /// <summary>Maps the player question (last user message) to the full answer text.</summary>
    public Func<string, string> Responder { get; set; }
    public TimeSpan FirstTokenDelay { get; set; } = TimeSpan.FromMilliseconds(150);
    public TimeSpan TokenDelay { get; set; } = TimeSpan.FromMilliseconds(10);
    /// <summary>Extra pause after the first piece, e.g. a fast "{" and a late spoken text.</summary>
    public TimeSpan DelayAfterFirstPiece { get; set; } = TimeSpan.Zero;
    /// <summary>Sends this raw line instead of a valid stream (malformed SSE test).</summary>
    public string? RawStream { get; set; }
    private int _requests, _active, _maxActive;
    public int Requests => Volatile.Read(ref _requests);
    /// <summary>Most requests that were being answered at the same time.</summary>
    public int MaxActive => Volatile.Read(ref _maxActive);

    public static int FreePort()
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
    public JsonObject? LastRequest { get; private set; }

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch (Exception) { return; }
            _ = Task.Run(() => Handle(ctx));
        }
    }

    private async Task Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url!.AbsolutePath;
            if (path == "/health") { await Write(ctx, "{\"status\":\"ok\"}"); return; }
            if (path == "/v1/models") { await Write(ctx, "{\"data\":[{\"id\":\"fake-model\"}]}"); return; }
            if (path != "/v1/chat/completions") { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }

            using var body = new StreamReader(ctx.Request.InputStream);
            var request = JsonNode.Parse(await body.ReadToEndAsync())!.AsObject();
            LastRequest = request;
            Interlocked.Increment(ref _requests);
            var now = Interlocked.Increment(ref _active);
            int seen;
            while (now > (seen = Volatile.Read(ref _maxActive)) && Interlocked.CompareExchange(ref _maxActive, now, seen) != seen) { }
            try { await Stream(ctx, request); }
            finally { Interlocked.Decrement(ref _active); }
        }
        catch (Exception) { try { ctx.Response.Abort(); } catch (Exception) { } }
    }

    private async Task Stream(HttpListenerContext ctx, JsonObject request)
    {
        {
            var question = request["messages"]!.AsArray().Last()!["content"]!.GetValue<string>();
            var answer = Responder(question);

            ctx.Response.ContentType = "text/event-stream";
            ctx.Response.SendChunked = true;
            var output = ctx.Response.OutputStream;
            await Task.Delay(FirstTokenDelay, _cts.Token);
            if (RawStream != null)
            {
                await output.WriteAsync(Encoding.UTF8.GetBytes(RawStream));
                ctx.Response.Close();
                return;
            }
            var pieces = 0;
            for (var i = 0; i < answer.Length; i += 4)
            {
                var piece = answer.Substring(i, Math.Min(4, answer.Length - i));
                var chunk = new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = piece } }) };
                await Send(output, chunk.ToJsonString());
                pieces++;
                await Task.Delay(pieces == 1 ? TokenDelay + DelayAfterFirstPiece : TokenDelay, _cts.Token);
            }
            var final = new JsonObject
            {
                ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject(), ["finish_reason"] = "stop" }),
                ["timings"] = new JsonObject
                {
                    ["prompt_ms"] = FirstTokenDelay.TotalMilliseconds, ["predicted_n"] = pieces,
                    ["predicted_per_second"] = 1000.0 / Math.Max(1, TokenDelay.TotalMilliseconds),
                },
            };
            await Send(output, final.ToJsonString());
            await Send(output, "[DONE]");
            ctx.Response.Close();
        }
    }

    private static async Task Send(Stream s, string data)
    {
        var bytes = Encoding.UTF8.GetBytes($"data: {data}\n\n");
        await s.WriteAsync(bytes);
        await s.FlushAsync();
    }

    private static async Task Write(HttpListenerContext ctx, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        ctx.Response.ContentType = "application/json";
        await ctx.Response.OutputStream.WriteAsync(bytes);
        ctx.Response.Close();
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Close();
    }
}
