using VocaLens.Models;
using VocaLens.Services.Translation;

namespace VocaLens.Services.Dictionaries;

/// <summary>Copies meaning, definition, forms and examples from the offline dictionary into a card.</summary>
internal sealed class DictionaryCardEnrichment(IDictionaryService dictionary)
{
    /// <summary>Fills the card from the offline dictionary. Returns true when a matching entry was found.</summary>
    internal async Task<bool> FillAsync(Card card, CancellationToken token)
    {
        var matches = await LookupAsync(card, card.TranslationLanguage, token);
        var pairMatch = FindSense(matches, card);
        var sourceMatches = await LookupAsync(card, "und", token);
        var sourceMatch = FindSense(sourceMatches, card);
        var match = sourceMatch ?? pairMatch;
        // Keep bilingual translations with a matching sense or an unambiguous single-sense entry.
        if (pairMatch is { } bilingual && sourceMatch is { } monolingual &&
            ((!string.IsNullOrWhiteSpace(bilingual.Sense.Definition) &&
                string.Equals(bilingual.Sense.Definition, monolingual.Sense.Definition, StringComparison.OrdinalIgnoreCase)) ||
             (bilingual.Entry.Headword == monolingual.Entry.Headword && bilingual.Entry.PartOfSpeech == monolingual.Entry.PartOfSpeech &&
                bilingual.Entry.Senses.Count == 1 && monolingual.Entry.Senses.Count == 1)))
            match = (monolingual.Entry, monolingual.Sense with { Translation = bilingual.Sense.Translation });
        if (match is not { } found) return false;

        var (entry, sense) = found;
        if (sourceMatch is { } source && entry.Details?.Pronunciation == null &&
            string.Equals(entry.Headword, source.Entry.Headword, StringComparison.OrdinalIgnoreCase) &&
            entry.PartOfSpeech == source.Entry.PartOfSpeech)
            entry = entry with { Forms = source.Entry.Forms, Details = source.Entry.Details };
        ApplyDictionaryFields(card, entry, sense);
        if (!string.IsNullOrWhiteSpace(sense.Translation) && string.IsNullOrWhiteSpace(card.Translation))
            card.Translation = sense.Translation;

        if (string.Equals(card.Definition, sense.Definition, StringComparison.Ordinal))
            card.DefinitionTranslation ??= sense.TranslatedDefinition;
        if (string.IsNullOrWhiteSpace(card.Translation) && sense.DefinitionLanguage == card.TranslationLanguage)
            card.Translation = sense.Definition;
        return true;
    }

