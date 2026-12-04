using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private Button CreateCenterArticleRemoveButton(XElement chain, XElement center, XElement demand,
        int? itemId, string articleName, Action<string, bool> report)
    {
        var actionName = $"Retirer {articleName} de ce centre";
        var remove = new Button
        {
            Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 },
            Padding = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Stretch,
            IsEnabled = itemId is > 0
        };
        var actionEnglish = $"Remove {articleName} from this centre";
        UiLanguage.Attach(remove, AutomationProperties.NameProperty, actionName, actionEnglish);
        UiLanguage.Attach(remove, ToolTipService.ToolTipProperty,
            itemId is > 0 ? actionName : "Corrigez la référence de l’article avant de le retirer.",
            itemId is > 0 ? actionEnglish : "Correct the item reference before removing it.");
        remove.Click += async (_, _) =>
        {
            var instance = document;
            if (instance is null || busy || itemId is not > 0 ||
                GuidedSupplyNetwork.Id(center) is not int centerId || !IsCurrentPair())
                return;

            var centerName = (string?)center.Attribute("name") is { Length: > 0 } name ? name : $"Centre {centerId}";
            var blocked = DependencyMessage();
            if (blocked is not null)
            {
                await new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    Title = UiLanguage.Text("Retrait impossible", "Cannot remove item"),
                    Content = new TextBlock { Text = $"{articleName} · {centerName}\n\n{blocked}", TextWrapping = TextWrapping.Wrap },
                    CloseButtonText = UiLanguage.Text("Fermer", "Close")
                }.ShowAsync();
                return;
            }

            var request = MatchingRecords(chain, "demands").ToArray();
            var sources = MatchingRecords(chain, "distributionCenterSourcings").ToArray();
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = UiLanguage.Text("Retirer l’article du centre ?", "Remove the item from the centre?"),
                Content = new TextBlock
                {
                    Text = $"{articleName} · Réf. {itemId}\n{centerName}\n\n" +
                        UiLanguage.Text(
                            $"Ce retrait enlèvera {request.Length} série(s) de demande et {sources.Length} liaison(s) d’approvisionnement pour ce couple.",
                            $"This removes {request.Length} demand series and {sources.Length} supply link(s) for this pair."),
                    TextWrapping = TextWrapping.Wrap
                },
                PrimaryButtonText = UiLanguage.Text("Retirer", "Remove"), CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || busy || !IsCurrentPair())
                return;

            blocked = DependencyMessage();
            if (blocked is not null)
            {
                report(blocked, true);
                return;
            }

            if (!request.SequenceEqual(MatchingRecords(chain, "demands")) ||
                !sources.SequenceEqual(MatchingRecords(chain, "distributionCenterSourcings")))
            {
                report(UiLanguage.Text("Les demandes ou approvisionnements ont changé. Relancez le retrait.",
                    "Demand or supply links have changed. Start the removal again."), true);
                return;
            }

            foreach (var record in request.Concat(sources))
                record.Remove();

            Changed($"Retrait · {articleName} de {centerName}", anchor: center);
            Open(center);
            SetResult(UiLanguage.Text("Article retiré de ce centre. Ctrl+Z restaure la demande et ses approvisionnements.",
                "Item removed from this centre. Ctrl+Z restores its demand and supply links."), InfoBarSeverity.Success);

            bool IsCurrentPair() => ReferenceEquals(current, center) && ReferenceEquals(document, instance) && ReferenceEquals(chain.Parent, instance.Root) &&
                ReferenceEquals(center.Parent, chain.Element("distributionCenters")) &&
                GuidedSupplyNetwork.Id(center) == centerId && GuidedSupplyNetwork.Id(demand, "distributionCenterId") == centerId &&
                GuidedSupplyNetwork.Id(demand, "itemId") == itemId && MatchingRecords(chain, "demands").Contains(demand);

            IEnumerable<XElement> MatchingRecords(XElement parent, string collection) =>
                GuidedSupplyNetwork.Records(parent, collection).Where(record =>
                    GuidedSupplyNetwork.Id(record, "distributionCenterId") == centerId &&
                    GuidedSupplyNetwork.Id(record, "itemId") == itemId);

            string? DependencyMessage()
            {
                var sales = MatchingRecords(chain, "salesOptions").Any();
                var returns = MatchingRecords(instance.Root, "closedLoopReturnStreams").Any();
                if (!sales && !returns)
                    return null;
                if (sales && returns)
                    return UiLanguage.Text("Des ventes supplémentaires et des retours utilisent encore ce couple. Retirez ces liens avant de retirer l’article du centre.",
                        "This pair still has extra sales and returns. Remove those links before removing the item from the centre.");
                return sales
                    ? UiLanguage.Text("Des ventes supplémentaires utilisent encore ce couple. Retirez ces liens avant de retirer l’article du centre.",
                        "This pair still has extra sales. Remove those links before removing the item from the centre.")
                    : UiLanguage.Text("Des retours utilisent encore ce couple. Retirez ces liens avant de retirer l’article du centre.",
                        "This pair still has returns. Remove those links before removing the item from the centre.");
            }
        };
        return remove;
    }
}

