using Microsoft.Maui.Controls.Shapes;
using VocaLens.Services;
using VocaLens.ViewModels;

namespace VocaLens.Views;

internal sealed class ProgressView : ContentPage
{
    internal ProgressView(ScannerViewModel model) // Shows recorded practice
    {
        Title = UiLanguage.Get("Progress");
        var cards = model.Library;
        var practiced = cards.Count(card => card.ReviewCount > 0);
        var today = cards.Count(card => card.LastReviewedAt?.LocalDateTime.Date == DateTime.Today);
        var accent = Color.FromArgb("#6441CD");
        var rows = new VerticalStackLayout { Padding = 20, Spacing = 14, MaximumWidthRequest = 600 };
        var hero = new VerticalStackLayout { Spacing = 4 };
        hero.Add(new Label { Text = UiLanguage.Get("Cards practiced today"), TextColor = Colors.White, FontSize = 18 });
        hero.Add(new Label { Text = today.ToString(), TextColor = Colors.White, FontSize = 52, FontAttributes = FontAttributes.Bold });
        rows.Add(new Border { Content = hero, BackgroundColor = accent, StrokeThickness = 0, Padding = 24, StrokeShape = new RoundRectangle { CornerRadius = 20 } });
        var stats = new VerticalStackLayout { Spacing = 14 };
        void Metric(string title, int count) // Shows a library total
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            row.Add(new Label { Text = UiLanguage.Get(title), FontSize = 16, VerticalOptions = LayoutOptions.Center });
            row.Add(new Label { Text = count.ToString(), FontSize = 22, FontAttributes = FontAttributes.Bold }, 1);
            stats.Add(row);
        }
        Metric("Cards in library", cards.Count);
        Metric("Cards practiced", practiced);
        stats.Add(new ProgressBar { Progress = cards.Count == 0 ? 0 : (double)practiced /cards.Count, ProgressColor = accent });
        Metric("Total reviews", cards.Sum(card => card.ReviewCount));
        var panel = new Border { Content = stats, Padding = 22, StrokeShape = new RoundRectangle { CornerRadius = 18 }, Stroke = Color.FromArgb("#BEAEDF") };
        panel.SetAppThemeColor(BackgroundColorProperty, Colors.White, Color.FromArgb("#30283C"));
        rows.Add(panel);
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#F6F3FF"), Color.FromArgb("#191522"));
        Content = new ScrollView { Content = rows };
        PageHeader.Attach(this, model);
    }
}
