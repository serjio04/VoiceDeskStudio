using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace VoiceDeskStudio;

/// <summary>Where the Liquid Glass material is allowed to appear. Content never uses it.</summary>
public enum GlassVariant
{
    /// <summary>Navigation rail, dialogs and the floating dictation capsule.</summary>
    Chrome,
    /// <summary>Small floating pills and toasts.</summary>
    Thin
}

/// <summary>Reads the Windows transparency preference so glass can fall back to an opaque surface.</summary>
public static class GlassEnvironment
{
    public static bool TransparencyEnabled { get; private set; } = true;

    public static void Refresh()
    {
        var enabled = !SystemParameters.HighContrast;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("EnableTransparency") is int value) enabled &= value != 0;
        }
        catch
        {
            // Missing key means transparency is on by default.
        }
        TransparencyEnabled = enabled;
    }
}

/// <summary>
/// Liquid-glass surface used only on the floating layer. Paints a translucent fill, a
/// prismatic rim (warm fringe on the lit corner, ice fringe on the opposite corner) and a
/// prismatic edge light that follows the pointer along the rim. Falls back to an opaque
/// surface with a hairline border when Windows transparency is disabled.
/// </summary>
public class GlassBorder : Border
{
    public static readonly DependencyProperty VariantProperty = DependencyProperty.Register(
        nameof(Variant), typeof(GlassVariant), typeof(GlassBorder),
        new PropertyMetadata(GlassVariant.Chrome, (d, _) => ((GlassBorder)d).ApplyVariant()));

