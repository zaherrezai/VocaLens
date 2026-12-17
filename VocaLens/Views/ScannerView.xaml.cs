namespace VocaLens.Views;
using VocaLens.Services;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Translation;
using VocaLens.Models;
using VocaLens.ViewModels;
/// <summary>Scanner page: shows the photo with selectable words and the selection basket.</summary>
public partial class ScannerView : ContentPage
{
    private readonly ScannerViewModel model;
    private readonly IPageFactory pages;
    private double zoom = 1, pinchZoom;
    private bool wide;
    private bool isOnScreen;
    private bool choosingTarget;
	internal ScannerView(ScannerViewModel model, IPageFactory pages)
	{
		this.model = model;
		this.pages = pages;
		InitializeComponent();
#if WINDOWS
        Canvas.HandlerChanged += AttachMouseSelection;
#endif
        View body = Content;
        Content = null;
        Content = PageHeader.WithNavigation(this, body, pages);
		BindingContext = model;
        if (OperatingSystem.IsWindows())
        {
            ScanTools.RowDefinitions[1].Height = GridLength.Auto;
            StatusScroll.Orientation = ScrollOrientation.Vertical;
            StatusScroll.MaximumHeightRequest = 112;
            StatusScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Default;
            StatusText.MaxLines = -1;
            StatusText.LineBreakMode = LineBreakMode.WordWrap;
        }
        UpdateSelectionMode();
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(model.IsPhraseMode)) UpdateSelectionMode();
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
                    button.BorderWidth = word.IsSelected ? 2.5 : 1;
                    button.SetDynamicResource(Button.BorderColorProperty, word.IsSelected ? "ThemeAccent"
                        : "ThemeScanOutline");
                    if (word.IsSelected || word.IsAdded)
                        button.SetDynamicResource(BackgroundColorProperty, word.IsSelected ? "ThemeScanSelected" : "ThemeScanAdded");
                    else
                    {
                        button.RemoveDynamicResource(BackgroundColorProperty);
                        button.BackgroundColor = Colors.Transparent;
                    }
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

    /// <summary>Adapts the basket.</summary>
    private void ResizeWorkspace(object? sender, EventArgs e)
    {
        if (Panel == null) return;
        bool desktop = OperatingSystem.IsWindows();
        bool next = desktop || Width >= 850;
        if (next != wide) Panel.IsVisible = next;
        wide = next;
        FrameGrid.Padding = OperatingSystem.IsWindows() ? new Thickness(22, 12, 22, 0) : new Thickness(10, 8, 10, 0);
        Workspace.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        Workspace.ColumnDefinitions[1].Width = wide && Panel.IsVisible
            ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(Panel, wide ? 1 : 0);
        Panel.VerticalOptions = wide ? LayoutOptions.Fill : LayoutOptions.End;
        Panel.MaximumHeightRequest = wide ? double.PositiveInfinity : Math.Max(120, Height * .58);
        ClosePanel.IsVisible = !wide;
    }

    /// <summary>Shows the full status.</summary>
    private async void ShowStatus(object? sender, EventArgs e)
    {
        await DisplayAlertAsync("Request status", model.StatusMessage, "OK");
    }

    private void UpdateSelectionMode()
    {
        SelectionModeButton.UpdateIcon(model.IsPhraseMode ? "phrase_active" : "word");
        SelectionModeButton.UpdateCaption(UiLanguage.Get(model.IsPhraseMode ? "Phrase" : "Word"));
    }

    private void OpenGallery(object? sender, EventArgs e)
    {
        if (model.SelectImageCommand.CanExecute(null)) model.SelectImageCommand.Execute(null);
    }

    private async void CreateTextCard(object? sender, EventArgs e)
    {
        var input = new TextCardInputPage(TranslationLanguages.Current.SourceLanguage);
        await Navigation.PushModalAsync(input);
        string? text = await input.Result;
        if (string.IsNullOrWhiteSpace(text)) return;
        var card = await model.CreateTextCardAsync(text);
        if (card == null)
            await DisplayAlertAsync(UiLanguage.Get("Create cards"), model.StatusMessage, "OK");
        else if (isOnScreen)
            await Navigation.PushAsync(pages.CreateCardPage([card]));
    }

    private async void CreateAndShowCards(object? sender, EventArgs e)
    {
        Guid? folder = model.CurrentScanFolderId;
        var cards = await model.CreateSelectionCardsAsync();
        if (cards.Length > 0 && isOnScreen)
            await Navigation.PushAsync(pages.CreateCardPage(cards, folder));
    }

    /// <inheritdoc/>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        isOnScreen = true;
        UpdateTargetButton();
    }

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        isOnScreen = false;
        base.OnDisappearing();
    }

    private void UpdateTargetButton()
    {
        string language = TranslationLanguages.Current.TargetLanguage.ToUpperInvariant();
        TargetLanguageButton.Text = OperatingSystem.IsWindows() ? $"{UiLanguage.Get("Target language")} · {language}" : language;
    }

    private async void ChangeTargetLanguage(object? sender, EventArgs e)
    {
        if (choosingTarget || model.IsBusy) return;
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
                await Navigation.PushAsync(pages.CreateSettingsPage());
                return;
            }
            int choice = Array.IndexOf(labels, selected);
            if (choice < 0 || choice >= choices.Length) return;
            var target = choices[choice];
            TranslationLanguages.SetTarget(target.Code);
            UpdateTargetButton();
            model.StatusMessage = $"{target.Name} · {await TargetPackageStatusAsync(TranslationLanguages.Current)}";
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

    /// <summary>Switches selection mode.</summary>
    private void ToggleMode(object? sender, EventArgs e)
    {
        (model.IsPhraseMode ? model.SelectWordModeCommand : model.SelectPhraseModeCommand).Execute(null);
    }

    /// <summary>Opens the camera.</summary>
    private async void Capture(object? sender, EventArgs e)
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

    /// <summary>Opens the basket.</summary>
    private void TogglePanel(object? sender, EventArgs e)
    {
        if (!OperatingSystem.IsWindows()) Panel.IsVisible = !Panel.IsVisible;
        ResizeWorkspace(sender, e);
    }

    private void ViewportChanged(object? sender, EventArgs e) => ResizePhoto(); // Fits the scan
    private void ZoomIn(object? sender, EventArgs e) => SetZoom(zoom * 1.25); // Enlarges the scan
    private void ZoomOut(object? sender, EventArgs e) => SetZoom(zoom / 1.25); // Shrinks the scan

    /// <summary>Handles touch zoom.</summary>
    private void Pinched(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Started) pinchZoom = zoom;
        if (e.Status == GestureStatus.Running) SetZoom(pinchZoom *= e.Scale);
    }

    /// <summary>Limits zoom.</summary>
    private void SetZoom(double value)
    {
        zoom = Math.Clamp(value, 1, 5);
        ResizePhoto();
    }

    /// <summary>Aligns words with image pixels.</summary>
    private void ResizePhoto()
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
