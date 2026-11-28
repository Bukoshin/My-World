using System;
using System.Collections.Generic;
using System.Linq;

namespace S1Viewer;

/// <summary>Frame time collection with nearest-rank percentiles (same logic as spike S0).</summary>
public sealed class FrameStatistics
{
    private readonly List<double> _frameMs = new();

    public FrameStatistics(double targetFps) => BudgetMs = 1000.0 / targetFps;

    public double BudgetMs { get; }
    public int Count => _frameMs.Count;
    public void AddFrame(double ms) => _frameMs.Add(ms);
    public double Max => _frameMs.Count == 0 ? double.NaN : _frameMs.Max();
    public int FramesOverBudget => _frameMs.Count(x => x > BudgetMs);

    public double Percentile(double p)
    {
        if (_frameMs.Count == 0) return double.NaN;
        var sorted = _frameMs.OrderBy(x => x).ToArray();
        return sorted[Math.Max((int)Math.Ceiling(p / 100.0 * sorted.Length), 1) - 1];
    }
}
