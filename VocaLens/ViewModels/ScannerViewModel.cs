using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Tesseract;

namespace VocaLens.ViewModels;

internal class ScannerViewModel : BaseViewModel
{
    private string _extractedText = string.Empty;
    private ImageSource? _selectedImage;
    private bool _areCardsVisible;
    private bool _isPhraseMode;
    private bool _isEnriching;
    private string _providerStatus = "Create cards, then choose a provider.";
    private string _geminiResultJson = string.Empty;
    private string _selectedProvider = "Google Gemini";
    private CancellationTokenSource? _geminiCancellation;
    private bool _cancelledByUser;
    private static readonly HttpClient GeminiClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    public ScannerViewModel() // Sets up commands
    {
        SelectImageCommand = new RelayCommand(SelectImage);
        SelectWordModeCommand = new RelayCommand(SelectWordMode);
        SelectPhraseModeCommand = new RelayCommand(SelectPhraseMode);
        ToggleTokenCommand = new RelayCommand(ToggleToken);
        AddSelectionCommand = new RelayCommand(AddSelection);
        RemoveSelectionCommand = new RelayCommand(RemoveSelection);
        CreateCardsCommand = new RelayCommand(CreateCards);
        ToggleCardsCommand = new RelayCommand(ToggleCards);
        EnrichCardsCommand = new RelayCommand(EnrichCards);
        CancelGeminiCommand = new RelayCommand(CancelGemini);
        RestoreLibrary();
        AiSettings settings = ReadSettings();
        if (Providers.Contains(settings.Provider)) _selectedProvider = settings.Provider;
    }

