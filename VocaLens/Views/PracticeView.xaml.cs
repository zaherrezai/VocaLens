using VocaLens.ViewModels;

namespace VocaLens.Views;

/// <summary>
/// Practice setup: choose folders and filters, then start practice.
/// When opened from a folder's "Add words", the same filters pick cards to add to that folder.
/// All choices are bound to PracticeViewModel; this file only handles layout and navigation.
/// </summary>
public partial class PracticeView : ContentPage
{
    private readonly IPageFactory pages;
    private readonly PracticeViewModel model;
    private bool widePractice;

    internal PracticeView(IPageFactory pages, PracticeViewModel model)
    {
        this.pages = pages;
        this.model = model;
        InitializeComponent();
        BindingContext = model;
        PageHeader.Attach(this, pages);
        if (model.AddToFolderTitle is { } title) Title = title;
    }

    // On wide Windows windows the word types and difficulty move to a second column.
    private void ResizePractice(object? sender, EventArgs e)
    {
        if (PracticeRatings == null || PracticeSecondary == null) return;
        bool wide = OperatingSystem.IsWindows() && PracticeLayout.Width >= 805;
        if (wide == widePractice) return;
        widePractice = wide;
        if (wide) PracticeLayout.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        var oldPanel = wide ? PracticePrimary : PracticeSecondary;
        var newPanel = wide ? PracticeSecondary : PracticePrimary;
        foreach (var panel in new[] { PracticeTypes, PracticeRatings })
        {
            oldPanel.Remove(panel);
            newPanel.Add(panel);
        }
        PracticeSecondary.IsVisible = wide;
        if (!wide) PracticeLayout.ColumnDefinitions.RemoveAt(1);
    }

    /// <summary>Cycles a label button between any, must have (+) and must not have (−).</summary>
    private void ToggleLabel(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: LabelChoice label }) model.CycleLabel(label);
    }

    /// <summary>Opens or closes the subfolders of a folder row.</summary>
    private void ToggleFolder(object? sender, EventArgs e)
    {
        if (sender is Button { CommandParameter: FolderChoice folder }) model.ToggleExpanded(folder);
    }

    /// <summary>Clears practice filters.</summary>
    private void Reset(object? sender, EventArgs e) => model.Reset();

    /// <summary>Starts practice, or opens the checklist in "add words" mode.</summary>
    private async void Begin(object? sender, EventArgs e)
    {
        if (!model.CanStart) return;
        if (model.AddToFolderId is { } folder)
            await Navigation.PushAsync(pages.CreateAddToFolderPage(folder, model.SelectedCards, this));
        else await Navigation.PushAsync(pages.CreatePracticeCardPage(model.SelectedCards));
    }
}
