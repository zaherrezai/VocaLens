using System.ComponentModel;

namespace VocaLens.Services;

/// <summary>
/// The status line shown on the scanner and card pages, and whether a card request is running.
/// Only one card request runs at a time.
/// </summary>
internal interface IAppStatus : INotifyPropertyChanged
{
    /// <summary>The latest status text, for example "Checking dictionary · Haus".</summary>
    string Message { get; set; }

    /// <summary>True while a card request is running.</summary>
    bool IsBusy { get; }

    /// <summary>Starts a card request. Returns null when another request is already running.</summary>
    CancellationToken? TryStartWork();

    /// <summary>Marks the running card request as finished.</summary>
    void FinishWork();

    /// <summary>Asks the running card request to stop.</summary>
    void CancelWork();
}

/// <inheritdoc cref="IAppStatus"/>
internal sealed class AppStatus : IAppStatus
{
    private string message = string.Empty;
    private CancellationTokenSource? work;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Message
    {
        get => message;
        set
        {
            if (message == value) return;
            message = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Message)));
        }
    }

    /// <inheritdoc/>
    public bool IsBusy => work != null;

    /// <inheritdoc/>
    public CancellationToken? TryStartWork()
    {
        if (work != null) return null;
        work = new CancellationTokenSource();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBusy)));
        return work.Token;
    }

    /// <inheritdoc/>
    public void FinishWork()
    {
        if (work == null) return;
        work.Dispose();
        work = null;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBusy)));
    }

    /// <inheritdoc/>
    public void CancelWork() => work?.Cancel();
}
