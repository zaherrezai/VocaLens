namespace VocaLens.Views;

internal static class PageHeader
{
    internal static void Attach(ContentPage page) // Places navigation above the page content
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
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        grid.Add(header);
        grid.Add(content, 0, 1);
        page.Content = grid;
    }
}
