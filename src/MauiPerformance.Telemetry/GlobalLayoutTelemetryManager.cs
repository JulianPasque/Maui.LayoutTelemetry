using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace MauiPerformance.Telemetry;

/// <summary>
/// Central telemetry engine that auto-instruments all pages, captures .NET 10 MAUI layout metrics,
/// and groups events into hardware-aware frame batches.
/// </summary>
public sealed class GlobalLayoutTelemetryManager : IDisposable
{
    private readonly MeterListener _meterListener;
    private readonly ActivityListener _activityListener;
    private readonly ConcurrentDictionary<string, PageTelemetrySession> _activeSessions = new();
    private readonly double _frameDurationMs;

    private string? _currentPageKey;

    public GlobalLayoutTelemetryManager()
    {
        _frameDurationMs = ComputeFrameDuration();

        _meterListener = new MeterListener();
        _meterListener.InstrumentPublished = OnInstrumentPublished;
        _meterListener.SetMeasurementEventCallback<int>(OnMeasurementInt);
        _meterListener.Start();

        _activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "Microsoft.Maui",
            Sample = (ref ActivityCreationOptions<ActivityContext> options) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(_activityListener);
    }

    internal PageTelemetrySession StartPageSession(Page page)
    {
        var pageName = page.GetType().Name;
        var session = new PageTelemetrySession(pageName, _frameDurationMs);
        var key = $"{pageName}_{page.Id}";

        _activeSessions[key] = session;
        _currentPageKey = key;

        return session;
    }

    internal void CompleteSession(Page page)
    {
        var key = $"{page.GetType().Name}_{page.Id}";
        if (!_activeSessions.TryRemove(key, out var session))
            return;

        session.MarkNativeDraw();
        var report = session.GenerateReport();
        ConsoleLayoutVisualizer.Render(report);
    }

    internal PageTelemetrySession? GetSession(Page page)
    {
        var key = $"{page.GetType().Name}_{page.Id}";
        return _activeSessions.TryGetValue(key, out var session) ? session : null;
    }

    private void OnInstrumentPublished(Instrument instrument, MeterListener listener)
    {
        if (instrument.Meter.Name.StartsWith("Microsoft.Maui") || instrument.Meter.Name is "System.Net.Http")
        {
            listener.EnableMeasurementEvents(instrument);
        }
    }

    private void OnMeasurementInt(Instrument instrument, int measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
    {
        if (_currentPageKey is null)
            return;

        if (!_activeSessions.TryGetValue(_currentPageKey, out var session))
            return;

        LayoutEventKind kind;
        switch (instrument.Name)
        {
            case "maui.layout.measure_duration":
                kind = LayoutEventKind.Measure;
                break;
            case "maui.layout.arrange_duration":
                kind = LayoutEventKind.Arrange;
                break;
            default:
                return;
        }

        string? elementType = null;
        foreach (var tag in tags)
        {
            if (tag.Key is "element.type" && tag.Value is string val)
            {
                elementType = val;
                break;
            }
        }

        session.RecordLayoutEvent(new LayoutEvent
        {
            TimestampTicks = Stopwatch.GetTimestamp(),
            Kind = kind,
            DurationNanoseconds = measurement,
            ElementType = elementType,
        });
    }

    private static double ComputeFrameDuration()
    {
        try
        {
            var refreshRate = DeviceDisplay.Current.MainDisplayInfo.RefreshRate;
            if (refreshRate > 0)
                return 1000.0 / refreshRate;
        }
        catch
        {
            // DeviceDisplay may not be available during early init
        }

        return 16.667;
    }

    public void Dispose()
    {
        _meterListener.Dispose();
        _activityListener.Dispose();
    }
}
