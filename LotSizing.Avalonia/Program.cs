using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace LotSizing.CrossPlatform;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

public sealed class App : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new InstanceWindow();
            desktop.MainWindow = window;
            if (desktop.Args is ["--recette", var source, var output, var quantity])
                window.Opened += async (_, _) => await window.RunRecipe(desktop, source, output, quantity);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
