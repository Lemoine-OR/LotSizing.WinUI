using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace LotSizing.Desktop;

internal static class UiLanguage
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LotSizing", "language.txt");

    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, Func<string>>> Labels = new();

    private static readonly HashSet<FrameworkElement> LoadedLabels = [];

    internal static T Attach<T>(T target, DependencyProperty property, string french, string english) where T : DependencyObject
        => AttachDynamic(target, property, () => Text(french, english));

    internal static T AttachDynamic<T>(T target, DependencyProperty property, Func<string> value) where T : DependencyObject
    {
        if (!Labels.TryGetValue(target, out var properties))
        {
            properties = Labels.GetOrCreateValue(target);
            if (target is FrameworkElement element)
            {
                element.Loaded += LabelLoaded;
                element.Unloaded += LabelUnloaded;
                if (element.IsLoaded)
                    LoadedLabels.Add(element);
            }
        }
        properties[property] = value;
        target.SetValue(property, value());
        return target;
    }

    internal static void Detach(DependencyObject target, DependencyProperty property)
    {
        if (Labels.TryGetValue(target, out var properties))
            properties.Remove(property);
    }

    internal static string Code { get; private set; } = "fr";

    // Legacy bilingual screens use English as their fallback.
    internal static bool English => Code != "fr";

    internal static void Load()
    {
        try
        {
            Code = File.Exists(SettingsFile) ? Normalize(File.ReadAllText(SettingsFile).Trim()) : "fr";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Code = "fr"; }
        ApplyCulture();
    }

    internal static bool Set(bool english) => Set(english ? "en" : "fr");

    internal static bool Set(string code)
    {
        Code = Normalize(code);
        ApplyCulture();
        foreach (var target in LoadedLabels.ToArray())
            RefreshLabel(target);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            File.WriteAllText(SettingsFile, Code);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void LabelLoaded(object sender, RoutedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        LoadedLabels.Add(element);
        RefreshLabel(element);
    }

    private static void LabelUnloaded(object sender, RoutedEventArgs args) =>
        LoadedLabels.Remove((FrameworkElement)sender);

    private static void RefreshLabel(FrameworkElement element)
    {
        if (!element.IsLoaded || !Labels.TryGetValue(element, out var properties))
            return;

        foreach (var (property, label) in properties.ToArray())
            element.SetValue(property, label());
    }

    private static string Normalize(string code) => code is "en" or "de" or "it" ? code : "fr";

    private static void ApplyCulture() =>
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(Code);

    internal static string Format(string french, string english, params object?[] values) =>
        string.Format(CultureInfo.CurrentUICulture, Text(french, english), values);

    internal static string Text(string french, string english) => Code == "fr" ? french : UiLanguageCatalog.Translate(Code, english);
}

