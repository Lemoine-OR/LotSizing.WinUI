using System.Globalization;
using System.Xml.Linq;
using LotSizing.Validation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace LotSizing.Desktop;

public sealed partial class ImportedEditor
{
    private XObject? preparationIssue;

    private bool OpenPreparationIssue(XObject target)
    {
        var element = target as XElement ?? (target as XAttribute)?.Parent;
        var family = element?.AncestorsAndSelf().FirstOrDefault(node => node.Name == "productionSetupFamily");
        var reference = family?.Element("workCenter");
        if (family is null || reference is null || document?.Root.Element("supplyChain") is not { } chain ||
            GuidedSupplyNetwork.Id(reference, "plantId") is not int plantId ||
            GuidedSupplyNetwork.Id(reference, "workCenterId") is not int centerId ||
            GuidedSupplyNetwork.Records(chain, "plants").Where(site => GuidedSupplyNetwork.Id(site) == plantId)
                .Take(2).ToArray() is not [var plant] ||
            GuidedSupplyNetwork.Records(plant, "workCenters").Where(post => GuidedSupplyNetwork.Id(post) == centerId)
                .Take(2).ToArray() is not [var center])
            return false;

        SetDiagramMode(false);
        SetSheet(3);
        Open(plant);
        workCenterSection = 3;
        plantDiagramExpanded = true;
        preparationIssue = target;
        Render(restoredWorkCenter: center);
        preparationIssue = null;
        return true;
    }