    /// <summary>
    /// Translates the card title, the definition and the first three examples with ONE call to a local AI model,
    /// where these translations are missing. Texts the model could not translate stay empty; the normal
    /// one-by-one translation fills them afterwards.
    /// </summary>
    internal static async Task TranslateFieldsTogetherAsync(Card card, ILocalBatchTranslator translator,
        CancellationToken token)
    {
        var pair = new LanguagePair(card.SourceLanguage, card.TranslationLanguage);
        if (pair.SourceLanguage == pair.TargetLanguage) return;

        // Collect the texts that still need a translation, and remember what each one is for.
        var texts = new List<string>();
        bool needsTitle = string.IsNullOrWhiteSpace(card.Translation);
        if (needsTitle) texts.Add(card.CardTitle);

        bool needsDefinition = !string.IsNullOrWhiteSpace(card.Definition) && card.DefinitionTranslation == null &&
            (card.DefinitionLanguage ?? card.SourceLanguage) == card.SourceLanguage;
        if (needsDefinition) texts.Add(card.Definition!);

        var exampleIndexes = new List<int>();
        for (int i = 0; i < Math.Min(card.DictionaryExamples.Count, 3); i++)
        {
            var example = card.DictionaryExamples[i];
            bool sameSource = (example.Language ?? card.SourceLanguage) == card.SourceLanguage;
            bool translated = example.TranslationLanguage == card.TranslationLanguage &&
                !string.IsNullOrWhiteSpace(example.Translation);
            if (sameSource && !translated)
            {
                exampleIndexes.Add(i);
                texts.Add(example.Text);
            }
        }
        if (texts.Count == 0) return;

        string?[]? answers;
        try
        {
            answers = await translator.TranslateManyAsync(texts.ToArray(), pair, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return;
        }
        if (answers == null) return;

        // Write the answers back in the same order as the texts were collected.
        int next = 0;
        if (needsTitle)
        {
            string? title = Clean(answers[next++]);
            if (title != null) card.Translation = title;
        }
        if (needsDefinition) card.DefinitionTranslation = Clean(answers[next++]);
        foreach (int index in exampleIndexes)
        {
            string? translation = Clean(answers[next++]);
            if (translation == null) continue;
            card.DictionaryExamples[index] = card.DictionaryExamples[index] with
            {
                Translation = translation,
                TranslationLanguage = card.TranslationLanguage
            };
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Translates the definition and the first examples with the local translator, where missing.</summary>
    internal static async Task TranslateFieldsAsync(Card card, ILocalTranslator? translator, CancellationToken token)
    {
        card.DefinitionTranslation ??= await TranslateAsync(card.Definition, card.DefinitionLanguage ?? card.SourceLanguage,
            card.TranslationLanguage, translator, token);
        for (int i = 0; i < Math.Min(card.DictionaryExamples.Count, 3); i++)
        {
            var example = card.DictionaryExamples[i];
            string source = example.Language ?? card.SourceLanguage;
            string? english = source == "en" ? example.Text : example.EnglishTranslation;
            if (string.IsNullOrWhiteSpace(english) && example.TranslationLanguage == "en") english = example.Translation;
            // The extra English translation is only made with a fast translator (ML Kit), never with an AI model:
            // with a model it is one more slow call per example, and the card shows the target language anyway.
            bool fastTranslator = translator is not ILocalCardDetailsProvider;
            if (string.IsNullOrWhiteSpace(english) && (!example.GeneratedLocally || card.TranslationLanguage == "en") &&
                (fastTranslator || card.TranslationLanguage == "en"))
                english = await TranslateAsync(example.Text, source, "en", translator, token);
            string? translated = card.TranslationLanguage == "en" ? english :
                example.TranslationLanguage == card.TranslationLanguage && !string.IsNullOrWhiteSpace(example.Translation)
                    ? example.Translation
                    : await TranslateAsync(example.Text, source,
                        card.TranslationLanguage, translator, token);
            card.DictionaryExamples[i] = example with
            {
                EnglishTranslation = english,
                Translation = translated ?? example.Translation,
                TranslationLanguage = translated == null ? example.TranslationLanguage : card.TranslationLanguage
            };
        }
    }

    private async Task<IReadOnlyList<DictionaryEntry>> LookupAsync(Card card, string target, CancellationToken token)
    {
        string lookupText = card.CardTitle;
        var matches = await dictionary.LookupAsync(new(lookupText, card.SourceLanguage, target, 8), token);
        if (matches.Count > 0 || card.CardType != CardType.Phrase) return matches;
        var firstWord = lookupText.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return firstWord == null ? [] : await dictionary.LookupAsync(new(firstWord, card.SourceLanguage, target, 8), token);
    }

    private static (DictionaryEntry Entry, DictionarySense Sense)? FindSense(
        IReadOnlyList<DictionaryEntry> entries, Card card)
    {
        var options = entries.SelectMany(entry => entry.Senses.Select(sense => (Entry: entry, Sense: sense)))
            .Where(item => !string.IsNullOrWhiteSpace(item.Sense.Definition) ||
                !string.IsNullOrWhiteSpace(item.Sense.Translation)).ToArray();
        if (options.Length == 0) return null;
        string text = JsonlDictionaryImporter.Normalize(card.CardTitle);
        if (card.CardType == CardType.Phrase)
        {
            foreach (var option in options)
                if (JsonlDictionaryImporter.Normalize(option.Entry.Headword) == text ||
                    option.Sense.Examples.Any(example => MatchPhrase(example, text)))
                    return option;
            return null;
        }
        return options.FirstOrDefault(item => item.Sense.SourceId == card.DictionarySenseId &&
            item.Sense.SourceId != null, options[0]);
    }

    private static bool MatchPhrase(string example, string text)
    {
        var normalized = System.Text.RegularExpressions.Regex.Replace(
            JsonlDictionaryImporter.Normalize(example), @"[^\p{L}\p{M}\p{N}]+", " ");
        return (" " + normalized.Trim() + " ").Contains(" " + text + " ", StringComparison.Ordinal);
    }

    private static void ApplyDictionaryFields(Card card, DictionaryEntry entry, DictionarySense sense)
    {
        card.DictionarySenseId ??= sense.SourceId;
        card.Lemma ??= entry.Lemma ?? entry.Headword;
        card.PartOfSpeech ??= entry.PartOfSpeech;
        if (string.IsNullOrWhiteSpace(card.Definition) && !string.IsNullOrWhiteSpace(sense.Definition))
        {
            card.Definition = sense.Definition;
            card.DefinitionLanguage = sense.DefinitionLanguage ?? card.SourceLanguage;
        }
        card.GrammarNotes ??= sense.Grammar;
        if (card.DictionaryExamples.Count == 0) card.DictionaryExamples = sense.ExampleDetails?.ToList() ?? [];
        card.HasDictionaryRelations = true;
        card.Synonyms = sense.Synonyms.ToList();
        card.Antonyms = sense.Antonyms.ToList();
        card.GrammarTags = sense.Tags?.ToList() ?? [];
        card.DictionaryForms = entry.Forms?.Where(form => form.Tags.Count > 0).ToList() ?? [];
        if (entry.Details is { } details)
        {
            card.Pronunciation = details.Pronunciation ?? card.Pronunciation;
            card.Hyphenation = details.Hyphenation;
            card.Etymology = details.Etymology;
            card.DictionarySourceUrl = details.SourceUrl;
            card.RelatedWords = details.Related.ToList();
            card.WordFamily = details.Derived.ToList();
            card.EntrySynonyms = details.Synonyms.Except(card.Synonyms).ToList();
            card.EntryAntonyms = details.Antonyms.Except(card.Antonyms).ToList();
        }
        if (card.SourceLanguage != "de") return;
        var tags = card.GrammarTags;
        if (entry.PartOfSpeech is "noun" or "name")
        {
            card.Article = tags.Contains("masculine") ? "der" : tags.Contains("feminine") ? "die" :
                tags.Contains("neuter") ? "das" : card.Article;
            card.Plural = FindForm(card, "plural") ?? card.Plural;
            card.Genitive = FindForm(card, "genitive") ?? card.Genitive;
        }
        if (entry.PartOfSpeech == "verb")
        {
            card.Praeteritum = FindForm(card, "past") ?? FindForm(card, "preterite") ?? card.Praeteritum;
            card.PartizipII = FindForm(card, "participle", "past") ?? card.PartizipII;
            card.AuxiliaryVerb = FindForm(card, "auxiliary") ?? card.AuxiliaryVerb;
        }
    }

    private static string? FindForm(Card card, params string[] tags) =>
        card.DictionaryForms.FirstOrDefault(form => form.Tags.SequenceEqual(tags))?.Text ??
        card.DictionaryForms.FirstOrDefault(form => tags.All(form.Tags.Contains))?.Text;

    private static async Task<string?> TranslateAsync(string? text, string? source, string target,
        ILocalTranslator? translator, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(source)) return null;
        if (source == target) return text;
        var pair = new LanguagePair(source, target);
        if (translator == null || !translator.Supports(pair)) return null;
        try
        {
            if (!await translator.IsAvailableAsync(pair, token)) return null;
            var result = await translator.TranslateAsync(new(text, pair), token);
            return string.IsNullOrWhiteSpace(result.Text) ? null : result.Text;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return null;
        }
    }
}
