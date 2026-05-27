namespace MauiPerformance.Telemetry;

/// <summary>
/// Extension methods to register the global layout telemetry system.
/// </summary>
public static class TelemetryHostingExtensions
{
    /// <summary>
    /// Adds global automated layout telemetry to the MAUI application.
    /// Instruments every page with lifecycle tracking, .NET 10 layout metrics,
    /// and native first-draw detection.
    /// </summary>
    public static MauiAppBuilder AddLayoutTelemetry(this MauiAppBuilder builder)
    {
        builder.Services.AddMetrics();
        builder.Services.AddSingleton<GlobalLayoutTelemetryManager>();
        builder.Services.AddSingleton<TelemetryPageAttacher>();
        builder.Services.AddTransient<IMauiInitializeService, TelemetryInitService>();

        return builder;
    }
}

internal sealed class TelemetryInitService : IMauiInitializeService
{
    public void Initialize(IServiceProvider services)
    {
        services.GetRequiredService<TelemetryPageAttacher>();
    }
}

internal sealed class TelemetryPageAttacher : IDisposable
{
    private readonly GlobalLayoutTelemetryManager _manager;
    private readonly HashSet<Guid> _attachedPages = new();

    public TelemetryPageAttacher(GlobalLayoutTelemetryManager manager)
    {
        _manager = manager;

        if (Application.Current is not null)
        {
            Application.Current.PageAppearing += OnPageAppearing;
        }
        else
        {
            WaitForApplication();
        }
    }

    private async void WaitForApplication()
    {
        for (var i = 0; i < 50; i++)
        {
            await Task.Delay(100);
            if (Application.Current is not null)
            {
                Application.Current.PageAppearing += OnPageAppearing;
                return;
            }
        }
    }

    private void OnPageAppearing(object? sender, Page page)
    {
        if (!_attachedPages.Add(page.Id))
            return;

        var behavior = new TelemetryPageBehavior(_manager);
        page.Behaviors.Add(behavior);
    }

    public void Dispose()
    {
        if (Application.Current is not null)
        {
            Application.Current.PageAppearing -= OnPageAppearing;
        }
    }
}
