using Microsoft.Extensions.Logging;

using VocaLens.Services;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Packages;
using VocaLens.Services.Storage;
using VocaLens.ViewModels;
using VocaLens.Views;

namespace VocaLens
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            SQLitePCL.Batteries_V2.Init();
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                    fonts.AddFont("DMSerifDisplay-Regular.ttf", "VocaDisplay");
                });

#if ANDROID
            builder.ConfigureMauiHandlers(handlers =>
                handlers.AddHandler<Views.CardSurface, Views.CardSurfaceHandler>());
#endif
            builder.Services.AddSingleton<ILanguageRegistry, LanguageRegistry>();
            builder.Services.AddSingleton<IResourcePackageManager, ResourcePackageManager>();
            builder.Services.AddSingleton<IDictionaryInstaller, JsonlDictionaryImporter>();
            builder.Services.AddSingleton<IDictionaryPackageInstaller, DictionaryPackageInstaller>();
            builder.Services.AddSingleton<IDictionaryService, SqliteDictionaryService>();

            // Card library: files on disk, in-memory folder tree, and the screens that use them.
            builder.Services.AddSingleton<ICardStore>(_ => new FileCardStore(FileSystem.AppDataDirectory,
                () => System.Text.Json.JsonSerializer.Deserialize<List<string>>(
                    Preferences.Default.Get("library.folders", "[]")) ?? []));
            builder.Services.AddSingleton<ICardLibrary, CardLibrary>();
            builder.Services.AddSingleton<ScannerViewModel>();
            builder.Services.AddTransient(services => new ScannerView(services.GetRequiredService<ScannerViewModel>()));
            builder.Services.AddTransient<AppShell>();

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
