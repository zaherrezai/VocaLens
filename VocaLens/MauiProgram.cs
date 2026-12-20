using Microsoft.Extensions.Logging;

using VocaLens.Services;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Packages;
using VocaLens.Services.Storage;
using VocaLens.Services.Ai;
using VocaLens.Services.Cards;
using VocaLens.Services.LocalAi;
using Microsoft.Extensions.DependencyInjection;
using VocaLens.ViewModels;
using VocaLens.ViewModels.Settings;
using VocaLens.Services.Translation;
using VocaLens.Views;

namespace VocaLens
{
    /// <summary>Builds the app and registers all services for dependency injection.</summary>
    public static class MauiProgram
    {
        /// <summary>Creates the .NET MAUI app.</summary>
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
                    // Readable fonts under the SIL Open Font License (license texts are in Resources/Raw).
                    fonts.AddFont("Vazirmatn-Regular.ttf", "Vazirmatn");
                    fonts.AddFont("Lora-Regular.ttf", "Lora");
                    fonts.AddFont("AtkinsonHyperlegibleNext-Regular.ttf", "Atkinson");
                });

#if ANDROID
            builder.ConfigureMauiHandlers(handlers =>
                handlers.AddHandler<Views.CardSurface, Views.CardSurfaceHandler>());
#endif
            RegisterServices(builder.Services);

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }

        /// <summary>
        /// Registers every service, view model and page factory. See docs/Architecture.md for what each one does.
        /// </summary>
        private static void RegisterServices(IServiceCollection services)
        {
            // Platform services from .NET MAUI.
            services.AddSingleton(Preferences.Default);
            services.AddSingleton(SecureStorage.Default);

            // Languages, downloads and dictionaries. The static Default instances are the same objects DI hands out.
            services.AddSingleton<ILanguageRegistry>(LanguageRegistry.Default);
            services.AddSingleton<IResourcePackageManager>(ResourcePackageManager.Default);
            services.AddSingleton<IDictionaryInstaller, JsonlDictionaryImporter>();
            services.AddSingleton<IDictionaryPackageInstaller, DictionaryPackageInstaller>();
            services.AddSingleton<IDictionaryService, SqliteDictionaryService>();
            services.AddSingleton<DictionaryCardEnrichment>();
            services.AddSingleton<ILanguagePackageStatus, LanguagePackageStatus>();

            // Settings that many screens read: languages, theme and offline translation.
            services.AddSingleton<ITranslationLanguages, TranslationLanguages>();
            services.AddSingleton<ILocalModelCatalog, LocalModelCatalog>();
            services.AddSingleton<ILocalModelFiles>(new LocalModelFiles(FileSystem.AppDataDirectory));
            services.AddSingleton<ILocalModelRunner, LlamaModelRunner>();
            services.AddSingleton<ILocalModelTranslators, LocalModelTranslators>();
            services.AddSingleton<IOfflineTranslation, OfflineTranslation>();
            services.AddSingleton<IVocaTheme, VocaTheme>();

            // Reading images, the local event log, feedback and app updates.
            services.AddSingleton<IScanLanguages, ScanLanguages>();
            services.AddSingleton<IImageScanner, ImageScanner>();
            services.AddSingleton<IAppDiagnostics, AppDiagnostics>();
            services.AddSingleton<IFeedbackEmail, FeedbackEmail>();
            services.AddSingleton<IAppUpdates, AppUpdates>();
            services.AddSingleton<IUpdatePrompt, UpdatePrompt>();
            services.AddSingleton<VocaLens.Services.AiApps.IAiAppConnector, VocaLens.Services.AiApps.AiAppConnector>();

            // Messages to the user and reading words aloud.
            services.AddSingleton<IUserDialogs, UserDialogs>();
            services.AddSingleton<ISpeechService, SpeechService>();

            // Card library: files on disk and the in-memory folder tree.
            services.AddSingleton<ICardStore>(provider => new FileCardStore(FileSystem.AppDataDirectory,
                () => System.Text.Json.JsonSerializer.Deserialize<List<string>>(
                    provider.GetRequiredService<IPreferences>().Get("library.folders", "[]")) ?? []));
            services.AddSingleton<ICardLibrary, CardLibrary>();

            // Card creation and the shared status line.
            services.AddSingleton<IAppStatus, AppStatus>();
            services.AddSingleton<IAiProviderSettings, AiProviderSettings>();
            services.AddSingleton<ICardCompletionService, CardCompletionService>();
            services.AddSingleton<ICardAiQueue, CardAiQueue>();

            // View models and pages.
            services.AddSingleton<ScannerViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddSingleton<IPageFactory, PageFactory>();
            services.AddTransient(provider => new ScannerView(
                provider.GetRequiredService<ScannerViewModel>(), provider.GetRequiredService<IPageFactory>()));
            services.AddTransient<AppShell>();
        }
    }
}
