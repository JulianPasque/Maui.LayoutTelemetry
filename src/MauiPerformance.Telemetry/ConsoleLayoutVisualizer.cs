using System.Diagnostics;
using System.Text;

namespace MauiPerformance.Telemetry;

/// <summary>
/// Renders a "Flame-Graph-Style" ASCII timeline of a page telemetry session
/// to the debug console. Uses a pooled StringBuilder to avoid GC pressure
/// during the formatting pass.
/// </summary>
internal static class ConsoleLayoutVisualizer
{
    [ThreadStatic] private static StringBuilder? t_builder;

    private const int TimestampColumnWidth = 16;
    private const int BarWidth = 8;

    public static void Render(TelemetryReport report)
    {
        var sb = RentBuilder();

        RenderHeader(sb, report);
        RenderLifecycleTimeline(sb, report);
        RenderCascadeBatches(sb, report);
        RenderSummaryTable(sb, report);

        var output = sb.ToString();
        Debug.Write(output);

        sb.Clear();
        t_builder = sb;
    }

    private static void RenderHeader(StringBuilder sb, TelemetryReport report)
    {
        var refreshHz = 1000.0 / report.FrameDurationMs;

        sb.AppendLine();
        sb.AppendLine("╔════════════════════════════════════════════════════════════════════════");
        sb.Append("║ SESSION START: [").Append(report.PageName).AppendLine("]");
        sb.Append("║ Hardware Detected: ")
          .Append(refreshHz.ToString("F0")).Append(" Hz Refresh Rate (1 Frame = ")
          .Append(report.FrameDurationMs.ToString("F2")).AppendLine(" ms)");
        sb.AppendLine("╚════════════════════════════════════════════════════════════════════════");
        sb.AppendLine();
    }

    private static void RenderLifecycleTimeline(StringBuilder sb, TelemetryReport report)
    {
        sb.AppendLine("  ┌─── LIFECYCLE ────────────────────────────────────────────────────────");

        AppendTimestamp(sb, 0);
        sb.AppendLine("  │  ⚡ [Constructor / XAML Inflation]");

        var constructorEnd = report.ConstructorDurationMs;
        AppendTimestamp(sb, constructorEnd);
        sb.Append("  │     └─ Completed in ").Append(constructorEnd.ToString("F2")).AppendLine(" ms");

        var appearingMs = constructorEnd + report.ConstructorToAppearingMs;
        var gap = report.ConstructorToAppearingMs;
        if (gap > report.FrameDurationMs)
        {
            AppendTimestamp(sb, constructorEnd);
            sb.Append("  │  🛑 [Thread Blocked] gap of ").Append(gap.ToString("F2"))
              .Append(" ms (").Append((gap / report.FrameDurationMs).ToString("F1"))
              .AppendLine(" frames)");
        }

        sb.AppendLine("  │");

        AppendTimestamp(sb, appearingMs);
        sb.AppendLine("  │  👁️ [OnAppearing]");

        sb.AppendLine("  │");

        AppendTimestamp(sb, report.TotalDurationMs);
        sb.AppendLine("  │  🎨 [Native Draw Complete]");

        sb.AppendLine("  └─────────────────────────────────────────────────────────────────────");
        sb.AppendLine();
    }

