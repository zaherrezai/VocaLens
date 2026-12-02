using Microsoft.Extensions.DependencyInjection;

namespace VocaLens
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            _ = Services.AppDiagnostics.RecordAsync(Services.DiagnosticEvent.AppStarted);
            UserAppTheme = (AppTheme)Preferences.Default.Get("app.theme", (int)AppTheme.Unspecified);
            Services.UiLanguage.Apply(this);
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());
#if WINDOWS
            window.Activated += SetWindowsIcon;
#endif
#if WINDOWS && !DEBUG
            window.Activated += OpenInstalledUpdate;
#endif
            return window;
        }
#if WINDOWS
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
