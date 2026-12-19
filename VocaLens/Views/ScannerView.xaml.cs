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
            ShowWords();
        };
        WordLayer.Drawable = wordsDrawable;
        Canvas.SizeChanged += (_, _) => RepaintWords();
#if ANDROID
        WordHitLayer.HandlerChanged += AttachTouchSelection;
#else
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, e) =>
        {
            if (scanDragging || e.GetPosition(Canvas) is not { } point) return;
            ToggleWordAt(point);
        };
        WordHitLayer.GestureRecognizers.Add(tap);
#endif
	}

    private readonly ScanWordsDrawable wordsDrawable = new();
    private WordToken[] shownWords = [];
    private bool wordRepaintQueued;

    /// <summary>Swaps the painted word boxes for the words of a new scan.</summary>
    private void ShowWords()
    {
        foreach (var word in shownWords) word.PropertyChanged -= WordChanged;
        shownWords = model.Words.ToArray();
        foreach (var word in shownWords) word.PropertyChanged += WordChanged;
        wordsDrawable.Words = shownWords;
        ResizePhoto();
        WordLayer.Invalidate();
    }

    /// <summary>Repaints the word boxes once per frame when a word is selected or added.</summary>
    private void WordChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs change)
    {
        if (change.PropertyName is not (nameof(WordToken.IsSelected) or nameof(WordToken.IsAdded))) return;
        // "Select all" can flip hundreds of words at once; paint them in one frame.
        if (wordRepaintQueued) return;
        wordRepaintQueued = true;
        Dispatcher.Dispatch(() =>
        {
            wordRepaintQueued = false;
            WordLayer.Invalidate();
        });
    }

    /// <summary>Finds the word under a point of the canvas.</summary>
    private WordToken? WordAt(Point point)
    {
        double scale = Canvas.WidthRequest / model.ScanWidth;
        if (!model.HasScan || scale <= 0) return null;
        return shownWords.LastOrDefault(word => word.Bounds.Contains(point.X / scale, point.Y / scale));
    }

    /// <summary>Selects or unselects the word under a point of the canvas.</summary>
    private void ToggleWordAt(Point point)
    {
        if (WordAt(point) is { } word) model.ToggleTokenCommand.Execute(word);
    }

    /// <summary>Keeps the word boxes aligned while the photo scrolls.</summary>
    private void ViewportScrolled(object? sender, ScrolledEventArgs e) => RepaintWords();

    /// <summary>Moves the painted boxes to the scrolled position of the photo and repaints them.</summary>
    private void RepaintWords()
    {
        wordsDrawable.OffsetX = Viewport.ScrollX;
        wordsDrawable.OffsetY = Viewport.ScrollY;
        WordLayer.Invalidate();
    }

    // The basket takes about a third of the width (between 280 and 420), the scan gets the rest.
    private const double BasketShare = 0.32, MinBasketWidth = 280, MaxBasketWidth = 420;

    /// <summary>Puts the basket beside the scan on wide windows, or below it on phones.</summary>
    private void ResizeWorkspace(object? sender, EventArgs e)
    {
        if (Panel == null) return;
        bool desktop = OperatingSystem.IsWindows();
        bool next = desktop || Width >= 850;
        if (next != wide) Panel.IsVisible = next;
        wide = next;
        FrameGrid.Padding = OperatingSystem.IsWindows() ? new Thickness(22, 12, 22, 0) : new Thickness(10, 8, 10, 0);
        Workspace.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        double available = Workspace.Width > 0 ? Workspace.Width : Width;
        double basketWidth = Math.Clamp(available * BasketShare, MinBasketWidth, MaxBasketWidth);
        Workspace.ColumnDefinitions[1].Width = wide && Panel.IsVisible
            ? new GridLength(basketWidth) : new GridLength(0);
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

    private async void OpenGallery(object? sender, EventArgs e)
    {
        if (!model.SelectImageCommand.CanExecute(null)) return;
        if (OperatingSystem.IsIOS())
        {
            // On iPhone the user chooses between the photo library and the files app.
            string photos = UiLanguage.Get("Photos");
            string files = UiLanguage.Get("Files");
            string? choice = await DisplayActionSheetAsync(UiLanguage.Get("Open image"), UiLanguage.Get("Cancel"), null, photos, files);
            if (choice == photos) await model.SelectImageFromPhotos();
            else if (choice == files) await model.SelectImage();
            return;
        }
        model.SelectImageCommand.Execute(null);
    }

    private async void CreateTextCard(object? sender, EventArgs e)
    {
        var input = new TextCardInputPage(model.SourceLanguageCode);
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
        var cards = await model.CreateSelectionCardsAsync();
        Guid? folder = model.CurrentScanFolderId; // Created with the first card of this image
        if (cards.Length > 0 && isOnScreen)
            await Navigation.PushAsync(pages.CreateCardPage(cards, folder));
    }

    private bool redCardsChecked;

    /// <inheritdoc/>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        isOnScreen = true;
        UpdateTargetButton();
        WordLayer.Invalidate(); // Picks up a theme change made in Settings
        if (!redCardsChecked)
        {
            // Once per app start: let the app settle, then fill red cards if an AI is available.
            redCardsChecked = true;
            await Task.Delay(TimeSpan.FromSeconds(6));
            await model.RetryRedCardsAsync();
        }
    }

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        isOnScreen = false;
        base.OnDisappearing();
    }

    private void UpdateTargetButton() => TargetLanguageButton.Text = model.TargetButtonText;

    // Menu of target languages, with what is installed for the current pair in the title.
    private async void ChangeTargetLanguage(object? sender, EventArgs e)
    {
        if (choosingTarget || model.IsBusy) return;
        var choices = model.TargetLanguages;
        string settings = UiLanguage.Get("Manage downloads");
        var labels = choices.Select(language => language.Code == model.TargetLanguageCode ? $"✓ {language.Name}" : language.Name)
            .Append(settings).ToArray();
        choosingTarget = true;
        try
        {
            string status = await model.DescribeTargetLanguageAsync();
            var selected = await DisplayActionSheetAsync($"{UiLanguage.Get("Target language")}\n{status}",
                UiLanguage.Get("Cancel"), null, labels);
            if (selected == settings)
            {
                await Navigation.PushAsync(pages.CreateSettingsPage());
                return;
            }
            int choice = Array.IndexOf(labels, selected);
            if (choice < 0 || choice >= choices.Length) return;
            await model.SetTargetLanguageAsync(choices[choice]);
            UpdateTargetButton();
        }
        finally { choosingTarget = false; }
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
        var bounds = new Rect(0, 0, Canvas.WidthRequest, Canvas.HeightRequest);
        AbsoluteLayout.SetLayoutBounds(Photo, bounds);
        AbsoluteLayout.SetLayoutBounds(WordHitLayer, bounds);
        wordsDrawable.Scale = scale;
        RepaintWords();
    }
}
