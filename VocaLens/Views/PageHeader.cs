using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>Adds the page title, back button and side or bottom navigation to a page.</summary>
internal static class PageHeader
{
    /// <summary>Wraps the page content with a title bar, back button and the navigation menu.</summary>
    internal static void Attach(ContentPage page, IPageFactory pages, bool showBack = true, bool showHeader = true)
    {
        Shell.SetNavBarIsVisible(page, false);
        Shell.SetBackButtonBehavior(page, new BackButtonBehavior { IsVisible = false });
        page.SetDynamicResource(VisualElement.FlowDirectionProperty, "UiFlow");
        var content = page.Content;
        page.Content = null;
        if (!showHeader)
        {
            page.Content = WithNavigation(page, content, pages);
            return;
        }

        var back = new ImageButton { WidthRequest = 44, HeightRequest = 44,
            Padding = 13, BackgroundColor = Colors.Transparent, IsVisible = showBack };
        back.SetDynamicResource(ImageButton.SourceProperty, "V9Icon_back");
        SemanticProperties.SetDescription(back, "Back");
        ToolTipProperties.SetText(back, "Back");
        back.Clicked += async (_, _) =>
        {
            back.IsEnabled = false;
            try { if (page.Navigation.NavigationStack.Count > 1) await page.Navigation.PopAsync(); }
            finally { back.IsEnabled = true; }
        };
        var title = new Label { FontSize = 24, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation };
        title.SetDynamicResource(Label.FontFamilyProperty, "ThemeDisplayFont");
        title.SetBinding(Label.TextProperty, new Binding(nameof(Page.Title), source: page));
        var header = new Grid { Padding = OperatingSystem.IsWindows() ? new Thickness(20, 4) : new Thickness(8, 0), ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
        header.Add(back);
        header.Add(title, 1);
        var body = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
        };
        body.Add(header);
        body.Add(content, 0, 1);
        page.Content = WithNavigation(page, body, pages);
    }

