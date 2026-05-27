namespace MauiPerformance.Telemetry;

/// <summary>
/// A behavior that automatically attaches to every page to capture lifecycle events.
/// Registered globally — no per-page wiring needed.
/// </summary>
internal sealed class TelemetryPageBehavior : Behavior<Page>
{
    private readonly GlobalLayoutTelemetryManager _manager;
    private Page? _page;
    private PageTelemetrySession? _session;

    public TelemetryPageBehavior(GlobalLayoutTelemetryManager manager)
    {
        _manager = manager;
    }

    protected override void OnAttachedTo(Page page)
    {
        base.OnAttachedTo(page);
        _page = page;

        _session = _manager.StartPageSession(page);
        _session.MarkConstructorEnd();

        page.Appearing += OnAppearing;
        page.Disappearing += OnDisappearing;

        _session.MarkAppearing();

        NativeRenderDetector.RegisterFirstDrawCallback(page, OnNativeFirstDraw);
        StartFallbackTimer();
    }

    private async void StartFallbackTimer()
    {
        await Task.Delay(5000);
        if (_page is not null && _session is { IsCompleted: false })
        {
            _manager.CompleteSession(_page);
        }
    }

    protected override void OnDetachingFrom(Page page)
    {
        page.Appearing -= OnAppearing;
        page.Disappearing -= OnDisappearing;
        _page = null;
        _session = null;
        base.OnDetachingFrom(page);
    }

    private void OnAppearing(object? sender, EventArgs e)
    {
        _session?.MarkAppearing();
    }

    private void OnDisappearing(object? sender, EventArgs e)
    {
        if (_page is not null && _session is { IsCompleted: false })
        {
            _manager.CompleteSession(_page);
        }
    }

    private void OnNativeFirstDraw()
    {
        if (_page is not null)
        {
            _manager.CompleteSession(_page);
        }
    }
}