    private static void RenderCascadeBatches(StringBuilder sb, TelemetryReport report)
    {
        if (report.Batches.Count == 0)
        {
            sb.AppendLine("  (no layout cascade batches recorded)");
            sb.AppendLine();
            return;
        }

        sb.Append("  ┌─── LAYOUT CASCADES (").Append(report.Batches.Count)
          .Append(" batch").Append(report.Batches.Count != 1 ? "es" : "")
          .AppendLine(") ──────────────────────────────────────");

        double previousBatchEndMs = 0;

        for (var i = 0; i < report.Batches.Count; i++)
        {
            var batch = report.Batches[i];
            var batchDurationMs = batch.TotalDurationMs;
            var idleBeforeBatch = batch.StartOffsetMs - previousBatchEndMs;

            if (i > 0 && idleBeforeBatch > report.FrameDurationMs)
            {
                AppendTimestamp(sb, previousBatchEndMs);
                sb.Append("  │  🛑 [Thread Blocked] ").Append(idleBeforeBatch.ToString("F2"))
                  .Append(" ms idle (").Append((idleBeforeBatch / report.FrameDurationMs).ToString("F1"))
                  .AppendLine(" frames)");
            }

            AppendTimestamp(sb, batch.StartOffsetMs);
            sb.Append("  │  ┌─ Frame Batch #").Append(batch.BatchIndex);
            if (batchDurationMs > report.FrameDurationMs)
                sb.Append("  ⚠️ OVER BUDGET");
            sb.AppendLine();

            var budgetRatio = Math.Min(batchDurationMs / report.FrameDurationMs, 1.0);
            var filledCells = (int)Math.Round(budgetRatio * BarWidth);
            var emptyCells = BarWidth - filledCells;
            var idleMs = Math.Max(0, report.FrameDurationMs - batchDurationMs);
            var pct = budgetRatio * 100;

            AppendTimestamp(sb, batch.StartOffsetMs);
            sb.Append("  │  │  [");
            sb.Append('█', filledCells);
            sb.Append('░', emptyCells);
            sb.Append("] ").Append(pct.ToString("F0")).Append("% Frame Budget (")
              .Append(batchDurationMs.ToString("F2")).Append(" ms Layout / ")
              .Append(idleMs.ToString("F2")).AppendLine(" ms Idle)");

            var groups = GroupEventsByType(batch.Events);
            foreach (var (elementType, measureCount, arrangeCount, totalNs) in groups)
            {
                var shortName = ShortenTypeName(elementType);
                var totalMs = totalNs / 1_000_000.0;

                AppendTimestamp(sb, batch.StartOffsetMs);
                sb.Append("  │  │  ");

                if (measureCount > 0)
                {
                    sb.Append("📐 Measure ×").Append(measureCount);
                    if (arrangeCount > 0) sb.Append("  ");
                }
                if (arrangeCount > 0)
                {
                    sb.Append("📍 Arrange ×").Append(arrangeCount);
                }

                sb.Append("  ").Append(shortName)
                  .Append(" (").Append(totalMs.ToString("F3")).AppendLine(" ms)");
            }

            AppendTimestamp(sb, batch.StartOffsetMs + batchDurationMs);
            sb.Append("  │  └─ Σ Measure: ").Append(batch.MeasureCount)
              .Append("  Arrange: ").Append(batch.ArrangeCount)
              .Append("  Duration: ").Append(batchDurationMs.ToString("F3")).AppendLine(" ms");

            previousBatchEndMs = batch.StartOffsetMs + batchDurationMs;

            if (i < report.Batches.Count - 1)
                sb.AppendLine("  │");
        }

        sb.AppendLine("  └─────────────────────────────────────────────────────────────────────");
        sb.AppendLine();
    }

