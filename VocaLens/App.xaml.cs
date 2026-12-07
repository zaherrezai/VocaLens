using Microsoft.Extensions.DependencyInjection;

namespace VocaLens
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            _ = Services.AppDiagnostics.RecordAsync(Services.DiagnosticEvent.AppStarted);
            Services.VocaTheme.Initialize(this);
            Services.UiLanguage.Apply(this);
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());
            // Card saves are delayed briefly; write any pending one before the app can be suspended or closed.
            window.Deactivated += (_, _) => Services.CardLibrary.Flush();
            window.Stopped += (_, _) => Services.CardLibrary.Flush();
            window.Destroying += (_, _) => Services.CardLibrary.Flush();
            window.Activated += CheckForUpdateOnStart;
#if WINDOWS
            window.Title = "VocaLens";
            window.TitleBar = CreateWindowsTitleBar();
            window.Activated += SetWindowsIcon;
#endif
#if WINDOWS && !DEBUG
            window.Activated += OpenInstalledUpdate;
#endif
            return window;
        }
        private static async void CheckForUpdateOnStart(object? sender, EventArgs e)
        {
            if (sender is Window window) window.Activated -= CheckForUpdateOnStart;
            await Task.Delay(TimeSpan.FromSeconds(4)); // Let the first page settle before asking anything
            await Services.UpdatePrompt.CheckOnStartAsync();
        }
#if WINDOWS
        private TitleBar CreateWindowsTitleBar()
        {
            var logo = new Grid { WidthRequest = 36, HeightRequest = 36, VerticalOptions = LayoutOptions.Center };
            var clipped = new Grid();
            if (Resources.TryGetValue("LogoSilhouette", out var shape) &&
                shape is Microsoft.Maui.Controls.Shapes.Geometry geometry)
                clipped.Clip = geometry;
            clipped.Add(new Image { Source = "vocalens_logo.png", Aspect = Aspect.AspectFill, Scale = 1.60, TranslationY = 0.5 });
            logo.Add(clipped);
            logo.Add(new Image { Source = "vocalens_logo_outline.png", Aspect = Aspect.AspectFit });

            var brand = new Label
            {
                Text = "VocaLens", FontFamily = "VocaDisplay", FontSize = 23,
                VerticalOptions = LayoutOptions.Center
            };
            brand.SetDynamicResource(Label.TextColorProperty, "ThemeText");
            var leading = new HorizontalStackLayout
            {
                Padding = new Thickness(14, 0, 6, 0), Spacing = 9, VerticalOptions = LayoutOptions.Center
            };
            leading.Add(logo);
            leading.Add(brand);
            var titleBar = new TitleBar
            {
                LeadingContent = leading, MinimumHeightRequest = 50,
                FlowDirection = FlowDirection.LeftToRight
            };
            titleBar.SetDynamicResource(VisualElement.BackgroundColorProperty, "ThemeSurface");
            titleBar.SetDynamicResource(TitleBar.ForegroundColorProperty, "ThemeText");
            return titleBar;
        }

        private static void SetWindowsIcon(object? sender, EventArgs e)
        {
            if (sender is not Window window || window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow)
                return;

            window.Activated -= SetWindowsIcon;
            string icon = Path.Combine(AppContext.BaseDirectory, "appicon.ico");
            if (File.Exists(icon)) nativeWindow.AppWindow?.SetIcon(icon);
        }
#endif
#if WINDOWS && !DEBUG
        private async void OpenInstalledUpdate(object? sender, EventArgs e)
        {
            if (sender is Window window) window.Activated -= OpenInstalledUpdate;
            if (await Services.AppUpdates.OpenNewerInstalledVersionAsync()) Quit();
        }
#endif
    }
}
