# VocaLens architecture

This note describes how the app is split into layers and where data is stored.
It is meant as a map for reading and changing the code.

## Layers

| Layer | Folder | Responsibility |
| --- | --- | --- |
| Models | `Models/` | Plain data: `Card`, `CardFolder`, OCR words and selections. No UI, no file access. |
| Services | `Services/` | Work that is independent of a screen: OCR, dictionary, translation, storage. |
| Storage | `Services/Storage/` | Card library persistence and the folder tree (see below). |
| View models | `ViewModels/` | Screen state and actions. They talk to services through interfaces. |
| Views | `Views/` | Pages and controls. They show dialogs, navigate, and forward user actions to view models. |

Rules of thumb:

- Models and services never reference `ViewModels` or `Views`.
- File access for cards goes only through `ICardLibrary`. Views and view models do not read or write card files.
- New services get an interface and are registered in `MauiProgram.cs`.

## Dependency injection

`MauiProgram.cs` registers the services. The app shell and the scanner page are created by the container:

- `ICardStore` → `FileCardStore` (files on disk)
- `ICardLibrary` → `CardLibrary` (in-memory cards and folder tree)
- `IAppStatus` → `AppStatus` (the shared status line, busy flag and Cancel)
- `IAiProviderSettings` → `AiProviderSettings` (chosen AI provider, model, API keys in secure storage)
- `ICardCompletionService` → `CardCompletionService` (fills cards: dictionary, then AI, then local translation)
- `IDictionaryService` → `SqliteDictionaryService`, plus the dictionary installers
- `ILanguagePackageStatus` → `LanguagePackageStatus` (which dictionary and offline model a language pair has)
- `IUserDialogs` → `UserDialogs` (messages and yes/no questions, so view models do not need a page)
- `ISpeechService` → `SpeechService` (reads words aloud)
- `IPageFactory` → `PageFactory` (creates every page with its view model)
- `ITranslationLanguages` → `TranslationLanguages` (the chosen source and translation language)
- `IOfflineTranslation` → `OfflineTranslation` (which local translator a language pair uses)
- `IVocaTheme` → `VocaTheme` (colors, font and card style)
- `IScanLanguages` → `ScanLanguages` (OCR languages and their downloads)
- `IImageScanner` → `ImageScanner` (reads text from an image with the OCR of the platform)
- `IAppDiagnostics` → `AppDiagnostics` (small local event log for feedback)
- `IFeedbackEmail` → `FeedbackEmail` (opens the mail app)
- `IAppUpdates` → `AppUpdates` (finds and installs new releases)
- `ScannerViewModel` (one instance for the app session), `SettingsViewModel`
- `ScannerView`, `AppShell`

Pages never create other pages with `new`. They ask `IPageFactory`, so a page only gets the services it needs.
Each page has its own view model; the table in `docs/Refactor-Map.md` (section 3) lists them.
The settings view model is split into one view model per section in `ViewModels/Settings/`.

`BaseViewModel` is abstract: every view model inherits from it, nobody creates it directly.

A few helpers stay static on purpose (UI texts and small pure functions); see `docs/Refactor-Map.md`, section 5.

## Card library storage

```
<AppData>/library/
  folders.json        folder tree: id, name, parent id, kind, linked card ids
  cards/<id>.json     one file per card
```

- Folders can contain folders and cards at any depth. The root folder (`CardFolder.RootId`) is not shown as a folder; its cards appear at the top of the library.
- A card is stored once and linked into folders by id. "Copy" adds a link, "Cut" moves the link. Copying a folder copies its tree and links the same cards.
- A card that is in no folder is kept in the root, so nothing becomes invisible.
- Deleting a folder deletes its subfolders. A card is deleted only when it is linked nowhere else.
- Saving rewrites only cards whose content changed, then the folder index.
- A card file that cannot be read is left on disk untouched and its folder links are kept.

### Migration from the old format

Up to version 1.0.14 all cards were in `<AppData>/cards.json` and each card listed its folder names.
On the first start of the new version, `LegacyLibraryMigration` converts it:

- every old folder name becomes a top-level folder (scan folders keep the scan kind);
- cards without a folder, or in "Earlier cards" / "Unfiled", go to the root;
- duplicate card ids get a new id instead of being dropped;
- the old file is renamed to `cards.json.backup` and never deleted.

### Folder export and import

Exported folder files use version 2 and include subfolders. Version 1 files from older app versions can still be imported.
An import always creates a new subfolder in the folder that is open.
