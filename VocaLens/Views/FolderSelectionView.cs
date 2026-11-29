using VocaLens.Services;
using VocaLens.ViewModels;
using System.ComponentModel;

namespace VocaLens.Views;

internal sealed class FolderSelectionView : ContentPage
{
    private sealed class Choice(CardDraft card) : INotifyPropertyChanged
    {
        internal CardDraft Card { get; } = card;
        public string Text => Card.DisplayText;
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

    internal FolderSelectionView(ScannerViewModel model, string folder, List<CardDraft> cards, Page? filters) // Selects folder members
    {
        bool removing = filters == null;
        string action = UiLanguage.Get(removing ? "Remove" : "Add");
        Title = removing ? $"Remove from {folder}" : $"Add to {folder}";
        var choices = cards.Select(card => new Choice(card)).ToList();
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
            foreach (var card in choices.Where(choice => choice.Selected).Select(choice => choice.Card))
            {
                if (removing) LibraryView.RemoveMembership(card, folder);
                else
                {
                    if (card.ScanFolders.Count + card.Categories.Count == 0) card.Categories.Add("Earlier cards");
                    if (!PracticeView.FoldersOf(card).Contains(folder, StringComparer.OrdinalIgnoreCase)) card.Categories.Add(folder);
                }
            }
            model.SaveLibrary();
            if (filters != null) Navigation.RemovePage(filters);
            await Navigation.PopAsync();
        };
        var layout = new Grid { Padding = 16, MaximumWidthRequest = 720, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        layout.Add(all);
        layout.Add(list, 0, 1);
        layout.Add(apply, 0, 2);
        Content = layout;
        PageHeader.Attach(this);
    }
}
