using CoreAnimation;
using Foundation;
using UIKit;

namespace MauiPerformance.Telemetry;

internal static partial class NativeRenderDetector
{
    public static partial void RegisterFirstDrawCallback(Page page, Action onFirstDraw)
    {
        if (page.Handler?.PlatformView is UIView)
        {
            RegisterCATransactionCallback(onFirstDraw);
            return;
        }

        page.HandlerChanged += OnHandlerChanged;

        void OnHandlerChanged(object? sender, EventArgs e)
        {
            page.HandlerChanged -= OnHandlerChanged;

            if (page.Handler?.PlatformView is not UIView)
                return;

            RegisterCATransactionCallback(onFirstDraw);
        }
    }

    private static void RegisterCATransactionCallback(Action onFirstDraw)
    {
        CATransaction.Begin();
        CATransaction.CompletionBlock = () =>
        {
            MainThread.BeginInvokeOnMainThread(onFirstDraw);
        };
        CATransaction.Commit();
    }
}
