namespace MauiPerformance.Telemetry;

/// <summary>
/// Platform-specific native render detection.
/// Detects the true first visual frame draw after a page appears.
/// </summary>
internal static partial class NativeRenderDetector
{
    /// <summary>
    /// Registers a one-shot callback for when the next native frame is drawn.
    /// Calls <paramref name="onFirstDraw"/> on the first visual completion frame.
    /// </summary>
    public static partial void RegisterFirstDrawCallback(Page page, Action onFirstDraw);
}
