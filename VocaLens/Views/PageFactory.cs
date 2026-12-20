using Microsoft.Extensions.DependencyInjection;
using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Cards;
using VocaLens.Services.Dictionaries;
using VocaLens.Services.Storage;
using VocaLens.ViewModels;
using VocaLens.ViewModels.Settings;

namespace VocaLens.Views;

/// <summary>
/// Creates pages together with the services they need, so pages do not have to pass
/// services to each other. Every "open page X" in the app goes through here.
/// </summary>
internal interface IPageFactory
{
    /// <summary>The library root, or one folder of it.</summary>
    Page CreateLibraryPage(Guid? folderId = null);

    /// <summary>Card viewer for a list of cards, for example cards that were just created.</summary>
    Page CreateCardPage(IEnumerable<Card> cards, Guid? folderId = null);

    /// <summary>Card viewer for a library folder; each position can have several translation-language variants.</summary>
    Page CreateFolderCardPage(Card[][] variants, int startIndex, Guid folderId);

    /// <summary>Card viewer in practice mode; flipping a card counts as a review.</summary>
    Page CreatePracticeCardPage(IEnumerable<Card> cards);

    /// <summary>Practice filters. With <paramref name="addToFolderId"/> the same filters pick cards to add to that folder.</summary>
    Page CreatePracticeSetupPage(Guid? folderId, Guid? addToFolderId = null);

    /// <summary>Checklist page that adds the chosen cards to a folder, then closes itself and <paramref name="filterPage"/>.</summary>
    Page CreateAddToFolderPage(Guid folderId, IReadOnlyList<Card> cards, Page filterPage);

    Page CreateProgressPage();

    Page CreateSettingsPage();

    /// <summary>A read-only card sample for the appearance settings.</summary>
    View CreateCardPreview(ContentPage owner, IEnumerable<Card> cards);
}

/// <inheritdoc cref="IPageFactory"/>
internal sealed class PageFactory(IServiceProvider services) : IPageFactory
{
    private ICardLibrary Library => services.GetRequiredService<ICardLibrary>();

    /// <inheritdoc/>
    public Page CreateLibraryPage(Guid? folderId = null) =>
        new LibraryView(this, new LibraryViewModel(Library, folderId ?? CardFolder.RootId));

    /// <inheritdoc/>
    public Page CreateCardPage(IEnumerable<Card> cards, Guid? folderId = null) =>
        new CardsView(this, CardsModel(cards, CardsMode.Browse, folderId));

    /// <inheritdoc/>
    public Page CreateFolderCardPage(Card[][] variants, int startIndex, Guid folderId) =>
        new CardsView(this, CardsModel(variants.Select(CardIdentity.MostComplete), CardsMode.Browse, folderId, startIndex, variants));

    /// <inheritdoc/>
    public Page CreatePracticeCardPage(IEnumerable<Card> cards) => new CardsView(this, CardsModel(cards, CardsMode.Practice));

    /// <inheritdoc/>
    public Page CreatePracticeSetupPage(Guid? folderId, Guid? addToFolderId = null) =>
        new PracticeView(this, new PracticeViewModel(Library, folderId, addToFolderId));

    /// <inheritdoc/>
    public Page CreateAddToFolderPage(Guid folderId, IReadOnlyList<Card> cards, Page filterPage) =>
        new FolderSelectionView(this, new FolderSelectionViewModel(Library, folderId, cards), filterPage);

    /// <inheritdoc/>
    public Page CreateProgressPage() => new ProgressView(this, new ProgressViewModel(Library));

    /// <inheritdoc/>
    public Page CreateSettingsPage() => new SettingsView(this, services.GetRequiredService<SettingsViewModel>());

    /// <inheritdoc/>
    public View CreateCardPreview(ContentPage owner, IEnumerable<Card> cards) =>
        CardsView.CreateAppearancePreview(this, owner, CardsModel(cards, CardsMode.Preview));

    private CardsViewModel CardsModel(IEnumerable<Card> cards, CardsMode mode, Guid? folderId = null,
        int startIndex = 0, Card[][]? variants = null) =>
        new(Library, services.GetRequiredService<IAppStatus>(), services.GetRequiredService<ICardCompletionService>(),
            services.GetRequiredService<ICardAiQueue>(), services.GetRequiredService<IDictionaryService>(), services.GetRequiredService<ISpeechService>(),
            cards, mode, folderId, startIndex, variants);
}
