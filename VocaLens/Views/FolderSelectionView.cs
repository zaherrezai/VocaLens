using VocaLens.Models;
using VocaLens.Services;
using VocaLens.Services.Storage;
using System.ComponentModel;

namespace VocaLens.Views;

/// <summary>Checklist of cards to add to a folder; opened from the practice filters in "Add words" mode.</summary>
internal sealed class FolderSelectionView : ContentPage
{
    /// <summary>One row of the checklist.</summary>
    private sealed class Choice(Card[] cards) : INotifyPropertyChanged
    {
        internal Card[] Cards { get; } = cards;
        public string Text => Cards[0].DisplayText;
        private bool selected;
        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
            }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    /// <summary>Lets the user pick which of the filtered cards to add to a folder.</summary>
    internal FolderSelectionView(IPageFactory pages, ICardLibrary library, Guid folderId, IReadOnlyList<Card> cards, Page filters)
    {
        string action = UiLanguage.Get("Add");
        Title = $"Add to {library.FindFolder(folderId)?.Name}";
        var choices = cards.GroupBy(CardIdentity.WordKey).Select(group => new Choice(group.ToArray())).ToList();
        var apply = new Button();
        var all = new Button { HorizontalOptions = LayoutOptions.Start, FontSize = 13 };
        int selected = 0;
        void Update() // Updates selection actions
        {
            all.Text = selected == choices.Count && selected > 0 ? UiLanguage.Get("Clear selection") : UiLanguage.Get("Select all");
            apply.Text = $"{action} ({selected})";
            apply.IsEnabled = selected > 0;
        }
        foreach (var choice in choices) choice.PropertyChanged += (_, _) => { selected += choice.Selected ? 1 : -1; Update(); };
        all.Clicked += (_, _) =>
        {
            bool select = selected < choices.Count;
            foreach (var choice in choices) choice.Selected = select;
        };
        Update();
        var list = new CollectionView { ItemsSource = choices };
        list.ItemTemplate = new DataTemplate(() =>
        {
            var check = new CheckBox();
            check.SetBinding(CheckBox.IsCheckedProperty, nameof(Choice.Selected), BindingMode.TwoWay);
            check.SetBinding(SemanticProperties.DescriptionProperty, nameof(Choice.Text));
            var text = new Label { VerticalOptions = LayoutOptions.Center };
            text.SetBinding(Label.TextProperty, nameof(Choice.Text));
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            row.Add(check);
            row.Add(text, 1);
            return row;
        });
        apply.Clicked += async (_, _) =>
        {
            foreach (var choice in choices.Where(choice => choice.Selected))
                foreach (var variant in choice.Cards.GroupBy(card => card.TranslationLanguage, StringComparer.OrdinalIgnoreCase))
                    library.LinkCard(CardIdentity.MostComplete(variant), folderId);
            library.TrySave();
            Navigation.RemovePage(filters);
            await Navigation.PopAsync();
        };
        var layout = new Grid { Padding = 16, MaximumWidthRequest = 720, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        layout.Add(all);
        layout.Add(list, 0, 1);
        layout.Add(apply, 0, 2);
        Content = layout;
        PageHeader.Attach(this, pages);
    }
}
