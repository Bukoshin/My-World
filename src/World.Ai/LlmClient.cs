using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace World.Ai;

/// <summary>Output and timing of one streamed completion.</summary>
public sealed record LlmResult(string Text, double FirstSayMs, double TotalMs);

/// <summary>Streams chat completions from llama-server's OpenAI-compatible endpoint (measured in S5).</summary>
public sealed partial class LlmClient(HttpClient http, string baseUrl)
{
    public double Temperature { get; init; } = 0.7;
    public int MaxTokens { get; init; } = 160;

    [GeneratedRegex("\"say\"\\s*:\\s*\"[^\"]")]
    private static partial Regex SayStarted();

    public async Task<LlmResult> CompleteAsync(DialogRequest request, CancellationToken ct, Action? onSayStarted = null)
    {
        var body = new JsonObject
        {
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = PromptBuilder.System(request) },
                new JsonObject { ["role"] = "user", ["content"] = PromptBuilder.Clean(request.Question) }),
            ["stream"] = true,
            ["temperature"] = Temperature,
            ["max_tokens"] = MaxTokens,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "npc_reply", ["schema"] = DialogSchema.Schema() },
            },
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
        double firstSay = -1;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") break;
            var delta = JsonNode.Parse(data)?["choices"]?[0]?["delta"]?["content"]?.GetValue<string>();
            if (string.IsNullOrEmpty(delta)) continue;
            text.Append(delta);
            if (firstSay < 0 && SayStarted().IsMatch(text.ToString())) { firstSay = clock.Elapsed.TotalMilliseconds; onSayStarted?.Invoke(); }
        }
        return new LlmResult(text.ToString(), firstSay, clock.Elapsed.TotalMilliseconds);
    }
}
