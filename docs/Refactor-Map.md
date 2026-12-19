# Refactor map

What changes, where, and what has to be checked after each change so nothing breaks.
Status: ✓ done · ○ later.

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
| `IAiProviderSettings` / `AiProviderSettings` | selected provider, model, API key lookup, local settings file | settings page, card completion | provider picker, model entry, saved key, "no API key" message |
| `ICardCompletionService` / `CardCompletionService` | dictionary lookup, local AI, online AI, status per card, retry | scanner, cards page | new cards, red cards, retry after edit, related card, cancel |
| `IPageFactory` / `PageFactory` | creating pages with their dependencies | every page and the side navigation | each menu entry, back button, opening cards from library and scanner |

`IDictionaryService` gets the headword lookup that was only reachable through the static
`SqliteDictionaryService.Default`, so the scanner and card completion receive the dictionary through DI.
The static `Default` instances stay only as the single instance that DI hands out, so there are never two copies.

## 3. A view model per page ✓

Every page has its own view model. The page builds controls, shows dialogs and navigates;
the view model holds the state, the texts and the rules.

| Page | View model | Logic moved out of the page | Check after the change |
| --- | --- | --- | --- |
| Scanner | `ScannerViewModel` | card creation (to `CardCompletionService`), target language menu | XAML bindings, target language button, Windows mouse and Android touch selection (`#if` code) |
| Library | `LibraryViewModel` | folders, selection, copy/cut/paste, sort, export, import, difficulty | toolbar, paste into itself, import file |
| Cards | `CardsViewModel` + `CardDetails` | deck position, flip and review, favorite, urgent, difficulty, retry, related card, speech, what the back of a card shows | practice mode, library mode, language variants, verb table, related word chips, pronunciation |
| Card editor | `CardEditViewModel` (`EditField`, `GrammarField`, `ExampleFields`) | all fields, grammar rules per part of speech, inflected forms, save with undo | change title, change part of speech, clear incompatible forms, save failure keeps old values |
| Text input | `TextCardInputViewModel` | typed text, Create button state | empty text, cancel |
| Practice setup | `PracticeViewModel` (`FolderChoice`, `LabelChoice`) + `PracticeFilter` | folder tree, label buttons, date, weekday, difficulty, card count | counts, custom dates, "add words" mode, Reset |
| Add to folder | `FolderSelectionViewModel` (`CardChoice`) | checklist, select all, add | add, select all / clear |
| Progress | `ProgressViewModel` | totals, reviews per day | week / month switch |
| Settings | `SettingsViewModel` with `AppearanceSettingsViewModel`, `LanguageSettingsViewModel`, `DownloadSettingsViewModel`, `OfflineTranslationSettingsViewModel`, `SupportSettingsViewModel` | theme, languages, OCR and dictionary downloads, offline models (Android ML Kit, Windows Ollama), updates, diagnostics, feedback, API key | every section on Windows and Android, downloads with progress, Ollama refresh, language change translates the page |

New shared services for this: `IUserDialogs` (messages and yes/no questions from view models),
`ISpeechService` (reading words aloud), `ILanguagePackageStatus` (what is installed for a language pair).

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

## 5. Static classes ✓

Moved behind an interface and registered in `MauiProgram` (they keep their old class names):
`VocaTheme` (`IVocaTheme`), `ScanLanguages` (`IScanLanguages`), `TranslationLanguages` (`ITranslationLanguages`),
`OfflineTranslation` (`IOfflineTranslation`), `ImageScanner` (`IImageScanner`), `AppDiagnostics` (`IAppDiagnostics`),
`FeedbackEmail` (`IFeedbackEmail`), `AppUpdates` (`IAppUpdates`).
View models get them through the constructor. Unused `ScanLanguages.German` and `ScanLanguages.DirectoryPath` were removed.

`BaseViewModel` is now `abstract`.

Still static, on purpose:

| Class | Why |
|---|---|
| `UiLanguage` | Text lookup used about 275 times in 30 files, also from XAML. Injecting it everywhere makes the code harder to read, not easier. |
| `CardIdentity`, `CardResponse`, `CardGrammar`, `CardDetails` | Pure functions: same input, same output, no saved state. |
| `CardLibraryExtensions` | Extension methods must be static in C#. |
| `LegacyLibraryMigration` | Pure conversion of the old cards.json format. |
| `PageHeader` | Small view helper that gets `IPageFactory` as a parameter. |
| `MauiProgram`, `AndroidImageScanner` | App start-up and an Android-only image helper. |

## 6. Documentation ✓

Every class and every public or internal method gets a `/// <summary>` that says in one sentence what it does.
