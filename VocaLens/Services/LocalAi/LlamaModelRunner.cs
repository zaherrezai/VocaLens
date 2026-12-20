using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace VocaLens.Services.LocalAi;

/// <summary>One question for the local model.</summary>
/// <param name="Instructions">The system message: how the model should answer.</param>
/// <param name="Question">The user message: the actual task.</param>
/// <param name="MaxAnswerTokens">The longest answer, in tokens.</param>
internal sealed record LocalModelQuestion(string Instructions, string Question, int MaxAnswerTokens);

/// <summary>Runs a downloaded model file on this device and answers questions with it.</summary>
internal interface ILocalModelRunner
{
    /// <summary>Loads the model file (if it is not loaded yet) and returns the model's answer.</summary>
    /// <param name="modelPath">Full path of the .gguf model file.</param>
    /// <param name="format">The chat format of this model.</param>
    /// <param name="question">The question and the answer limits.</param>
    /// <param name="token">Stops the answer early.</param>
    Task<string> AskAsync(string modelPath, ChatFormat format, LocalModelQuestion question, CancellationToken token);

    /// <summary>Frees the memory of the loaded model, for example before the model file is deleted.</summary>
    Task UnloadAsync();
}

/// <summary>
/// Runs a GGUF model with llama.cpp. The model stays loaded between questions, because loading takes seconds.
/// Only one question runs at a time. All native work runs on a background thread, never on the UI thread.
/// </summary>
internal sealed class LlamaModelRunner : ILocalModelRunner
{
    // Small context: a card prompt and answer need less than 1,000 tokens. A small context saves memory on phones.
    private const uint ContextSize = 2048;
    private const uint BatchSize = 512;

    private readonly SemaphoreSlim oneAtATime = new(1, 1);
    private static bool backendStarted;
    private string? loadedPath;
    private IntPtr model;
    private IntPtr context;
    private IntPtr vocab;

    /// <inheritdoc/>
    public async Task<string> AskAsync(string modelPath, ChatFormat format, LocalModelQuestion question,
        CancellationToken token)
    {
        await oneAtATime.WaitAsync(token);
        try
        {
            return await Task.Run(() =>
            {
                LoadModel(modelPath);
                return Answer(format, question, token);
            }, token);
        }
        finally
        {
            oneAtATime.Release();
        }
    }

    /// <inheritdoc/>
    public async Task UnloadAsync()
    {
        await oneAtATime.WaitAsync();
        try
        {
            await Task.Run(FreeModel);
        }
        finally
        {
            oneAtATime.Release();
        }
    }

    /// <summary>Loads the model file and creates a context, unless this file is already loaded.</summary>
    private void LoadModel(string modelPath)
    {
        if (loadedPath == modelPath && context != IntPtr.Zero) return;
        FreeModel();
        StartBackend();

        var modelSettings = LlamaNative.DefaultModelParams();
        // Run on the CPU. Phone GPUs of older iPhones are not supported well, and the CPU keeps memory use low.
        modelSettings.GpuLayerCount = 0;
        // Do not copy the weights into extra buffers: the memory-mapped file is enough and uses less RAM.
        modelSettings.UseExtraBufferTypes = 0;
        model = LlamaNative.LoadModel(Utf8(modelPath), modelSettings);
        if (model == IntPtr.Zero) throw new InvalidOperationException("The local model file could not be loaded.");

        var contextSettings = LlamaNative.DefaultContextParams();
        contextSettings.ContextSize = ContextSize;
        contextSettings.BatchSize = BatchSize;
        contextSettings.MicroBatchSize = BatchSize;
        int threads = Math.Clamp(Environment.ProcessorCount - 1, 1, 4);
        contextSettings.ThreadCount = threads;
        contextSettings.BatchThreadCount = threads;
        contextSettings.OffloadKqv = 0;
        contextSettings.OperationOffload = 0;
        context = LlamaNative.CreateContext(model, contextSettings);
        if (context == IntPtr.Zero)
        {
            FreeModel();
            throw new InvalidOperationException("The local model could not start.");
        }

        vocab = LlamaNative.GetVocab(model);
        loadedPath = modelPath;
    }

    /// <summary>Starts llama.cpp once per app run.</summary>
    private static void StartBackend()
    {
        if (backendStarted) return;
        LlamaNative.AddLibraryResolver();
#if !IOS
        LlamaNative.LoadAllBackends();
#endif
        LlamaNative.BackendInit();
        backendStarted = true;
    }

    private void FreeModel()
    {
        if (context != IntPtr.Zero) LlamaNative.FreeContext(context);
        if (model != IntPtr.Zero) LlamaNative.FreeModel(model);
        context = IntPtr.Zero;
        model = IntPtr.Zero;
        vocab = IntPtr.Zero;
        loadedPath = null;
    }