    public GlassVariant Variant
    {
        get => (GlassVariant)GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    private bool _pointerInside;
    private double _pointerX = 0.16;
    private double _pointerY = 0.0;
    private double _targetX = 0.16;
    private double _targetY;
    private double _light;
    private double _targetLight;
    private bool _renderHooked;

    public GlassBorder()
    {
        CornerRadius = new CornerRadius(20);
        SnapsToDevicePixels = true;
        BorderBrush = Brushes.Transparent;
        ApplyVariant();
        Loaded += (_, _) =>
        {
            ThemeManager.ThemeChanged += HandleThemeChanged;
            InvalidateVisual();
        };
        Unloaded += (_, _) =>
        {
            ThemeManager.ThemeChanged -= HandleThemeChanged;
            StopRenderLoop();
        };
    }

    private void HandleThemeChanged() => InvalidateVisual();

    private void ApplyVariant()
    {
        SetResourceReference(BackgroundProperty, Variant == GlassVariant.Thin ? "GlassThinFill" : "GlassChromeFill");
        BorderBrush = Brushes.Transparent;
        InvalidateVisual();
    }

    private void MoveLightTo(double x, double y, bool visible)
    {
        _targetX = x;
        _targetY = y;
        _pointerInside = visible;
        _targetLight = visible ? 1 : 0;
        if (!SystemParameters.ClientAreaAnimation)
        {
            _pointerX = x;
            _pointerY = y;
            _light = _targetLight;
            InvalidateVisual();
            return;
        }
        if (!_renderHooked)
        {
            _renderHooked = true;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void StopRenderLoop()
    {
        if (!_renderHooked) return;
        _renderHooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        // One exponential settle for both the light position and its intensity.
        const double k = 0.24;
        _pointerX += (_targetX - _pointerX) * k;
        _pointerY += (_targetY - _pointerY) * k;
        _light += (_targetLight - _light) * k;
        if (Math.Abs(_targetX - _pointerX) + Math.Abs(_targetY - _pointerY) + Math.Abs(_targetLight - _light) < 0.004)
        {
            _pointerX = _targetX;
            _pointerY = _targetY;
            _light = _targetLight;
            StopRenderLoop();
        }
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var p = e.GetPosition(this);
        MoveLightTo(Math.Clamp(p.X / ActualWidth, 0, 1), Math.Clamp(p.Y / ActualHeight, 0, 1), true);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_pointerInside && _targetLight <= 0) return;
        MoveLightTo(0.16, 0.0, false);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0)
        {
            base.OnRender(dc);
            return;
        }

        base.OnRender(dc);

        var radius = Math.Min(CornerRadius.TopLeft, Math.Min(w, h) / 2);
        if (!GlassEnvironment.TransparencyEnabled)
        {
            if (w > 2 && h > 2)
            {
                var fallback = TryFindResource("GlassFallbackBorder") as Brush ?? Brushes.Black;
                dc.DrawRoundedRectangle(null, new Pen(fallback, 1), new Rect(0.5, 0.5, w - 1, h - 1), Math.Max(0, radius - 0.5), Math.Max(0, radius - 0.5));
            }
            return;
        }
        if (w < 8 || h < 8) return;

        var dark = ThemeManager.IsDark;

        // 1. Specular sheen across the top of the glass.
        var sheen = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(dark ? (byte)30 : (byte)92, 255, 255, 255), 0));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.38));
        sheen.Freeze();
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), radius, radius));
        dc.DrawRectangle(sheen, null, new Rect(0, 0, w, h));
        dc.Pop();

        // 2. Chromatic dispersion fringe: warm on the top-left arc, ice on the bottom-right arc.
        var warm = Color.FromRgb(255, 196, 132);
        var ice = Color.FromRgb(132, 162, 255);
        var fringe = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        var f1 = dark ? (byte)120 : (byte)150;
        fringe.GradientStops.Add(new GradientStop(Color.FromArgb(f1, warm.R, warm.G, warm.B), 0));
        fringe.GradientStops.Add(new GradientStop(Color.FromArgb(0, warm.R, warm.G, warm.B), 0.34));
        fringe.GradientStops.Add(new GradientStop(Color.FromArgb(0, ice.R, ice.G, ice.B), 0.62));
        fringe.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(f1 + 20), ice.R, ice.G, ice.B), 0.9));
        fringe.GradientStops.Add(new GradientStop(Color.FromArgb(f1, ice.R, ice.G, ice.B), 1));
        fringe.Freeze();
        dc.DrawRoundedRectangle(null, new Pen(fringe, 1), new Rect(1.6, 1.6, w - 3.2, h - 3.2), Math.Max(0, radius - 1.6), Math.Max(0, radius - 1.6));

        // 3. Pointer light caught by the rim.
        if (_light > 0.01)
        {
            var rimRect = new Rect(0.5, 0.5, w - 1, h - 1);
            var rimRadius = Math.Max(0, radius - 0.5);
            var cx = w / 2;
            var cy = h / 2;
            var halfW = Math.Max(1, w / 2 - 1.5);
            var halfH = Math.Max(1, h / 2 - 1.5);
            var dx = _pointerX * w - cx;
            var dy = _pointerY * h - cy;
            var tx = Math.Abs(dx) > 0.0001 ? halfW / Math.Abs(dx) : double.MaxValue;
            var ty = Math.Abs(dy) > 0.0001 ? halfH / Math.Abs(dy) : double.MaxValue;
            var scale = Math.Min(1, Math.Min(tx, ty));
            var rimPoint = new Point(cx + dx * scale, cy + dy * scale);
            var reach = Math.Clamp(Math.Min(w, h) * 0.6, 64, 150);
            var a = _light;

            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), radius, radius));

            // Soft caustic spilling just inside the lit edge.
            var caustic = Radial(rimPoint, reach * 1.35,
                (WithAlpha(dark ? Colors.White : ice, 0.10 * a), 0),
                (WithAlpha(ice, 0.045 * a), 0.5),
                (WithAlpha(ice, 0), 1));
            dc.DrawRoundedRectangle(caustic, null, new Rect(0, 0, w, h), radius, radius);

            // Dispersed halo: a wider, softer band in the prismatic colours.
            var halo = Radial(rimPoint, reach * 1.25,
                (WithAlpha(warm, 0.30 * a), 0),
                (WithAlpha(ice, 0.22 * a), 0.45),
                (WithAlpha(ice, 0), 1));
            dc.DrawRoundedRectangle(null, new Pen(halo, 9), rimRect, rimRadius, rimRadius);

            // Warm fringe catch where the light bends out.
            var warmCatch = Radial(rimPoint, reach * 0.9,
                (WithAlpha(warm, (dark ? 0.55 : 0.45) * a), 0),
                (WithAlpha(warm, 0), 1));
            dc.DrawRoundedRectangle(null, new Pen(warmCatch, 1.2), new Rect(1.9, 1.9, w - 3.8, h - 3.8), Math.Max(0, radius - 1.9), Math.Max(0, radius - 1.9));

            // Bright core on the edge.
            var core = Radial(rimPoint, reach,
                (WithAlpha(Colors.White, 0.95 * a), 0),
                (WithAlpha(dark ? ice : Color.FromRgb(190, 206, 255), 0.62 * a), 0.22),
                (WithAlpha(ice, 0), 1));
            dc.DrawRoundedRectangle(null, new Pen(core, 2), rimRect, rimRadius, rimRadius);

            dc.Pop();
        }

        // 4. Static rim: bright where the light lands on the top-left, cool shadow at bottom-right.
        var rim = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        if (dark)
        {
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(138, 255, 255, 255), 0));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(64, 255, 255, 255), 0.34));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(22, 255, 255, 255), 0.66));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(92, 255, 255, 255), 1));
        }
        else
        {
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(240, 255, 255, 255), 0));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(176, 255, 255, 255), 0.34));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(46, 21, 21, 23), 0.66));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(112, 21, 21, 23), 1));
        }
        rim.Freeze();
        dc.DrawRoundedRectangle(null, new Pen(rim, 1), new Rect(0.5, 0.5, w - 1, h - 1), Math.Max(0, radius - 0.5), Math.Max(0, radius - 0.5));
    }

    private static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), color.R, color.G, color.B);

    private static RadialGradientBrush Radial(Point center, double radius, params (Color Color, double Offset)[] stops)
    {
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = center,
            GradientOrigin = center,
            RadiusX = radius,
            RadiusY = radius
        };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(color, offset));
        brush.Freeze();
        return brush;
    }
}

