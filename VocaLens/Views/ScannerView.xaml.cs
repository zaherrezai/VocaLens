namespace VocaLens.Views;
using VocaLens.Services;
using VocaLens.ViewModels;
public partial class ScannerView : ContentPage
{
    private readonly ScannerViewModel model = new();
    private double zoom = 1, pinchZoom;
    private bool wide;
	public ScannerView()
	{
		InitializeComponent();
		BindingContext = model;
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(model.HasScan)) return;
            zoom = 1;
            while (Canvas.Children.Count > 1) Canvas.Children.RemoveAt(Canvas.Children.Count - 1);
            foreach (var word in model.Words)
            {
                var button = new Button { BindingContext = word, BackgroundColor = Colors.Transparent,
                    Padding = 0, MinimumHeightRequest = 0, MinimumWidthRequest = 0, BorderWidth = 1, ZIndex = 2,
                    CornerRadius = 3, Command = model.ToggleTokenCommand, CommandParameter = word };
                SemanticProperties.SetDescription(button, word.Text);
                void Paint() // Highlights the active selection
                {
                    button.BorderColor = word.IsSelected ? Color.FromArgb("#854CFF") :
                        word.IsAdded ? Color.FromArgb("#167C79") : Color.FromArgb("#9075898A");
                    button.BackgroundColor = word.IsSelected ? Color.FromArgb("#888354FF") :
                        word.IsAdded ? Color.FromArgb("#556A83B7") : Color.FromArgb("#1075898A");
                }
                word.PropertyChanged += (_, _) => Paint();
                Paint();
                Canvas.Children.Add(button);
            }
            ResizePhoto();
        };
	}

    private void ResizeWorkspace(object? sender, EventArgs e) // Adapts the basket
    {
        if (Panel == null || NavigationBar == null) return;
        bool next = Width >= 850;
        if (next != wide) Panel.IsVisible = next;
        wide = next;
        FrameGrid.ColumnDefinitions[0].Width = new GridLength(wide ? 110 : 0);
        Grid.SetRow(NavigationBar, wide ? 0 : 1);
        Grid.SetColumn(NavigationBar, wide ? 0 : 1);
        NavigationBar.Orientation = wide ? StackOrientation.Vertical : StackOrientation.Horizontal;
        NavigationBar.HorizontalOptions = wide ? LayoutOptions.Fill : LayoutOptions.Center;
        Workspace.ColumnDefinitions[1].Width = new GridLength(wide && Panel.IsVisible ? 320 : 0);
        Grid.SetColumn(Panel, wide ? 1 : 0);
        Panel.VerticalOptions = wide ? LayoutOptions.Fill : LayoutOptions.End;
        Panel.MaximumHeightRequest = wide ? double.PositiveInfinity : Math.Max(120, Height * .58);
        ClosePanel.IsVisible = !wide;
        StatusArea.WidthRequest = wide ? 240 : -1;
        Grid.SetRow(StatusArea, wide ? 0 : 1);
        Grid.SetColumnSpan(StatusArea, wide ? 1 : 2);
        Grid.SetColumn(ToolStrip, wide ? 1 : 0);
        Grid.SetColumnSpan(ToolStrip, wide ? 1 : 2);
        Grid.SetRow(ScanTools, wide ? 3 : 1);
    }

    private async void ShowStatus(object? sender, EventArgs e) // Shows the full status
    {
        await DisplayAlertAsync("Request status", model.ProviderStatus, "OK");
    }

    private async void CreateTextCard(object? sender, EventArgs e)
    {
        string? text = await DisplayPromptAsync(UiLanguage.Get("Enter text"), UiLanguage.Get("Text to translate"),
            UiLanguage.Get("Create cards"), UiLanguage.Get("Cancel"), maxLength: 2000);
        if (!string.IsNullOrWhiteSpace(text)) await model.CreateTextCardAsync(text.Trim());
    }

    private async void ShowProgress(object? sender, EventArgs e) // Opens practice statistics
    {
        await Navigation.PushAsync(new ProgressView(model));
    }

    private async void ShowSettings(object? sender, EventArgs e) // Opens app settings
    {
        await Navigation.PushAsync(new SettingsView(model));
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
        Panel.IsVisible = !Panel.IsVisible;
        Workspace.ColumnDefinitions[1].Width = new GridLength(wide && Panel.IsVisible ? 320 : 0);
    }

    private async void ShowCards(object? sender, EventArgs e) // Opens the card library
    {
        await Navigation.PushAsync(new LibraryView(model));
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
