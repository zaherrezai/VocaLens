using VocaLens.Services;
using VocaLens.ViewModels;
using System.ComponentModel;

namespace VocaLens.Views;

internal sealed class FolderSelectionView : ContentPage
{
    private sealed class Choice(CardDraft[] cards) : INotifyPropertyChanged
    {
        internal CardDraft[] Cards { get; } = cards;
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

    internal FolderSelectionView(ScannerViewModel model, string folder, List<CardDraft> cards, Page? filters) // Selects folder members
    {
        bool removing = filters == null;
        string action = UiLanguage.Get(removing ? "Remove" : "Add");
        Title = removing ? $"Remove from {folder}" : $"Add to {folder}";
        var choices = cards.GroupBy(CardIdentity.Word).Select(group => new Choice(group.ToArray())).ToList();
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
            {
                if (removing)
                {
                    foreach (var card in choice.Cards) LibraryView.RemoveMembership(card, folder);
                }
                else
                {
                    foreach (var variant in choice.Cards.GroupBy(card => card.TranslationLanguage, StringComparer.OrdinalIgnoreCase))
                    {
                        var card = CardIdentity.Best(variant);
                        if (card.ScanFolders.Count + card.Categories.Count == 0) card.Categories.Add("Earlier cards");
                        if (!PracticeView.FoldersOf(card).Contains(folder, StringComparer.OrdinalIgnoreCase)) card.Categories.Add(folder);
                    }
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
        PageHeader.Attach(this, model);
    }
}

internal sealed class CardBulkSelectionView : ContentPage
{
    private sealed class Choice(CardDraft[] cards) : INotifyPropertyChanged
    {
        internal CardDraft[] Cards { get; } = cards;
        public string Text => CardIdentity.Best(Cards).DisplayText;
        private bool selected;
        public bool Selected
        {
            get => selected;
            set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly ScannerViewModel model;
    private readonly string folder;
    private readonly List<Choice> choices;
    private readonly Button selectAll = new() { HorizontalOptions = LayoutOptions.Start };
    private readonly Button delete = new();
    private readonly Button copy = new();
    private readonly Button move = new();

    internal CardBulkSelectionView(ScannerViewModel model, string folder, IEnumerable<CardDraft> cards)
    {
        this.model = model;
        this.folder = folder;
        Title = UiLanguage.Get("Manage cards");
        choices = cards.GroupBy(CardIdentity.Word).Select(group => new Choice(group.ToArray())).ToList();
        foreach (var choice in choices) choice.PropertyChanged += (_, _) => UpdateActions();
        selectAll.Clicked += (_, _) =>
        {
            bool value = choices.Any(choice => !choice.Selected);
            foreach (var choice in choices) choice.Selected = value;
        };
        delete.Clicked += DeleteSelected;
        copy.Clicked += async (_, _) => await TransferSelectedAsync(false);
        move.Clicked += async (_, _) => await TransferSelectedAsync(true);
        var list = new CollectionView { ItemsSource = choices, ItemTemplate = ChoiceTemplate() };
        var actions = new Grid { ColumnSpacing = 8, ColumnDefinitions =
            { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) } };
        actions.Add(delete); actions.Add(copy, 1); actions.Add(move, 2);
        var layout = new Grid { Padding = 16, MaximumWidthRequest = 720, RowSpacing = 8,
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        layout.Add(selectAll); layout.Add(list, 0, 1); layout.Add(actions, 0, 2);
        Content = layout;
        UpdateActions();
        PageHeader.Attach(this, model);
    }

    private static DataTemplate ChoiceTemplate() => new(() =>
    {
        var check = new CheckBox();
        check.SetBinding(CheckBox.IsCheckedProperty, nameof(Choice.Selected), BindingMode.TwoWay);
        var text = new Label { VerticalOptions = LayoutOptions.Center };
        text.SetBinding(Label.TextProperty, nameof(Choice.Text));
        var row = new Grid { Padding = new Thickness(4, 6), ColumnDefinitions =
            { new(GridLength.Auto), new(GridLength.Star) } };
        row.Add(check); row.Add(text, 1);
        return row;
    });

    private Choice[] Selected() => choices.Where(choice => choice.Selected).ToArray();

    private void UpdateActions()
    {
        int count = choices.Count(choice => choice.Selected);
        selectAll.Text = count == choices.Count && count > 0 ? UiLanguage.Get("Clear selection") : UiLanguage.Get("Select all");
        delete.Text = $"{UiLanguage.Get("Delete")} ({count})";
        copy.Text = $"{UiLanguage.Get("Copy")} ({count})";
        move.Text = $"{UiLanguage.Get("Move")} ({count})";
        delete.IsEnabled = copy.IsEnabled = move.IsEnabled = count > 0;
    }

    private async void DeleteSelected(object? sender, EventArgs e)
    {
        var selected = Selected();
        if (selected.Length == 0 || !await DisplayAlertAsync(UiLanguage.Get("Delete cards"),
            $"{UiLanguage.Get("Delete selected cards permanently?")} ({selected.Length})",
            UiLanguage.Get("Delete"), UiLanguage.Get("Cancel"))) return;
        foreach (var card in selected.SelectMany(choice => choice.Cards).Distinct().ToArray()) model.Library.Remove(card);
        model.SaveLibrary();
        await Navigation.PopAsync();
    }

    private async Task TransferSelectedAsync(bool moving)
    {
        var selected = Selected();
        if (selected.Length == 0) return;
        var destinations = model.FolderNames.Where(name => !name.Equals(folder, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
        string create = UiLanguage.Get("New folder");
        var labels = destinations.Append(create).ToArray();
        string? picked = await DisplayActionSheetAsync(UiLanguage.Get(moving ? "Move to folder" : "Copy to folder"),
            UiLanguage.Get("Cancel"), null, labels);
        if (picked == null || picked == UiLanguage.Get("Cancel")) return;
        string destination;
        if (picked == create)
        {
            destination = (await DisplayPromptAsync(create, UiLanguage.Get("Folder name"), maxLength: 80))?.Trim() ?? "";
            if (destination.Length == 0) return;
            if (!model.AddFolder(destination) && !model.FolderNames.Contains(destination, StringComparer.OrdinalIgnoreCase)) return;
        }
        else destination = picked;

        foreach (var card in selected.SelectMany(choice => choice.Cards).Distinct())
        {
            if (!PracticeView.FoldersOf(card).Contains(destination, StringComparer.OrdinalIgnoreCase))
                card.Categories.Add(destination);
            if (moving) LibraryView.RemoveMembership(card, folder);
        }
        model.SaveLibrary();
        await Navigation.PopAsync();
    }
}

internal sealed class FolderBulkSelectionView : ContentPage
{
    private sealed class Choice(LibraryView.FolderBatch batch) : INotifyPropertyChanged
    {
        internal LibraryView.FolderBatch Batch { get; } = batch;
        public string Text => $"{Batch.Name} ({Batch.Cards.Select(CardIdentity.Word).Distinct().Count()})";
        private bool selected;
        public bool Selected
        {
            get => selected;
            set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    internal FolderBulkSelectionView(ScannerViewModel model, IEnumerable<LibraryView.FolderBatch> batches)
    {
        Title = UiLanguage.Get("Manage folders");
        var choices = batches.Select(batch => new Choice(batch)).ToList();
        var all = new Button { HorizontalOptions = LayoutOptions.Start };
        var delete = new Button();
        void Update()
        {
            int count = choices.Count(choice => choice.Selected);
            all.Text = count == choices.Count && count > 0 ? UiLanguage.Get("Clear selection") : UiLanguage.Get("Select all");
            delete.Text = $"{UiLanguage.Get("Delete folders")} ({count})";
            delete.IsEnabled = count > 0;
        }
        foreach (var choice in choices) choice.PropertyChanged += (_, _) => Update();
        all.Clicked += (_, _) =>
        {
            bool value = choices.Any(choice => !choice.Selected);
            foreach (var choice in choices) choice.Selected = value;
        };
        var list = new CollectionView { ItemsSource = choices, ItemTemplate = new DataTemplate(() =>
        {
            var check = new CheckBox();
            check.SetBinding(CheckBox.IsCheckedProperty, nameof(Choice.Selected), BindingMode.TwoWay);
            var text = new Label { VerticalOptions = LayoutOptions.Center };
            text.SetBinding(Label.TextProperty, nameof(Choice.Text));
            var row = new Grid { Padding = new Thickness(4, 6), ColumnDefinitions =
                { new(GridLength.Auto), new(GridLength.Star) } };
            row.Add(check); row.Add(text, 1); return row;
        }) };
        delete.Clicked += async (_, _) =>
        {
            var selected = choices.Where(choice => choice.Selected).Select(choice => choice.Batch).ToArray();
            var cards = selected.SelectMany(batch => batch.Cards).Distinct().ToArray();
            if (selected.Length == 0 || !await DisplayAlertAsync(UiLanguage.Get("Delete folders"),
                $"{UiLanguage.Get("Delete selected folders and all of their cards?")} {selected.Length} / {cards.Select(CardIdentity.Word).Distinct().Count()}",
                UiLanguage.Get("Delete"), UiLanguage.Get("Cancel"))) return;
            foreach (var card in cards) model.Library.Remove(card);
            model.ForgetFolders(selected.Select(batch => batch.Name));
            await Navigation.PopAsync();
        };
        var layout = new Grid { Padding = 16, MaximumWidthRequest = 720, RowSpacing = 8,
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        layout.Add(all); layout.Add(list, 0, 1); layout.Add(delete, 0, 2);
        Content = layout;
        Update();
        PageHeader.Attach(this, model);
    }
}
