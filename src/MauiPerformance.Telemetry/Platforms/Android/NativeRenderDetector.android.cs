using Android.Views;
using Microsoft.Maui.Platform;

namespace MauiPerformance.Telemetry;

internal static partial class NativeRenderDetector
{
    public static partial void RegisterFirstDrawCallback(Page page, Action onFirstDraw)
    {
        if (page.Handler?.PlatformView is Android.Views.View existingView)
        {
            AttachDrawListener(existingView, onFirstDraw);
            return;
        }

        page.HandlerChanged += OnHandlerChanged;

        void OnHandlerChanged(object? sender, EventArgs e)
        {
            page.HandlerChanged -= OnHandlerChanged;

            if (page.Handler?.PlatformView is not Android.Views.View nativeView)
                return;

            AttachDrawListener(nativeView, onFirstDraw);
        }
    }

    private static void AttachDrawListener(Android.Views.View nativeView, Action onFirstDraw)
    {
        var viewTreeObserver = nativeView.ViewTreeObserver;
        if (viewTreeObserver is null || !viewTreeObserver.IsAlive)
            return;

        var listener = new OnDrawListener(onFirstDraw, nativeView);
        viewTreeObserver.AddOnDrawListener(listener);
    }

    private sealed class OnDrawListener : Java.Lang.Object, ViewTreeObserver.IOnDrawListener
    {
        private readonly Action _callback;
        private readonly Android.Views.View _view;
        private bool _fired;

        public OnDrawListener(Action callback, Android.Views.View view)
        {
            _callback = callback;
            _view = view;
        }

        public void OnDraw()
        {
            if (_fired) return;
            _fired = true;

            _view.Post(() =>
            {
                var vto = _view.ViewTreeObserver;
                if (vto is not null && vto.IsAlive)
                    vto.RemoveOnDrawListener(this);
            });

            _callback();
        }
    }
}
