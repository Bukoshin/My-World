using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NpcDialog;

// S5 spike: measures a local llama-server for NPC dialog.
// S5 bench [url=http://127.0.0.1:8080] [runs=100] [--no-schema]   real model (Alex's PC, RTX 2070)
// S5 fallback                                                     template answers without a model (Steam Frame path)
// S5 selftest                                                     the bench against a fake server, proves the tool works
var mode = args.Length > 0 ? args[0] : "selftest";
var positional = args.Skip(1).Where(a => !a.StartsWith("--")).ToList();
var useSchema = !args.Contains("--no-schema");
Console.WriteLine($"Machine: {Environment.ProcessorCount} logical CPUs, {RuntimeInformation.OSArchitecture}, {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");

switch (mode)
{
    case "bench":
        return await Bench(positional.ElementAtOrDefault(0) ?? "http://127.0.0.1:8080", int.Parse(positional.ElementAtOrDefault(1) ?? "100"), useSchema) ? 0 : 1;
    case "fallback":
        return Fallback() ? 0 : 1;
    case "selftest":
    {
        using var fake = new FakeLlamaServer(18080, q => DialogSchema.ToJson(FallbackDialog.Answer(Scenarios.All.First(s => s.Request.PlayerQuestion == q).Request)));
        Console.WriteLine("Self-test against a fake llama-server (no model, fixed delays). The numbers below say nothing about a real LLM.");
        var ok = await Bench(fake.Url, 16, useSchema) & Fallback();
        return ok ? 0 : 1;
    }
    default:
        Console.Error.WriteLine($"Unknown mode {mode}");
        return 2;
}

static bool Fallback()
{
    Console.WriteLine("\n== fallback: template answers without a model ==");
    var ok = true;
    foreach (var s in Scenarios.All)
    {
        var r = FallbackDialog.Answer(s.Request);
        var valid = DialogSchema.Validate(DialogSchema.ToJson(r), s.Request.Memories, out var error) != null
                    && FactCheck.IsGrounded(r, s.Request.Memories, out error);
        var consistent = Consistent(r.MemoryIds, s.ExpectedMemoryIds);
        var noWrongFact = r.MemoryIds.All(s.ExpectedMemoryIds.Contains); // may say "I don't know", never cite the wrong thing
        ok &= valid && noWrongFact;
        Console.WriteLine($"{s.Name,-20} valid {valid,-5} consistent {consistent,-5} \"{r.Say}\" {error}");
    }
    Console.WriteLine($"fallback (all valid, never cites a wrong memory): {(ok ? "PASS" : "FAIL")}");
    return ok;
}

static bool Consistent(IReadOnlyList<int> cited, IReadOnlyList<int> expected) =>
    expected.Count == 0 ? cited.Count == 0 : expected.All(cited.Contains);

