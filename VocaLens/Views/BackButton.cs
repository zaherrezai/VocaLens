namespace VocaLens.Views;

public sealed class BackButton : Button
{
    public BackButton() // Returns to the previous page
    {
        Text = "‹ Back";
        HorizontalOptions = LayoutOptions.Start;
        BackgroundColor = Colors.Transparent;
        TextColor = Color.FromArgb("#8666C4");
        HeightRequest = 44;
        SemanticProperties.SetDescription(this, "Back");
        Clicked += async (_, _) => { if (Navigation.NavigationStack.Count > 1) await Navigation.PopAsync(); };
    }
}
