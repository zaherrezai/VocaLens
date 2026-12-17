using Microsoft.Maui.Controls.Internals;

namespace VocaLens.Views;

/// <summary>Compact toolbar button with an icon, and a caption on Windows.</summary>
public sealed class ToolbarCommand : Button
{
    public ToolbarCommand()
    {
        bool desktop = OperatingSystem.IsWindows();
        HeightRequest = MinimumHeightRequest = 43;
        MinimumWidthRequest = desktop ? 40 : 42;
        WidthRequest = desktop ? -1 : 42;
        Padding = desktop ? new Thickness(9, 0) : new Thickness(7, 0);
        CornerRadius = 8;
        BorderWidth = 0;
        BackgroundColor = Colors.Transparent;
        ContentLayout = new ButtonContentLayout(ButtonContentLayout.ImagePosition.Left, desktop ? 7 : 0);
        FontSize = 12;
        SetDynamicResource(FontFamilyProperty, "ThemeFont");
        SetDynamicResource(TextColorProperty, "ThemeText");

        var states = new VisualStateGroup { Name = "CommonStates" };
        states.States.Add(new VisualState { Name = "Normal" });
        states.States.Add(new VisualState { Name = "PointerOver", Setters =
            { new Setter { Property = BackgroundColorProperty, Value = new DynamicResource("ThemeSoft") } } });
        states.States.Add(new VisualState { Name = "Pressed", Setters =
            { new Setter { Property = BackgroundColorProperty, Value = new DynamicResource("ThemeRaised") } } });
        states.States.Add(new VisualState { Name = "Disabled", Setters =
            { new Setter { Property = OpacityProperty, Value = 0.4 } } });
        VisualStateManager.SetVisualStateGroups(this, new VisualStateGroupList { states });
    }

    public string CaptionResource
    {
        set
        {
            SetDynamicResource(SemanticProperties.DescriptionProperty, value);
            SetDynamicResource(ToolTipProperties.TextProperty, value);
            if (OperatingSystem.IsWindows()) SetDynamicResource(TextProperty, value);
        }
    }

    /// <summary>Sets the tooltip, screen-reader text and (on Windows) the caption.</summary>
    internal void UpdateCaption(string text)
    {
        SemanticProperties.SetDescription(this, text);
        ToolTipProperties.SetText(this, text);
        if (OperatingSystem.IsWindows()) Text = text;
    }

    /// <summary>Changes the icon to the theme icon with this name.</summary>
    internal void UpdateIcon(string name) => SetDynamicResource(ImageSourceProperty, $"V9Icon_{name}");
}
