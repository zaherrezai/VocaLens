using Microsoft.Extensions.DependencyInjection;

namespace VocaLens
{
    public partial class AppShell : Shell
    {
        public AppShell(IServiceProvider services)
        {
            InitializeComponent();
            // The scanner page gets its view model from the service container.
            HomeContent.ContentTemplate = new DataTemplate(() => services.GetRequiredService<Views.ScannerView>());
        }
    }
}
