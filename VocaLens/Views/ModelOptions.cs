namespace VocaLens.Views;

/// <summary>A simple list of options that works the same on Windows and Android.</summary>
public sealed class ModelOptions : VerticalStackLayout
{
    private readonly string group = $"model-{Guid.NewGuid():N}";
    private readonly List<RadioButton> options = [];
    private string[] items = [];
    private int selected = -1;
    public event EventHandler? SelectedIndexChanged;

    public string[] ItemsSource
    {
        get => items;
        set
        {
            items = value;
            selected = -1;
            Children.Clear();
            options.Clear();
            for (int i = 0; i < items.Length; i++)
            {
                int index = i;
                var option = new RadioButton
                {
                    Content = items[i], GroupName = group, MinimumHeightRequest = 40,
                    BackgroundColor = Colors.Transparent
                };
                option.SetDynamicResource(RadioButton.TextColorProperty, "ThemeText");
                option.SetDynamicResource(RadioButton.FontFamilyProperty, "ThemeFont");
                option.CheckedChanged += (_, e) =>
                {
                    if (e.Value) SelectedIndex = index;
                };
                options.Add(option);
                Children.Add(option);
            }
        }
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value == selected || value < -1 || value >= options.Count) return;
            int previous = selected;
            selected = value;
            if (previous >= 0) options[previous].IsChecked = false;
            if (selected >= 0) options[selected].IsChecked = true;
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string? SelectedItem => selected >= 0 ? items[selected] : null;
}