    private FrameworkElement CreatePreparationPanel(XElement plant, XElement center, XElement chain, int horizon,
        Func<bool> isCurrent, Func<XElement, Expander> createTimeSeries)
    {
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(SiteSectionTitle("Familles de préparation", Symbol.Setting));
        panel.Children.Add(CapacityText("Regroupez les articles qui partagent un réglage sur ce poste. En planification, le temps de réglage de la famille est compté une fois dans la période si au moins un de ses articles est fabriqué sur ce poste. Les réglages propres aux articles peuvent s’y ajouter."));
        var plantId = GuidedSupplyNetwork.Id(plant);
        var centerId = GuidedSupplyNetwork.Id(center);
        if (plantId is not > 0 || centerId is not > 0)
            return panel;

        bool UsesPost(XElement reference) => GuidedSupplyNetwork.Id(reference, "plantId") == plantId &&
            GuidedSupplyNetwork.Id(reference, "workCenterId") == centerId;
        var routed = GuidedSupplyNetwork.Records(chain, "productionRoutings")
            .Where(route => route.Element("workCenters")?.Elements("workCenterReference").Any(UsesPost) == true)
            .Select(route => GuidedSupplyNetwork.Id(route, "itemId")).ToHashSet();
        var eligible = GuidedSupplyNetwork.Records(chain, "items").GroupBy(item => GuidedSupplyNetwork.Id(item))
            .Where(group => group.Key is > 0 && group.Count() == 1 && routed.Contains(group.Key))
            .Select(group => (Id: group.Key!.Value, Name: ProductName(group.First())))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var target = preparationIssue as XElement ?? (preparationIssue as XAttribute)?.Parent;
        var collection = chain.Element("productionSetupFamilies");
        var families = collection?.Elements("productionSetupFamily").Where(family =>
            family.Element("workCenter") is { } reference && UsesPost(reference)).ToArray() ?? [];
        var add = UiLanguage.Attach(new Button { IsEnabled = eligible.Length > 0 }, ContentControl.ContentProperty, "Ajouter une famille", "Add setup family");
        foreach (var family in families)
            AddFamily(family);

        add.Click += (_, _) => AddFamily(null);
        panel.Children.Add(add);
        if (eligible.Length == 0)
            panel.Children.Add(CapacityText("Associez au moins une gamme au poste pour créer une famille."));
        return panel;

        void AddFamily(XElement? family)
        {
            var isNew = family is null;
            if (isNew && panel.Children.OfType<Border>().Any(card => ReferenceEquals(card.Tag, add)))
                return;
            var members = family?.Element("memberItemIds");
            var originalIds = members?.Elements("itemId").Select(node => node.Value).ToArray() ?? [];
            var nextId = (long)(GuidedSupplyNetwork.Records(chain, "productionSetupFamilies")
                .Select(record => GuidedSupplyNetwork.Id(record) ?? 0).DefaultIfEmpty(0).Max()) + 1;
            var idInput = new TextBox { Header = "Référence de la famille", MaxWidth = 170, HorizontalAlignment = HorizontalAlignment.Left,
                Text = family?.Attribute("id")?.Value ?? nextId.ToString(CultureInfo.InvariantCulture) };
            NumericInput.Filter(idInput, NumericInput.NumberKind.Integer);
            var name = isNew ? "Nouvelle famille" : $"Famille {SiteReference(family!)}";
            var body = new StackPanel { Spacing = 8, Children = { SiteSectionTitle(name, Symbol.Tag), idInput } };
            var memberPanel = new StackPanel { Spacing = 4 };
            memberPanel.Children.Add(CapacityText("Articles de la famille"));
            var options = eligible.Select(item =>
            {
                var value = item.Id.ToString(CultureInfo.InvariantCulture);
                var box = new CheckBox { Content = $"{item.Name} · Réf. {value}", IsChecked = originalIds.Contains(value) };
                memberPanel.Children.Add(box);
                return (Id: value, Box: box);
            }).ToArray();
            var invalidMembers = originalIds.Where(value => !options.Any(option => option.Id == value) ||
                originalIds.Count(other => other == value) > 1).Distinct().ToArray();
            if (invalidMembers.Length > 0)
                memberPanel.Children.Add(CapacityText($"Références à corriger : {string.Join(", ", invalidMembers)}. Appliquer conserve une seule occurrence des articles admissibles cochés."));
            body.Children.Add(memberPanel);
            var apply = new Button { Content = isNew ? "Créer la famille" : "Appliquer les articles et la référence" };
            body.Children.Add(apply);

            if (family is not null)
            {
                var times = createTimeSeries(family);
                body.Children.Add(times);
                var series = family.Element("setupTime");
                var values = series?.Elements("values").ToArray();
                if (values is not null && values.Length != horizon)
                {
                    var repair = new Button { Content = $"Ajuster les temps à {horizon} périodes" };
                    repair.Click += (_, _) =>
                    {
                        if (!isCurrent() || family.Document != chain.Document || series is null)
                            return;
                        foreach (var extra in series.Elements("values").Skip(horizon).ToArray())
                            extra.Remove();
                        for (var period = series.Elements("values").Count(); period < horizon; period++)
                            series.Add(new XElement("values", "0"));
                        Finish(family, series, "Ajustement de l’horizon des temps de réglage");
                    };
                    body.Children.Add(repair);
                    if (target == series)
                        FocusWhenLoaded(repair);
                }
                else if (target is not null && series is not null && target.AncestorsAndSelf().Contains(series))
                {
                    times.IsExpanded = true;
                    FocusWhenLoaded(times);
                }

                var remove = new Button { Content = "Retirer la famille" };
                remove.Click += async (_, _) =>
                {
                    var confirmation = new ContentDialog { XamlRoot = remove.XamlRoot, Title = $"Retirer {name} ?",
                        Content = "Les articles et leurs gammes restent disponibles. Les temps partagés de cette famille seront retirés.",
                        PrimaryButtonText = "Retirer", CloseButtonText = UiLanguage.Text("Annuler", "Cancel"), DefaultButton = ContentDialogButton.Close };
                    if (await confirmation.ShowAsync() != ContentDialogResult.Primary || !isCurrent() ||
                        family.Document != chain.Document)
                        return;
                    family.Remove();
                    Finish(null, null, "Retrait de la famille de préparation");
                };
                body.Children.Add(remove);
                if (target == family)
                    FocusWhenLoaded(idInput);
                else if (target == members && options.FirstOrDefault().Box is { } firstMember)
                    FocusWhenLoaded(firstMember);
            }

            var card = InspectorCard(body);
            if (isNew)
                card.Tag = add;
            panel.Children.Add(card);
            idInput.TextChanged += (_, _) => UpdateApply();
            foreach (var (_, box) in options)
            {
                box.Checked += (_, _) => UpdateApply();
                box.Unchecked += (_, _) => UpdateApply();
            }
            UpdateApply();
            if (isNew)
                idInput.Focus(FocusState.Programmatic);

            bool TryId(out int id)
            {
                var parsed = int.TryParse(idInput.Text, NumberStyles.None, CultureInfo.InvariantCulture, out id);
                var candidate = id;
                return parsed &&
                id > 0 && !GuidedSupplyNetwork.Records(chain, "productionSetupFamilies")
                    .Any(record => record != family && GuidedSupplyNetwork.Id(record) == candidate);
            }

            IEnumerable<string> SelectedIds() => options.Where(option => option.Box.IsChecked == true).Select(option => option.Id);
            void UpdateApply() => apply.IsEnabled = TryId(out var id) && SelectedIds().Any() &&
                (isNew || id != GuidedSupplyNetwork.Id(family) || !SelectedIds().Order().SequenceEqual(originalIds.Order()));
            apply.Click += (_, _) =>
            {
                if (!isCurrent() || !TryId(out var id) || (family is not null && family.Document != chain.Document))
                    return;
                var selection = SelectedIds().ToArray();
                if (selection.Length == 0)
                    return;

                var record = family ?? new XElement("productionSetupFamily",
                    new XElement("workCenter", new XAttribute("plantId", plantId.Value), new XAttribute("workCenterId", centerId.Value)));
                record.SetAttributeValue("id", id);
                var updated = new XElement("memberItemIds", selection.Select(value => new XElement("itemId", value)));
                if (record.Element("memberItemIds") is { } previous)
                    previous.ReplaceWith(updated);
                else
                    record.Element("workCenter")!.AddAfterSelf(updated);
                if (isNew)
                {
                    var container = chain.Element("productionSetupFamilies");
                    if (container is null)
                    {
                        var member = document!.Members(chain).First(entry => entry.Name == "productionSetupFamilies");
                        container = document.AddChild(chain, member);
                    }
                    container.Add(record);
                }
                Finish(record, null, isNew ? "Ajout de la famille de préparation" : "Modification de la famille de préparation");
            };
        }

        void Finish(XElement? family, XObject? focus, string label)
        {
            Changed(label);
            preparationIssue = focus ?? family;
            Render(restoredWorkCenter: center);
            preparationIssue = null;
        }

        void FocusWhenLoaded(Control control)
        {
            control.Loaded += (_, _) => DispatcherQueue.TryEnqueue(() =>
            {
                control.Focus(FocusState.Programmatic);
                control.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            });
        }
    }
}
