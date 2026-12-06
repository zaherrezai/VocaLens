using VocaLens.Services;
using VocaLens.Services.Translation;
using VocaLens.Models;
using System.Text.Json;
using static VocaLens.ViewModels.CardResponse;

namespace VocaLens.ViewModels;

internal partial class ScannerViewModel
{
    internal async Task<CardDraft?> CreateRelatedCardAsync(CardDraft parent, string text, string? folder)
    {
        if (IsEnriching) return null;
        var pair = new LanguagePair(parent.SourceLanguage, parent.TranslationLanguage);
        var related = Library.FirstOrDefault(card => CardIdentity.Matches(card, CardType.Word,
            pair.SourceLanguage, pair.TargetLanguage, text));
        related ??= new CardDraft(CardType.Word, text, [])
        {
            SourceLanguage = pair.SourceLanguage, TranslationLanguage = pair.TargetLanguage
        };
        IsEnriching = true;
        try
        {
            if (!string.IsNullOrWhiteSpace(folder) && folder != "Earlier cards")
            {
                var membership = parent.ScanFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)
                    ? related.ScanFolders : related.Categories;
                if (!membership.Contains(folder, StringComparer.OrdinalIgnoreCase)) membership.Add(folder);
            }
            if (!Library.Contains(related)) Library.Add(related);
            if (related.NeedsEnrichment) await CompleteCardsAsync([related], pair, "", CancellationToken.None);
            return related;
        }
        finally
        {
            SaveLibrary();
            IsEnriching = false;
        }
    }

    internal async Task<bool> CompleteSavedCardAsync(CardDraft card)
    {
        if (IsEnriching || !card.NeedsEnrichment) return false;
        IsEnriching = true;
        try
        {
            var pair = new LanguagePair(card.SourceLanguage, card.TranslationLanguage);
            await CompleteCardsAsync([card], pair, "", CancellationToken.None);
            return !card.NeedsEnrichment;
        }
        finally
        {
            SaveLibrary();
            IsEnriching = false;
        }
    }

    private static async Task FillLocalCardDetailsAsync(CardDraft card, LanguagePair pair, string context,
        ILocalTranslator? translator, CancellationToken token)
    {
        bool needsDefinition = string.IsNullOrWhiteSpace(card.Definition);
        bool needsExamples = card.NeedsExamples;
        if (translator is not ILocalCardDetailsProvider generator || (!needsDefinition && !needsExamples)) return;

        LocalCardDetails? details;
        try
        {
            details = await generator.GenerateDetailsAsync(new(pair, card.DisplayText,
                card.CardType == CardType.Phrase, context, card.Definition, needsExamples), token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return;
        }

        token.ThrowIfCancellationRequested();
        if (details == null) return;
        if (needsDefinition && !string.IsNullOrWhiteSpace(details.Definition))
        {
            card.Definition = details.Definition.Trim();
            card.DefinitionLanguage = pair.SourceLanguage;
        }
        if (!needsExamples || details.Examples == null) return;
        card.DictionaryExamples = details.Examples.Where(example => !string.IsNullOrWhiteSpace(example?.Text))
            .DistinctBy(example => example.Text!.Trim(), StringComparer.OrdinalIgnoreCase).Take(3)
            .Select(example =>
            {
                string text = example.Text!.Trim();
                string? translated = Clean(example.Translation);
                return new DictionaryExample(text, translated, pair.SourceLanguage,
                    translated == null ? null : pair.TargetLanguage,
                    EnglishTranslation: pair.SourceLanguage == "en" ? text : pair.TargetLanguage == "en" ? translated : null,
                    GeneratedLocally: true);
            }).ToList();

        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private async Task<string?> TryEnrichOnlineAsync(CardDraft[] batch, string source, string target,
        string context, CancellationToken cancellationToken)
    {
        try
        {
            AiSettings settings = ReadSettings();
            var providerName = SelectedProvider;
            var (provider, reason) = await GetProviderSettings(settings);
            if (provider == null) return reason;
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
                return UiLanguage.Get("No internet connection");

            var prompt = CardProviderClient.CreatePrompt(context, batch, source, target);
            var client = new CardProviderClient(providerName, prompt, batch.Select(card => card.Id).ToArray(), status =>
            {
                string current = $"{string.Join(", ", batch.Select(card => card.CardTitle))} · {status}";
                ProviderStatus = current;
                foreach (var card in batch) card.GenerationStatus = current;
            });
            using var onlineBudget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            onlineBudget.CancelAfter(TimeSpan.FromSeconds(30));
            string responseText = await client.SendAsync(provider, onlineBudget.Token);
            cancellationToken.ThrowIfCancellationRequested();

            string json = providerName == "Google Gemini"
                ? ReadGeminiText(responseText)
                : ReadOpenAiText(responseText);
            MergeCards(json, batch, providerName);
            foreach (var card in batch) card.TranslationLanguage = target;
            GeminiResultJson = json;
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UiLanguage.Get("Online request timed out");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            return UiLanguage.Get("Online request failed");
        }
    }

    private void CancelGemini() // Cancels the Gemini request
    {
        if (!IsEnriching) return;
        _geminiCancellation?.Cancel();
    }

    private static AiSettings ReadSettings() // Reads local provider settings
    {
        string[] paths =
        {
            Path.Combine(AppContext.BaseDirectory, "gemini.local.json"),
            Path.Combine(Environment.CurrentDirectory, "gemini.local.json"),
            Path.Combine(FileSystem.AppDataDirectory, "gemini.local.json")
        };
        foreach (string path in paths.Distinct())
        {
            if (!File.Exists(path)) continue;
            try
            {
                AiSettings? settings = JsonSerializer.Deserialize<AiSettings>(File.ReadAllText(path), JsonOptions());
                if (settings != null)
                {
                    if (!string.IsNullOrWhiteSpace(settings.ApiKey) && string.IsNullOrWhiteSpace(settings.Gemini.ApiKey))
                        settings.Gemini.ApiKey = settings.ApiKey;
                    return settings;
                }
            }
            catch (JsonException)
            {
                return new AiSettings();
            }
        }

        var result = new AiSettings();
        result.Gemini.ApiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY")
            ?? Environment.GetEnvironmentVariable("GOOGLE_API_KEY");
        result.OpenAI.ApiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        return result;
    }

    public string SelectedModel
    {
        get => Preferences.Default.Get($"ai.model.{SelectedProvider}", ProviderFor(ReadSettings()).Model ?? string.Empty);
        set
        {
            if (IsEnriching) return;
            string key = $"ai.model.{SelectedProvider}";
            if (string.IsNullOrWhiteSpace(value)) Preferences.Default.Remove(key);
            else Preferences.Default.Set(key, value.Trim());
        }
    }

    private ProviderSettings ProviderFor(AiSettings settings) // Finds provider configuration
    {
        return SelectedProvider switch
        {
            "Google Gemini" => settings.Gemini,
            "OpenAI" => settings.OpenAI,
            _ => settings.Custom
        };
    }

    private async Task<(ProviderSettings? Provider, string Reason)> GetProviderSettings(AiSettings settings)
    {
        var provider = ProviderFor(settings);
        provider.Model = Preferences.Default.Get($"ai.model.{SelectedProvider}", provider.Model ?? string.Empty);
        try
        {
            var saved = await SecureStorage.Default.GetAsync("provider.key." + SelectedProvider);
            if (!string.IsNullOrWhiteSpace(saved)) provider.ApiKey = saved;
        }
        catch (Exception)
        {
        }
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            return (null, UiLanguage.Get("No online API key"));
        }
        if (string.IsNullOrWhiteSpace(provider.Model))
        {
            return (null, UiLanguage.Get("Online model is not configured"));
        }
        if (SelectedProvider == "Custom" && !Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out _))
        {
            return (null, UiLanguage.Get("Online model is not configured"));
        }
        return (provider, "");
    }
}
