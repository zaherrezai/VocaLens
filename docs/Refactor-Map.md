# Refactor map

What changes, where, and what has to be checked after each change so nothing breaks.
Status: ✓ done (PR #1) · ○ later.

## 1. Card library and folders ✓

| Change | Where | Check after the change |
| --- | --- | --- |
| Folder tree + one file per card | `Services/Storage/*` | migration of `cards.json`, reload from disk, delete rules |
| `LibraryViewModel` | `ViewModels/LibraryViewModel.cs`, `Views/LibraryView.*` | paste into itself, empty folder, back navigation after delete |
| Folder ids instead of names | `PracticeView`, `FolderSelectionView`, `CardsView`, `ScannerViewModel` | scan folder, related card folder, practice filter |

## 2. Shared services instead of one big view model ✓

`ScannerViewModel` used to do everything: OCR, word selection, card creation, AI settings, online requests,
library saving and the status line. Every page received it. It is split like this:

| New piece | Takes over | Used by | Check after the change |
| --- | --- | --- | --- |
| `IAppStatus` / `AppStatus` | the status line (`ProviderStatus`) and the "busy" flag (`IsEnriching`) | scanner, cards, settings | status text in scanner and card pages, buttons disabled while busy, cancel button |
| `IAiSettings` / `AiSettingsService` | selected provider, model, API key lookup, local settings file | settings page, card completion | provider picker, model entry, saved key, "no API key" message |
| `ICardCompletionService` / `CardCompletionService` | dictionary lookup, local AI, online AI, status per card, retry | scanner, cards page | new cards, red cards, retry after edit, related card, cancel |
| `INavigationService` / `NavigationService` | creating pages with their dependencies | every page and the side navigation | each menu entry, back button, opening cards from library and scanner |

`IDictionaryService` gets the headword lookup that was only reachable through the static
`SqliteDictionaryService.Default`, so the scanner and card completion receive the dictionary through DI.
The static `Default` instances stay only as the single instance that DI hands out, so there are never two copies.

## 3. A view model per page ✓

| Page | View model | Logic moved out of the page | Check after the change |
| --- | --- | --- | --- |
| Scanner | `ScannerViewModel` (smaller) | card creation moves to `CardCompletionService` | XAML bindings in `ScannerView.xaml`, Windows mouse and Android touch selection (`#if` code) |
| Cards | `CardsViewModel` | deck position, flip and review count, favorite, urgent, difficulty, retry, related card | practice mode, library mode, language variants, edit then retry |
| Settings | `SettingsViewModel` | provider, model, last AI response, busy state | bindings in `SettingsView.xaml` |
| Practice | `PracticeFilter` | folder, date, weekday, difficulty and label filters | counts, "add words" mode |
| Progress | – | reads `ICardLibrary` instead of `ScannerViewModel` | totals |

## 4. Names ✓

Simple names that say what the thing is or does. Names stored in JSON files are not changed.

| Old | New | Why |
| --- | --- | --- |
| `CardDraft` | `Card` | it is the saved card, not a draft |
| `ProviderStatus` | `StatusMessage` | it is the status line for everything |
| `IsEnriching` / `CanEnrich` | `IsBusy` / `IsIdle` | "enrich" was unclear |
| `CancelGeminiCommand` | `CancelCommand` | cancels any card request, not only Gemini |
| `GeminiResultJson` | `LastAiResponse` | also used for OpenAI and custom |
| `CardDrafts` | `CardsInProgress` | cards of the current request |
| `CardIdentity.Best` | `CardIdentity.MostComplete` | says how it picks |
| `CardIdentity.Word` / `Variant` | `WordKey` / `WordAndLanguageKey` | they return keys |
| `CardsJson` | removed | not used by any page |

Check after renames: every `{Binding …}` in XAML, every `#if WINDOWS` / `#if ANDROID` block and `Platforms/`,
because the Linux compile check cannot see them.

## 5. Kept static on purpose ○

`UiLanguage`, `VocaTheme`, `ScanLanguages`, `TranslationLanguages`, `OfflineTranslation`, `AppDiagnostics`, `AppUpdates`.
They are app-wide lookups used in 20+ files (`UiLanguage.Get` alone ~290 times). Turning them into injected
services changes almost every file for little gain right now. They are documented and can move to DI later.

## 6. Documentation ✓

Every class and every public or internal method gets a `/// <summary>` that says in one sentence what it does.
