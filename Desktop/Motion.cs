using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DropScan.Desktop;

// Short UI motion (90-250 ms). Animations are skipped when Windows' "show animations" is off, and nothing
// moves for an element that is not on screen yet (so layout tests and hidden windows stay deterministic).
public static class Motion
{
    static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static bool Enabled => SystemParameters.ClientAreaAnimation;
    static Duration Ms(int ms) => new(TimeSpan.FromMilliseconds(ms));

    // Button hover fade and press scale, applied to every Button without touching each one.
    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(Button), UIElement.MouseEnterEvent, new MouseEventHandler((s, _) => Hover((Button)s, true)));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.MouseLeaveEvent, new MouseEventHandler((s, _) => { Hover((Button)s, false); Press((Button)s, false); }));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((s, _) => Press((Button)s, true)));
        EventManager.RegisterClassHandler(typeof(Button), UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s, _) => Press((Button)s, false)));
    }

    static void Hover(Button button, bool on)
    {
        if (!button.IsVisible || !button.IsEnabled) return;
        To(button, UIElement.OpacityProperty, on ? 0.86 : 1, 150);
    }

    static void Press(Button button, bool down)
    {
        if (!button.IsVisible || !button.IsEnabled) return;
        var scale = ScaleOf(button);
        int ms = down ? 90 : 180;
        To(scale, ScaleTransform.ScaleXProperty, down ? 0.96 : 1, ms);
        To(scale, ScaleTransform.ScaleYProperty, down ? 0.96 : 1, ms);
    }

    static void To(Animatable target, DependencyProperty property, double value, int ms)
    {
        if (Enabled) target.BeginAnimation(property, new DoubleAnimation(value, Ms(ms)) { EasingFunction = Ease });
        else { target.BeginAnimation(property, null); target.SetValue(property, value); }
    }

    static void To(UIElement target, DependencyProperty property, double value, int ms)
    {
        if (Enabled) target.BeginAnimation(property, new DoubleAnimation(value, Ms(ms)) { EasingFunction = Ease });
        else { target.BeginAnimation(property, null); target.SetValue(property, value); }
    }

    static ScaleTransform ScaleOf(UIElement element)
    {
        if (element.RenderTransform is ScaleTransform { IsFrozen: false } existing) return existing;
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        return scale;
    }

    // Used for opacity changes that stay (drop-zone highlight).
    public static void Fade(UIElement element, double to, int ms) => To(element, UIElement.OpacityProperty, to, ms);

    // Page change: fade in while sliding up a few pixels. The animation ends on the element's own values.
    public static void FadeIn(FrameworkElement element, double fromY = 8, int ms = 220)
    {
        if (!Enabled || !element.IsVisible) return;
        if (element.RenderTransform is not TranslateTransform { IsFrozen: false } slide) element.RenderTransform = slide = new TranslateTransform();
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(ms)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, 0, Ms(ms)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
    }

    // QR code appears with a short fade and grow.
    public static void Pop(FrameworkElement element, int ms = 250)
    {
        if (!Enabled || !element.IsVisible) return;
        var scale = ScaleOf(element);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Ms(ms)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
        var grow = new DoubleAnimation(0.94, 1, Ms(ms)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow.Clone());
    }

    public static void Level(RectangleGeometry geometry, Rect to, bool visible)
    {
        if (Enabled && visible) geometry.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(to, Ms(250)) { EasingFunction = Ease });
        else { geometry.BeginAnimation(RectangleGeometry.RectProperty, null); geometry.Rect = to; }
    }
}
