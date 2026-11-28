using NpcDialog;
using Xunit;

public class ValidationTests
{
    private static readonly MemoryFact[] Memories = [new(7, "bridge_destroyed", "Brücke zerstört", 8)];

    [Theory]
    [InlineData("""{"say":"Die Brücke ist weg.","emotion":"angry","action":"none","memory_ids":[7]}""", null)]
    [InlineData("""{"say":"Hallo","emotion":"angry","action":"none","memory_ids":[9]}""", "unknown memory id 9")]
    [InlineData("""{"say":"Hallo","emotion":"furious","action":"none","memory_ids":[]}""", "emotion invalid")]
    [InlineData("""{"say":"","emotion":"angry","action":"none","memory_ids":[]}""", "say missing")]
    [InlineData("""{"say":"Hallo","emotion":"angry","action":"none","memory_ids":[],"x":1}""", "unexpected fields")]
    [InlineData("""{"say":"Hallo","emotion":"angry",""", "invalid JSON")]
    public void Validate_AcceptsOnlySchemaConformAnswers(string text, string? expectedError)
    {
        var result = DialogSchema.Validate(text, Memories, out var error);
        if (expectedError == null) { Assert.NotNull(result); Assert.Equal([7], result!.MemoryIds); }
        else { Assert.Null(result); Assert.StartsWith(expectedError, error); }
    }

    [Fact]
    public void Schema_ListsSayFirst_SoTextStreamsEarly()
    {
        var props = DialogSchema.Schema()["properties"]!.AsObject();
        Assert.Equal("say", props.First().Key);
    }

    [Fact]
    public void Fallback_IsAlwaysValid_AndNeverCitesWrongMemory()
    {
        foreach (var s in Scenarios.All)
        {
            var r = FallbackDialog.Answer(s.Request);
            Assert.NotNull(DialogSchema.Validate(DialogSchema.ToJson(r), s.Request.Memories, out _));
            Assert.All(r.MemoryIds, id => Assert.Contains(id, s.ExpectedMemoryIds));
        }
    }
}

public class ClientTests
{
    private static readonly Scenario Bridge = Scenarios.All[0];
    private static string Answer(string _) => """{"say":"Der Fremde hat die Brücke zerstört.","emotion":"angry","action":"none","memory_ids":[7]}""";

    [Fact]
    public async Task Client_StreamsAnswer_MeasuresTimes_AndSendsSchema()
    {
        using var fake = new FakeLlamaServer(18101, Answer) { FirstTokenDelay = TimeSpan.FromMilliseconds(100) };
        using var http = new HttpClient();
        var r = await new LlmClient(http, fake.Url).CompleteAsync(Bridge.Request);
        Assert.Equal(Answer(""), r.Text);
        Assert.InRange(r.FirstTokenMs, 90, 2000);
        Assert.True(r.FirstSayMs >= r.FirstTokenMs);
        Assert.True(r.TotalMs >= r.FirstSayMs);
        Assert.NotNull(r.TokensPerSecond);
        Assert.Equal("json_schema", fake.LastRequest!["response_format"]!["type"]!.GetValue<string>());
        Assert.Contains("[7]", fake.LastRequest!["messages"]![0]!["content"]!.GetValue<string>());
    }

    [Fact]
    public async Task Client_WithoutSchema_SendsNoResponseFormat()
    {
        using var fake = new FakeLlamaServer(18102, Answer);
        using var http = new HttpClient();
        await new LlmClient(http, fake.Url) { UseSchema = false }.CompleteAsync(Bridge.Request);
        Assert.Null(fake.LastRequest!["response_format"]);
    }

    [Fact]
    public async Task Service_UsesLlm_WhenStartIsFast_EvenIfWholeAnswerIsSlow()
    {
        using var fake = new FakeLlamaServer(18103, Answer) { FirstTokenDelay = TimeSpan.FromMilliseconds(50), TokenDelay = TimeSpan.FromMilliseconds(60) };
        using var http = new HttpClient();
        var service = new DialogService(new LlmClient(http, fake.Url), TimeSpan.FromMilliseconds(500));
        var (response, source) = await service.AskAsync(Bridge.Request); // ~20 pieces x 60 ms > 500 ms
        Assert.Equal(DialogSource.Llm, source);
        Assert.Equal([7], response.MemoryIds);
    }

    [Fact]
    public async Task Service_FallsBack_OnLateStart_InvalidOutput_AndNoServer()
    {
        using var http = new HttpClient();
        using (var slow = new FakeLlamaServer(18104, Answer) { FirstTokenDelay = TimeSpan.FromSeconds(3) })
        {
            var (r, source) = await new DialogService(new LlmClient(http, slow.Url), TimeSpan.FromMilliseconds(300)).AskAsync(Bridge.Request);
            Assert.Equal(DialogSource.FallbackTimeout, source);
            Assert.Equal([7], r.MemoryIds);
        }
        using (var broken = new FakeLlamaServer(18105, _ => "Die Brücke? Keine Ahnung."))
        {
            var (_, source) = await new DialogService(new LlmClient(http, broken.Url), TimeSpan.FromSeconds(2)).AskAsync(Bridge.Request);
            Assert.Equal(DialogSource.FallbackInvalid, source);
        }
        var (_, none) = await new DialogService(new LlmClient(http, "http://127.0.0.1:18199/"), TimeSpan.FromSeconds(2)).AskAsync(Bridge.Request);
        Assert.Equal(DialogSource.FallbackUnavailable, none);
        var (_, offline) = await new DialogService(null, TimeSpan.FromSeconds(2)).AskAsync(Bridge.Request);
        Assert.Equal(DialogSource.FallbackUnavailable, offline);
    }
}
