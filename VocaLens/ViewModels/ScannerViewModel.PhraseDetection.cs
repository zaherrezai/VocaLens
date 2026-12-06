using System.Text.RegularExpressions;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Dictionaries;

namespace VocaLens.ViewModels;

internal partial class ScannerViewModel
{
    private async Task DetectAutomaticExpressionsAsync(string sourceLanguage)
    {
        if (Words.Count < 2) return;

        ProviderStatus = UiLanguage.Get("Searching for phrases");
        var phrases = new List<(WordToken[] Words, string Text)>();
        for (int length = Math.Min(8, Words.Count); length >= 2; length--)
        {
            for (int start = 0; start + length <= Words.Count; start++)
            {
                WordToken[] span = Words.Skip(start).Take(length).ToArray();
                if (!IsOneClause(span)) continue;
                phrases.Add((span, string.Join(" ", span.Select(word => word.Text))));
            }
        }

        try
        {
            var wordMatches = await SqliteDictionaryService.Default.LookupHeadwordsAsync(
                Words.Select(word => word.Text), sourceLanguage, "und");
            var lemmasByWord = wordMatches
                .Where(match => !match.Headword.Contains(' '))
                .GroupBy(match => JsonlDictionaryImporter.Normalize(match.QueryText))
                .ToDictionary(group => group.Key,
                    group => group.Select(match => match.Headword).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray(),
                    StringComparer.Ordinal);
            string[] phraseCandidates = phrases.SelectMany(phrase => PhraseVariants(phrase, lemmasByWord))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var matches = await SqliteDictionaryService.Default.LookupHeadwordsAsync(
                phraseCandidates, sourceLanguage, "und");
            var phraseKeys = matches.Where(IsMultiwordExpression)
                .Select(match => JsonlDictionaryImporter.Normalize(match.QueryText))
                .ToHashSet(StringComparer.Ordinal);
            var occupied = new HashSet<WordToken>();
            foreach (var phrase in phrases)
            {
                if (!PhraseVariants(phrase, lemmasByWord).Any(candidate =>
                        phraseKeys.Contains(JsonlDictionaryImporter.Normalize(candidate))) ||
                    phrase.Words.Any(occupied.Contains)) continue;
                if (SelectionBasket.Any(item => item.CardType == CardType.Phrase &&
                        CardIdentity.Normalize(item.Text) == CardIdentity.Normalize(phrase.Text))) continue;

                SelectionBasket.Add(SelectionItem.FromPhrase(new SelectedPhrase(phrase.Words)));
                foreach (WordToken word in phrase.Words)
                {
                    word.IsInPhraseBasket = true;
                    occupied.Add(word);
                }
            }

            int separableVerbCount = await DetectSeparatedVerbsAsync(sourceLanguage, occupied);
            int found = SelectionBasket.Count(item => item.CardType == CardType.Phrase) + separableVerbCount;
            if (found > 0) ProviderStatus = $"{found} {UiLanguage.Get("Expressions detected automatically")}";
            else ProviderStatus = UiLanguage.Get("No known expressions found");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            ProviderStatus = UiLanguage.Get("Automatic phrase detection unavailable");
        }

        RefreshSelectionState();
    }

    private async Task<int> DetectSeparatedVerbsAsync(string sourceLanguage, HashSet<WordToken> occupied)
    {
        var candidates = new List<(WordToken Verb, WordToken Particle, string Query)>();
        foreach (WordToken particle in Words.Where(word => SeparableParticles.Contains(word.Text,
                     StringComparer.OrdinalIgnoreCase) && IsClauseFinalParticle(word)))
        {
            foreach (WordToken verb in Words.Where(word => word.Index < particle.Index &&
                         particle.Index - word.Index <= 12 && !occupied.Contains(word))
                         .OrderByDescending(word => word.Index))
            {
                if (!AreInSameClause(verb, particle)) continue;
                candidates.Add((verb, particle, particle.Text + verb.Text));
            }
        }
        if (candidates.Count == 0) return 0;

        var matches = await SqliteDictionaryService.Default.LookupHeadwordsAsync(
            candidates.Select(candidate => candidate.Query), sourceLanguage, "und");
        var verbsByQuery = matches.Where(match =>
                match.PartOfSpeech?.Contains("verb", StringComparison.OrdinalIgnoreCase) == true)
            .GroupBy(match => JsonlDictionaryImporter.Normalize(match.QueryText))
            .ToDictionary(group => group.Key, group => group.Select(match => match.Headword).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                StringComparer.Ordinal);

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

    private bool IsOneClause(IReadOnlyList<WordToken> words)
    {
        for (int index = 1; index < words.Count; index++)
        {
            int start = words[index - 1].Start + words[index - 1].Length;
            int end = words[index].Start;
            if (start >= end || start >= ExtractedText.Length) continue;
            string between = ExtractedText[start..Math.Min(end, ExtractedText.Length)];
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