    /// <summary>Wraps content with the navigation menu (side rail on Windows, bottom bar on Android).</summary>
    internal static Grid WithNavigation(ContentPage page, View content, IPageFactory pages)
    {
        bool desktop = OperatingSystem.IsWindows();
        var menu = CreateMenu(desktop);
        var layout = new Grid();
        if (desktop)
        {
            layout.RowDefinitions.Add(new RowDefinition(1));
            layout.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            layout.ColumnDefinitions.Add(new ColumnDefinition(212));
            layout.ColumnDefinitions.Add(new ColumnDefinition(1));
            layout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var divider = new BoxView { WidthRequest = 1 };
            divider.SetDynamicResource(BoxView.ColorProperty, "ThemeBorder");
            var topLine = new BoxView();
            topLine.SetDynamicResource(BoxView.ColorProperty, "ThemeBorder");
            Grid.SetColumnSpan(topLine, 3);
            layout.Add(topLine);
            layout.Add(menu, 0, 1);
            layout.Add(divider, 1, 1);
            layout.Add(content, 2, 1);
        }
        else
        {
            layout.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            layout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            layout.Add(content);
            layout.Add(menu, 0, 1);
        }

        string[] labels = ["Home", "Cards", "Progress", "Settings"];
        int current = page switch { ScannerView => 0, ProgressView => 2, SettingsView => 3, _ => 1 };
        var captions = new List<Label>(labels.Length);
        bool navigating = false;
        for (int i = 0; i < labels.Length; i++)
        {
            int destination = i;
            bool selected = i == current;
            string key = $"Ui{labels[i]}";
            string iconName = labels[i].ToLowerInvariant();
            if (desktop) menu.RowDefinitions.Add(new RowDefinition(43));
            else menu.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

            var item = CreateMenuItem(iconName, key, desktop);
            item.Select(selected);
            captions.Add(item.Caption);
            menu.Add(item.View, desktop ? 0 : i, desktop ? i : 0);

            item.Target.Clicked += async (_, _) =>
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
                        1 => pages.CreateLibraryPage(),
                        2 => pages.CreateProgressPage(),
                        3 => pages.CreateSettingsPage(),
                        _ => null
                    };
                    if (next != null) await navigation.PushAsync(next);
                }
                finally { navigating = false; }
            };
        }

        if (desktop)
        {
            layout.SizeChanged += (_, _) =>
            {
                bool expanded = layout.Width >= 860;
                layout.ColumnDefinitions[0].Width = expanded ? 212 : 62;
                foreach (var caption in captions) caption.IsVisible = expanded;
            };
        }
        return layout;
    }

    /// <summary>Builds the navigation menu with its four entries.</summary>
    internal static Grid CreateMenu(bool desktop)
    {
        var menu = new Grid
        {
            RowSpacing = 3,
            ColumnSpacing = 4,
            Padding = desktop ? new Thickness(7, 12) : new Thickness(8, 4, 8, 10),
            VerticalOptions = desktop ? LayoutOptions.Fill : LayoutOptions.End
        };
        menu.SetDynamicResource(VisualElement.BackgroundColorProperty, "ThemeSurface");
        return menu;
    }

    /// <summary>Builds one navigation entry with icon and caption.</summary>
    internal static MenuItem CreateMenuItem(string iconName, string key, bool desktop)
    {
        var target = new Button
        {
            BorderWidth = 0, CornerRadius = 6, Padding = 0, MinimumHeightRequest = 42, MinimumWidthRequest = 0
        };
        target.SetDynamicResource(SemanticProperties.DescriptionProperty, key);
        target.SetDynamicResource(ToolTipProperties.TextProperty, key);
        target.BackgroundColor = Colors.Transparent;
        var state = new VisualStateGroup { Name = "CommonStates" };
        state.States.Add(new VisualState { Name = "Normal" });
        state.States.Add(new VisualState { Name = "PointerOver", Setters =
        {
            new Setter { Property = VisualElement.BackgroundColorProperty,
                Value = new Microsoft.Maui.Controls.Internals.DynamicResource("ThemeNavigationHover") }
        } });
        state.States.Add(new VisualState { Name = "Pressed", Setters =
        {
            new Setter { Property = VisualElement.BackgroundColorProperty,
                Value = new Microsoft.Maui.Controls.Internals.DynamicResource("ThemeNavigationPressed") }
        } });
        VisualStateManager.SetVisualStateGroups(target, new VisualStateGroupList { state });

        var image = new Image { WidthRequest = 21, HeightRequest = 21, VerticalOptions = LayoutOptions.Center };
        image.SetDynamicResource(Image.SourceProperty, $"V9Icon_{iconName}");
        var caption = new Label
        {
            FontSize = desktop ? 13 : 11, LineBreakMode = LineBreakMode.TailTruncation,
            VerticalOptions = LayoutOptions.Center, HorizontalOptions = desktop ? LayoutOptions.Start : LayoutOptions.Center
        };
        caption.SetDynamicResource(Label.TextProperty, key);
        Layout itemContent = desktop
            ? new HorizontalStackLayout { Spacing = 9, Padding = new Thickness(13, 0), VerticalOptions = LayoutOptions.Center }
            : new VerticalStackLayout { Spacing = 2, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        itemContent.InputTransparent = true;
        itemContent.Add(image);
        itemContent.Add(caption);
        var row = new Grid { MinimumHeightRequest = desktop ? 43 : 48 };
        var fill = new BoxView { CornerRadius = 6, BackgroundColor = Colors.Transparent, InputTransparent = true };
        fill.SetDynamicResource(BoxView.ColorProperty, "ThemeSoft");
        row.Add(fill);
        row.Add(itemContent);
        var indicator = new BoxView
        {
            WidthRequest = 3, HeightRequest = 17, CornerRadius = 1, BackgroundColor = Colors.Transparent,
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center, InputTransparent = true
        };
        indicator.SetDynamicResource(BoxView.ColorProperty, "ThemeAccent");
        if (desktop) row.Add(indicator);
        row.Add(target);
        return new MenuItem(row, target, caption, fill, indicator);
    }

    /// <summary>One entry of the navigation menu.</summary>
    internal sealed record MenuItem(Grid View, Button Target, Label Caption, BoxView Fill, BoxView Indicator)
    {
        /// <summary>Highlights or un-highlights this menu entry.</summary>
        internal void Select(bool selected)
        {
            Fill.IsVisible = Indicator.IsVisible = selected;
            Caption.SetDynamicResource(Label.TextColorProperty, selected ? "ThemeOnSoft" : "ThemeText");
            SemanticProperties.SetHint(Target, selected ? "Current section" : null);
        }
    }
}
