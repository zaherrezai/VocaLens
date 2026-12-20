using Microsoft.Maui.Graphics;
#if ANDROID
using Android.Content;
using Android.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
#elif WINDOWS
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
#endif

namespace VocaLens.Views;

/// <summary>The card area that reacts to swipe and tap gestures.</summary>
public sealed class CardSurface : Grid
{
    internal event Action<int>? Gesture;

    /// <summary>Turns a finished touch or mouse movement into a swipe or a tap.</summary>
    internal void Complete(Point start, Point end, bool moved)
    {
        double x = end.X - start.X;
        double y = end.Y - start.Y;
        if (Math.Abs(x) >= 48 && Math.Abs(x) >= Math.Abs(y) * 1.4) Gesture?.Invoke(x < 0 ? 1 : -1);
        else if (!moved && Math.Abs(x) < 10 && Math.Abs(y) < 10) Gesture?.Invoke(0);
    }

#if WINDOWS
    private uint? pointer;
    private Point origin;
    private bool moved;

    /// <inheritdoc/>
    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        if (args.OldHandler?.PlatformView is UIElement surface)
        {
            surface.RemoveHandler(UIElement.PointerPressedEvent, new PointerEventHandler(Pressed));
            surface.RemoveHandler(UIElement.PointerMovedEvent, new PointerEventHandler(Moved));
            surface.RemoveHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Released));
            surface.PointerCanceled -= Reset;
            surface.PointerCaptureLost -= Reset;
            pointer = null;
        }
        base.OnHandlerChanging(args);
    }

    /// <inheritdoc/>
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        if (Handler?.PlatformView is not UIElement surface) return;
        surface.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(Pressed), true);
        surface.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(Moved), true);
        surface.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(Released), true);
        surface.PointerCanceled += Reset;
        surface.PointerCaptureLost += Reset;
    }

    private void Pressed(object sender, PointerRoutedEventArgs args)
    {
        if (pointer != null || sender is not UIElement surface) return;
        for (var element = args.OriginalSource as DependencyObject; element != null && element != surface;
            element = VisualTreeHelper.GetParent(element))
            if (element is ButtonBase or Selector or ScrollBar or Microsoft.UI.Xaml.Controls.TextBox) return;
        var point = args.GetCurrentPoint(surface);
        if (args.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !point.Properties.IsLeftButtonPressed) return;
        pointer = args.Pointer.PointerId;
        origin = new Point(point.Position.X, point.Position.Y);
        moved = false;
        if (args.Pointer.PointerDeviceType == PointerDeviceType.Mouse)
            surface.CapturePointer(args.Pointer);
    }

    private void Moved(object sender, PointerRoutedEventArgs args)
    {
        if (pointer != args.Pointer.PointerId) return;
        var position = args.GetCurrentPoint((UIElement)sender).Position;
        moved |= origin.Distance(new Point(position.X, position.Y)) >= 10;
    }

    private void Released(object sender, PointerRoutedEventArgs args)
    {
        if (pointer != args.Pointer.PointerId) return;
        var position = args.GetCurrentPoint((UIElement)sender).Position;
        pointer = null;
        ((UIElement)sender).ReleasePointerCapture(args.Pointer);
        Complete(origin, new Point(position.X, position.Y), moved);
    }

    private void Reset(object sender, PointerRoutedEventArgs args)
    {
        if (pointer == args.Pointer.PointerId) pointer = null;
    }
#elif !ANDROID
    public CardSurface()
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => Gesture?.Invoke(0);
        GestureRecognizers.Add(tap);
        AddSwipe(SwipeDirection.Left, 1);
        AddSwipe(SwipeDirection.Right, -1);
    }

    private void AddSwipe(SwipeDirection direction, int offset)
    {
        var swipe = new SwipeGestureRecognizer { Direction = direction };
        swipe.Swiped += (_, _) => Gesture?.Invoke(offset);
        GestureRecognizers.Add(swipe);
    }
#endif
}

#if ANDROID
/// <summary>Android handler that delivers touch gestures to the card surface.</summary>
internal sealed class CardSurfaceHandler : LayoutHandler
{
    /// <inheritdoc/>
    protected override LayoutViewGroup CreatePlatformView() => new TouchSurface(Context)
    {
        CrossPlatformLayout = VirtualView,
        Surface = (CardSurface)VirtualView
    };

    /// <inheritdoc/>
    protected override void DisconnectHandler(LayoutViewGroup platformView)
    {
        if (platformView is TouchSurface surface) surface.Surface = null;
        base.DisconnectHandler(platformView);
    }

    /// <summary>Android view that detects swipes and taps on the card.</summary>
    private sealed class TouchSurface(Context context) : LayoutViewGroup(context)
    {
        private Point origin;
        private bool tracking;
        private bool moved;
        private bool horizontal;
        internal CardSurface? Surface { get; set; }

        /// <inheritdoc/>
        public override bool DispatchTouchEvent(MotionEvent? motion)
        {
            if (motion == null) return base.DispatchTouchEvent(motion);
            double density = Resources?.DisplayMetrics?.Density ?? 1;
            var point = new Point(motion.RawX / density, motion.RawY / density);
            switch (motion.ActionMasked)
            {
                case MotionEventActions.Down:
                    tracking = !HitsControl(this, motion.RawX, motion.RawY);
                    origin = point;
                    moved = horizontal = false;
                    return base.DispatchTouchEvent(motion) || tracking;
                case MotionEventActions.Move when tracking:
                    double dx = Math.Abs(point.X - origin.X);
                    double dy = Math.Abs(point.Y - origin.Y);
                    moved |= dx >= 10 || dy >= 10;
                    if (!horizontal && dx >= 18 && dx >= dy * 1.4)
                    {
                        using var cancel = MotionEvent.Obtain(motion)!;
                        cancel.Action = MotionEventActions.Cancel;
                        base.DispatchTouchEvent(cancel);
                        horizontal = true;
                    }
                    return horizontal || base.DispatchTouchEvent(motion) || tracking;
                case MotionEventActions.Up when tracking:
                    tracking = false;
                    if (!horizontal) base.DispatchTouchEvent(motion);
                    Surface?.Complete(origin, point, moved);
                    return true;
                case MotionEventActions.Cancel:
                case MotionEventActions.PointerDown:
                    tracking = horizontal = false;
                    break;
            }
            return base.DispatchTouchEvent(motion);
        }

        private static bool HitsControl(Android.Views.View view, float x, float y)
        {
            using var rect = new Android.Graphics.Rect();
            if (!view.IsShown || !view.GetGlobalVisibleRect(rect) || !rect.Contains((int)x, (int)y)) return false;
            // MAUI's ImageButton is a clickable ImageView on Android, not an Android ImageButton,
            // so a clickable image counts as a control too; otherwise the speaker icon turns the card.
            if (view is Android.Widget.Button or Android.Widget.ImageButton or Android.Widget.Spinner
                or Android.Widget.ImageView { Clickable: true }) return true;
            if (view is ViewGroup group)
                for (int i = group.ChildCount - 1; i >= 0; i--)
                    if (group.GetChildAt(i) is { } child && HitsControl(child, x, y)) return true;
            return false;
        }
    }
}
#endif
