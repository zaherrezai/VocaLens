using VocaLens.ViewModels;

namespace VocaLens.Views;

internal sealed class FolderSelectionView : ContentPage
{
    private readonly HashSet<CardDraft> selected = [];
    private readonly Button add = new() { Text = "Add (0)", IsEnabled = false };

    internal FolderSelectionView(ScannerViewModel model, string folder, List<CardDraft> cards, Page filters) // Selects filtered cards
    {
        Title = $"Add to {folder}";
        var list = new CollectionView { ItemsSource = cards };
        list.ItemTemplate = new DataTemplate(() =>
        {
            var check = new CheckBox();
            var text = new Label { VerticalOptions = LayoutOptions.Center };
            text.SetBinding(Label.TextProperty, nameof(CardDraft.DisplayText));
            check.BindingContextChanged += (_, _) => check.IsChecked = check.BindingContext is CardDraft card && selected.Contains(card);
            check.CheckedChanged += (_, e) =>
            {
                if (check.BindingContext is not CardDraft card) return;
                if (e.Value) selected.Add(card); else selected.Remove(card);
                add.Text = $"Add ({selected.Count})";
                add.IsEnabled = selected.Count > 0;
            };
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            row.Add(check);
            row.Add(text, 1);
            return row;
        });
        add.Clicked += async (_, _) =>
        {
            foreach (var card in selected)
            {
                if (card.ScanFolders.Count + card.Categories.Count == 0) card.Categories.Add("Earlier cards");
                if (!PracticeView.FoldersOf(card).Contains(folder, StringComparer.OrdinalIgnoreCase)) card.Categories.Add(folder);
            }
            model.SaveLibrary();
            Navigation.RemovePage(filters);
            await Navigation.PopAsync();
        };
        var layout = new Grid { Padding = 16, MaximumWidthRequest = 720, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        layout.Add(new BackButton());
        layout.Add(list, 0, 1);
        layout.Add(add, 0, 2);
        Content = layout;
    }
}
