using Microsoft.Extensions.DependencyInjection;

namespace VocaLens
{
    /// <summary>The application: theme, interface language and the main window.</summary>
    public partial class App : Application
    {
        private readonly IServiceProvider services;

        public App(IServiceProvider services)
        {
            this.services = services;
            InitializeComponent();
            _ = services.GetRequiredService<Services.IAppDiagnostics>().RecordAsync(Services.DiagnosticEvent.AppStarted);
            services.GetRequiredService<Services.IVocaTheme>().Initialize(this);
            Services.UiLanguage.Apply(this);
        }

        /// <inheritdoc/>
        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(services.GetRequiredService<AppShell>());
#if WINDOWS
            window.Title = "VocaLens";
            // Keep the navigation rail, toolbar and card surface usable on desktop.
            window.MinimumWidth = MinimumWindowWidth;
            window.MinimumHeight = MinimumWindowHeight;
            window.TitleBar = CreateWindowsTitleBar();
            window.Activated += SetWindowsIcon;
#endif
#if WINDOWS && !DEBUG
            window.Activated += OpenInstalledUpdate;
#endif
#if WINDOWS
            // After an app update, the card tools that AI apps start are replaced with the new version.
            Task.Run(() => services.GetRequiredService<Services.AiApps.IAiAppConnector>().UpdateInstalledServer());
#endif
#if !DEBUG
            window.Activated += CheckForUpdateOnStart;
#endif
            return window;
        }
#if WINDOWS
        private const double MinimumWindowWidth = 720;
        private const double MinimumWindowHeight = 560;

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
#if !DEBUG
        /// <summary>Asks once per start whether to install a newer release, after the first page has settled.</summary>
        private async void CheckForUpdateOnStart(object? sender, EventArgs e)
        {
            if (sender is Window window) window.Activated -= CheckForUpdateOnStart;
            await Task.Delay(TimeSpan.FromSeconds(4));
            await services.GetRequiredService<Services.IUpdatePrompt>().CheckOnStartAsync();
        }
#endif
#if WINDOWS && !DEBUG
        private async void OpenInstalledUpdate(object? sender, EventArgs e)
        {
            if (sender is Window window) window.Activated -= OpenInstalledUpdate;
            if (await services.GetRequiredService<Services.IAppUpdates>().OpenNewerInstalledVersionAsync()) Quit();
        }
#endif
    }
}
