using Microsoft.Extensions.DependencyInjection;

namespace VocaLens
{
    /// <summary>Shell that hosts the scanner page; other pages are pushed on its navigation stack.</summary>
    public partial class AppShell : Shell
    {
        public AppShell(IServiceProvider services)
        {
            InitializeComponent();
            // The scanner page gets its view model from the service container.
            HomeContent.ContentTemplate = new DataTemplate(() => CreateHomePage(services));
        }

        /// <summary>
        /// Creates the scanner page. If that fails, a simple page with the error text is shown instead,
        /// so the app does not close and the error can be read (and copied) on the device.
        /// </summary>
        private static Page CreateHomePage(IServiceProvider services)
        {
            try
            {
                return services.GetRequiredService<Views.ScannerView>();
            }
            catch (Exception exception)
            {
                var errorText = new Editor
                {
                    Text = "VocaLens could not open the start page." + Environment.NewLine + Environment.NewLine + exception,
                    IsReadOnly = true,
                    FontSize = 12,
                    AutoSize = EditorAutoSizeOption.TextChanges
                };
                return new ContentPage
                {
                    Title = "VocaLens",
                    Padding = new Thickness(16, 60, 16, 16),
                    Content = new ScrollView { Content = errorText }
                };
            }
        }
    }
}
