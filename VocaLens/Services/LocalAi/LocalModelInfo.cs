namespace VocaLens.Services.LocalAi;

/// <summary>The chat format a model was trained with. Each model family marks the messages with its own special texts.</summary>
internal enum ChatFormat
{
    /// <summary>Cohere models such as Tiny Aya.</summary>
    Cohere,

    /// <summary>ChatML, used by Qwen models.</summary>
    ChatMl
}

/// <summary>One local AI model that the app can download.</summary>
/// <param name="Id">Short id that is saved in the settings, for example "tiny-aya-global".</param>
/// <param name="Name">Name shown to the user.</param>
/// <param name="Profile">Short description shown next to the name.</param>
/// <param name="FileName">Name of the .gguf file on the device.</param>
/// <param name="DownloadUrl">Where the file is downloaded from.</param>
/// <param name="SizeBytes">Exact file size, used to check that the download is complete.</param>
/// <param name="Format">The chat format of the model.</param>
internal sealed record LocalModelInfo(string Id, string Name, string Profile, string FileName, string DownloadUrl,
    long SizeBytes, ChatFormat Format)
{
    /// <summary>The size in gigabytes, for example "2.0 GB".</summary>
    public string SizeText => $"{SizeBytes / 1_000_000_000.0:0.0} GB";
}

/// <summary>The list of local AI models the app offers.</summary>
internal interface ILocalModelCatalog
{
    /// <summary>All models, the recommended one first.</summary>
    IReadOnlyList<LocalModelInfo> Models { get; }
}

/// <summary>
/// The local AI models the app offers. They were tested with German words and Persian meanings:
/// Tiny Aya gave clearly the best Persian. Qwen 0.8B is much smaller and faster, but its Persian is weak.
/// </summary>
internal sealed class LocalModelCatalog : ILocalModelCatalog
{
    /// <inheritdoc/>
    public IReadOnlyList<LocalModelInfo> Models { get; } =
    [
        new LocalModelInfo("tiny-aya-global", "Tiny Aya Global", "Best quality, 70 languages",
            "tiny-aya-global-q4_0.gguf",
            "https://huggingface.co/CohereLabs/tiny-aya-global-GGUF/resolve/main/tiny-aya-global-q4_0.gguf",
            2034490976, ChatFormat.Cohere),
        new LocalModelInfo("qwen3.5-0.8b", "Qwen 3.5 0.8B", "Small and fast, weak Persian",
            "Qwen3.5-0.8B-Q4_K_M.gguf",
            "https://huggingface.co/unsloth/Qwen3.5-0.8B-GGUF/resolve/main/Qwen3.5-0.8B-Q4_K_M.gguf",
            532517120, ChatFormat.ChatMl)
    ];
}
