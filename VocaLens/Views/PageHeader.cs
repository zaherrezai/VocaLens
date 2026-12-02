using VocaLens.ViewModels;

namespace VocaLens.Views;

internal static class PageHeader
{
    internal static void Attach(ContentPage page, ScannerViewModel model)
    {
        Shell.SetNavBarIsVisible(page, false);
        page.SetDynamicResource(VisualElement.FlowDirectionProperty, "UiFlow");
        var content = page.Content;
        page.Content = null;
        var back = new ImageButton { Source = "nav_back.png", WidthRequest = 44, HeightRequest = 44,
            Padding = 13, BackgroundColor = Colors.Transparent };
        SemanticProperties.SetDescription(back, "Back");
        ToolTipProperties.SetText(back, "Back");
        back.Clicked += async (_, _) =>
        {
            back.IsEnabled = false;
            try { if (page.Navigation.NavigationStack.Count > 1) await page.Navigation.PopAsync(); }
            finally { back.IsEnabled = true; }
        };
        var title = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };
        title.SetBinding(Label.TextProperty, new Binding(nameof(Page.Title), source: page));
        var header = new Grid { Padding = new Thickness(8,0), ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        header.Add(back);
        header.Add(title, 1);
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        grid.Add(header);
        grid.Add(content, 0, 1);
        grid.Add(CreateBottomMenu(page, model), 0, 2);
        page.Content = grid;
    }

    internal static View CreateBottomMenu(ContentPage page, ScannerViewModel model)
    {
        var menu = new Grid { ColumnSpacing = 4, Padding = new Thickness(8, 4, 8, 14), MaximumWidthRequest = 560 };
        string[] labels = ["Home", "Cards", "Progress", "Settings"];
        int current = page switch { ScannerView => 0, ProgressView => 2, SettingsView => 3, _ => 1 };
        bool navigating = false;
        for (int index = 0; index < labels.Length; index++)
        {
            int destination = index;
            menu.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var button = new Button
            {
                ImageSource = $"nav_{labels[index].ToLowerInvariant()}.png",
                ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 3),
                FontSize = 11,
                MinimumHeightRequest = 48,
                Padding = new Thickness(4, 5),
                CornerRadius = 12,
                BorderWidth = 0
            };
            button.SetDynamicResource(Button.TextProperty, $"Ui{labels[index]}");
            button.SetAppThemeColor(Button.BackgroundColorProperty, index == current ? Color.FromArgb("#E8DFFF") : Colors.Transparent,
                index == current ? Color.FromArgb("#493573") : Colors.Transparent);
            button.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb("#5532AC"), Colors.White);
            if (index == current) SemanticProperties.SetHint(button, "Current section");
            button.Clicked += async (_, _) =>
            {
                if (navigating || destination == 0 && page is ScannerView ||
                    destination == 1 && page is LibraryView { IsLibraryRoot: true } ||
                    destination == 2 && page is ProgressView || destination == 3 && page is SettingsView) return;
                navigating = true;
                try
                {
                    var navigation = page.Navigation;
                    if (destination == 0)
                    {
                        await navigation.PopToRootAsync();
                        return;
                    }
                    Page? next = destination switch
                    {
                        1 => new LibraryView(model),
                        2 => new ProgressView(model),
                        3 => new SettingsView(model),
                        _ => null
                    };
                    if (next != null) await navigation.PushAsync(next);
                }
                finally { navigating = false; }
            };
            menu.Add(button, index);
        }
        return menu;
    }
}
