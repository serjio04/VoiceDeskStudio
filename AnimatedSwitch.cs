using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VoiceDeskStudio;

public sealed class AnimatedSwitch : CheckBox
{
    private TranslateTransform? _shift;
    private ScaleTransform? _scale;
    private Border? _track;
    private Border? _thumb;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("Thumb") is Border thumb)
        {
            _shift = new TranslateTransform();
            thumb.RenderTransform = _shift;
        }
        if (GetTemplateChild("ThumbFace") is Grid face)
        {
            _scale = new ScaleTransform(1, 1);
            face.RenderTransform = _scale;
        }
        _track = GetTemplateChild("ActiveTrack") as Border;
        _thumb = GetTemplateChild("ActiveThumb") as Border;
        UpdatePosition(false);
    }

    protected override void OnChecked(RoutedEventArgs e)
    {
        base.OnChecked(e);
        UpdatePosition(true);
    }

    protected override void OnUnchecked(RoutedEventArgs e)
    {
        base.OnUnchecked(e);
        UpdatePosition(true);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        AnimateScale(0.88);
        base.OnPreviewMouseLeftButtonDown(e);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        AnimateScale(1);
        base.OnPreviewMouseLeftButtonUp(e);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        AnimateScale(1);
        base.OnLostMouseCapture(e);
    }

    private void UpdatePosition(bool animate)
    {
        var on = IsChecked == true;
        Move(_shift, TranslateTransform.XProperty, on ? 20 : 0, animate, 440);
        Move(_track, OpacityProperty, on ? 1 : 0, animate, 440);
        Move(_thumb, OpacityProperty, on ? 1 : 0, animate, 440);
    }

    private void AnimateScale(double value)
    {
        Move(_scale, ScaleTransform.ScaleXProperty, value, true, 180);
        Move(_scale, ScaleTransform.ScaleYProperty, value, true, 180);
    }

    private static void Move(DependencyObject? target, DependencyProperty property, double value, bool animate, int milliseconds)
    {
        if (target is null) return;
        var current = (double)target.GetValue(property);
        if (!animate || !SystemParameters.ClientAreaAnimation)
        {
            Begin(target, property, null);
            target.SetValue(property, value);
            return;
        }

        var animation = new DoubleAnimation
        {
            From = current,
            To = value,
            Duration = TimeSpan.FromMilliseconds(milliseconds),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        target.SetValue(property, value);
        Begin(target, property, animation);
    }

    private static void Begin(DependencyObject target, DependencyProperty property, AnimationTimeline? animation)
    {
        if (target is UIElement element)
            element.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        else if (target is Animatable animatable)
            animatable.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }
}