    /// <summary>Writes the prompt into the model and reads the answer token by token.</summary>
    private string Answer(ChatFormat format, LocalModelQuestion question, CancellationToken token)
    {
        LlamaNative.ClearMemory(LlamaNative.GetMemory(context), true);

        string prompt = BuildChatPrompt(format, question.Instructions, question.Question);
        string endText = EndOfAnswerText(format);
        int[] promptTokens = Tokenize(prompt);
        int maxPromptTokens = (int)ContextSize - question.MaxAnswerTokens;
        if (promptTokens.Length > maxPromptTokens)
            throw new InvalidOperationException("The text is too long for the local model.");

        IntPtr sampler = CreateSampler();
        var answer = new List<byte>();
        try
        {
            DecodePrompt(promptTokens, token);
            var nextToken = new int[1];
            for (int i = 0; i < question.MaxAnswerTokens; i++)
            {
                token.ThrowIfCancellationRequested();
                int tokenId = LlamaNative.Sample(sampler, context, -1);
                if (LlamaNative.IsEndOfGeneration(vocab, tokenId)) break;
                byte[] piece = TokenText(tokenId);
                if (Encoding.UTF8.GetString(piece) == endText) break;
                answer.AddRange(piece);
                nextToken[0] = tokenId;
                Decode(nextToken);
            }
        }
        finally
        {
            LlamaNative.FreeSampler(sampler);
        }
        // Remove special marker texts such as <|START_RESPONSE|> that are not part of the answer.
        string text = Encoding.UTF8.GetString(answer.ToArray());
        return Regex.Replace(text, @"<\|[A-Za-z_]+\|>", "").Trim();
    }

    /// <summary>Writes the prompt tokens in parts that fit into one batch.</summary>
    private void DecodePrompt(int[] tokens, CancellationToken token)
    {
        for (int start = 0; start < tokens.Length; start += (int)BatchSize)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min((int)BatchSize, tokens.Length - start);
            var part = new int[count];
            Array.Copy(tokens, start, part, 0, count);
            Decode(part);
        }
    }

    /// <summary>Runs the model on some tokens. The array is pinned so llama.cpp can read it.</summary>
    private void Decode(int[] tokens)
    {
        var handle = GCHandle.Alloc(tokens, GCHandleType.Pinned);
        try
        {
            var batch = LlamaNative.GetBatch(handle.AddrOfPinnedObject(), tokens.Length);
            int result = LlamaNative.Decode(context, batch);
            if (result != 0) throw new InvalidOperationException($"The local model stopped with error {result}.");
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>Always picks the most likely next token, so the same question gives the same answer.</summary>
    private static IntPtr CreateSampler()
    {
        IntPtr chain = LlamaNative.CreateSamplerChain(LlamaNative.DefaultSamplerChainParams());
        LlamaNative.AddToSamplerChain(chain, LlamaNative.CreateGreedySampler());
        return chain;
    }

    /// <summary>Puts the two messages into the chat format the model was trained with.</summary>
    private static string BuildChatPrompt(ChatFormat format, string instructions, string question)
    {
        if (format == ChatFormat.Cohere)
        {
            return "<BOS_TOKEN><|START_OF_TURN_TOKEN|><|SYSTEM_TOKEN|>" + instructions + "<|END_OF_TURN_TOKEN|>" +
                "<|START_OF_TURN_TOKEN|><|USER_TOKEN|>" + question + "<|END_OF_TURN_TOKEN|>" +
                "<|START_OF_TURN_TOKEN|><|CHATBOT_TOKEN|><|START_RESPONSE|>";
        }
        // ChatML. The empty think block tells Qwen to answer directly, without a long reasoning text.
        return "<|im_start|>system\n" + instructions + "<|im_end|>\n" +
            "<|im_start|>user\n" + question + "<|im_end|>\n" +
            "<|im_start|>assistant\n<think>\n\n</think>\n\n";
    }

    /// <summary>The special text the model writes when its answer is finished.</summary>
    private static string EndOfAnswerText(ChatFormat format) =>
        format == ChatFormat.Cohere ? "<|END_RESPONSE|>" : "<|im_end|>";

    private int[] Tokenize(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        var tokens = new int[bytes.Length + 16];
        // The chat template already contains the start token, so addSpecial is false.
        int count = LlamaNative.Tokenize(vocab, bytes, bytes.Length, tokens, tokens.Length, false, true);
        if (count < 0)
        {
            tokens = new int[-count];
            count = LlamaNative.Tokenize(vocab, bytes, bytes.Length, tokens, tokens.Length, false, true);
        }
        if (count < 0) throw new InvalidOperationException("The text could not be prepared for the local model.");
        Array.Resize(ref tokens, count);
        return tokens;
    }

    private byte[] TokenText(int tokenId)
    {
        var buffer = new byte[64];
        int length = LlamaNative.TokenToPiece(vocab, tokenId, buffer, buffer.Length, 0, true);
        if (length < 0)
        {
            buffer = new byte[-length];
            length = LlamaNative.TokenToPiece(vocab, tokenId, buffer, buffer.Length, 0, true);
        }
        if (length <= 0) return [];
        Array.Resize(ref buffer, length);
        return buffer;
    }

    /// <summary>UTF-8 bytes with a zero at the end, as C functions expect.</summary>
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    private static IntPtr AllocUtf8(string text, List<IntPtr> texts)
    {
        byte[] bytes = Utf8(text);
        IntPtr pointer = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, pointer, bytes.Length);
        texts.Add(pointer);
        return pointer;
    }
}
