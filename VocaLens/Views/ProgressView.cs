using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

internal sealed class ProgressView : ContentPage
{
    internal ProgressView(ScannerViewModel model) // Shows recorded practice
    {
        Title = UiLanguage.Get("Progress");
        var cards = model.Library;
        var rows = new VerticalStackLayout { Padding = 20, Spacing = 12, MaximumWidthRequest = 560 };
        void Metric(string title, int count) // Displays a study total
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            row.Add(new Label { Text = UiLanguage.Get(title), FontSize = 17 });
            row.Add(new Label { Text = count.ToString(), FontSize = 20, FontAttributes = FontAttributes.Bold }, 1);
            rows.Add(row);
        }
        Metric("Cards in library", cards.Count);
        Metric("Cards practiced", cards.Count(card => card.ReviewCount > 0));
        Metric("Cards practiced today", cards.Count(card => card.LastReviewedAt?.LocalDateTime.Date == DateTime.Today));
        Metric("Total reviews", cards.Sum(card => card.ReviewCount));
        Content = new ScrollView { Content = rows };
        PageHeader.Attach(this);
    }
}
