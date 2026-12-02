using System.IO.Compression;
using VocaLens.Services.Dictionaries;

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: KaikkiDictionaryBuilder <input.jsonl.gz> <output.db> <source-language>");
    return 2;
}

await using var file = File.OpenRead(args[0]);
await using Stream input = args[0].EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
    ? new GZipStream(file, CompressionMode.Decompress, leaveOpen: true)
    : file;
await new JsonlDictionaryImporter().ImportJsonLinesAsync(input, Path.GetFullPath(args[1]), args[2], "und");
return 0;
