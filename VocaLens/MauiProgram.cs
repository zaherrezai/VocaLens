using Microsoft.Extensions.Logging;

using VocaLens.Services;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Packages;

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

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
