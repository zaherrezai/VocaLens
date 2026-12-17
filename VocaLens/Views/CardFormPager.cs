using VocaLens.Services;

namespace VocaLens.Views;

/// <summary>Pages through verb or noun forms in small groups.</summary>
internal sealed class CardFormPager : VerticalStackLayout
{
    private const int PageSize = 8;
    private readonly Picker section = new();
    private readonly VerticalStackLayout rows = new() { Spacing = 6 };
    private readonly Grid navigation = new() { ColumnDefinitions =
        { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
    private readonly Button previous = new() { Text = "‹", HeightRequest = 36 };
    private readonly Button next = new() { Text = "›", HeightRequest = 36 };
    private readonly Label position = new() { HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly Func<int, View> createRow;
    private (string Title, int[] Indexes)[] groups = [];
    private int page;

    internal CardFormPager(Func<int, View> createRow)
    {
        this.createRow = createRow;
        Spacing = 8;
        SemanticProperties.SetDescription(section, UiLanguage.Get("Inflected forms"));
        SemanticProperties.SetDescription(previous, UiLanguage.Get("Previous page"));
        SemanticProperties.SetDescription(next, UiLanguage.Get("Next page"));
        navigation.Add(previous);
        navigation.Add(position, 1);
        navigation.Add(next, 2);
        Add(section);
        Add(rows);
        Add(navigation);
        section.SelectedIndexChanged += (_, _) => { page = 0; Render(); };
        previous.Clicked += (_, _) => { page--; Render(); };
        next.Clicked += (_, _) => { page++; Render(); };
    }

    /// <summary>Shows the given forms, grouped and paged.</summary>
    internal void SetForms(IEnumerable<(int Index, string Group)> forms)
    {
        string? selected = groups.ElementAtOrDefault(section.SelectedIndex).Title;
        groups = forms.GroupBy(form => form.Group)
            .Select(group => (Title: group.Key, Indexes: group.Select(form => form.Index).ToArray())).ToArray();
        section.ItemsSource = groups.Select(group => $"{UiLanguage.Get(group.Title)} ({group.Indexes.Length})").ToArray();
        section.SelectedIndex = groups.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(groups, group => group.Title == selected));
        section.IsVisible = groups.Length > 1;
        Render();
    }

    private void Render()
    {
        rows.Clear();
        var indexes = groups.ElementAtOrDefault(section.SelectedIndex).Indexes ?? [];
        int pages = Math.Max(1, (indexes.Length + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 0, pages - 1);
        foreach (int index in indexes.Skip(page * PageSize).Take(PageSize)) rows.Add(createRow(index));
        navigation.IsVisible = pages > 1;
        previous.IsEnabled = page > 0;
        next.IsEnabled = page + 1 < pages;
        position.Text = $"{page + 1} / {pages}";
    }
}
