using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace S0SteamFrame;

/// <summary>
/// Collects frame times without engine dependencies, so the math is unit-testable.
/// </summary>
public sealed class FrameStatistics
{
    private readonly List<double> _frameMs = new();

    public double BudgetMs { get; }

    public FrameStatistics(double targetFps)
    {
        if (targetFps <= 0) throw new ArgumentOutOfRangeException(nameof(targetFps));
        BudgetMs = 1000.0 / targetFps;
    }

    public int Count => _frameMs.Count;

    public void AddFrame(double milliseconds)
    {
        if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        _frameMs.Add(milliseconds);
    }

    /// <summary>Nearest-rank percentile, p in (0, 100].</summary>
    public double Percentile(double p)
    {
        if (_frameMs.Count == 0) return double.NaN;
        if (p <= 0 || p > 100) throw new ArgumentOutOfRangeException(nameof(p));
        var sorted = _frameMs.OrderBy(x => x).ToArray();
        var rank = (int)Math.Ceiling(p / 100.0 * sorted.Length);
        return sorted[Math.Max(rank, 1) - 1];
    }

    public double Max => _frameMs.Count == 0 ? double.NaN : _frameMs.Max();

    /// <summary>Frames slower than the budget (e.g. 11.11 ms at 90 FPS).</summary>
    public int FramesOverBudget => _frameMs.Count(x => x > BudgetMs);

    public string ToCsv()
    {
        var sb = new StringBuilder("frame,ms\n");
        for (var i = 0; i < _frameMs.Count; i++)
            sb.Append(i).Append(',').Append(_frameMs[i].ToString("F3", CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }
}
