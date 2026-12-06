# VocaLens 1.0.14

VocaLens turns text from photos or manual input into vocabulary cards. Save words and phrases in folders and review them later.

## Install and make your first card

1. On Android, open the downloaded APK on your device. On Windows x64, extract the entire ZIP, then run `VocaLens.exe` from the extracted folder.
2. Select your source and target languages in Settings. You can also change the target from the Home toolbar.
3. Use Gallery or Camera to scan text. To type instead, tap `Aa` and use your system keyboard, including its German or Persian layout.
4. Choose Word or Phrase, select text, and tap `+` to add it to the selection. Use the last toolbar button to build the cards and open them.
5. In Cards, open a folder and flip a card to see available details. Tap a linked synonym or antonym for a preview. Confirm to add or open its card in the same folder.

## How card enrichment works

- **Automatic German expression detection** checks OCR text against the bundled Kaikki dictionary. Recognized multiword phrases and separated verbs are added to the selection basket automatically. Review the matches before building cards; unmatched expressions still need manual selection.

- **Text recognition** extracts text from the image. Android includes recognition for Latin text.
- **Kaikki / Wiktionary** supplies the bundled German dictionary. Its database is unpacked on first use and needs additional storage. Downloadable bilingual dictionaries are managed separately in Settings.
- **Card completion** starts with dictionary lookup. With a configured API key and a connection, the app can use the online provider. The Android offline model can translate available text when the pair is supported and its model files are installed.
- **Card fields** show the data available for that entry. A sense may have examples, grammar, synonyms, antonyms, or etymology. Dictionary relationships come from the source entries. The current Google ML Kit offline translation implementation runs on Android.

## Development history

| Stage | What changed |
|---|---|
| Scanning and selection | Camera, Gallery, manual text, and the Word/Phrase selection workflow were brought together on the scanner page. |
| Offline German dictionary | Raw Kaikki data was converted to SQLite. Search indexes inflected forms and resolves them to headwords. For example, `macht` resolves to `machen`, with the scanned form retained in the card source. |
| Card completion | Dictionary lookup, the API-key and connectivity checks, and offline translation were wired into card creation and enrichment of existing cards. |
| Card layout | Meanings and grammar were given stable positions. Verb cards show Präteritum and Partizip II separately, with an expandable conjugation table. |
| Folders and practice | Scan-folder names became readable. Earlier Cards was pinned first. Difficulty and review priority were added to the review workflow. |
| Related words | Synonyms and antonyms that resolve to dictionary entries can open a preview and, after confirmation, a card in the same folder. |
| Interface refinements | The Home toolbar and status message have fixed layout space, the target language is accessible from Home, and manual input uses the system keyboard. |

## Testing and platform notes

- Android emulator checks covered photo scanning, offline German cards, conjugation, folder handling, synonym preview, and removal of the extra umlaut buttons.
- The Windows x64 build was launched on the development machine. Online translation with a live API key, installation on a physical Android phone, and iOS are outside the verified test coverage for this release.
- Building iOS requires a Mac with a compatible Xcode and .NET MAUI setup. A TestFlight build can be installed remotely and is available for testing for up to 90 days.
- Planned work includes matching separated German constructions such as `sich … auf freuen`, improving sense-specific examples, and optional user-approved diagnostic reports.

## Dictionary attribution

German lexical data is drawn from [Kaikki](https://kaikki.org/dictionary/German/) and [English Wiktionary](https://en.wiktionary.org/). The Kaikki source references are included with the bundled data and surfaced in dictionary details when available.
