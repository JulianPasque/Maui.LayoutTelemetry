using System.Diagnostics;

namespace MauiPerformance.Telemetry;

/// <summary>
/// Tracks the full lifecycle timeline of a single page navigation.
/// Groups rapid-fire layout events into cascade batches based on device frame duration.
/// </summary>
internal sealed class PageTelemetrySession
{
    private readonly string _pageName;
    private readonly double _frameDurationMs;
    private readonly long _createdTicks;
    private readonly List<LayoutCascadeBatch> _batches = new();
    private readonly List<LayoutEvent> _pendingEvents = new();
    private readonly object _lock = new();

    private long _constructorEndTicks;
    private long _appearingTicks;
    private long _nativeDrawTicks;
    private long _lastEventTicks;
    private bool _isCompleted;

    public PageTelemetrySession(string pageName, double frameDurationMs)
    {
        _pageName = pageName;
        _frameDurationMs = frameDurationMs;
        _createdTicks = Stopwatch.GetTimestamp();
    }

    public string PageName => _pageName;
    public bool IsCompleted => _isCompleted;

    public void MarkConstructorEnd()
    {
        _constructorEndTicks = Stopwatch.GetTimestamp();
    }

    public void MarkAppearing()
    {
        _appearingTicks = Stopwatch.GetTimestamp();
    }

    public void MarkNativeDraw()
    {
        if (_isCompleted) return;

        _nativeDrawTicks = Stopwatch.GetTimestamp();
        _isCompleted = true;

        lock (_lock)
        {
            FlushPendingBatch();
        }
    }

    public void RecordLayoutEvent(LayoutEvent evt)
    {
        if (_isCompleted) return;

        lock (_lock)
        {
            var nowTicks = evt.TimestampTicks;

            if (_pendingEvents.Count > 0 && TicksToMs(nowTicks - _lastEventTicks) > _frameDurationMs)
            {
                FlushPendingBatch();
            }

            _pendingEvents.Add(evt);
            _lastEventTicks = nowTicks;
        }
    }

    public TelemetryReport GenerateReport()
    {
        lock (_lock)
        {
            FlushPendingBatch();
        }

        var createdToConstructor = TicksToMs(_constructorEndTicks - _createdTicks);
        var constructorToAppearing = _appearingTicks > 0 ? TicksToMs(_appearingTicks - _constructorEndTicks) : 0;
        var appearingToNativeDraw = _nativeDrawTicks > 0 && _appearingTicks > 0 ? TicksToMs(_nativeDrawTicks - _appearingTicks) : 0;
        var totalDuration = TicksToMs((_nativeDrawTicks > 0 ? _nativeDrawTicks : Stopwatch.GetTimestamp()) - _createdTicks);

        var totalLayoutTimeNs = 0L;
        var totalMeasureCount = 0;
        var totalArrangeCount = 0;

        foreach (var batch in _batches)
        {
            totalMeasureCount += batch.MeasureCount;
            totalArrangeCount += batch.ArrangeCount;
            totalLayoutTimeNs += batch.TotalDurationNanoseconds;
        }

        var totalLayoutTimeMs = totalLayoutTimeNs / 1_000_000.0;
        var missingTimeMs = totalDuration - totalLayoutTimeMs - createdToConstructor;

        return new TelemetryReport
        {
            PageName = _pageName,
            FrameDurationMs = _frameDurationMs,
            TotalDurationMs = totalDuration,
            ConstructorDurationMs = createdToConstructor,
            ConstructorToAppearingMs = constructorToAppearing,
            AppearingToNativeDrawMs = appearingToNativeDraw,
            Batches = _batches.ToList(),
            TotalMeasureCount = totalMeasureCount,
            TotalArrangeCount = totalArrangeCount,
            TotalLayoutTimeMs = totalLayoutTimeMs,
            MissingTimeMs = Math.Max(0, missingTimeMs),
        };
    }

    private void FlushPendingBatch()
    {
        if (_pendingEvents.Count == 0) return;

        var batch = new LayoutCascadeBatch
        {
            BatchIndex = _batches.Count,
            StartOffsetMs = TicksToMs(_pendingEvents[0].TimestampTicks - _createdTicks),
            Events = _pendingEvents.ToList(),
            MeasureCount = _pendingEvents.Count(e => e.Kind == LayoutEventKind.Measure),
            ArrangeCount = _pendingEvents.Count(e => e.Kind == LayoutEventKind.Arrange),
            TotalDurationNanoseconds = _pendingEvents.Sum(e => (long)e.DurationNanoseconds),
        };

        _batches.Add(batch);
        _pendingEvents.Clear();
    }

    private static double TicksToMs(long ticks)
    {
        return ticks * 1000.0 / Stopwatch.Frequency;
    }
}

internal sealed class LayoutCascadeBatch
{
    public int BatchIndex { get; init; }
    public double StartOffsetMs { get; init; }
    public List<LayoutEvent> Events { get; init; } = new();
    public int MeasureCount { get; init; }
    public int ArrangeCount { get; init; }
    public long TotalDurationNanoseconds { get; init; }
    public double TotalDurationMs => TotalDurationNanoseconds / 1_000_000.0;
}

internal sealed class TelemetryReport
{
    public string PageName { get; init; } = "";
    public double FrameDurationMs { get; init; }
    public double TotalDurationMs { get; init; }
    public double ConstructorDurationMs { get; init; }
    public double ConstructorToAppearingMs { get; init; }
    public double AppearingToNativeDrawMs { get; init; }
    public List<LayoutCascadeBatch> Batches { get; init; } = new();
    public int TotalMeasureCount { get; init; }
    public int TotalArrangeCount { get; init; }
    public double TotalLayoutTimeMs { get; init; }
    public double MissingTimeMs { get; init; }
}
