using System.Reflection;
using System.Runtime.InteropServices;

namespace VocaLens.Services.LocalAi;

/// <summary>
/// Calls into the llama.cpp library that runs the local AI model.
/// The structs below copy the C structs of llama.cpp release b13525 field by field.
/// When the llama.cpp version changes, compare them again with include/llama.h of the new version.
/// </summary>
/// <remarks>
/// This class only holds the native function declarations. The model logic lives in <see cref="LlamaModelRunner"/>.
/// </remarks>
internal static class LlamaNative
{
    /// <summary>The llama.cpp release the structs below were copied from.</summary>
    internal const string Version = "b13525";

    private const string LibraryName = "llama";
    private const string GgmlLibraryName = "ggml";
    private static bool resolverAdded;

    /// <summary>
    /// True when this app build contains the llama library. On iPhone it is only included in device builds,
    /// because llama.cpp offers no build for the iPhone simulator.
    /// </summary>
    internal static bool IsIncluded
    {
        get
        {
#if IOS
            string path = Path.Combine(Foundation.NSBundle.MainBundle.PrivateFrameworksPath!, "llama.framework", "llama");
            return File.Exists(path);
#else
            return true;
#endif
        }
    }

    /// <summary>
    /// Tells .NET where the llama library is. On iPhone it is inside the app as llama.framework.
    /// Call once before the first native call.
    /// </summary>
    internal static void AddLibraryResolver()
    {
        if (resolverAdded) return;
        resolverAdded = true;
        NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), ResolveLibrary);
    }

    private static IntPtr ResolveLibrary(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != LibraryName && name != GgmlLibraryName) return IntPtr.Zero;
#if IOS
        string path = Path.Combine(Foundation.NSBundle.MainBundle.PrivateFrameworksPath!, "llama.framework", "llama");
        return NativeLibrary.Load(path);
#else
        // For tests on a computer: VOCALENS_LLAMA_FOLDER is the folder of a llama.cpp release.
        string? folder = Environment.GetEnvironmentVariable("VOCALENS_LLAMA_FOLDER");
        if (!string.IsNullOrEmpty(folder))
        {
            string fileName = OperatingSystem.IsWindows() ? $"{name}.dll" : $"lib{name}.so";
            return NativeLibrary.Load(Path.Combine(folder, fileName));
        }
        return NativeLibrary.TryLoad(name, assembly, searchPath, out IntPtr handle) ? handle : IntPtr.Zero;
