namespace VocaLens.Views;
using VocaLens.Services;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Translation;
using VocaLens.Models;
using VocaLens.ViewModels;
public partial class ScannerView : ContentPage
{
    private readonly ScannerViewModel model = new();
    private double zoom = 1, pinchZoom;
    private bool wide;
    private bool isOnScreen;
    private bool choosingTarget;
	public ScannerView()
	{
		InitializeComponent();
#if WINDOWS
        Canvas.HandlerChanged += AttachMouseSelection;
#endif
		NavigationBar.Content = PageHeader.CreateBottomMenu(this, model);
		BindingContext = model;
        if (OperatingSystem.IsWindows())
        {
            BasketButton.IsVisible = false;
            ScanTools.RowDefinitions[1].Height = GridLength.Auto;
            StatusScroll.Orientation = ScrollOrientation.Vertical;
            StatusScroll.MaximumHeightRequest = 112;
            StatusScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Default;
            StatusText.MaxLines = -1;
            StatusText.LineBreakMode = LineBreakMode.WordWrap;
        }
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(model.HasScan)) return;
            zoom = 1;
            while (Canvas.Children.Count > 1) Canvas.Children.RemoveAt(Canvas.Children.Count - 1);
            foreach (var word in model.Words)
            {
                var button = new Button { BindingContext = word, BackgroundColor = Colors.Transparent,
                    Padding = 0, MinimumHeightRequest = 0, MinimumWidthRequest = 0, BorderWidth = 1, ZIndex = 2,
                    CornerRadius = 3 };
                button.Clicked += (_, _) =>
                {
                    if (scanDragging) return;
                    model.ToggleTokenCommand.Execute(word);
                };
#if ANDROID
                button.HandlerChanged += AttachTouchSelection;
#endif
                SemanticProperties.SetDescription(button, word.Text);
                void Paint() // Highlights the active selection
                {
                    button.BorderColor = word.IsSelected ? Color.FromArgb("#854CFF") :
                        word.IsAdded ? Color.FromArgb("#167C79") : Color.FromArgb("#9075898A");
                    button.BackgroundColor = word.IsSelected ? Color.FromArgb("#888354FF") :
                        word.IsAdded ? Color.FromArgb("#556A83B7") : Color.FromArgb("#1075898A");
                }
                word.PropertyChanged += (_, change) =>
                {
                    if (change.PropertyName is nameof(WordToken.IsSelected) or nameof(WordToken.IsAdded))
                        Paint();
                };
                Paint();
                Canvas.Children.Add(button);
            }
            ResizePhoto();
        };
	}

    private void ResizeWorkspace(object? sender, EventArgs e) // Adapts the basket
    {
        if (Panel == null || NavigationBar == null) return;
        bool desktop = OperatingSystem.IsWindows();
        bool next = desktop || Width >= 850;
        if (desktop || next != wide) Panel.IsVisible = next;
        wide = next;
        ScanTools.ColumnDefinitions[1].Width = Workspace.ColumnDefinitions[1].Width =
            new GridLength(wide && Panel.IsVisible ? (desktop ? Math.Clamp(Width * .32, 120, 320) : 320) : 0);
        Grid.SetColumn(Panel, wide ? 1 : 0);
        Panel.VerticalOptions = wide ? LayoutOptions.Fill : LayoutOptions.End;
        Panel.MaximumHeightRequest = wide ? double.PositiveInfinity : Math.Max(120, Height * .58);
        ClosePanel.IsVisible = !wide;
    }

    private async void ShowStatus(object? sender, EventArgs e) // Shows the full status
    {
        await DisplayAlertAsync("Request status", model.ProviderStatus, "OK");
    }

    private async void CreateTextCard(object? sender, EventArgs e)
    {
        var input = new TextCardInputPage(TranslationLanguages.Current.SourceLanguage);
        await Navigation.PushModalAsync(input);
        string? text = await input.Result;
        if (string.IsNullOrWhiteSpace(text)) return;
        var card = await model.CreateTextCardAsync(text);
        if (card == null)
            await DisplayAlertAsync(UiLanguage.Get("Create cards"), model.ProviderStatus, "OK");
        else if (isOnScreen)
            await Navigation.PushAsync(new CardsView(model, new[] { card }));
    }

    private async void CreateAndShowCards(object? sender, EventArgs e)
    {
        string? folder = model.CurrentScanFolder;
        var cards = await model.CreateSelectionCardsAsync();
        if (cards.Length > 0 && isOnScreen)
            await Navigation.PushAsync(new CardsView(model, cards, folder: folder));
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        isOnScreen = true;
        UpdateTargetButton();
    }

    protected override void OnDisappearing()
    {
        isOnScreen = false;
        base.OnDisappearing();
    }

    private void UpdateTargetButton() =>
        TargetLanguageButton.Text = $"→ {TranslationLanguages.Current.TargetLanguage.ToUpperInvariant()}";

    private async void ChangeTargetLanguage(object? sender, EventArgs e)
    {
        if (choosingTarget || model.IsEnriching) return;
        var current = TranslationLanguages.Current;
        var choices = LanguageRegistry.Default.All
            .Where(language => language.Capabilities.HasFlag(LanguageCapability.TranslationTarget)).ToArray();
        string settings = UiLanguage.Get("Manage downloads");
        var labels = choices.Select(language => language.Code == current.TargetLanguage ? $"✓ {language.Name}" : language.Name)
            .Append(settings).ToArray();
        choosingTarget = true;
        try
        {
            string status = await TargetPackageStatusAsync(current);
            var selected = await DisplayActionSheetAsync($"{UiLanguage.Get("Target language")}\n{status}",
                UiLanguage.Get("Cancel"), null, labels);
            if (selected == settings)
            {
                await Navigation.PushAsync(new SettingsView(model));
                return;
            }
            int choice = Array.IndexOf(labels, selected);
            if (choice < 0 || choice >= choices.Length) return;
            var target = choices[choice];
            TranslationLanguages.SetTarget(target.Code);
            UpdateTargetButton();
            model.ProviderStatus = $"{target.Name} · {await TargetPackageStatusAsync(TranslationLanguages.Current)}";
        }
        finally { choosingTarget = false; }
    }

    private static async Task<string> TargetPackageStatusAsync(LanguagePair pair)
    {
        var packages = LanguageRegistry.Default.Find(pair.SourceLanguage)?.Packages ?? [];
        var dictionary = packages.FirstOrDefault(package => package.Type == ResourcePackageType.Dictionary &&
            package.TargetLanguage == pair.TargetLanguage);
        bool hasSource = packages.Any(package => package.Type == ResourcePackageType.Dictionary &&
            package.TargetLanguage == "und" && package.Bundled);
        string dictionaryStatus = dictionary is { Bundled: true } ? UiLanguage.Get("Included in app")
            : dictionary != null ? UiLanguage.Get(DictionaryPackageInstaller.IsInstalled(dictionary) ? "Installed" : "Not downloaded")
            : hasSource ? "Kaikki · " + UiLanguage.Get("Included in app")
            : UiLanguage.Get("No bilingual dictionary for this language pair");
#if WINDOWS
        if (pair.SourceLanguage == pair.TargetLanguage) return dictionaryStatus;
        if (OfflineTranslation.ForCards(pair) is not { } translator)
            return $"{dictionaryStatus}\n{UiLanguage.Get("Select a model to translate cards with Ollama.")}";
        try
        {
            bool available = await translator.IsAvailableAsync(pair);
            return $"{dictionaryStatus}\nOllama · {UiLanguage.Get(available ? "Ready offline" : "The selected Ollama model is unavailable.")}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return $"{dictionaryStatus}\n{UiLanguage.Get("Could not check offline models.")}";
        }
#else
        var model = OfflineTranslation.Preferred(pair) ?? OfflineTranslation.Providers.FirstOrDefault(provider => provider.Supports(pair));
        if (model == null) return $"{dictionaryStatus}\n{UiLanguage.Get("No offline model for this language pair")}";
        try
        {
            bool installed = await model.IsAvailableAsync(pair);
            return $"{dictionaryStatus}\n{model.Name} · {UiLanguage.Get(installed ? "Ready offline" : "Not downloaded")}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return $"{dictionaryStatus}\n{UiLanguage.Get("Could not check offline models.")}";
        }
#endif
    }

    private void ToggleMode(object? sender, EventArgs e) // Switches selection mode
    {
        (model.IsPhraseMode ? model.SelectWordModeCommand : model.SelectPhraseModeCommand).Execute(null);
    }

    private async void Capture(object? sender, EventArgs e) // Opens the camera
    {
        var stage = "Opening camera";
        try
        {
#if !ANDROID
            if (!MediaPicker.Default.IsCaptureSupported)
            {
                await DisplayAlertAsync("Camera unavailable", "Choose a photo from the gallery on this device.", "OK");
                return;
            }
#else
            if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted)
            {
                if (await DisplayAlertAsync("Camera access", "Allow camera access in app settings to take a photo.", "Settings", "Cancel"))
                    AppInfo.ShowSettingsUI();
                return;
            }
#endif
#if ANDROID
            var file = await ((MainActivity)Platform.CurrentActivity!).CaptureImage();
#else
            var file = await MediaPicker.Default.CapturePhotoAsync();
#endif
            if (file == null) return;
            stage = "Reading captured photo";
            try { await model.ScanImage(file); }
            finally
            {
#if ANDROID
                File.Delete(file.FullPath);
#endif
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            await DisplayAlertAsync(stage, $"{error.GetType().Name}: {error.GetBaseException().Message}", "OK");
        }
    }

    private void TogglePanel(object? sender, EventArgs e) // Opens the basket
    {
        if (OperatingSystem.IsWindows()) return;
        Panel.IsVisible = !Panel.IsVisible;
        ScanTools.ColumnDefinitions[1].Width = Workspace.ColumnDefinitions[1].Width =
            new GridLength(wide && Panel.IsVisible ? 320 : 0);
    }

    private void ViewportChanged(object? sender, EventArgs e) => ResizePhoto(); // Fits the scan
    private void ZoomIn(object? sender, EventArgs e) => SetZoom(zoom * 1.25); // Enlarges the scan
    private void ZoomOut(object? sender, EventArgs e) => SetZoom(zoom / 1.25); // Shrinks the scan

    private void Pinched(object? sender, PinchGestureUpdatedEventArgs e) // Handles touch zoom
    {
        if (e.Status == GestureStatus.Started) pinchZoom = zoom;
        if (e.Status == GestureStatus.Running) SetZoom(pinchZoom *= e.Scale);
    }

    private void SetZoom(double value) // Limits zoom
    {
        zoom = Math.Clamp(value, 1, 5);
        ResizePhoto();
    }

    private void ResizePhoto() // Aligns words with image pixels
    {
        if (!model.HasScan || Viewport.Width <= 0 || Viewport.Height <= 0) return;
        double scale = zoom * Math.Min(Viewport.Width / model.ScanWidth, Viewport.Height / model.ScanHeight);
        Canvas.WidthRequest = model.ScanWidth * scale;
        Canvas.HeightRequest = model.ScanHeight * scale;
        AbsoluteLayout.SetLayoutBounds(Photo, new Rect(0, 0, Canvas.WidthRequest, Canvas.HeightRequest));
        foreach (var button in Canvas.Children.OfType<Button>())
        {
            var r = ((WordToken)button.BindingContext).Bounds;
            AbsoluteLayout.SetLayoutBounds(button, new Rect(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale));
        }
    }
}