    public ICommand SelectImageCommand { get; }
    public ICommand SelectWordModeCommand { get; }
    public ICommand SelectPhraseModeCommand { get; }
    public ICommand ToggleTokenCommand { get; }
    public ICommand AddSelectionCommand { get; }
    public ICommand RemoveSelectionCommand { get; }
    public ICommand CreateCardsCommand { get; }
    public ICommand ToggleCardsCommand { get; }
    public ICommand EnrichCardsCommand { get; }
    public ICommand CancelGeminiCommand { get; }
    public IReadOnlyList<string> Providers { get; } = new[] { "Google Gemini", "OpenAI", "Custom" };
    public string SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            if (_selectedProvider == value) return;
            _selectedProvider = value;
            OnPropertyChanged(nameof(SelectedProvider));
            ProviderStatus = $"{value} selected.";
        }
    }

    public ObservableCollection<WordToken> Words { get; } = new();
    public ObservableCollection<SelectionItem> SelectionBasket { get; } = new();
    public ObservableCollection<CardDraft> CardDrafts { get; } = new();
    public ObservableCollection<CardDraft> Library { get; } = new();
    private bool libraryReadable = true;
    private static string LibraryPath => Path.Combine(FileSystem.AppDataDirectory, "cards.json");

    private void RestoreLibrary() // Loads saved cards
    {
        try
        {
            if (!File.Exists(LibraryPath)) return;
            var cards = JsonSerializer.Deserialize<List<CardDraft>>(File.ReadAllText(LibraryPath));
            foreach (var card in cards ?? []) Library.Add(card);
        }
        catch (Exception)
        {
            libraryReadable = false;
            ProviderStatus = "Could not open the saved library. Changes will stay in this session.";
        }
    }

    internal void SaveLibrary() // Saves the card collection
    {
        if (!libraryReadable) return;
        try
        {
            File.WriteAllText(LibraryPath + ".tmp", JsonSerializer.Serialize(Library));
            File.Move(LibraryPath + ".tmp", LibraryPath, true);
        }
        catch (Exception)
        {
            ProviderStatus = "Could not save cards on this device.";
        }
    }

    public string CardsJson => JsonSerializer.Serialize(
        CardDrafts,
        new JsonSerializerOptions
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        });
    public bool IsEnriching
    {
        get => _isEnriching;
        set
        {
            if (_isEnriching == value) return;
            _isEnriching = value;
            OnPropertyChanged(nameof(IsEnriching));
            OnPropertyChanged(nameof(CanEnrich));
        }
    }
    public bool CanEnrich => !IsEnriching;
    public string ProviderStatus
    {
        get => _providerStatus;
        set
        {
            if (_providerStatus == value) return;
            _providerStatus = value;
            OnPropertyChanged(nameof(ProviderStatus));
        }
    }
    public string GeminiResultJson
    {
        get => _geminiResultJson;
        set
        {
            if (_geminiResultJson == value) return;
            _geminiResultJson = value;
            OnPropertyChanged(nameof(GeminiResultJson));
        }
    }

    public string ExtractedText
    {
        get => _extractedText;
        set
        {
            _extractedText = value;
            OnPropertyChanged(nameof(ExtractedText));
        }
    }

    public ImageSource? SelectedImage
    {
        get => _selectedImage;
        set
        {
            _selectedImage = value;
            OnPropertyChanged(nameof(SelectedImage));
        }
    }

    public bool AreCardsVisible
    {
        get => _areCardsVisible;
        set
        {
            if (_areCardsVisible == value) return;
            _areCardsVisible = value;
            OnPropertyChanged(nameof(AreCardsVisible));
        }
    }

    public bool IsWordMode => !_isPhraseMode;
    public bool IsPhraseMode => _isPhraseMode;
    public string AddButtonText => _isPhraseMode ? "Add Phrase" : "Add Words";

    public async Task SelectImage() // Reads text from an image
    {
        FileResult? file = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
        if (file != null) await ScanImage(file);
    }

    internal async Task ScanImage(FileResult file) // Scans a selected or captured image
    {
        using var input = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer);
        var pixels = buffer.ToArray();
        string tessdataPath = Path.Combine(FileSystem.AppDataDirectory, "tessdata");
        Directory.CreateDirectory(tessdataPath);

        using var sourceStream = await FileSystem.OpenAppPackageFileAsync("tessdata/deu.traineddata");
        string filePath = Path.Combine(tessdataPath, "deu.traineddata");
        using (var destinationStream = File.Create(filePath))
        {
            await sourceStream.CopyToAsync(destinationStream);
        }

        using var engine = new TesseractEngine(tessdataPath, "deu", EngineMode.Default);
        using var img = Pix.LoadFromMemory(pixels);
        using var page = engine.Process(img);
        var recognized = new System.Text.StringBuilder();
        LoadWords(string.Empty);
        ScanWidth = img.Width;
        ScanHeight = img.Height;
        using var iterator = page.GetIterator();
        iterator.Begin();
        do
        {
            var raw = iterator.GetText(PageIteratorLevel.Word)?.Trim();
            if (string.IsNullOrEmpty(raw) || !iterator.TryGetBoundingBox(PageIteratorLevel.Word, out var box)) continue;
            if (recognized.Length > 0) recognized.Append(' ');
            int start = recognized.Length;
            recognized.Append(raw);
            var match = Regex.Match(raw, @"\p{L}+(?:[-’']\p{L}+)*");
            if (match.Success)
                Words.Add(new WordToken(match.Value, Words.Count, start + match.Index, match.Length)
                {
                    Bounds = new Microsoft.Maui.Graphics.Rect(box.X1, box.Y1, box.Width, box.Height),
                    IsPhraseMode = IsPhraseMode
                });
        } while (iterator.Next(PageIteratorLevel.Word));
        ExtractedText = recognized.ToString();
        SelectedImage = ImageSource.FromStream(() => new MemoryStream(pixels, false));
        OnPropertyChanged(nameof(HasScan));
    }

    public int ScanWidth { get; private set; }
    public int ScanHeight { get; private set; }
    public bool HasScan => ScanWidth > 0;

    internal void LoadWords(string text) // Creates words in text order
    {
        Words.Clear();
        SelectionBasket.Clear();
        CardDrafts.Clear();
        GeminiResultJson = string.Empty;
        AreCardsVisible = false;

        int index = 0;
        foreach (Match match in Regex.Matches(text, @"\p{L}+"))
        {
            Words.Add(new WordToken(match.Value, index++, match.Index, match.Length));
        }
    }

    private void SelectWordMode() // Opens word selection
    {
        SetMode(false);
    }

    private void SelectPhraseMode() // Opens phrase selection
    {
        SetMode(true);
    }

    private void SetMode(bool phraseMode) // Changes selection mode
    {
        if (_isPhraseMode == phraseMode) return;
        _isPhraseMode = phraseMode;
        OnPropertyChanged(nameof(IsWordMode));
        OnPropertyChanged(nameof(IsPhraseMode));
        OnPropertyChanged(nameof(AddButtonText));

        foreach (WordToken word in Words)
        {
            word.IsPhraseMode = phraseMode;
        }
    }

    private void ToggleToken(object? value) // Toggles the current choice
    {
        if (value is not WordToken word) return;

        if (_isPhraseMode)
        {
            word.IsPhraseSelected = !word.IsPhraseSelected;
        }
        else if (!word.IsInWordBasket)
        {
            word.IsWordSelected = !word.IsWordSelected;
        }
    }

    private void AddSelection() // Adds the current choice
    {
        if (_isPhraseMode)
        {
            AddPhrase();
        }
        else
        {
            AddWords();
        }
    }

    private void AddWords() // Adds separate words
    {
        foreach (WordToken word in Words.Where(word => word.IsWordSelected).OrderBy(word => word.Index))
        {
            SelectionBasket.Add(SelectionItem.FromWord(word));
            word.IsInWordBasket = true;
            word.IsWordSelected = false;
        }
    }

    private void AddPhrase() // Adds one phrase
    {
        WordToken[] words = Words
            .Where(word => word.IsPhraseSelected)
            .OrderBy(word => word.Index)
            .ToArray();

        if (words.Length <= 1) return;

        SelectionBasket.Add(SelectionItem.FromPhrase(new SelectedPhrase(words)));
        foreach (WordToken word in words)
        {
            word.IsInPhraseBasket = true;
            word.IsPhraseSelected = false;
        }
    }

    private void RemoveSelection(object? value) // Removes a basket item
    {
        if (value is not SelectionItem item) return;

        SelectionBasket.Remove(item);
        if (item.Word != null)
        {
            item.Word.IsInWordBasket = false;
        }

        if (item.Phrase != null)
        {
            foreach (WordToken word in item.Phrase.Words)
            {
                word.IsInPhraseBasket = SelectionBasket.Any(entry => entry.Phrase?.Words.Contains(word) == true);
            }
        }
    }

    private void CreateCards() // Creates drafts from the basket
    {
        if (IsEnriching) return;
        CardDrafts.Clear();
        foreach (SelectionItem item in SelectionBasket)
        {
            item.Draft ??= item.Word != null
                ? CardDraft.FromWord(item.Word)
                : CardDraft.FromPhrase(item.Phrase!);
            CardDrafts.Add(item.Draft);
            if (!Library.Contains(item.Draft)) Library.Add(item.Draft);
        }

        SaveLibrary();
        AreCardsVisible = true;
        OnPropertyChanged(nameof(CardsJson));
    }

    private void ToggleCards() // Shows or hides cards
    {
        AreCardsVisible = !AreCardsVisible;
    }

    private async Task EnrichCards() // Fills cards with Gemini
    {
        if (IsEnriching) return;
        if (CardDrafts.Count == 0)
        {
            ProviderStatus = "Create cards before enrichment.";
            return;
        }

        AiSettings settings = ReadSettings();
        ProviderSettings? provider = GetProviderSettings(settings);
        if (provider == null)
        {
            return;
        }

        IsEnriching = true;
        _cancelledByUser = false;
        try
        {
            _geminiCancellation = new CancellationTokenSource();
            string responseText = await SendWithRetry(provider, _geminiCancellation.Token);

            string json = SelectedProvider == "Google Gemini"
                ? ReadGeminiText(responseText)
                : ReadOpenAiText(responseText);
            MergeGeminiResponse(json);
            GeminiResultJson = json;
            ProviderStatus = $"{CardDrafts.Count} cards updated with {SelectedProvider}.";
            SaveLibrary();
            AreCardsVisible = true;
        }
        catch (OperationCanceledException)
        {
            ProviderStatus = _cancelledByUser ? "Request cancelled." : "Provider request timed out after all attempts.";
        }
        catch (Exception exception)
        {
            ProviderStatus = exception.Message;
        }
        finally
        {
            _geminiCancellation?.Dispose();
            _geminiCancellation = null;
            IsEnriching = false;
        }
    }

    private async Task<string> SendWithRetry(ProviderSettings provider, CancellationToken cancellationToken) // Sends with limited retries
    {
        if (SelectedProvider == "Google Gemini")
            return await SendGeminiBackground(provider, cancellationToken);

        int timeoutSeconds = GetTimeoutSeconds(provider);
        int maxRetries = GetMaxRetries(provider);
        int attempts = maxRetries + 1;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            ProviderStatus = $"{SelectedProvider}: attempt {attempt} of {attempts}...";
            using var request = SelectedProvider == "Google Gemini"
                ? BuildGeminiRequest(provider)
                : BuildOpenAiRequest(provider, SelectedProvider == "Custom");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            try
            {
                using HttpResponseMessage response = await GeminiClient.SendAsync(request, timeout.Token);
                string responseText = await response.Content.ReadAsStringAsync(timeout.Token);
                bool retryable = IsRetryable(response.StatusCode);
                if (response.IsSuccessStatusCode) return responseText;
                if (!retryable || attempt == attempts)
                    throw new InvalidOperationException(
                        $"{SelectedProvider} request failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && attempt < attempts)
            {
            }

            if (attempt < attempts)
            {
                int delaySeconds = attempt * 2;
                ProviderStatus = $"{SelectedProvider}: retrying in {delaySeconds} seconds...";
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cancellationToken);
            }
        }
        throw new TimeoutException("Provider request did not complete.");
    }

    private async Task<string> SendGeminiBackground(ProviderSettings provider, CancellationToken cancellationToken) // Polls one Gemini interaction
    {
        int timeoutSeconds = GetTimeoutSeconds(provider);
        int maxRetries = GetMaxRetries(provider);
        using var overall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        overall.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        string? interactionId = null;
        string responseText = string.Empty;

        for (int attempt = 1; attempt <= maxRetries + 1; attempt++)
        {
            ProviderStatus = $"Google Gemini: starting interaction ({attempt}/{maxRetries + 1})...";
            using var request = BuildGeminiRequest(provider);
            using HttpResponseMessage response = await GeminiClient.SendAsync(request, overall.Token);
            responseText = await response.Content.ReadAsStringAsync(overall.Token);
            if (response.IsSuccessStatusCode) break;
            bool retryable = IsRetryable(response.StatusCode);
            if (!retryable || attempt > maxRetries)
                throw new InvalidOperationException($"Google Gemini request failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            int delay = attempt * 2;
            ProviderStatus = $"Google Gemini: service busy, retrying in {delay} seconds...";
            await Task.Delay(TimeSpan.FromSeconds(delay), overall.Token);
        }

        string status = ReadInteractionState(responseText, out interactionId);
        if (status == "completed") return responseText;
        if (string.IsNullOrWhiteSpace(interactionId)) throw new InvalidOperationException("Gemini did not return an interaction ID.");

        int pollFailures = 0;
        while (!overall.IsCancellationRequested)
        {
            ProviderStatus = $"Google Gemini: {status}, waiting for completion...";
            await Task.Delay(TimeSpan.FromSeconds(3), overall.Token);
            using var poll = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://generativelanguage.googleapis.com/v1beta/interactions/{Uri.EscapeDataString(interactionId)}");
            poll.Headers.Add("x-goog-api-key", provider.ApiKey);
            using HttpResponseMessage response = await GeminiClient.SendAsync(poll, overall.Token);
            responseText = await response.Content.ReadAsStringAsync(overall.Token);
            if (!response.IsSuccessStatusCode)
            {
                bool retryable = IsRetryable(response.StatusCode);
                if (retryable && pollFailures++ < maxRetries) continue;
                throw new InvalidOperationException($"Gemini status check failed ({(int)response.StatusCode}): {ReadSafeError(responseText)}");
            }
            pollFailures = 0;
            status = ReadInteractionState(responseText, out _);
            if (status == "completed") return responseText;
            if (status == "failed") throw new InvalidOperationException($"Gemini interaction failed: {ReadSafeError(responseText)}");
        }
        throw new OperationCanceledException(overall.Token);
    }

    private static string ReadInteractionState(string responseJson, out string? id) // Reads interaction progress
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        id = document.RootElement.TryGetProperty("id", out JsonElement idElement) ? idElement.GetString() : null;
        return document.RootElement.TryGetProperty("status", out JsonElement statusElement)
            ? statusElement.GetString() ?? "unknown"
            : "unknown";
    }

    private static int GetTimeoutSeconds(ProviderSettings provider) // Limits request timeout
    {
        return Math.Clamp(provider.TimeoutSeconds ?? 300, 30, 300);
    }

    private static int GetMaxRetries(ProviderSettings provider) // Limits retry count
    {
        return Math.Clamp(provider.MaxRetries ?? 2, 0, 3);
    }

    private static bool IsRetryable(System.Net.HttpStatusCode statusCode) // Checks transient failures
    {
        return statusCode is System.Net.HttpStatusCode.TooManyRequests or System.Net.HttpStatusCode.ServiceUnavailable;
    }

    private void CancelGemini() // Cancels the Gemini request
    {
        if (!IsEnriching) return;
        _cancelledByUser = true;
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

    private ProviderSettings? GetProviderSettings(AiSettings settings) // Validates provider settings
    {
        ProviderSettings provider = SelectedProvider switch
        {
            "Google Gemini" => settings.Gemini,
            "OpenAI" => settings.OpenAI,
            _ => settings.Custom
        };
        if (string.IsNullOrWhiteSpace(provider.ApiKey))
        {
            ProviderStatus = $"Add an API key for {SelectedProvider} to gemini.local.json.";
            return null;
        }
        if (string.IsNullOrWhiteSpace(provider.Model))
        {
            ProviderStatus = $"Add a model for {SelectedProvider} to gemini.local.json.";
            return null;
        }
        if (SelectedProvider == "Custom" && !Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out _))
        {
            ProviderStatus = "Add a valid Custom baseUrl to gemini.local.json.";
            return null;
        }
        return provider;
    }

    private HttpRequestMessage BuildGeminiRequest(ProviderSettings provider) // Builds one Gemini request
    {
        var input = new
        {
            sourceLanguage = "de",
            targetLanguage = "fa",
            context = string.IsNullOrWhiteSpace(ExtractedText) ? null : ExtractedText,
            cards = CardDrafts.Select(card => new { card.Id, card.OriginalText, card.CardType })
        };
        string prompt = BuildPrompt(input);
        var body = new
        {
            model = NormalizeGeminiModel(provider.Model),
            input = prompt,
            background = true,
            response_format = new
            {
                type = "text",
                mime_type = "application/json",
                schema = GeminiSchema()
            }
        };
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            "https://generativelanguage.googleapis.com/v1beta/interactions");
        request.Headers.Add("x-goog-api-key", provider.ApiKey);
        request.Content = JsonContent.Create(body, options: JsonOptions());
        return request;
    }

    private static string NormalizeGeminiModel(string? model) // Updates retired Gemini models
    {
        return string.IsNullOrWhiteSpace(model) || model.Equals("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase)
            ? "gemini-3.8-flash"
            : model.Trim();
    }

    private HttpRequestMessage BuildOpenAiRequest(ProviderSettings provider, bool custom) // Builds an OpenAI request
    {
        var input = new
        {
            sourceLanguage = "de",
            targetLanguage = "fa",
            context = string.IsNullOrWhiteSpace(ExtractedText) ? null : ExtractedText,
            cards = CardDrafts.Select(card => new { card.Id, card.OriginalText, card.CardType })
        };
        var body = new
        {
            model = provider.Model,
            input = BuildPrompt(input),
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "vocalens_cards",
                    strict = true,
                    schema = GeminiSchema()
                }
            }
        };
        string url = custom ? provider.BaseUrl! : "https://api.openai.com/v1/responses";
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provider.ApiKey);
        request.Content = JsonContent.Create(body, options: JsonOptions());
        return request;
    }

    private static string BuildPrompt(object input) // Builds the shared prompt
    {
        return "Fill the linguistic fields for every card. Keep id, originalText, and cardType unchanged. " +
            "Definition must be German and translation must be Persian. Return every card exactly once. Input:\n" +
            JsonSerializer.Serialize(input, JsonOptions());
    }

    private static object GeminiSchema() // Defines the Gemini output
    {
        object text = new { type = "string" };
        object optionalText = new { type = new[] { "string", "null" } };
        object list = new { type = "array", items = text };
        return new
        {
            type = "object",
            additionalProperties = false,
            properties = new
            {
                cards = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        additionalProperties = false,
                        properties = new
                        {
                            id = text, originalText = text, correctedText = optionalText, lemma = optionalText,
                            cardType = new { type = "string", @enum = new[] { "Word", "Phrase" } },
                            partOfSpeech = optionalText, translation = optionalText, definition = optionalText,
                            colloquialMeaning = optionalText, synonyms = list, antonyms = list, examples = list,
                            article = optionalText, plural = optionalText, partizipII = optionalText,
                            praeteritum = optionalText, auxiliaryVerb = optionalText, prepositions = list,
                            languageLevel = optionalText, grammarNotes = optionalText, pronunciation = optionalText, wordFamily = list, genitive = optionalText
                        },
                        required = new[] { "id", "originalText", "correctedText", "lemma", "cardType", "partOfSpeech", "translation", "definition", "colloquialMeaning", "synonyms", "antonyms", "examples", "article", "plural", "partizipII", "praeteritum", "auxiliaryVerb", "prepositions", "languageLevel", "grammarNotes", "pronunciation", "wordFamily", "genitive" }
                    }
                }
            },
            required = new[] { "cards" }
        };
    }

    private static string ReadGeminiText(string responseJson) // Reads structured output
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        if (!document.RootElement.TryGetProperty("steps", out JsonElement steps))
            throw new InvalidOperationException("Gemini returned no interaction steps.");
        foreach (JsonElement step in steps.EnumerateArray())
        {
            if (!step.TryGetProperty("type", out JsonElement stepType) || stepType.GetString() != "model_output") continue;
            if (!step.TryGetProperty("content", out JsonElement content)) continue;
            foreach (JsonElement block in content.EnumerateArray())
            {
                if (block.TryGetProperty("type", out JsonElement blockType) && blockType.GetString() == "text" &&
                    block.TryGetProperty("text", out JsonElement text))
                    return text.GetString() ?? throw new InvalidOperationException("Gemini returned empty output.");
            }
        }
        throw new InvalidOperationException("Gemini returned no structured output.");
    }

    private static string ReadSafeError(string responseText) // Reads a safe provider error
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(responseText);
            if (document.RootElement.TryGetProperty("error", out JsonElement error) &&
                error.TryGetProperty("message", out JsonElement message))
                return Limit(message.GetString());
        }
        catch (JsonException)
        {
        }
        return Limit(responseText);
    }

    private static string Limit(string? text) // Limits provider error text
    {
        string value = string.IsNullOrWhiteSpace(text) ? "No error details returned." : text.Trim();
        return value.Length <= 240 ? value : value[..240] + "...";
    }

    private static string ReadOpenAiText(string responseJson) // Reads an OpenAI response
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        if (!document.RootElement.TryGetProperty("output", out JsonElement output))
            throw new InvalidOperationException("Provider returned no output.");
        foreach (JsonElement item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("content", out JsonElement content)) continue;
            foreach (JsonElement part in content.EnumerateArray())
            {
                if (part.TryGetProperty("type", out JsonElement type) && type.GetString() == "output_text" &&
                    part.TryGetProperty("text", out JsonElement text))
                    return text.GetString() ?? throw new InvalidOperationException("Provider returned empty output.");
            }
        }
        throw new InvalidOperationException("Provider returned no structured output.");
    }

    internal void MergeGeminiResponse(string json) // Validates and merges Gemini cards
    {
        GeminiCardResponse? result;
        try
        {
            result = JsonSerializer.Deserialize<GeminiCardResponse>(json, JsonOptions());
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Gemini returned invalid JSON.", exception);
        }

        if (result?.Cards == null) throw new InvalidOperationException("Gemini returned no cards.");
        if (result.Cards.GroupBy(card => card.Id).Any(group => group.Count() > 1))
            throw new InvalidOperationException("Gemini returned duplicate card IDs.");

        Dictionary<Guid, GeminiCard> returned = result.Cards.ToDictionary(card => card.Id);
        if (returned.Count != CardDrafts.Count || CardDrafts.Any(card => !returned.ContainsKey(card.Id)))
            throw new InvalidOperationException("Gemini did not return every card.");

        foreach (CardDraft card in CardDrafts)
        {
            GeminiCard value = returned[card.Id];
            if (value.CardType != card.CardType) throw new InvalidOperationException("Gemini changed a card type.");
            if (value.OriginalText != card.OriginalText) throw new InvalidOperationException("Gemini changed original text.");
        }

        foreach (CardDraft card in CardDrafts)
        {
            card.Apply(returned[card.Id]);
        }
        OnPropertyChanged(nameof(CardsJson));
    }

    private static JsonSerializerOptions JsonOptions() // Sets JSON naming
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}

