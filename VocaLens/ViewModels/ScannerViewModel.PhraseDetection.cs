using System.Text.RegularExpressions;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Dictionaries;

namespace VocaLens.ViewModels;

/// <summary>Phrase detection part of the scanner view model.</summary>
internal partial class ScannerViewModel
{
    private const int AutomaticDetectionWordLimit = 160;
    private const int AutomaticDetectionCandidateLimit = 2500;

    private async Task DetectAutomaticExpressionsAsync(string sourceLanguage, CancellationToken cancellationToken)
    {
        if (Words.Count < 2) return;

        StatusMessage = UiLanguage.Get("Searching for phrases");
        WordToken[] detectionWords = Words.Take(AutomaticDetectionWordLimit).ToArray();
        string text = ExtractedText;

        try
        {
            // Microsoft.Data.Sqlite completes its "async" calls synchronously, so the n-gram building and
            // every dictionary query run on a worker thread. Only the basket updates come back to the UI.
            var phrases = await Task.Run(() => FindKnownPhrasesAsync(detectionWords, text, sourceLanguage,
                cancellationToken), cancellationToken);
            if (!IsCurrentScan(detectionWords)) return;

            var occupied = new HashSet<WordToken>();
            foreach (var phrase in phrases)
            {
                if (phrase.Words.Any(occupied.Contains)) continue;
                if (SelectionBasket.Any(item => item.CardType == CardType.Phrase &&
                        CardIdentity.Normalize(item.Text) == CardIdentity.Normalize(phrase.Text))) continue;

                SelectionBasket.Add(SelectionItem.FromPhrase(new SelectedPhrase(phrase.Words)));
                foreach (WordToken word in phrase.Words)
                {
                    word.IsInPhraseBasket = true;
                    occupied.Add(word);
                }
            }

            int separableVerbCount = await DetectSeparatedVerbsAsync(sourceLanguage, occupied, detectionWords,
                cancellationToken);
            if (!IsCurrentScan(detectionWords)) return;
            int found = CurrentImageItems().Count(item => item.CardType == CardType.Phrase) + separableVerbCount;
            if (found > 0) StatusMessage = $"{found} {UiLanguage.Get("Expressions detected automatically")}";
            else StatusMessage = UiLanguage.Get("No known expressions found");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StatusMessage = UiLanguage.Get("Automatic phrase detection unavailable");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            StatusMessage = UiLanguage.Get("Automatic phrase detection unavailable");
        }

        RefreshSelectionState();
    }

    /// <summary>
    /// True while the words being checked still belong to the scan on screen.
    /// A new scan replaces Words while detection is still running; its results must not leak into it.
    /// </summary>
    private bool IsCurrentScan(WordToken[] detectionWords) =>
        detectionWords.Length > 0 && Words.Count > 0 && ReferenceEquals(Words[0], detectionWords[0]);

    /// <summary>Runs on a worker thread. Returns dictionary phrases, longest first, ready to add.</summary>
    private async Task<List<(WordToken[] Words, string Text)>> FindKnownPhrasesAsync(
        WordToken[] detectionWords, string text, string sourceLanguage, CancellationToken cancellationToken)
    {
        // Longest first, so a long expression wins over the shorter ones inside it.
        var phrases = new List<(WordToken[] Words, string Text)>();
        for (int length = Math.Min(8, detectionWords.Length); length >= 2; length--)
        {
            for (int start = 0; start + length <= detectionWords.Length; start++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WordToken[] span = detectionWords[start..(start + length)];
                if (!IsOneClause(span, text)) continue;
                phrases.Add((span, string.Join(" ", span.Select(word => word.Text))));
            }
        }

        var wordMatches = await dictionary.LookupHeadwordsAsync(
            detectionWords.Select(word => word.Text), sourceLanguage, "und", cancellationToken,
            installBundled: false);
        var lemmasByWord = wordMatches
            .Where(match => !match.Headword.Contains(' '))
            .GroupBy(match => JsonlDictionaryImporter.Normalize(match.QueryText))
            .ToDictionary(group => group.Key,
                group => group.Select(match => match.Headword).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray(),
                StringComparer.Ordinal);

        // The candidate cap keeps short n-grams first: two- and three-word expressions are by far the most
        // common dictionary entries, and long spans used to use up the whole budget on a full page.
        string[] phraseCandidates = phrases.OrderBy(phrase => phrase.Words.Length)
            .SelectMany(phrase => PhraseVariants(phrase, lemmasByWord))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(AutomaticDetectionCandidateLimit).ToArray();
        var matches = await dictionary.LookupHeadwordsAsync(
            phraseCandidates, sourceLanguage, "und", cancellationToken, installBundled: false);
        var phraseKeys = matches.Where(IsMultiwordExpression)
            .Select(match => JsonlDictionaryImporter.Normalize(match.QueryText))
            .ToHashSet(StringComparer.Ordinal);
        if (phraseKeys.Count == 0) return [];

        cancellationToken.ThrowIfCancellationRequested();
        return phrases.Where(phrase => PhraseVariants(phrase, lemmasByWord).Any(candidate =>
            phraseKeys.Contains(JsonlDictionaryImporter.Normalize(candidate)))).ToList();
    }

