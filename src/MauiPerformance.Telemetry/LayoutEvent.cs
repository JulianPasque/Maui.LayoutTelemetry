namespace MauiPerformance.Telemetry;

/// <summary>
/// Zero-allocation struct capturing a single layout instrumentation event.
/// </summary>
internal readonly record struct LayoutEvent
{
    public long TimestampTicks { get; init; }
    public LayoutEventKind Kind { get; init; }
    public int DurationNanoseconds { get; init; }
    public string? ElementType { get; init; }
}

internal enum LayoutEventKind : byte
{
    Measure,
    Arrange
}
