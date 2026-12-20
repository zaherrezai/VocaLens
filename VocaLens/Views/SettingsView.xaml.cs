using VocaLens.Services;
using VocaLens.ViewModels.Settings;

namespace VocaLens.Views;

/// <summary>
/// Settings page: languages, appearance, online AI, offline models, downloads and support.
/// Everything the page shows is bound to SettingsViewModel. This file only builds the Windows side menu,
/// switches sections, and passes the choices of the option lists to the view model.
/// </summary>
public partial class SettingsView : ContentPage
{
    private readonly IPageFactory pages;
    private readonly SettingsViewModel model;
    private readonly Dictionary<string, PageHeader.MenuItem> sectionItems = [];
    private bool ready;

    internal SettingsView(IPageFactory pages, SettingsViewModel model)
    {
        this.pages = pages;
        this.model = model;
        InitializeComponent();
        PageHeader.Attach(this, pages, showHeader: false);
        BindingContext = model;
        OnlineProviders.ItemsSource = model.Providers.ToArray();
        OnlineProviders.SelectedIndex = Array.IndexOf(OnlineProviders.ItemsSource, model.SelectedProvider);
        ShowOfflineProviders();
        model.Offline.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is nameof(OfflineTranslationSettingsViewModel.ProviderNames)
                or nameof(OfflineTranslationSettingsViewModel.ProviderIndex) or "")
                ShowOfflineProviders();
        };
        if (OperatingSystem.IsWindows())
        {
            SetUpDesktopMenu();
            model.OpenSection = "Appearance";
        }
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(SettingsViewModel.OpenSection)) ShowSection();
        };
        AddSwipeToCloseSection();
        ready = true;
        ShowSection();
    }

    /// <inheritdoc/>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await model.RefreshAsync();
    }

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        AllowSwipeBack(true);
        _ = model.RetryRedCardsAsync();
    }

    // The option list control is not bindable, so its items and selection are copied here.
    private void ShowOfflineProviders()
    {
        if (!ReferenceEquals(OfflineProviders.ItemsSource, model.Offline.ProviderNames))
            OfflineProviders.ItemsSource = model.Offline.ProviderNames;
        OfflineProviders.SelectedIndex = model.Offline.ProviderIndex;
    }

    private void OfflineProviderChanged(object? sender, EventArgs e) =>
        model.Offline.ProviderIndex = OfflineProviders.SelectedIndex;

    private void ProviderChanged(object? sender, EventArgs e)
    {
        if (ready && OnlineProviders.SelectedItem is { } provider) model.SelectedProvider = provider;
    }

    private async void SaveKey(object? sender, EventArgs e) => await model.SaveApiKeyAsync();

    private async void OpenProjectPage(object? sender, EventArgs e) => await model.OpenProjectPageAsync();

    private void ForgetKey(object? sender, EventArgs e) => model.RemoveApiKey();

    // On Windows the sections are listed in a side menu instead of the phone list.
    private void SetUpDesktopMenu()
    {
        var menu = PageHeader.CreateMenu(desktop: true);
        foreach (var (section, icon, key) in new[]
        {
            ("Appearance", "edit", "UiSettingsAppearance"),
            ("Languages", "language", "UiSettingsLanguages"),
            ("Translation", "text", "UiCardTranslation"),
            ("Support", "settings", "UiSettingsSupport"),
            ("About", "star", "UiSettingsAbout")
        })
        {
            var item = PageHeader.CreateMenuItem(icon, key, desktop: true);
            item.Target.Clicked += async (_, _) => await OpenSectionAsync(section);
            sectionItems.Add(section, item);
            menu.RowDefinitions.Add(new RowDefinition(43));
            menu.Add(item.View, 0, menu.RowDefinitions.Count - 1);
        }
        DesktopMenu.Content = menu;
        CategoryList.IsVisible = false;
        DesktopMenu.IsVisible = DesktopDivider.IsVisible = true;
        SettingsWorkspace.RowDefinitions[0].Height = GridLength.Star;
        SettingsWorkspace.RowDefinitions[1].Height = new GridLength(0);
        SettingsWorkspace.ColumnDefinitions[0].Width = new GridLength(226);
        SettingsWorkspace.ColumnDefinitions.Add(new ColumnDefinition(1));
        SettingsWorkspace.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        Grid.SetColumn(DesktopDivider, 1);
        Grid.SetColumn(SettingsScroll, 2);
        Grid.SetRow(SettingsScroll, 0);
    }

    private async void OpenCategory(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: string section }) await OpenSectionAsync(section);
    }

    private async Task OpenSectionAsync(string section)
    {
        model.OpenSection = section;
        await SettingsScroll.ScrollToAsync(0, 0, false);
    }

    private void ReturnToCategories(object? sender, EventArgs e) => CloseMobileSection();

    /// <inheritdoc/>
    protected override bool OnBackButtonPressed() => CloseMobileSection() || base.OnBackButtonPressed();

    // On phones, Back first returns from a section to the section list.
    private bool CloseMobileSection()
    {
        if (OperatingSystem.IsWindows() || model.OpenSection == null) return false;
        model.OpenSection = null;
        return true;
    }

    // Narrow Windows windows show only the icons of the side menu.
    private void ResizeWorkspace(object? sender, EventArgs e)
    {
        if (!ready || !OperatingSystem.IsWindows()) return;
        bool expanded = SettingsWorkspace.Width >= 665;
        SettingsWorkspace.ColumnDefinitions[0].Width = new GridLength(expanded ? 226 : 62);
        foreach (var item in sectionItems.Values) item.Caption.IsVisible = expanded;
    }

    /// <summary>
    /// On iPhone, turns the system gesture "swipe from the left edge to go back" on or off.
    /// When it is off, a swipe to the right closes the open section instead (see AddSwipeToCloseSection).
    /// </summary>
    private void AllowSwipeBack(bool allowed)
    {
#if IOS
        // Find the iOS view controller of this page, then its navigation controller.
        UIKit.UIResponder? responder = Handler?.PlatformView as UIKit.UIView;
        while (responder != null && responder is not UIKit.UIViewController)
            responder = responder.NextResponder;
        var navigation = (responder as UIKit.UIViewController)?.NavigationController;
        if (navigation?.InteractivePopGestureRecognizer != null)
            navigation.InteractivePopGestureRecognizer.Enabled = allowed;
#endif
    }

    /// <summary>On iPhone, a swipe to the right inside a section goes back to the section list.</summary>
    private void AddSwipeToCloseSection()
    {
        if (!OperatingSystem.IsIOS()) return;
        var swipe = new SwipeGestureRecognizer { Direction = SwipeDirection.Right };
        swipe.Swiped += (_, _) => CloseMobileSection();
        SettingsScroll.GestureRecognizers.Add(swipe);
    }

    private void ShowSection()
    {
        string? section = model.OpenSection;
        foreach (var (name, item) in sectionItems) item.Select(section == name);
        if (!OperatingSystem.IsWindows())
        {
            CategoryList.IsVisible = section == null;
            MobileSectionHeader.IsVisible = section != null;
            // While a section is open, a swipe must not leave the settings page.
            AllowSwipeBack(section == null);
            if (section != null)
                MobileSectionTitle.SetDynamicResource(Label.TextProperty,
                    section == "Translation" ? "UiCardTranslation" : $"UiSettings{section}");
        }
        if (model.IsAppearanceOpen && AppearanceCard.Content == null)
            AppearanceCard.Content = pages.CreateCardPreview(this, model.PreviewCards());
    }
}
