using Microsoft.Extensions.DependencyInjection;

namespace VocaLens
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            UserAppTheme = (AppTheme)Preferences.Default.Get("app.theme", (int)AppTheme.Unspecified);
            Services.UiLanguage.Apply(this);
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new AppShell());
        }
    }
}