internal sealed class WordToken : INotifyPropertyChanged
{
    public Microsoft.Maui.Graphics.Rect Bounds { get; init; }
    private bool _isWordSelected;
    private bool _isPhraseSelected;
    private bool _isInWordBasket;
    private bool _isInPhraseBasket;
    private bool _isPhraseMode;

    public WordToken(string text, int index, int start, int length) // Stores one word occurrence
    {
        Text = text;
        Index = index;
        Start = start;
        Length = length;
    }

    public string Text { get; }
    public int Index { get; }
    public int Start { get; }
    public int Length { get; }
    public bool IsSelected => _isPhraseMode ? IsPhraseSelected : IsWordSelected;
    public bool IsAdded => _isPhraseMode ? IsInPhraseBasket : IsInWordBasket;

    public bool IsPhraseMode
    {
        get => _isPhraseMode;
        set
        {
            if (_isPhraseMode == value) return;
            _isPhraseMode = value;
            Changed(nameof(IsPhraseMode), nameof(IsSelected), nameof(IsAdded));
        }
    }

    public bool IsWordSelected
    {
        get => _isWordSelected;
        set
        {
            if (_isWordSelected == value) return;
            _isWordSelected = value;
            Changed(nameof(IsWordSelected), nameof(IsSelected));
        }
    }

