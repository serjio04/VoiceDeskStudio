using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace VoiceDeskStudio;

/// <summary>Runtime UI localization (Russian source strings → English) with reversible tree translation.</summary>
public static class Loc
{
    private static readonly Dictionary<string, string> English = LocalizationMap.English;
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<string, string>> Originals = new();

    public static string Language { get; private set; } = "ru";
    public static bool IsEnglish => Language == "en";

    public static void SetLanguage(string? language)
    {
        Language = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ru";
    }

    public static void ApplyCulture()
    {
        var culture = CultureInfo.GetCultureInfo(IsEnglish ? "en-US" : "ru-RU");
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    /// <summary>Translates a Russian source string when the UI language is English.</summary>
    public static string T(string ru)
    {
        if (!IsEnglish || string.IsNullOrEmpty(ru)) return ru;
        return English.TryGetValue(ru, out var en) && !string.IsNullOrEmpty(en) ? en : ru;
    }

    /// <summary>Translates a Russian format string and formats it with the supplied arguments.</summary>
    public static string F(string ruFormat, params object?[] args) => string.Format(T(ruFormat), args);

    public static bool HasCyrillic(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (var character in value)
            if (character is >= '\u0400' and <= '\u04FF') return true;
        return false;
    }

    public static string PageTitle(string pageKey) => T(pageKey);

    private static void ApplyProperty(DependencyObject owner, string propertyKey, Func<string?> getter, Action<string> setter)
    {
        var current = getter();
        if (current is null) return;
        var store = Originals.GetOrCreateValue(owner);
        if (!store.TryGetValue(propertyKey, out var source))
        {
            if (!HasCyrillic(current)) return;
            source = current;
            store[propertyKey] = source;
        }
        var target = IsEnglish ? T(source) : source;
        if (!string.Equals(current, target, StringComparison.Ordinal)) setter(target);
    }

    /// <summary>
    /// Walks the logical tree and translates Russian UI strings in place. Original Russian values are cached
    /// so switching back to Russian restores them without rebuilding static XAML.
    /// </summary>
    public static void Apply(DependencyObject? root)
    {
        if (root is null) return;
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        Visit(root, visited);
    }

    private static void Visit(DependencyObject node, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(node)) return;

        switch (node)
        {
            case TextBlock textBlock:
                ApplyProperty(textBlock, "Text", () => textBlock.Text, value => textBlock.Text = value);
                break;
            case ContentControl contentControl when contentControl.Content is string contentText:
                ApplyProperty(contentControl, "Content", () => contentControl.Content as string, value => contentControl.Content = value);
                break;
            case HeaderedContentControl headeredContent when headeredContent.Header is string headerText:
                ApplyProperty(headeredContent, "Header", () => headeredContent.Header as string, value => headeredContent.Header = value);
                break;
            case HeaderedItemsControl headeredItems when headeredItems.Header is string headerText:
                ApplyProperty(headeredItems, "Header", () => headeredItems.Header as string, value => headeredItems.Header = value);
                break;
            case Window window:
                ApplyProperty(window, "Title", () => window.Title, value => window.Title = value);
                break;
        }

        if (node is FrameworkElement element)
        {
            if (element.ToolTip is string tooltip)
                ApplyProperty(element, "ToolTip", () => element.ToolTip as string, value => element.ToolTip = value);
            var accessibleName = AutomationProperties.GetName(element);
            if (!string.IsNullOrEmpty(accessibleName))
                ApplyProperty(element, "AutomationName", () => AutomationProperties.GetName(element), value => AutomationProperties.SetName(element, value));
            var helpText = AutomationProperties.GetHelpText(element);
            if (!string.IsNullOrEmpty(helpText))
                ApplyProperty(element, "AutomationHelp", () => AutomationProperties.GetHelpText(element), value => AutomationProperties.SetHelpText(element, value));
        }

        switch (node)
        {
            case ContentControl { Content: DependencyObject content }:
                Visit(content, visited);
                break;
            case Decorator { Child: { } child }:
                Visit(child, visited);
                break;
            case Panel panel:
                foreach (var panelChild in panel.Children.OfType<DependencyObject>()) Visit(panelChild, visited);
                break;
            case HeaderedContentControl { Header: DependencyObject header } headered:
                Visit(header, visited);
                break;
            case HeaderedItemsControl { Header: DependencyObject itemsHeader } headeredItems:
                Visit(itemsHeader, visited);
                break;
            case ItemsControl itemsControl:
                foreach (var item in itemsControl.Items.OfType<DependencyObject>()) Visit(item, visited);
                break;
            case ContentPresenter { Content: DependencyObject presenterContent }:
                Visit(presenterContent, visited);
                break;
        }
    }
}