#endif
    }

    /// <summary>Settings for loading a model file (C struct llama_model_params).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ModelParams
    {
        public IntPtr Devices;
        public IntPtr TensorBufferOverrides;
        public int GpuLayerCount;
        public int SplitMode;
        public int LoadMode;
        public int LazyMode;
        public int MainGpu;
        public IntPtr TensorSplit;
        public IntPtr ProgressCallback;
        public IntPtr ProgressCallbackUserData;
        public IntPtr KeyValueOverrides;
        public byte VocabOnly;
        public byte CheckTensors;
        public byte UseExtraBufferTypes;
        public byte NoHost;
        public byte NoAlloc;
        public byte LoadMtp;
    }

    /// <summary>Settings for a working context (C struct llama_context_params).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ContextParams
    {
        public uint ContextSize;
        public uint BatchSize;
        public uint MicroBatchSize;
        public uint MaxSequences;
        public uint RecurrentStateSnapshots;
        public uint MaxOutputs;
        public uint MaxOutputsPerSequence;
        public int ThreadCount;
        public int BatchThreadCount;
        public int ContextType;
        public int RopeScalingType;
        public int PoolingType;
        public int AttentionType;
        public int FlashAttentionType;
        public float RopeFrequencyBase;
        public float RopeFrequencyScale;
        public float YarnExtensionFactor;
        public float YarnAttentionFactor;
        public float YarnBetaFast;
        public float YarnBetaSlow;
        public uint YarnOriginalContext;
        public IntPtr EvalCallback;
        public IntPtr EvalCallbackUserData;
        public int KeyCacheType;
        public int ValueCacheType;
        public UIntPtr MoeCacheSize;
        public float MoeCacheCpuShare;
        public IntPtr AbortCallback;
        public IntPtr AbortCallbackData;
        public byte Embeddings;
        public byte OffloadKqv;
        public byte NoPerformanceTimings;
        public byte OperationOffload;
        public byte SwaFull;
        public byte KvUnified;
        public IntPtr Samplers;
        public UIntPtr SamplerCount;
        public IntPtr OtherContext;
    }

    /// <summary>A group of tokens to process (C struct llama_batch).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Batch
    {
        public int TokenCount;
        public IntPtr Tokens;
        public IntPtr Embeddings;
        public IntPtr Positions;
        public IntPtr SequenceIdCounts;
        public IntPtr SequenceIds;
        public IntPtr Logits;
    }

    /// <summary>Settings for a sampler chain (C struct llama_sampler_chain_params).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct SamplerChainParams
    {
        public byte NoPerformanceTimings;
    }

    [DllImport(LibraryName, EntryPoint = "llama_backend_init")]
    internal static extern void BackendInit();

    /// <summary>
    /// Loads the compute backends that are separate files (Windows and Linux builds of llama.cpp).
    /// Not needed on iPhone, where the backends are inside llama.framework.
    /// </summary>
    [DllImport(GgmlLibraryName, EntryPoint = "ggml_backend_load_all")]
    internal static extern void LoadAllBackends();

    [DllImport(LibraryName, EntryPoint = "llama_model_default_params")]
    internal static extern ModelParams DefaultModelParams();

    [DllImport(LibraryName, EntryPoint = "llama_context_default_params")]
    internal static extern ContextParams DefaultContextParams();

    [DllImport(LibraryName, EntryPoint = "llama_sampler_chain_default_params")]
    internal static extern SamplerChainParams DefaultSamplerChainParams();

    [DllImport(LibraryName, EntryPoint = "llama_model_load_from_file")]
    internal static extern IntPtr LoadModel(byte[] path, ModelParams settings);

    [DllImport(LibraryName, EntryPoint = "llama_model_free")]
    internal static extern void FreeModel(IntPtr model);

    [DllImport(LibraryName, EntryPoint = "llama_init_from_model")]
    internal static extern IntPtr CreateContext(IntPtr model, ContextParams settings);

    [DllImport(LibraryName, EntryPoint = "llama_free")]
    internal static extern void FreeContext(IntPtr context);

    [DllImport(LibraryName, EntryPoint = "llama_n_ctx")]
    internal static extern uint ContextSize(IntPtr context);

    [DllImport(LibraryName, EntryPoint = "llama_get_memory")]
    internal static extern IntPtr GetMemory(IntPtr context);

    [DllImport(LibraryName, EntryPoint = "llama_memory_clear")]
    internal static extern void ClearMemory(IntPtr memory, [MarshalAs(UnmanagedType.U1)] bool clearData);

    [DllImport(LibraryName, EntryPoint = "llama_model_get_vocab")]
    internal static extern IntPtr GetVocab(IntPtr model);

    [DllImport(LibraryName, EntryPoint = "llama_tokenize")]
    internal static extern int Tokenize(IntPtr vocab, byte[] text, int textLength, int[] tokens, int maxTokens,
        [MarshalAs(UnmanagedType.U1)] bool addSpecial, [MarshalAs(UnmanagedType.U1)] bool parseSpecial);

    [DllImport(LibraryName, EntryPoint = "llama_token_to_piece")]
    internal static extern int TokenToPiece(IntPtr vocab, int token, byte[] buffer, int length, int leftStrip,
        [MarshalAs(UnmanagedType.U1)] bool special);

    [DllImport(LibraryName, EntryPoint = "llama_vocab_is_eog")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool IsEndOfGeneration(IntPtr vocab, int token);

    [DllImport(LibraryName, EntryPoint = "llama_batch_get_one")]
    internal static extern Batch GetBatch(IntPtr tokens, int tokenCount);

    [DllImport(LibraryName, EntryPoint = "llama_decode")]
    internal static extern int Decode(IntPtr context, Batch batch);

    [DllImport(LibraryName, EntryPoint = "llama_sampler_chain_init")]
    internal static extern IntPtr CreateSamplerChain(SamplerChainParams settings);

    [DllImport(LibraryName, EntryPoint = "llama_sampler_chain_add")]
    internal static extern void AddToSamplerChain(IntPtr chain, IntPtr sampler);

    [DllImport(LibraryName, EntryPoint = "llama_sampler_init_greedy")]
    internal static extern IntPtr CreateGreedySampler();

    [DllImport(LibraryName, EntryPoint = "llama_sampler_sample")]
    internal static extern int Sample(IntPtr sampler, IntPtr context, int index);

    [DllImport(LibraryName, EntryPoint = "llama_sampler_free")]
    internal static extern void FreeSampler(IntPtr sampler);
}
