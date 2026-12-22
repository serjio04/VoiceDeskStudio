using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace VoiceDeskStudio;

/// <summary>Shared frameless shell for modal dialogs and small tool windows.</summary>
internal static class ThemedWindowChrome
{
    public static Border Attach(Window window, string title, double width, bool showFooter, out StackPanel body, out StackPanel footer)
    {
        window.Title = title;
        window.Width = width;
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Background = Brushes.Transparent;
        window.ResizeMode = ResizeMode.NoResize;
        window.ShowInTaskbar = false;
        window.SizeToContent = SizeToContent.Height;
        window.UseLayoutRounding = true;
        window.SnapsToDevicePixels = true;
        window.FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
        window.SetResourceReference(Control.ForegroundProperty, "Ink");

        var shell = new GlassBorder
        {
            Variant = GlassVariant.Chrome,
            CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(18),
            RenderTransformOrigin = new Point(0.5, 0.5)
        };

        // Glass sheet entrance: one ease, short settle, no overshoot.
        if (SystemParameters.ClientAreaAnimation)
        {
            window.Opacity = 0;
            window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = Motion.EaseOut });
            Motion.FadeSlideIn(shell, 10, 240);
        }

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid { Background = Brushes.Transparent, Margin = new Thickness(24, 16, 12, 4) };
        header.MouseLeftButtonDown += (_, args) => { if (args.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        var headerText = new TextBlock
        {
            Text = title,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 44, 0)
        };
        headerText.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        header.Children.Add(headerText);
        var close = new Button
        {
            Content = new Icon { Geometry = Icons.X, Width = 14, Height = 14 },
            Style = (Style)Application.Current.FindResource("WindowCloseButton"),
            Width = 32,
            Height = 28,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Закрыть"
        };
        AutomationProperties.SetName(close, "Закрыть");
        AutomationProperties.SetHelpText(close, "Закрыть окно");
        close.Click += (_, _) => window.Close();
        header.Children.Add(close);
        Grid.SetRow(header, 0);
        layout.Children.Add(header);

        body = new StackPanel { Margin = new Thickness(24, 12, 24, 4) };
        Grid.SetRow(body, 1);
        layout.Children.Add(body);

        footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 20, 24, 22) };
        if (!showFooter) footer.Visibility = Visibility.Collapsed;
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);

        shell.Child = layout;
        window.Content = shell;
        return shell;
    }
}

/// <summary>Frameless modal window that follows the app palette in both themes.</summary>
internal sealed class AppDialog : Window
{
    public StackPanel Body { get; }
    public StackPanel Footer { get; }
    public bool Accepted { get; private set; }

    public AppDialog(Window? owner, string title, double width = 470, bool showFooter = true)
    {
        if (owner is { IsVisible: true })
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ThemedWindowChrome.Attach(this, title, width, showFooter, out var body, out var footer);
        Body = body;
        Footer = footer;
        MinHeight = 200;
        MaxHeight = 700;
        SourceInitialized += (_, _) => Loc.Apply(this);
        KeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
    }

    public void Accept()
    {
        Accepted = true;
        if (IsLoaded)
        {
            try { DialogResult = true; }
            catch (InvalidOperationException) { Close(); }
        }
        else Close();
    }

    public bool ShowModal()
    {
        ShowDialog();
        return Accepted;
    }
}

/// <summary>Small non-modal tool window (for example the audio player).</summary>
internal sealed class PlayerWindow : Window
{
    public StackPanel Body { get; }

    public PlayerWindow(Window? owner, string title, double width = 470)
    {
        if (owner is { IsVisible: true })
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ThemedWindowChrome.Attach(this, title, width, false, out var body, out _);
        Body = body;
        MinHeight = 200;
        MaxHeight = 700;
        SourceInitialized += (_, _) => Loc.Apply(this);
        KeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
    }
}

internal static class DialogUi
{
    public static Button SecondaryButton(string text) => new()
    {
        Content = text,
        Style = (Style)Application.Current.FindResource("BaseButton"),
        MinWidth = 96,
        Margin = new Thickness(8, 0, 0, 0)
    };

    public static Button PrimaryButton(string text)
    {
        var button = SecondaryButton(text);
        button.Style = (Style)Application.Current.FindResource("PrimaryButton");
        return button;
    }

    public static Button DestructiveButton(string text)
    {
        var button = SecondaryButton(text);
        button.Style = (Style)Application.Current.FindResource("DestructiveButton");
        return button;
    }

    public static TextBlock Label(string text)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Margin = new Thickness(0, 0, 0, 6)
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        return label;
    }

    public static TextBox Input(string text = "")
    {
        var box = new TextBox { Text = text, Margin = new Thickness(0, 0, 0, 14) };
        return box;
    }

    public static TextBlock MutedText(string text, double marginTop = 8)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 12,
            LineHeight = 18,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, marginTop, 0, 0)
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedInk");
        return block;
    }
}

internal static class Dialogs
{
    public static void Info(Window? owner, string title, string message) =>
        ShowMessage(owner, Loc.T(title), Loc.T(message), DialogTone.Info);

    public static void Warn(Window? owner, string title, string message) =>
        ShowMessage(owner, Loc.T(title), Loc.T(message), DialogTone.Warning);

    public static bool Confirm(Window? owner, string title, string message, string confirmText = "Да", string cancelText = "Нет", bool destructive = true)
    {
        title = Loc.T(title);
        message = Loc.T(message);
        confirmText = Loc.T(confirmText);
        cancelText = Loc.T(cancelText);
        var dialog = CreateShell(owner, title, message, destructive ? DialogTone.Warning : DialogTone.Question);
        var cancel = DialogUi.SecondaryButton(cancelText);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => dialog.Close();
        var confirm = destructive ? DialogUi.DestructiveButton(confirmText) : DialogUi.PrimaryButton(confirmText);
        confirm.IsDefault = true;
        confirm.Click += (_, _) => dialog.Accept();
        dialog.Footer.Children.Add(cancel);
        dialog.Footer.Children.Add(confirm);
        return dialog.ShowModal();
    }

    private static void ShowMessage(Window? owner, string title, string message, DialogTone tone)
    {
        var dialog = CreateShell(owner, title, message, tone);
        var ok = DialogUi.PrimaryButton("Понятно");
        ok.IsDefault = true;
        ok.IsCancel = true;
        ok.Click += (_, _) => dialog.Accept();
        dialog.Footer.Children.Add(ok);
        dialog.ShowModal();
    }

    private static AppDialog CreateShell(Window? owner, string title, string message, DialogTone tone)
    {
        var dialog = new AppDialog(owner, title, 470);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var badge = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 14, 0)
        };
        badge.SetResourceReference(Border.BackgroundProperty, tone == DialogTone.Warning ? "SoftSurface" : "AccentSoft");
        var geometry = tone switch { DialogTone.Info => Icons.Info, DialogTone.Warning => Icons.TriangleAlert, _ => Icons.CircleHelp };
        var glyph = new Icon
        {
            Geometry = geometry,
            Width = 18,
            Height = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        glyph.SetResourceReference(Icon.ForegroundProperty, tone == DialogTone.Warning ? "Warning" : "Accent");
        badge.Child = glyph;
        row.Children.Add(badge);

        var text = new TextBlock
        {
            Text = message,
            FontSize = 13,
            LineHeight = 20,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        dialog.Body.Children.Add(row);
        return dialog;
    }

    private enum DialogTone { Info, Warning, Question }
}