    private async Task<int> DetectSeparatedVerbsAsync(string sourceLanguage, HashSet<WordToken> occupied,
        WordToken[] detectionWords, CancellationToken cancellationToken)
    {
        var candidates = new List<(WordToken Verb, WordToken Particle, string Query)>();
        foreach (WordToken particle in detectionWords.Where(word => SeparableParticles.Contains(word.Text,
                     StringComparer.OrdinalIgnoreCase) && IsClauseFinalParticle(word)))
        {
            foreach (WordToken verb in detectionWords.Where(word => word.Index < particle.Index &&
                         particle.Index - word.Index <= 12 && !occupied.Contains(word))
                         .OrderByDescending(word => word.Index))
            {
                if (!AreInSameClause(verb, particle)) continue;
                candidates.Add((verb, particle, particle.Text + verb.Text));
            }
        }
        if (candidates.Count == 0) return 0;

        string[] queries = candidates.Select(candidate => candidate.Query).ToArray();
        var matches = await Task.Run(() => dictionary.LookupHeadwordsAsync(
            queries, sourceLanguage, "und", cancellationToken, installBundled: false), cancellationToken);
        var verbsByQuery = matches.Where(match =>
                match.PartOfSpeech?.Contains("verb", StringComparison.OrdinalIgnoreCase) == true)
            .GroupBy(match => JsonlDictionaryImporter.Normalize(match.QueryText))
            .ToDictionary(group => group.Key, group => group.Select(match => match.Headword).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                StringComparer.Ordinal);
        if (!IsCurrentScan(detectionWords)) return 0;

        var added = new HashSet<WordToken>();
        var existing = WordBasketKeys();
        foreach (var candidate in candidates)
        {
            if (occupied.Contains(candidate.Verb) || occupied.Contains(candidate.Particle) ||
                added.Contains(candidate.Verb) || added.Contains(candidate.Particle)) continue;
            if (!verbsByQuery.TryGetValue(JsonlDictionaryImporter.Normalize(candidate.Query), out var headwords)) continue;
            string? headword = headwords.FirstOrDefault(value => !value.Contains(' '));
            if (headword == null || !existing.Add(CardIdentity.Normalize(headword))) continue;

            SelectionBasket.Add(SelectionItem.FromJoinedWords(new[] { candidate.Verb, candidate.Particle }, headword));
            candidate.Verb.IsInWordBasket = true;
            candidate.Particle.IsInWordBasket = true;
            occupied.Add(candidate.Verb);
            occupied.Add(candidate.Particle);
            added.Add(candidate.Verb);
            added.Add(candidate.Particle);
        }
        return added.Count / 2;
    }

    /// <summary>True when no sentence mark (. ! ? ; : or a line break) stands between the words.</summary>
    private static bool IsOneClause(IReadOnlyList<WordToken> words, string text)
    {
        for (int index = 1; index < words.Count; index++)
        {
            int start = words[index - 1].Start + words[index - 1].Length;
            int end = words[index].Start;
            if (start >= end || start >= text.Length) continue;
            string between = text[start..Math.Min(end, text.Length)];
            if (between.Any(character => character is '.' or '!' or '?' or ';' or ':' or '\n')) return false;
        }
        return true;
    }

    private static IEnumerable<string> PhraseVariants((WordToken[] Words, string Text) phrase,
        IReadOnlyDictionary<string, string[]> lemmasByWord)
    {
        yield return phrase.Text;
        for (int index = 0; index < phrase.Words.Length; index++)
        {
            WordToken word = phrase.Words[index];
            if (!lemmasByWord.TryGetValue(JsonlDictionaryImporter.Normalize(word.Text), out var lemmas)) continue;
            foreach (string lemma in lemmas)
            {
                if (string.Equals(lemma, word.Text, StringComparison.OrdinalIgnoreCase)) continue;
                yield return string.Join(" ", phrase.Words.Select((part, partIndex) =>
                    partIndex == index ? lemma : part.Text));
            }
        }
    }

    private static bool IsMultiwordExpression(DictionaryLookupMatch match)
    {
        if (!match.Headword.Contains(' ')) return false;
        string pos = match.PartOfSpeech ?? string.Empty;
        return Regex.IsMatch(pos, @"\b(phrase|idiom|proverb|expression)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
