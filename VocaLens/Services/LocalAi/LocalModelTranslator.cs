using VocaLens.Services.Translation;

namespace VocaLens.Services.LocalAi;

/// <summary>
/// The on-device AI model as an offline translator. It translates text and fills whole cards:
/// meaning, part of speech, article, plural, definition and examples. Everything runs on the device, without internet.
/// There is one instance for each model in the <see cref="ILocalModelCatalog"/>.
/// </summary>
internal sealed class LocalModelTranslator : IOfflineModelProvider, ILocalCardDetailsProvider, ILocalBatchTranslator
{
    private readonly LocalModelInfo model;
    private readonly ILocalModelFiles files;
    private readonly ILocalModelRunner runner;
    private readonly ILanguageRegistry languages;
    private readonly LocalModelPrompts prompts = new();

    /// <summary>Creates the translator for one model.</summary>
    public LocalModelTranslator(LocalModelInfo model, ILocalModelFiles files, ILocalModelRunner runner,
        ILanguageRegistry languages)
    {
        this.model = model;
        this.files = files;
        this.runner = runner;
        this.languages = languages;
    }

    /// <inheritdoc/>
    public string Id => "local-ai-" + model.Id;

    /// <inheritdoc/>
    public string Name => model.Name;

    /// <inheritdoc/>
    public string Profile => $"{model.Profile} · {model.SizeText}";

    /// <inheritdoc/>
    public string ModelName(string modelId) => $"{model.Name} ({model.SizeText})";

    /// <inheritdoc/>
    public bool Supports(LanguagePair pair) =>
        pair.SourceLanguage != pair.TargetLanguage &&
        languages.Find(pair.SourceLanguage) != null &&
        languages.Find(pair.TargetLanguage) != null;

    /// <inheritdoc/>
    public string[] RequiredModels(LanguagePair pair) => Supports(pair) ? [model.Id] : [];

    /// <inheritdoc/>
    public Task<bool> IsInstalledAsync(string modelId) => Task.FromResult(files.IsInstalled(model));

    /// <inheritdoc/>
    public Task<bool> IsAvailableAsync(LanguagePair pair, CancellationToken cancellationToken = default) =>
        Task.FromResult(Supports(pair) && files.IsInstalled(model));

    /// <inheritdoc/>
    public Task DownloadAsync(string modelId, IProgress<double>? progress) =>
        files.DownloadAsync(model, progress, CancellationToken.None);

    /// <inheritdoc/>
    public async Task RemoveAsync(string modelId)
    {
        await runner.UnloadAsync();
        files.Delete(model);
    }

    /// <inheritdoc/>
    public async Task<TranslationResult> TranslateAsync(TranslationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await IsAvailableAsync(request.Pair, cancellationToken))
            throw new InvalidOperationException("The local AI model is not downloaded.");
        var question = prompts.TranslationQuestion(request.Text, LanguageName(request.Pair.SourceLanguage),
            LanguageName(request.Pair.TargetLanguage));
        string answer = await runner.AskAsync(files.PathOf(model), model.Format, question, cancellationToken);
        return new TranslationResult(answer, Id, true);
    }

    /// <inheritdoc/>
    public async Task<string?[]?> TranslateManyAsync(string[] texts, LanguagePair pair, CancellationToken token)
    {
        if (texts.Length == 0) return [];
        if (!await IsAvailableAsync(pair, token)) return null;
        var question = prompts.TranslationListQuestion(texts, LanguageName(pair.SourceLanguage), LanguageName(pair.TargetLanguage));
        string answer = await runner.AskAsync(files.PathOf(model), model.Format, question, token);
        return prompts.ReadTranslationList(answer, texts.Length);
    }

    /// <inheritdoc/>
    public async Task<LocalCardDetails?> GenerateDetailsAsync(LocalCardDetailsRequest request, CancellationToken token)
    {
        if (!await IsAvailableAsync(request.Pair, token)) return null;
        string source = LanguageName(request.Pair.SourceLanguage);
        string target = LanguageName(request.Pair.TargetLanguage);
        string path = files.PathOf(model);

        LocalModelCardAnswer? card = null;
        if (request.NeedsTranslation || request.NeedsExamples)
        {
            string answer = await runner.AskAsync(path, model.Format,
                prompts.CardQuestion(request.Text, source, target, request.Context), token);
            card = prompts.ReadCardAnswer(answer);
        }

        string? definition = null;
        if (string.IsNullOrWhiteSpace(request.Definition))
        {
            definition = await runner.AskAsync(path, model.Format,
                prompts.DefinitionQuestion(request.Text, source, request.Context), token);
        }

        if (card == null && string.IsNullOrWhiteSpace(definition)) return null;
        return CreateDetails(card, definition, request);
    }

    /// <summary>Turns the model answer into card details and removes values that do not fit.</summary>
    private static LocalCardDetails CreateDetails(LocalModelCardAnswer? card, string? definition,
        LocalCardDetailsRequest request)
    {
        string? partOfSpeech = request.IsPhrase ? "phrase" : Clean(card?.PartOfSpeech);
        if (partOfSpeech == "other") partOfSpeech = null;
        bool isNoun = partOfSpeech == "noun";

        // The article is often already part of the scanned text, for example "die Voraussetzung".
        string? article = ArticleOf(request.Text) ?? Clean(card?.Article)?.ToLowerInvariant();
        if (!isNoun || (article != "der" && article != "die" && article != "das")) article = null;
        string? plural = isNoun ? Clean(card?.Plural) : null;

        LocalCardExample[] examples = [];
        if (request.NeedsExamples && card != null)
        {
            examples = card.Examples
                .Where(example => !string.IsNullOrWhiteSpace(example.Text))
                .Select(example => new LocalCardExample(example.Text!.Trim(), Clean(example.Translation)))
                .ToArray();
        }

        string? translation = request.NeedsTranslation ? Clean(card?.Translation) : null;
        return new LocalCardDetails(Clean(definition), examples, translation, partOfSpeech, article, plural);
    }

    /// <summary>Returns der, die or das when the text starts with it, otherwise null.</summary>
    private static string? ArticleOf(string text)
    {
        string first = text.Trim().Split(' ')[0].ToLowerInvariant();
        return first == "der" || first == "die" || first == "das" ? first : null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The English name of a language, for example "Persian" for "fa". Small models understand English names best.</summary>
    private static string LanguageName(string code)
    {
        try
        {
            return new System.Globalization.CultureInfo(code).EnglishName;
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return code;
        }
    }
}

/// <summary>Creates one <see cref="LocalModelTranslator"/> for each model the app offers.</summary>
internal interface ILocalModelTranslators
{
    /// <summary>The translators, in the order of the model catalog.</summary>
    IReadOnlyList<IOfflineModelProvider> All { get; }
}

/// <inheritdoc cref="ILocalModelTranslators"/>
internal sealed class LocalModelTranslators : ILocalModelTranslators
{
    /// <summary>Creates the translators. All of them share one model runner, so only one model is in memory.</summary>
    public LocalModelTranslators(ILocalModelCatalog catalog, ILocalModelFiles files, ILocalModelRunner runner,
        ILanguageRegistry languages)
    {
        var translators = new List<IOfflineModelProvider>();
        foreach (var model in catalog.Models)
            translators.Add(new LocalModelTranslator(model, files, runner, languages));
        All = translators;
    }

    /// <inheritdoc/>
    public IReadOnlyList<IOfflineModelProvider> All { get; }
}
