using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>Checklist of cards to add to a folder; opened from the practice filters in "Add words" mode.</summary>
internal sealed class FolderSelectionView : ContentPage
{
    /// <summary>Builds the checklist. After adding, it closes itself and the filter page <paramref name="filters"/>.</summary>
    internal FolderSelectionView(IPageFactory pages, FolderSelectionViewModel model, Page filters)
    {
        BindingContext = model;
        Title = model.Title;
        var all = new Button { HorizontalOptions = LayoutOptions.Start, FontSize = 13 };
        all.SetBinding(Button.TextProperty, nameof(FolderSelectionViewModel.SelectAllText));
        all.Clicked += (_, _) => model.SelectAllOrNone();
        var apply = new Button();
        apply.SetBinding(Button.TextProperty, nameof(FolderSelectionViewModel.AddText));
        apply.SetBinding(IsEnabledProperty, nameof(FolderSelectionViewModel.CanAdd));
        apply.Clicked += async (_, _) =>
        {
            if (!model.AddSelectedCards())
            {
                await DisplayAlertAsync(Title, UiLanguage.Get("Could not save cards on this device."), "OK");
                return;
            }
            Navigation.RemovePage(filters);
            await Navigation.PopAsync();
        };
        var list = new CollectionView { ItemsSource = model.Choices };
        list.ItemTemplate = new DataTemplate(() =>
        {
            var check = new CheckBox();
            check.SetBinding(CheckBox.IsCheckedProperty, nameof(CardChoice.IsSelected), BindingMode.TwoWay);
            check.SetBinding(SemanticProperties.DescriptionProperty, nameof(CardChoice.Text));
            var text = new Label { VerticalOptions = LayoutOptions.Center };
            text.SetBinding(Label.TextProperty, nameof(CardChoice.Text));
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) } };
            row.Add(check);
            row.Add(text, 1);
            return row;
        });
        var layout = new Grid { Padding = 16, MaximumWidthRequest = 720, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) } };
        layout.Add(all);
        layout.Add(list, 0, 1);
        layout.Add(apply, 0, 2);
        Content = layout;
        PageHeader.Attach(this, pages);
    }
}