    public bool IsPhraseSelected
    {
        get => _isPhraseSelected;
        set
        {
            if (_isPhraseSelected == value) return;
            _isPhraseSelected = value;
            Changed(nameof(IsPhraseSelected), nameof(IsSelected));
        }
    }

    public bool IsInWordBasket
    {
        get => _isInWordBasket;
        set
        {
            if (_isInWordBasket == value) return;
            _isInWordBasket = value;
            Changed(nameof(IsInWordBasket), nameof(IsAdded));
        }
    }

    public bool IsInPhraseBasket
    {
        get => _isInPhraseBasket;
        set
        {
            if (_isInPhraseBasket == value) return;
            _isInPhraseBasket = value;
            Changed(nameof(IsInPhraseBasket), nameof(IsAdded));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Changed(params string[] names) // Updates token styles
    {
        foreach (string name in names)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}

internal sealed class SelectedPhrase
{
    public SelectedPhrase(IEnumerable<WordToken> words) // Stores a word group
    {
        Words = new ObservableCollection<WordToken>(words.OrderBy(word => word.Index));
    }

    public ObservableCollection<WordToken> Words { get; }
    public string Text => string.Join(" ", Words.Select(word => word.Text));
}

internal sealed class SelectionItem
{
    public CardDraft? Draft { get; set; }

    private SelectionItem(CardType cardType, string text, WordToken? word, SelectedPhrase? phrase) // Stores one basket item
    {
        CardType = cardType;
        Text = text;
        Word = word;
        Phrase = phrase;
    }

    public CardType CardType { get; }
    public string Text { get; }
    public WordToken? Word { get; }
    public SelectedPhrase? Phrase { get; }

    public static SelectionItem FromWord(WordToken word) // Creates a word item
    {
        return new SelectionItem(CardType.Word, word.Text, word, null);
    }

    public static SelectionItem FromPhrase(SelectedPhrase phrase) // Creates a phrase item
    {
        return new SelectionItem(CardType.Phrase, phrase.Text, null, phrase);
    }
}

internal sealed class CardDraft : INotifyPropertyChanged
{
    [JsonConstructor]
    public CardDraft(CardType cardType, string originalText, IReadOnlyList<int> wordIndexes) // Stores a card draft
    {
        Id = Guid.NewGuid();
        CardType = cardType;
        OriginalText = originalText;
        WordIndexes = wordIndexes;
        CreatedAt = DateTimeOffset.Now;
    }

    public Guid Id { get; init; }
    public string OriginalText { get; }
    public string? CorrectedText { get; set; }
    public string? Lemma { get; set; }
    public CardType CardType { get; }
    public string? PartOfSpeech { get; set; }
    public string? Translation { get; set; }
    public string? Definition { get; set; }
    public string? ColloquialMeaning { get; set; }
    public List<string> Synonyms { get; set; } = new();
    public List<string> Antonyms { get; set; } = new();
    public List<string> Examples { get; set; } = new();
    public string? Article { get; set; }
    public string? Plural { get; set; }
    public string? PartizipII { get; set; }
    public string? Praeteritum { get; set; }
    public string? AuxiliaryVerb { get; set; }
    public List<string> Prepositions { get; set; } = new();
    public string? LanguageLevel { get; set; }
    public string? Pronunciation { get; set; }
    public List<string>? WordFamily { get; set; }
    public string? Genitive { get; set; }
    public string? GrammarNotes { get; set; }
    public bool IsFavorite { get; set; }
    public int? Difficulty { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<string> Categories { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public IReadOnlyList<int> WordIndexes { get; }
    [JsonIgnore]
    public string DisplayText => CorrectedText ?? OriginalText;
    [JsonIgnore]
    public string WordIndexesText => string.Join(", ", WordIndexes);
    [JsonIgnore]
    public string CorrectedTextDisplay => Show(CorrectedText);
    [JsonIgnore]
    public string LemmaDisplay => Show(Lemma);
    [JsonIgnore]
    public string PartOfSpeechDisplay => Show(PartOfSpeech);
    [JsonIgnore]
    public string TranslationDisplay => Show(Translation);
    [JsonIgnore]
    public string DefinitionDisplay => Show(Definition);
    [JsonIgnore]
    public string ColloquialMeaningDisplay => Show(ColloquialMeaning);
    [JsonIgnore]
    public string SynonymsDisplay => Show(Synonyms);
    [JsonIgnore]
    public string AntonymsDisplay => Show(Antonyms);
    [JsonIgnore]
    public string ExamplesDisplay => Show(Examples);
    [JsonIgnore]
    public string ArticleDisplay => Show(Article);
    [JsonIgnore]
    public string PluralDisplay => Show(Plural);
    [JsonIgnore]
    public string PartizipIIDisplay => Show(PartizipII);
    [JsonIgnore]
    public string PraeteritumDisplay => Show(Praeteritum);
    [JsonIgnore]
    public string AuxiliaryVerbDisplay => Show(AuxiliaryVerb);
    [JsonIgnore]
    public string PrepositionsDisplay => Show(Prepositions);
    [JsonIgnore]
    public string LanguageLevelDisplay => Show(LanguageLevel);
    [JsonIgnore]
    public string GrammarNotesDisplay => Show(GrammarNotes);
    [JsonIgnore]
    public string DifficultyDisplay => Difficulty?.ToString() ?? "Not generated";
    [JsonIgnore]
    public string CategoriesDisplay => Show(Categories);
    [JsonIgnore]
    public string TagsDisplay => Show(Tags);
    public event PropertyChangedEventHandler? PropertyChanged;

    public static CardDraft FromWord(WordToken word) // Creates a word draft
    {
        return new CardDraft(CardType.Word, word.Text, new[] { word.Index });
    }

    public static CardDraft FromPhrase(SelectedPhrase phrase) // Creates a phrase draft
    {
        return new CardDraft(CardType.Phrase, phrase.Text, phrase.Words.Select(word => word.Index).ToArray());
    }

    public void Apply(GeminiCard value) // Applies Gemini fields
    {
        CorrectedText = value.CorrectedText;
        Lemma = value.Lemma;
        PartOfSpeech = value.PartOfSpeech;
        Translation = value.Translation;
        Definition = value.Definition;
        ColloquialMeaning = value.ColloquialMeaning;
        Synonyms = value.Synonyms ?? new();
        Antonyms = value.Antonyms ?? new();
        Examples = value.Examples ?? new();
        Article = value.Article;
        Plural = value.Plural;
        PartizipII = value.PartizipII;
        Praeteritum = value.Praeteritum;
        AuxiliaryVerb = value.AuxiliaryVerb;
        Prepositions = value.Prepositions ?? new();
        LanguageLevel = value.LanguageLevel;
        Pronunciation = value.Pronunciation;
        WordFamily = value.WordFamily;
        Genitive = value.Genitive;
        GrammarNotes = value.GrammarNotes;
        foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(this))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property.Name));
        }
    }

    private static string Show(string? value) // Formats an empty value
    {
        return string.IsNullOrWhiteSpace(value) ? "Not generated" : value;
    }

    private static string Show(IEnumerable<string> values) // Formats an empty list
    {
        string text = string.Join(", ", values);
        return string.IsNullOrWhiteSpace(text) ? "Not generated" : text;
    }
}

internal enum CardType
{
    Word,
    Phrase
}

internal sealed class GeminiCardResponse
{
    public List<GeminiCard> Cards { get; set; } = new();
}

internal sealed class GeminiCard
{
    public Guid Id { get; set; }
    public string OriginalText { get; set; } = string.Empty;
    public string? CorrectedText { get; set; }
    public string? Lemma { get; set; }
    public CardType CardType { get; set; }
    public string? PartOfSpeech { get; set; }
    public string? Translation { get; set; }
    public string? Definition { get; set; }
    public string? ColloquialMeaning { get; set; }
    public List<string>? Synonyms { get; set; }
    public List<string>? Antonyms { get; set; }
    public List<string>? Examples { get; set; }
    public string? Article { get; set; }
    public string? Plural { get; set; }
    public string? PartizipII { get; set; }
    public string? Praeteritum { get; set; }
    public string? AuxiliaryVerb { get; set; }
    public List<string>? Prepositions { get; set; }
    public string? LanguageLevel { get; set; }
    public string? Pronunciation { get; set; }
    public List<string>? WordFamily { get; set; }
    public string? Genitive { get; set; }
    public string? GrammarNotes { get; set; }
}

internal sealed class AiSettings
{
    public string Provider { get; set; } = "Google Gemini";
    public string? ApiKey { get; set; }
    public ProviderSettings Gemini { get; set; } = new() { Model = "gemini-3.8-flash" };
    public ProviderSettings OpenAI { get; set; } = new();
    public ProviderSettings Custom { get; set; } = new();
}

internal sealed class ProviderSettings
{
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }
    public int? TimeoutSeconds { get; set; }
    public int? MaxRetries { get; set; }
}
