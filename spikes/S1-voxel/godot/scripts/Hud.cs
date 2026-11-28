using System;
using System.Linq;
using System.Text.Json;
using Godot;

namespace S1Viewer;

/// <summary>
/// Live numbers for the budget in docs/PERFORMANCE_BUDGET.md, plus a measurement run.
/// Press "measure" (M / Start) or launch with "-- --measure=60 [--camera=ego]" to record and write JSON to user://.
/// </summary>
public partial class Hud : CanvasLayer
{
    private Label _label = null!;
    private WorldView _world = null!;
    private CameraRig _rig = null!;
    private FrameStatistics? _run;
    private double _runLeft;
    private bool _quitAfterRun;
    private long _maxDrawCalls, _maxPrimitives, _sumDrawCalls;
    private ulong _lastTicks;
    private double _refresh;
    private string _lastResult = "";
    private bool _foveation = true;

    public override void _Ready()
    {
        _label = new Label { Position = new Vector2(16, 16) };
        AddChild(_label);
        _world = GetNode<WorldView>("../WorldView");
        _rig = GetNode<CameraRig>("../CameraRig");
        _lastTicks = Time.GetTicksUsec();

        var args = OS.GetCmdlineUserArgs();
        _foveation = !args.Contains("--vrs=off");
        Foveation.Apply(GetViewport(), _foveation);
        if (args.Contains("--camera=ego")) _rig.SetMode(CameraRig.Mode.FirstPerson);
        var measure = args.FirstOrDefault(a => a.StartsWith("--measure=", StringComparison.Ordinal));
        if (measure != null && double.TryParse(measure["--measure=".Length..], System.Globalization.CultureInfo.InvariantCulture, out var sec))
        {
            StartRun(sec);
            _quitAfterRun = true;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("measure") && _run == null) StartRun(30);
        if (e.IsActionPressed("toggle_foveation"))
        {
            _foveation = !_foveation;
            Foveation.Apply(GetViewport(), _foveation);
        }
    }

    private void StartRun(double seconds)
    {
        _run = new FrameStatistics(90);
        _runLeft = seconds;
        _maxDrawCalls = _maxPrimitives = _sumDrawCalls = 0;
    }

    public override void _Process(double delta)
    {
        var now = Time.GetTicksUsec();
        var frameMs = (now - _lastTicks) / 1000.0;
        _lastTicks = now;

        var drawCalls = (long)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        var primitives = (long)Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
        var videoMb = Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1024 / 1024;

        if (_run != null)
        {
            _run.AddFrame(frameMs);
            _maxDrawCalls = Math.Max(_maxDrawCalls, drawCalls);
            _maxPrimitives = Math.Max(_maxPrimitives, primitives);
            _sumDrawCalls += drawCalls;
            _runLeft -= delta;
            if (_runLeft <= 0) FinishRun(videoMb);
        }

        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.25;
        var cut = _world.CutY == VoxelCore.GreedyMesher.NoCut ? "aus" : _world.CutY.ToString();
        _label.Text =
            $"{_rig.Current}  {Engine.GetFramesPerSecond():F0} FPS  {frameMs:F2} ms\n" +
            $"Draw Calls {drawCalls} (Budget 300)  Dreiecke {primitives:N0} (Budget 750.000)\n" +
            $"VRAM {videoMb:F0} MB  Chunks {_world.ChunkCount}  Schnitt {cut}  Foveation {(_foveation ? "fest" : "aus")}\n" +
            $"Edit {_world.LastEditMs:F2} ms  Rebuild {_world.LastRebuildMs:F0} ms  Gen {_world.GenerateMs:F0} ms\n" +
            (_run != null ? $"Messung läuft: {_runLeft:F0} s\n" : _lastResult) +
            "Tab/Y Kamera  Q/E LB/RB drehen  C/Steuerkreuz Schnitt  LMB/A setzen  RMB/B abbauen  M/Start messen  F/X Foveation";
    }

    private void FinishRun(double videoMb)
    {
        var run = _run!;
        _run = null;
        var summary = new
        {
            camera = _rig.Current.ToString(),
            foveation = _foveation ? "fixed-vrs" : "off",
            area_m = _world.AreaMeters,
            view_distance_m = _rig.ViewDistance,
            cut_y = _world.CutY == VoxelCore.GreedyMesher.NoCut ? (int?)null : _world.CutY,
            gpu = RenderingServer.GetVideoAdapterName(),
            renderer = ProjectSettings.GetSetting("rendering/renderer/rendering_method").AsString(),
            viewport = GetViewport().GetVisibleRect().Size.ToString(),
            frames = run.Count,
            p50_ms = run.Percentile(50),
            p95_ms = run.Percentile(95),
            p99_ms = run.Percentile(99),
            max_ms = run.Max,
            frames_over_11_11_ms = run.FramesOverBudget,
            draw_calls_avg = run.Count == 0 ? 0 : (double)_sumDrawCalls / run.Count,
            draw_calls_max = _maxDrawCalls,
            triangles_max = _maxPrimitives,
            video_mem_mb = videoMb,
            last_edit_ms = _world.LastEditMs,
            generate_ms = _world.GenerateMs,
        };
        var path = $"user://s1_{DateTime.Now:yyyyMMdd-HHmmss}_{_rig.Current}.json";
        using (var file = FileAccess.Open(path, FileAccess.ModeFlags.Write))
            file.StoreString(JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        _lastResult = $"Letzte Messung: p99 {run.Percentile(99):F2} ms, {run.FramesOverBudget} Frames > 11,11 ms\n";
        GD.Print($"S1 measurement written to {ProjectSettings.GlobalizePath(path)}");
        if (_quitAfterRun) GetTree().Quit();
    }
}
