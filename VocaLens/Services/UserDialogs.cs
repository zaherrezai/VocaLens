namespace VocaLens.Services;

/// <summary>
/// Shows simple messages and yes/no questions to the user.
/// View models use this instead of calling a page directly, so they do not depend on a page.
/// </summary>
internal interface IUserDialogs
{
    /// <summary>Shows a message with an OK button.</summary>
    Task ShowMessageAsync(string title, string message);

    /// <summary>Asks a yes/no question. Returns true when the user presses <paramref name="accept"/>.</summary>
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
}

/// <inheritdoc cref="IUserDialogs"/>
internal sealed class UserDialogs : IUserDialogs
{
    /// <inheritdoc/>
    public Task ShowMessageAsync(string title, string message) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (TopPage() is { } page) await page.DisplayAlertAsync(title, message, "OK");
        });

    /// <inheritdoc/>
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
            TopPage() is { } page && await page.DisplayAlertAsync(title, message, accept, cancel));

    // The page the user sees now: the newest modal page, or the current page of the shell.
    private static Page? TopPage()
    {
        var root = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (root == null) return null;
        return root.Navigation.ModalStack.LastOrDefault() ?? (root as Shell)?.CurrentPage ?? root;
    }
}
