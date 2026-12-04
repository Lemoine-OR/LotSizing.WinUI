using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LotSizing.Validation;
using System.Xml.Linq;

namespace LotSizing.CrossPlatform;

internal sealed partial class InstanceWindow
{
    internal async Task RunRecipe(IClassicDesktopStyleApplicationLifetime desktop, string source, string output, string expected)
    {
        try
        {
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            if (Content is ScrollViewer viewport)
                viewport.Background = Avalonia.Media.Brushes.White;
            LoadInstance(source);
            var row = demands.Items.OfType<Demand>().Single(item => item.Label == "Dépôt Paris · Kit Atlas");
            demands.SelectedItem = row;
            periods.SelectedIndex = 0;
            if (quantity.Text != "120")
                throw new InvalidOperationException($"Quantité de départ inattendue : {quantity.Text}");
            quantity.Text = expected;
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            validate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!save.IsEnabled || SelectedCell?.Value != expected)
                throw new InvalidOperationException($"La saisie ou la validation a échoué : {status.Text}");

            Directory.CreateDirectory(output);
            var path = SaveCopy(output);
            var copy = GuidedInstanceDocument.Load(path);
            var savedQuantity = copy.Root.Descendants("demand")
                .Single(x => (string?)x.Attribute("itemId") == "100" && (string?)x.Attribute("distributionCenterId") == "20")
                .Elements("quantities").First().Value;
            if (savedQuantity != expected || !InstanceXmlValidation.Validate(copy.Snapshot()).IsValid)
                throw new InvalidOperationException("La copie enregistrée ne passe pas le contrôle de réouverture.");
            status.Text = $"Instance cohérente · Copie enregistrée · Période 1 : {savedQuantity}";
            await Task.Delay(350);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            if (Content is not Control view || view.Bounds.Width <= 0 || view.Bounds.Height <= 0)
                throw new InvalidOperationException("La fenêtre native n’a pas été mise en page.");
            var pixels = new PixelSize((int)Math.Ceiling(view.Bounds.Width), (int)Math.Ceiling(view.Bounds.Height));
            using var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(output, "avalonia.png"), PngBitmapEncoderOptions.Default);
            File.WriteAllText(Path.Combine(output, "recette.txt"),
                $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription}\nDépôt Paris · Kit Atlas · Période 1 : 120 → {savedQuantity}\nValidation et réouverture réussies.\n");
            desktop.Shutdown();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            desktop.Shutdown(1);
        }
    }
}
