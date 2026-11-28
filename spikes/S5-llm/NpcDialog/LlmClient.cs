using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NpcDialog;

/// <summary>Timing and output of one streamed completion.</summary>
public sealed record LlmResult(
    string Text,
    double FirstTokenMs,   // first content token (with a schema usually "{")
    double FirstSayMs,     // first character of the "say" value: what the player would see start
    double TotalMs,
    int StreamedChunks,
    double? PromptMs,      // from llama-server "timings", if present
    double? TokensPerSecond,
    int? PredictedTokens);

/// <summary>Streams chat completions from llama-server's OpenAI-compatible endpoint.</summary>
public sealed partial class LlmClient(HttpClient http, string baseUrl)
{
    public bool UseSchema { get; init; } = true;
    public double Temperature { get; init; } = 0.7;
    public int MaxTokens { get; init; } = 160;

    [GeneratedRegex("\"say\"\\s*:\\s*\"[^\"]")]
    private static partial Regex SayStarted();

    public async Task<LlmResult> CompleteAsync(DialogRequest request, CancellationToken ct = default, Action? onFirstToken = null)
    {
        var body = new JsonObject
        {
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = PromptBuilder.System(request) },
                new JsonObject { ["role"] = "user", ["content"] = request.PlayerQuestion }),
            ["stream"] = true,
            ["temperature"] = Temperature,
            ["max_tokens"] = MaxTokens,
        };
        if (UseSchema)
            body["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "npc_reply", ["schema"] = DialogSchema.Schema() },
            };

        var clock = Stopwatch.StartNew();
        using var msg = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + "/v1/chat/completions")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        msg.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await http.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));

        var text = new StringBuilder();
        double firstToken = -1, firstSay = -1;
        int chunks = 0;
        double? promptMs = null, tps = null;
        int? predicted = null;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") break;
            var node = JsonNode.Parse(data);
            var delta = node?["choices"]?[0]?["delta"]?["content"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(delta))
            {
                chunks++;
                text.Append(delta);
                if (firstToken < 0) { firstToken = clock.Elapsed.TotalMilliseconds; onFirstToken?.Invoke(); }
                if (firstSay < 0 && SayStarted().IsMatch(text.ToString())) firstSay = clock.Elapsed.TotalMilliseconds;
            }
            if (node?["timings"] is JsonObject t)
            {
                promptMs = t["prompt_ms"]?.GetValue<double>();
                tps = t["predicted_per_second"]?.GetValue<double>();
                predicted = t["predicted_n"]?.GetValue<int>();
            }
        }
        return new LlmResult(text.ToString(), firstToken, firstSay, clock.Elapsed.TotalMilliseconds, chunks, promptMs, tps, predicted);
    }
}

public enum DialogSource { Llm, FallbackTimeout, FallbackInvalid, FallbackUnavailable }

/// <summary>
/// What the game calls. Uses the LLM if it starts answering within the deadline and returns valid
/// JSON; otherwise the template fallback. The game never waits longer than the deadline for a start.
/// </summary>
public sealed class DialogService(LlmClient? llm, TimeSpan firstTokenDeadline, TimeSpan? totalDeadline = null)
{
    private readonly TimeSpan _total = totalDeadline ?? TimeSpan.FromSeconds(10);

    public async Task<(DialogResponse Response, DialogSource Source)> AskAsync(DialogRequest request, CancellationToken ct = default)
    {
        if (llm == null) return (FallbackDialog.Answer(request), DialogSource.FallbackUnavailable);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(firstTokenDeadline);
        try
        {
            // Once the answer has started, the player sees text streaming; only a hang is cut off then.
            var result = await llm.CompleteAsync(request, cts.Token, () => cts.CancelAfter(_total));
            var parsed = DialogSchema.Validate(result.Text, request.Memories, out _);
            return parsed != null ? (parsed, DialogSource.Llm) : (FallbackDialog.Answer(request), DialogSource.FallbackInvalid);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (FallbackDialog.Answer(request), DialogSource.FallbackTimeout);
        }
        catch (HttpRequestException)
        {
            return (FallbackDialog.Answer(request), DialogSource.FallbackUnavailable);
        }
    }
}
