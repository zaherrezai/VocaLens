using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using VocaLens.Services;
using VocaLens.Services.Storage;

namespace VocaLens.Views;

/// <summary>Practice statistics: totals and reviews per day.</summary>
internal sealed class ProgressView : ContentPage
{
    internal ProgressView(IPageFactory pages, ICardLibrary library)
    {
        Title = UiLanguage.Get("Progress");
        var cards = library.Cards;
        int all = cards.Count;
        int practiced = cards.Count(card => card.ReviewCount > 0);
        int today = cards.Count(card => card.LastReviewedAt?.LocalDateTime.Date == DateTime.Today);
        var rows = new VerticalStackLayout { Padding = new Thickness(14, 12, 14, 20), Spacing = 14, MaximumWidthRequest = 1140 };
        var metrics = new Grid { ColumnSpacing = 7,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
        metrics.Add(Metric("Cards in library", all, all));
        metrics.Add(Metric("Cards practiced", practiced, all), 1);
        metrics.Add(Metric("Cards practiced today", today, all), 2);
        rows.Add(metrics);

        var activity = new VerticalStackLayout { Spacing = 10 };
        var chartTitle = new Label { Text = UiLanguage.Get("Last reviewed by day"), FontSize = 17, FontAttributes = FontAttributes.Bold };
        activity.Add(chartTitle);
        var range = new Picker { ItemsSource = new[] { UiLanguage.Get("Past week"), UiLanguage.Get("Past month") },
            SelectedIndex = 0, HorizontalOptions = LayoutOptions.End };
        SemanticProperties.SetDescription(range, UiLanguage.Get("Last reviewed by day"));
        activity.Add(range);
        DateTime current = DateTime.Today;
        var lastReviewDays = cards.Where(card => card.LastReviewedAt.HasValue)
            .GroupBy(card => card.LastReviewedAt!.Value.LocalDateTime.Date).ToDictionary(group => group.Key, group => group.Count());
        int[] Counts(int days) => Enumerable.Range(1 - days, days)
            .Select(offset => lastReviewDays.GetValueOrDefault(current.AddDays(offset))).ToArray();
        var chart = new GraphicsView { Drawable = new ReviewLine(Counts(7)), HeightRequest = 164 };
        var periods = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        var firstDate = new Label { FontSize = 12 };
        firstDate.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
        var endDate = new Label { Text = current.ToString("d"), FontSize = 12 };
        endDate.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
        periods.Add(firstDate);
        periods.Add(endDate, 1);
        void SetRange()
        {
            int days = range.SelectedIndex == 1 ? 30 : 7;
            var counts = Counts(days);
            chart.Drawable = new ReviewLine(counts);
            chart.Invalidate();
            firstDate.Text = current.AddDays(1 - days).ToString("d");
            SemanticProperties.SetDescription(chart, $"{UiLanguage.Get("Last reviewed by day")}: {string.Join(", ", counts)}");
        }
        range.SelectedIndexChanged += (_, _) => SetRange();
        SetRange();
        activity.Add(chart);
        activity.Add(periods);
        var total = new Label { Text = $"{UiLanguage.Get("Total reviews")} · {cards.Sum(card => card.ReviewCount)}", FontSize = 14 };
        total.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
        activity.Add(total);
        rows.Add(Panel(activity, new Thickness(16)));

        SetDynamicResource(BackgroundColorProperty, "ThemeCanvas");
        Content = new ScrollView { Content = rows };
        PageHeader.Attach(this, pages, showBack: false);
    }

    private static View Metric(string title, int value, int total)
    {
        float fraction = total == 0 ? 0 : (float)value / total;
        double size = OperatingSystem.IsWindows() ? 105 : 63;
        var indicator = new GraphicsView { HeightRequest = size, WidthRequest = size, Drawable = new ReviewRing(fraction) };
        var count = new Label { Text = value.ToString(), FontSize = OperatingSystem.IsWindows() ? 28 : 19,
            FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        count.SetDynamicResource(Label.TextColorProperty, "ThemeAccent");
        var overlay = new Grid { HorizontalOptions = LayoutOptions.Center };
        overlay.Add(indicator);
        overlay.Add(count);
        var label = new Label { Text = UiLanguage.Get(title), FontSize = OperatingSystem.IsWindows() ? 14 : 11,
            HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, MinimumHeightRequest = 38 };
        var rate = new Label { Text = fraction.ToString("P0"), FontSize = 12, HorizontalOptions = LayoutOptions.Center };
        rate.SetDynamicResource(Label.TextColorProperty, "ThemeMuted");
        return Panel(new VerticalStackLayout { Spacing = 5, Children = { label, overlay, rate } }, new Thickness(4, 8));
    }

    private static Border Panel(View content, Thickness padding)
    {
        var panel = new Border { Content = content, Padding = padding, StrokeShape = new RoundRectangle { CornerRadius = 7 } };
        panel.SetDynamicResource(BackgroundColorProperty, "ThemeSurface");
        panel.SetDynamicResource(Border.StrokeProperty, "ThemeLine");
        return panel;
    }

    private static Color ThemeColor(string key) =>
        Application.Current?.Resources[key] as Color ?? Colors.SlateGray;

    /// <summary>Draws the ring chart of practiced cards.</summary>
    private sealed class ReviewRing(float fraction) : IDrawable
    {
        /// <summary>Draws the chart.</summary>
        public void Draw(ICanvas canvas, RectF bounds)
        {
            float diameter = Math.Min(bounds.Width, bounds.Height) - 12;
            if (diameter <= 0) return;
            float x = bounds.Center.X - diameter / 2;
            float y = bounds.Center.Y - diameter / 2;
            canvas.StrokeSize = 5;
            canvas.StrokeColor = ThemeColor("ThemeBorder");
            canvas.DrawEllipse(x, y, diameter, diameter);
            canvas.StrokeColor = ThemeColor("ThemeAccent");
            if (fraction >= 1) canvas.DrawEllipse(x, y, diameter, diameter);
            else if (fraction > 0) canvas.DrawArc(x, y, diameter, diameter, 90, 90 - fraction * 360, true, false);
        }
    }

    /// <summary>Draws the reviews-per-day chart.</summary>
    private sealed class ReviewLine(int[] counts) : IDrawable
    {
        /// <summary>Draws the chart.</summary>
        public void Draw(ICanvas canvas, RectF bounds)
        {
            const float padding = 6;
            float width = Math.Max(0, bounds.Width - 2 * padding);
            float height = Math.Max(0, bounds.Height - 2 * padding);
            int maximum = Math.Max(1, counts.Max());
            canvas.StrokeColor = ThemeColor("ThemeBorder");
            canvas.StrokeSize = 1;
            for (int i = 0; i <= 4; i++)
            {
                float y = padding + (height * i / 4);
                canvas.DrawLine(padding, y, padding + width, y);
            }
            var line = new PathF();
            for (int i = 0; i < counts.Length; i++)
            {
                float x = padding + (width * i / (counts.Length - 1));
                float y = padding + (height * (1 - (float)counts[i] / maximum));
                if (i == 0) line.MoveTo(x, y);
                else line.LineTo(x, y);
            }
            canvas.StrokeColor = ThemeColor("ThemeAccent");
            canvas.StrokeSize = 2;
            canvas.DrawPath(line);
        }
    }
}