/// <summary>One easing curve and a few short, purposeful transitions shared by the shell.</summary>
public static class Motion
{
    /// <summary>The single easing curve used across the interface: fast start, long settle.</summary>
    public static IEasingFunction EaseOut => new CubicEase { EasingMode = EasingMode.EaseOut };
    public static IEasingFunction EaseInOut => new CubicEase { EasingMode = EasingMode.EaseInOut };

    public static void FadeSlideIn(FrameworkElement element, double offsetY = 10, int milliseconds = 240)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            element.Opacity = 1;
            element.RenderTransform = Transform.Identity;
            return;
        }
        var shift = new TranslateTransform(0, offsetY);
        element.RenderTransform = shift;
        element.Opacity = 0;
        var duration = TimeSpan.FromMilliseconds(milliseconds);
        var ease = EaseOut;
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, duration) { EasingFunction = ease });
    }

    public static void ToastIn(FrameworkElement element)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            element.Opacity = 1;
            return;
        }
        var shift = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = shift;
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = EaseOut });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = EaseOut });
    }

    public static void ToastOut(FrameworkElement element, Action? completed = null)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            element.Opacity = 0;
            completed?.Invoke();
            return;
        }
        var shift = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = shift;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)) { EasingFunction = EaseOut };
        fade.Completed += (_, _) => completed?.Invoke();
        element.BeginAnimation(UIElement.OpacityProperty, fade);
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, TimeSpan.FromMilliseconds(160)) { EasingFunction = EaseOut });
    }

    public static void Reveal(FrameworkElement element, bool show, double distance = 8, int milliseconds = 220)
    {
        if (show)
        {
            element.Visibility = Visibility.Visible;
            FadeSlideIn(element, distance, milliseconds);
        }
        else if (SystemParameters.ClientAreaAnimation)
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140)) { EasingFunction = EaseOut };
            fade.Completed += (_, _) =>
            {
                if (element.Opacity <= 0.001) element.Visibility = Visibility.Collapsed;
            };
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }
        else
        {
            element.Visibility = Visibility.Collapsed;
        }
    }
}