    private static void RenderSummaryTable(StringBuilder sb, TelemetryReport report)
    {
        sb.AppendLine();
        var ttp = report.TotalDurationMs;
        var layoutMs = report.TotalLayoutTimeMs;
        var gapMs = report.MissingTimeMs + report.ConstructorDurationMs;
        var layoutPct = ttp > 0 ? (layoutMs / ttp) * 100.0 : 0;
        var gapPct = ttp > 0 ? (gapMs / ttp) * 100.0 : 0;
        var framesDropped = (int)Math.Floor(ttp / report.FrameDurationMs);
        var riskLabel = gapPct > 60 ? "⚠️ HIGH RISK" : gapPct > 30 ? "⚠️ MODERATE" : "✅ OK";

        sb.AppendLine("  ┌───────────────────────────────────────────────────────────────────────┐");
        sb.AppendLine("  │ PERFORMANCE BUDGET SUMMARY                                           │");
        sb.AppendLine("  ├────────────────────────────────────┬──────────────────────────────────┤");

        sb.Append("  │ Total Time to Pixels (TTP):       │ ");
        AppendFixedWidth(sb, FormatMs(ttp), 33);
        sb.AppendLine("│");

        sb.Append("  │ Layout Math (Measure/Arrange):    │ ");
        var layoutStr = $"{FormatMs(layoutMs)}  ({layoutPct:F1}%)";
        AppendFixedWidth(sb, layoutStr, 33);
        sb.AppendLine("│");

        sb.Append("  │ Main Thread Gaps / Inflation:     │ ");
        var gapStr = $"{FormatMs(gapMs)}  ({gapPct:F1}%)  {riskLabel}";
        AppendFixedWidth(sb, gapStr, 33);
        sb.AppendLine("│");

        sb.Append("  │ Target Frame Budget Status:       │ ");
        var frameStr = framesDropped > 0
            ? $"{framesDropped} Frames Dropped during Inflation"
            : "No frames dropped ✅";
        AppendFixedWidth(sb, frameStr, 33);
        sb.AppendLine("│");

        sb.AppendLine("  ├────────────────────────────────────┼──────────────────────────────────┤");

        sb.Append("  │ Constructor Duration:             │ ");
        AppendFixedWidth(sb, FormatMs(report.ConstructorDurationMs), 33);
        sb.AppendLine("│");

        sb.Append("  │ Constructor → OnAppearing:        │ ");
        AppendFixedWidth(sb, FormatMs(report.ConstructorToAppearingMs), 33);
        sb.AppendLine("│");

        sb.Append("  │ OnAppearing → Native Draw:        │ ");
        AppendFixedWidth(sb, FormatMs(report.AppearingToNativeDrawMs), 33);
        sb.AppendLine("│");

        sb.Append("  │ Total Measure Passes:             │ ");
        AppendFixedWidth(sb, report.TotalMeasureCount.ToString(), 33);
        sb.AppendLine("│");

        sb.Append("  │ Total Arrange Passes:             │ ");
        AppendFixedWidth(sb, report.TotalArrangeCount.ToString(), 33);
        sb.AppendLine("│");

        sb.AppendLine("  └────────────────────────────────────┴──────────────────────────────────┘");
        sb.AppendLine();
    }

    private static void AppendTimestamp(StringBuilder sb, double ms)
    {
        var formatted = ms.ToString("F1");
        var padding = TimestampColumnWidth - 8 - formatted.Length;
        sb.Append("[T +");
        if (padding > 0) sb.Append(' ', padding);
        sb.Append(formatted).Append(" ms]");
    }

    private static void AppendFixedWidth(StringBuilder sb, string value, int width)
    {
        sb.Append(value);
        var remaining = width - value.Length;
        if (remaining > 0)
            sb.Append(' ', remaining);
    }

    private static string FormatMs(double ms)
    {
        return ms >= 1000 ? $"{ms / 1000.0:F2} s" : $"{ms:F2} ms";
    }

    private static string ShortenTypeName(string fullName)
    {
        var dotIdx = fullName.LastIndexOf('.');
        return dotIdx >= 0 ? fullName[(dotIdx + 1)..] : fullName;
    }

    private static List<(string ElementType, int MeasureCount, int ArrangeCount, long TotalNs)> GroupEventsByType(
        List<LayoutEvent> events)
    {
        var dict = new Dictionary<string, (int Measure, int Arrange, long Ns)>(StringComparer.Ordinal);

        foreach (var evt in events)
        {
            var key = evt.ElementType ?? "(unknown)";
            dict.TryGetValue(key, out var acc);

            if (evt.Kind == LayoutEventKind.Measure)
                acc.Measure++;
            else
                acc.Arrange++;

            acc.Ns += evt.DurationNanoseconds;
            dict[key] = acc;
        }

        var result = new List<(string, int, int, long)>(dict.Count);
        foreach (var kvp in dict)
            result.Add((kvp.Key, kvp.Value.Measure, kvp.Value.Arrange, kvp.Value.Ns));

        result.Sort((a, b) => b.Item4.CompareTo(a.Item4));

        if (result.Count > 6)
            result.RemoveRange(6, result.Count - 6);

        return result;
    }

    private static StringBuilder RentBuilder()
    {
        var sb = t_builder;
        if (sb is not null)
        {
            t_builder = null;
            sb.Clear();
            return sb;
        }
        return new StringBuilder(2048);
    }
}
