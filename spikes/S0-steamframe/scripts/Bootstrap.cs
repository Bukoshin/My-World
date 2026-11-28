using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text.Json;
using Godot;

namespace S0SteamFrame;

/// <summary>
/// S0 entry point. Starts VR (OpenXR) or flat mode, records frame times and GC data,
/// and writes results to user:// when the run ends.
///
/// User arguments (after "--"):
///   --flat            force non-VR mode (virtual screen on the Steam Frame)
///   --duration=SEC    measurement length in seconds (default 60; S0 acceptance run: 3600)
///   --cubes=N         number of cubes in the load scene (default 4096)
///   --gc-stress=KB    allocate KB of garbage per frame to provoke GC pauses (default 0)
///   --target-fps=N    frame budget target (default 90)
/// </summary>
public partial class Bootstrap : Node3D
{
    private FrameStatistics _stats = null!;
    private double _startupMs;
    private double _durationSec = 60;
    private int _gcStressKb;
    private bool _xrActive;
    private float _refreshRate;
    private ulong _lastTicksUsec;
    private double _elapsedSec;
    private const double WarmupSec = 2.0;
    private double _labelTimer;
    private TimeSpan _gcPauseAtStart;
    private int[] _gcCountsAtStart = new int[3];
    private bool _finished;
    private Label3D _label = null!;
    private Label _flatLabel = null!;

    // Prevents the GC stress allocations from being optimized away.
    private byte[]? _sink;

    public override void _Ready()
    {
        _startupMs = (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;

        var args = OS.GetCmdlineUserArgs();
        var flat = args.Contains("--flat");
        _durationSec = ArgDouble(args, "--duration=", 60);
        _gcStressKb = (int)ArgDouble(args, "--gc-stress=", 0);
        var targetFps = ArgDouble(args, "--target-fps=", 90);
        GetNode<LoadScene>("Load").Build((int)ArgDouble(args, "--cubes=", 4096));

        _stats = new FrameStatistics(targetFps);
        _label = GetNode<Label3D>("XROrigin3D/XRCamera3D/StatsLabel");
        _flatLabel = new Label { Position = new Vector2(16, 16) };
        var overlay = new CanvasLayer();
        AddChild(overlay);
        overlay.AddChild(_flatLabel);

        var xr = XRServer.FindInterface("OpenXR") as OpenXRInterface;
        if (!flat && xr != null && xr.IsInitialized())
        {
            GetViewport().UseXR = true;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            _refreshRate = PickRefreshRate(xr, (float)targetFps);
            Engine.PhysicsTicksPerSecond = (int)Mathf.Round(_refreshRate);
            _xrActive = true;
        }
        else
        {
            GetNode<Camera3D>("FlatCamera").Current = true;
            _refreshRate = (float)DisplayServer.ScreenGetRefreshRate();
            if (!flat) GD.PushWarning("OpenXR not initialized, running flat.");
        }

        _gcPauseAtStart = GC.GetTotalPauseDuration();
        for (var g = 0; g < 3; g++) _gcCountsAtStart[g] = GC.CollectionCount(g);
        _lastTicksUsec = Time.GetTicksUsec();
        GD.Print($"S0 start: xr={_xrActive} refresh={_refreshRate} arch={RuntimeInformation.ProcessArchitecture} startup={_startupMs:F0}ms");
    }

    public override void _Process(double delta)
    {
        if (_finished) return;

        var now = Time.GetTicksUsec();
        _elapsedSec += delta;
        // Skip the warm-up: shader compilation and loading distort the first frames.
        if (_elapsedSec > WarmupSec) _stats.AddFrame((now - _lastTicksUsec) / 1000.0);
        _lastTicksUsec = now;

        if (_gcStressKb > 0) _sink = new byte[_gcStressKb * 1024];

        _labelTimer += delta;
        if (_labelTimer >= 0.5)
        {
            _labelTimer = 0;
            var text = $"S0 {(_xrActive ? "VR" : "Flat")}  {Engine.GetFramesPerSecond():F0} FPS\n" +
                       $"p99 {_stats.Percentile(99):F2} ms  over budget {_stats.FramesOverBudget}\n" +
                       $"{_elapsedSec:F0}/{_durationSec:F0} s";
            _label.Text = text;
            _flatLabel.Text = text;
        }

        if (_elapsedSec >= _durationSec + WarmupSec) Finish();
    }

    private void Finish()
    {
        _finished = true;
        var summary = new
        {
            mode = _xrActive ? "vr" : "flat",
            architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            os = RuntimeInformation.OSDescription,
            dotnet = RuntimeInformation.FrameworkDescription,
            renderer = ProjectSettings.GetSetting("rendering/renderer/rendering_method").AsString(),
            gpu = RenderingServer.GetVideoAdapterName(),
            viewport = GetViewport().GetVisibleRect().Size.ToString(),
            refresh_rate = _refreshRate,
            duration_s = _elapsedSec - WarmupSec,
            warmup_s = WarmupSec,
            frames = _stats.Count,
            budget_ms = _stats.BudgetMs,
            p50_ms = _stats.Percentile(50),
            p95_ms = _stats.Percentile(95),
            p99_ms = _stats.Percentile(99),
            max_ms = _stats.Max,
            frames_over_budget = _stats.FramesOverBudget,
            startup_ms = _startupMs,
            gc_pause_total_ms = (GC.GetTotalPauseDuration() - _gcPauseAtStart).TotalMilliseconds,
            gc_gen0 = GC.CollectionCount(0) - _gcCountsAtStart[0],
            gc_gen1 = GC.CollectionCount(1) - _gcCountsAtStart[1],
            gc_gen2 = GC.CollectionCount(2) - _gcCountsAtStart[2],
            gc_mode = GCSettings.IsServerGC ? "server" : "workstation",
            gc_stress_kb_per_frame = _gcStressKb,
        };

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        Write($"user://s0_{stamp}_summary.json", JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        Write($"user://s0_{stamp}_frames.csv", _stats.ToCsv());
        GD.Print($"S0 done. Results in {ProjectSettings.GlobalizePath("user://")}");
        GetTree().Quit();
    }

    private static void Write(string path, string content)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        file.StoreString(content);
    }

    private static float PickRefreshRate(OpenXRInterface xr, float target)
    {
        var rates = xr.GetAvailableDisplayRefreshRates().Select(v => v.AsSingle()).ToArray();
        if (rates.Length == 0) return xr.DisplayRefreshRate;
        // Prefer exactly the target, otherwise the closest rate at or above it.
        var pick = rates.Where(r => r >= target - 0.5f).DefaultIfEmpty(rates.Max()).Min();
        xr.DisplayRefreshRate = pick;
        return pick;
    }

    private static double ArgDouble(string[] args, string prefix, double fallback)
    {
        var arg = args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
        return arg != null && double.TryParse(arg[prefix.Length..], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }
}