/// <summary>
/// Applies the "Editorial Mono" palette: near-black and off-white with one cool accent,
/// tinted neutral surfaces, hairlines and opaque fallbacks for reduced transparency.
/// </summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; }
    public static event Action? ThemeChanged;

    private static Color Hex(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromArgb(
            hex.Length == 8 ? Convert.ToByte(hex[..2], 16) : (byte)255,
            Convert.ToByte(hex.Substring(hex.Length - 6, 2), 16),
            Convert.ToByte(hex.Substring(hex.Length - 4, 2), 16),
            Convert.ToByte(hex.Substring(hex.Length - 2, 2), 16));
    }

    private static SolidColorBrush Solid(string hex)
    {
        var brush = new SolidColorBrush(Hex(hex));
        brush.Freeze();
        return brush;
    }

    private static DrawingBrush Dots(string dotHex)
    {
        var dot = Solid(dotHex);
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(dot, null, new EllipseGeometry(new Point(12, 12), 1.1, 1.1)));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 24, 24),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 24, 24),
            ViewboxUnits = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }

    public static void Apply(bool dark)
    {
        IsDark = dark;
        GlassEnvironment.Refresh();
        var glass = GlassEnvironment.TransparencyEnabled;
        var r = Application.Current.Resources;

        if (dark)
        {
            r["WindowBackground"] = Solid("#0A0A0B");
            r["Surface"] = Solid(glass ? "#F2141416" : "#141416");
            r["SoftSurface"] = Solid("#1D1D21");
            r["HoverSurface"] = Solid("#202025");
            r["InputFill"] = Solid("#1A1A1E");
            r["ButtonFill"] = Solid("#0FEDEDEA");
            r["Ink"] = Solid("#EDEDEA");
            r["MutedInk"] = Solid("#9A9A93");
            r["Accent"] = Solid("#9DB4FF");
            r["OnAccent"] = Solid("#0A0A0B");
            r["AccentSoft"] = Solid("#1F2A4D");
            r["AccentLine"] = Solid("#669DB4FF");
            r["Border"] = Solid("#2B2B30");
            r["BorderStrong"] = Solid("#3E3E44");
            r["Warning"] = Solid("#F2C46D");
            r["Error"] = Solid("#FF8A80");
            r["Success"] = Solid("#9FD5A3");

            r["PrimaryFill"] = Solid("#EDEDEA");
            r["PrimaryInk"] = Solid("#0A0A0B");
            r["PrimaryOverlay"] = Solid("#000000");
            r["DestructiveFill"] = Solid("#E8887E");
            r["DestructiveInk"] = Solid("#1A0A08");
            r["DestructiveOverlay"] = Solid("#000000");

            r["SwitchTrack"] = Solid("#3A3A40");
            r["SwitchThumb"] = Solid("#B9B9B2");
            r["SwitchThumbOn"] = Solid("#0A0A0B");
            r["PopupSurface"] = Solid("#18181B");
            r["TooltipFill"] = Solid("#F52B2B30");
            r["TooltipInk"] = Solid("#F2F2EF");

            r["NavActiveFill"] = Solid("#232D4A");
            r["NavHoverFill"] = Solid("#14EDEDEA");
            r["NavIndicatorFill"] = Solid("#232D4A");
            r["AccentFill"] = Solid("#9DB4FF");
            r["ProgressFill"] = Solid("#9DB4FF");
            r["DeskPattern"] = Dots("#30EDEDEA");

            r["GlassChromeFill"] = Solid(glass ? "#B8151517" : "#141416");
            r["GlassThinFill"] = Solid(glass ? "#991D1D21" : "#1A1A1E");
            r["GlassFallbackBorder"] = Solid("#2B2B30");
        }
        else
        {
            r["WindowBackground"] = Solid("#EDEDE8");
            r["Surface"] = Solid(glass ? "#FAFAF7" : "#FAFAF7");
            r["SoftSurface"] = Solid("#ECECE7");
            r["HoverSurface"] = Solid("#F1F1EC");
            r["InputFill"] = Solid("#F1F1EC");
            r["ButtonFill"] = Solid("#08151517");
            r["Ink"] = Solid("#151517");
            r["MutedInk"] = Solid("#61615D");
            r["Accent"] = Solid("#2F4FBF");
            r["OnAccent"] = Solid("#FFFFFF");
            r["AccentSoft"] = Solid("#E2E7F6");
            r["AccentLine"] = Solid("#662F4FBF");
            r["Border"] = Solid("#DADAD4");
            r["BorderStrong"] = Solid("#BEBEB7");
            r["Warning"] = Solid("#9A5B0B");
            r["Error"] = Solid("#B3261E");
            r["Success"] = Solid("#2E6B36");

            r["PrimaryFill"] = Solid("#151517");
            r["PrimaryInk"] = Solid("#FAFAF7");
            r["PrimaryOverlay"] = Solid("#FFFFFF");
            r["DestructiveFill"] = Solid("#B3261E");
            r["DestructiveInk"] = Solid("#FFFFFF");
            r["DestructiveOverlay"] = Solid("#FFFFFF");

            r["SwitchTrack"] = Solid("#C6C6C0");
            r["SwitchThumb"] = Solid("#FFFFFF");
            r["SwitchThumbOn"] = Solid("#FFFFFF");
            r["PopupSurface"] = Solid("#FCFCFA");
            r["TooltipFill"] = Solid("#F0141416");
            r["TooltipInk"] = Solid("#F7F7F4");

            r["NavActiveFill"] = Solid("#D8E0F5");
            r["NavHoverFill"] = Solid("#0D151517");
            r["NavIndicatorFill"] = Solid("#D8E0F5");
            r["AccentFill"] = Solid("#2F4FBF");
            r["ProgressFill"] = Solid("#2F4FBF");
            r["DeskPattern"] = Dots("#2B151517");

            r["GlassChromeFill"] = Solid(glass ? "#B8FAFAF6" : "#FAFAF7");
            r["GlassThinFill"] = Solid(glass ? "#99FAFAF6" : "#FFFFFF");
            r["GlassFallbackBorder"] = Solid("#DADAD4");
        }

        // High contrast: opaque system surfaces, no glass, system highlight as the only accent.
        if (SystemParameters.HighContrast)
        {
            r["WindowBackground"] = new SolidColorBrush(SystemColors.WindowColor);
            r["Surface"] = new SolidColorBrush(SystemColors.WindowColor);
            r["SoftSurface"] = new SolidColorBrush(SystemColors.ControlColor);
            r["HoverSurface"] = new SolidColorBrush(SystemColors.ControlColor);
            r["InputFill"] = new SolidColorBrush(SystemColors.WindowColor);
            r["Ink"] = new SolidColorBrush(SystemColors.WindowTextColor);
            r["MutedInk"] = new SolidColorBrush(SystemColors.GrayTextColor);
            r["Border"] = new SolidColorBrush(SystemColors.ControlDarkColor);
            r["BorderStrong"] = new SolidColorBrush(SystemColors.ControlDarkDarkColor);
            r["Accent"] = new SolidColorBrush(SystemColors.HighlightColor);
            r["AccentFill"] = new SolidColorBrush(SystemColors.HighlightColor);
            r["ProgressFill"] = new SolidColorBrush(SystemColors.HighlightColor);
            r["OnAccent"] = new SolidColorBrush(SystemColors.HighlightTextColor);
            r["AccentSoft"] = new SolidColorBrush(SystemColors.ControlColor);
            r["NavActiveFill"] = new SolidColorBrush(SystemColors.HighlightColor);
            r["NavIndicatorFill"] = new SolidColorBrush(SystemColors.HighlightColor);
            r["PrimaryFill"] = new SolidColorBrush(SystemColors.HighlightColor);
            r["PrimaryInk"] = new SolidColorBrush(SystemColors.HighlightTextColor);
            r["GlassChromeFill"] = new SolidColorBrush(SystemColors.WindowColor);
            r["GlassThinFill"] = new SolidColorBrush(SystemColors.WindowColor);
            r["DeskPattern"] = Brushes.Transparent;
        }

        ThemeChanged?.Invoke();
    }
}