static async Task<bool> Bench(string url, int runs, bool useSchema)
{
    Console.WriteLine($"\n== bench: {url}, {runs} runs, JSON schema {(useSchema ? "on" : "off")} ==");
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
    try
    {
        var health = await http.GetStringAsync(url.TrimEnd('/') + "/health");
        var models = JsonNode.Parse(await http.GetStringAsync(url.TrimEnd('/') + "/v1/models"));
        Console.WriteLine($"server health {health.Trim()}, model {models?["data"]?[0]?["id"]}");
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        Console.WriteLine($"llama-server not reachable at {url}: {e.Message}");
        Console.WriteLine("Start it first, see README. RESULT: FAIL");
        return false;
    }

    var client = new LlmClient(http, url) { UseSchema = useSchema };
    await client.CompleteAsync(Scenarios.All[0].Request); // warm-up: loads weights into cache, not measured

    using var gpu = new GpuSampler();
    var rows = new List<(Scenario S, LlmResult R, bool Valid, bool Consistent, bool Grounded, string? Error)>();
    for (var i = 0; i < runs; i++)
    {
        var s = Scenarios.All[i % Scenarios.All.Count];
        var r = await client.CompleteAsync(s.Request);
        var parsed = DialogSchema.Validate(r.Text, s.Request.Memories, out var error);
        var consistent = parsed != null && Consistent(parsed.MemoryIds, s.ExpectedMemoryIds);
        string? factProblem = null;
        var grounded = parsed != null && FactCheck.IsGrounded(parsed, s.Request.Memories, out factProblem);
        rows.Add((s, r, parsed != null, consistent, grounded, error ?? factProblem));
        if ((i + 1) % 10 == 0) Console.WriteLine($"  {i + 1}/{runs}, last answer start {r.FirstSayMs:F0} ms");
    }

    var say = rows.Where(x => x.R.FirstSayMs >= 0).Select(x => x.R.FirstSayMs).ToList();
    var validRate = rows.Count(x => x.Valid) / (double)rows.Count;
    var consistentRate = rows.Count(x => x.Consistent) / (double)rows.Count;
    var p95Say = Percentile(say, 0.95);
    Console.WriteLine($"first token: {Stats(rows.Select(x => x.R.FirstTokenMs).ToList())}");
    Console.WriteLine($"answer text starts (\"say\"): {Stats(say)}");
    Console.WriteLine($"complete answer: {Stats(rows.Select(x => x.R.TotalMs).ToList())}");
    var tps = rows.Where(x => x.R.TokensPerSecond != null).Select(x => x.R.TokensPerSecond!.Value).ToList();
    if (tps.Count > 0) Console.WriteLine($"generation speed (llama-server timings): {Stats(tps, "tok/s", "F1")}");
    var groundedRate = rows.Count(x => x.Grounded) / (double)rows.Count;
    Console.WriteLine($"valid JSON per schema: {validRate:P1}; cites the right memories: {consistentRate:P1}; text passes fact check: {groundedRate:P1}");
    foreach (var g in rows.Where(x => !x.Valid || !x.Grounded).GroupBy(x => x.Error).OrderByDescending(g => g.Count()).Take(5))
        Console.WriteLine($"  rejected x{g.Count()}: {g.Key}");
    foreach (var g in rows.GroupBy(x => x.S.Name))
        Console.WriteLine($"  {g.Key,-20} consistent {g.Count(x => x.Consistent)}/{g.Count()}  e.g. {Short(g.First().R.Text)}");
    gpu.Print();

    var dir = Path.GetFullPath("results");
    Directory.CreateDirectory(dir);
    var file = Path.Combine(dir, $"s5-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
    var csv = new StringBuilder("scenario,first_token_ms,first_say_ms,total_ms,tokens_per_s,valid,consistent,grounded,error,text\n");
    foreach (var x in rows)
        csv.AppendLine(string.Join(',', Q(x.S.Name), F(x.R.FirstTokenMs), F(x.R.FirstSayMs), F(x.R.TotalMs), F(x.R.TokensPerSecond ?? -1), x.Valid, x.Consistent, x.Grounded, Q(x.Error ?? ""), Q(x.R.Text)));
    await File.WriteAllTextAsync(file, csv.ToString());
    Console.WriteLine($"CSV: {file}");

    var pass = say.Count == rows.Count && p95Say < 2000 && validRate >= 0.95;
    Console.WriteLine($"S5 criteria (answer starts p95 < 2 s, >= 95 % valid JSON): {(pass ? "PASS" : "FAIL")}");
    Console.WriteLine("Not measured here: whether the game stays smooth. Run the S1 viewer at the same time, see README.");
    return pass;

    static string Q(string s) => "\"" + s.Replace("\"", "\"\"").Replace("\n", " ") + "\"";
    static string F(double v) => v.ToString("F1", CultureInfo.InvariantCulture);
    static string Short(string s) => s.Length > 90 ? s[..90].Replace("\n", " ") + "…" : s.Replace("\n", " ");
}

static double Percentile(List<double> v, double q) => v.Count == 0 ? double.NaN : v.OrderBy(x => x).ElementAt(Math.Min(v.Count - 1, (int)(q * v.Count)));

static string Stats(List<double> v, string unit = "ms", string format = "F0") =>
    v.Count == 0 ? "no samples" : $"p50 {Percentile(v, 0.5).ToString(format)} {unit}, p95 {Percentile(v, 0.95).ToString(format)} {unit}, max {v.Max().ToString(format)} {unit} ({v.Count} samples)";

/// <summary>Samples nvidia-smi once per second while the bench runs, if it exists.</summary>
sealed class GpuSampler : IDisposable
{
    private readonly List<(double MemMb, double Util)> _samples = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _task;
    private string? _error;

    public GpuSampler() => _task = Task.Run(async () =>
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var psi = new ProcessStartInfo("nvidia-smi", "--query-gpu=memory.used,memory.total,utilization.gpu --format=csv,noheader,nounits") { RedirectStandardOutput = true };
                using var p = Process.Start(psi)!;
                var parts = (await p.StandardOutput.ReadToEndAsync()).Split(',', StringSplitOptions.TrimEntries);
                lock (_samples) _samples.Add((double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[2], CultureInfo.InvariantCulture)));
                Total = double.Parse(parts[1], CultureInfo.InvariantCulture);
            }
            catch (Exception e) { _error = e.Message; return; }
            try { await Task.Delay(1000, _cts.Token); } catch (OperationCanceledException) { return; }
        }
    });

    private double Total { get; set; }

    public void Print()
    {
        lock (_samples)
        {
            if (_samples.Count == 0) { Console.WriteLine($"GPU: no nvidia-smi samples ({_error ?? "none yet"})"); return; }
            Console.WriteLine($"GPU: VRAM used max {_samples.Max(s => s.MemMb):F0} of {Total:F0} MiB, utilization mean {_samples.Average(s => s.Util):F0} %, max {_samples.Max(s => s.Util):F0} %");
        }
    }

    public void Dispose() { _cts.Cancel(); try { _task.Wait(2000); } catch (AggregateException) { } }
}
