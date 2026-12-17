using VocaLens.Services;

namespace VocaLens.Views;

/// <summary>Five small bars to show and set the difficulty of a card.</summary>
public sealed class DifficultyBar : HorizontalStackLayout
{
    public static readonly BindableProperty RatingProperty = BindableProperty.Create(
        nameof(Rating), typeof(int), typeof(DifficultyBar), 0,
        propertyChanged: (view, _, _) => ((DifficultyBar)view).RefreshIndicators());

    private readonly Button[] inputs = new Button[5];
    private readonly BoxView[] bars = new BoxView[5];
    public event EventHandler<int>? RatingRequested;

    public int Rating
    {
        get => (int)GetValue(RatingProperty);
        set => SetValue(RatingProperty, value);
    }

    public DifficultyBar()
    {
        var choices = UiLanguage.DifficultyChoices();
        VerticalOptions = LayoutOptions.Center;
        FlowDirection = FlowDirection.LeftToRight;
        for (int i = 0; i < inputs.Length; i++)
        {
            int value = i + 1;
            var button = new Button
            {
                Padding = 0, BackgroundColor = Colors.Transparent, BorderWidth = 0, CornerRadius = 0,
                WidthRequest = 24, MinimumWidthRequest = 24, HeightRequest = 42, MinimumHeightRequest = 42
            };
            SemanticProperties.SetDescription(button, $"{UiLanguage.Get("Difficulty")} · {choices[i]}");
            ToolTipProperties.SetText(button, choices[i]);
            button.Clicked += (_, _) => RatingRequested?.Invoke(this, value == Rating ? 0 : value);
            var bar = new BoxView { WidthRequest = 10, HeightRequest = 4, CornerRadius = 2, BackgroundColor = Colors.Transparent,
                HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, InputTransparent = true };
            inputs[i] = button;
            bars[i] = bar;
            var cell = new Grid { Children = { button, bar } };
            Children.Add(cell);
        }
        RefreshIndicators();
    }

    private void RefreshIndicators()
    {
        for (int i = 0; i < bars.Length; i++)
        {
            bool filled = i < Rating;
            bars[i].SetDynamicResource(BoxView.ColorProperty, filled ? "ThemeAccent" : "ThemeBorder");
            SemanticProperties.SetHint(inputs[i], i + 1 == Rating ? UiLanguage.Get("Clear") : "");
        }
    }
}
