using Microsoft.Maui.Graphics;
#if WINDOWS
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
#endif
#if ANDROID
using Android.Views;
using AndroidView = Android.Views.View;
#endif
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>Scanner page, part 2: selecting many words by dragging with the mouse (Windows) or a finger (Android).</summary>
public partial class ScannerView
{
    private bool scanDragStarted;
    private Point scanDragOrigin;
    private Point scanDragPrevious;
    private bool scanDragging;
    private bool scanDragValue;

#if ANDROID
    private bool touchSelectionMultitouch;
    private readonly int[] touchCanvasPosition = new int[2];

    private void AttachTouchSelection(object? sender, EventArgs e)
    {
        if (sender is Button { Handler.PlatformView: AndroidView button })
            button.Touch += HandleScanTouch;
    }

    private void HandleScanTouch(object? sender, AndroidView.TouchEventArgs e)
    {
        if (sender is not AndroidView button || e.Event is not { } touch ||
            Canvas.Handler?.PlatformView is not AndroidView canvas) return;

        e.Handled = false;
        switch (touch.ActionMasked)
        {
            case MotionEventActions.Down:
                touchSelectionMultitouch = false;
                BeginScanDrag(TouchPosition(touch, canvas));
                if (scanDragStarted)
                {
                    button.Pressed = true;
                    button.Parent?.RequestDisallowInterceptTouchEvent(true);
                    e.Handled = true;
                }
                break;
            case MotionEventActions.Move when !touchSelectionMultitouch && touch.PointerCount == 1:
                MoveScanDrag(TouchPosition(touch, canvas));
                if (scanDragStarted)
                {
                    if (scanDragging) button.Pressed = false;
                    e.Handled = true;
                }
                break;
            case MotionEventActions.PointerDown:
                touchSelectionMultitouch = true;
                scanDragStarted = false;
                button.Pressed = false;
                button.Parent?.RequestDisallowInterceptTouchEvent(false);
                break;
            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                bool tap = touch.ActionMasked == MotionEventActions.Up && scanDragStarted &&
                    !scanDragging && !touchSelectionMultitouch;
                e.Handled = scanDragStarted || scanDragging || touchSelectionMultitouch;
                if (e.Handled) button.Pressed = false;
                scanDragStarted = scanDragging = false;
                button.Parent?.RequestDisallowInterceptTouchEvent(false);
                if (tap) button.PerformClick();
                break;
        }
    }

    private Point TouchPosition(MotionEvent touch, AndroidView canvas)
    {
        canvas.GetLocationOnScreen(touchCanvasPosition);
        float density = canvas.Resources?.DisplayMetrics?.Density ?? 1f;
        return new Point((touch.RawX - touchCanvasPosition[0]) / density,
            (touch.RawY - touchCanvasPosition[1]) / density);
    }
#endif

#if WINDOWS
    private void AttachMouseSelection(object? sender, EventArgs e)
    {
        if (Canvas.Handler?.PlatformView is not UIElement surface) return;
        surface.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(StartMouseSelection), true);
        surface.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(UpdateMouseSelection), true);
        surface.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(EndMouseSelection), true);
        surface.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(EndMouseSelection), true);
        surface.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(EndMouseSelection), true);
    }

    private void StartMouseSelection(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse || !model.HasScan || model.IsBusy) return;
        var point = e.GetCurrentPoint((UIElement)sender);
        if (!point.Properties.IsLeftButtonPressed) return;
        BeginScanDrag(new Point(point.Position.X, point.Position.Y));
    }

    private void UpdateMouseSelection(object sender, PointerRoutedEventArgs e)
    {
        if (!scanDragStarted || e.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        var point = e.GetCurrentPoint((UIElement)sender);
        if (!point.Properties.IsLeftButtonPressed)
        {
            EndMouseSelection(sender, e);
            return;
        }

        MoveScanDrag(new Point(point.Position.X, point.Position.Y));
    }

    private void EndMouseSelection(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse) return;
        scanDragStarted = false;
        if (scanDragging)
        {
            // A native word button can deliver its click while the mouse-up event is still routing.
            ((UIElement)sender).DispatcherQueue.TryEnqueue(() => scanDragging = false);
        }
    }
#endif

    private void BeginScanDrag(Point point)
    {
        scanDragStarted = false;
        scanDragging = false;
        if (!model.HasScan || model.IsBusy) return;
        double scale = Canvas.WidthRequest / model.ScanWidth;
        if (scale <= 0) return;

        var word = model.Words.LastOrDefault(word => word.Bounds.Contains(point.X / scale, point.Y / scale));
        if (word == null) return;
        scanDragStarted = true;
        scanDragOrigin = scanDragPrevious = point;
        scanDragValue = !word.IsSelected;
    }

    private void MoveScanDrag(Point point)
    {
        if (!scanDragStarted || (!scanDragging && scanDragOrigin.Distance(point) < 6)) return;
        double scale = Canvas.WidthRequest / model.ScanWidth;
        if (scale <= 0) return;
        scanDragging = true;
        var from = new Point(scanDragPrevious.X / scale, scanDragPrevious.Y / scale);
        var to = new Point(point.X / scale, point.Y / scale);
        model.SetTokenSelection(model.Words.Where(word => Crosses(word.Bounds, from, to)), scanDragValue);
        scanDragPrevious = point;
    }

    private static bool Crosses(Rect bounds, Point from, Point to)
    {
        // Clip the pointer segment to the word box so fast drags don't skip small words.
        double start = 0, end = 1;

        bool Clip(double min, double max, double origin, double delta)
        {
            if (delta == 0) return origin >= min && origin <= max;
            double enter = (min - origin) / delta, exit = (max - origin) / delta;
            start = Math.Max(start, Math.Min(enter, exit));
            end = Math.Min(end, Math.Max(enter, exit));
            return start <= end;
        }

        return Clip(bounds.Left, bounds.Right, from.X, to.X - from.X) &&
            Clip(bounds.Top, bounds.Bottom, from.Y, to.Y - from.Y);
    }
}
