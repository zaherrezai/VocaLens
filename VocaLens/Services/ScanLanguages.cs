using System.Security.Cryptography;

namespace VocaLens.Services;

internal sealed record ScanLanguage(string Name, string Code, string Pack, string Digest);

internal static class ScanLanguages
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(2) };
    internal static readonly ScanLanguage[] All =
    [
#if WINDOWS
        new("Українська", "uk", "ukr", "D59E53E2BDED32F4445F124B4B00240FCAC7E8044C003AB822CCB94F0B3DB59B"),
        new("فارسی", "fa", "fas", "DB1C0A91208AFF00D3CF1ED2C1D23F76419AFD5F024688B4F71ADC3F2CE4A505"),
        new("العربية", "ar", "ara", "E3206D3DC87FD50C24A0FB9F01838615911D25168F4E64415244B67D2BB3E729"),
#endif
        new("Türkçe", "tr", "tur", "7393381111E1152420FC4092CB44EEF4237580D21B92BF30D7D221AAD192C6B7"),
        new("Deutsch", "de", "deu", ""),
        new("English", "en", "eng", "7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2"),
        new("Français", "fr", "fra", "CED037562E8C80C13122DECE28DD477D399AF80911A28791A66A63AC1E3445CA"),
        new("Italiano", "it", "ita", "B8F89E1E785118DAC4D51AE042C029A64EDB5C3EE42EF73027A6D412748D8827"),
        new("Español", "es", "spa", "6F2E04D02774A18F01BED44B1111F2CD7F3BA7AC9DC4373CD3F898A40EA6B464")
    ];
    internal static ScanLanguage German => All.First(x => x.Code == "de");
    internal static ScanLanguage Current => All.FirstOrDefault(x => x.Code == Preferences.Default.Get("scan.language", "de")) ?? German;
    internal static string DirectoryPath => Path.Combine(FileSystem.AppDataDirectory, "tessdata");

    internal static bool Available(ScanLanguage language) // Checks offline availability
    {
#if ANDROID
        return true;
#else
        return language.Code == "de" || File.Exists(Path.Combine(DirectoryPath, language.Pack + ".traineddata"));
#endif
    }

    internal static async Task PrepareAsync(ScanLanguage language, bool download) // Installs verified OCR data
    {
#if ANDROID
        await Task.CompletedTask;
#else
        Directory.CreateDirectory(DirectoryPath);
        var name = language.Pack + ".traineddata";
        var path = Path.Combine(DirectoryPath, name);
        if (File.Exists(path) && new FileInfo(path).Length > 0) return;
        byte[] bytes;
        if (language.Code == "de")
        {
            using var input = await FileSystem.OpenAppPackageFileAsync("tessdata/" + name);
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            bytes = buffer.ToArray();
        }
        else
        {
            if (!download) throw new FileNotFoundException("Download the scan language in Settings.");
            const string source = "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/";
            bytes = await Client.GetByteArrayAsync(source + name);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != language.Digest)
                throw new InvalidDataException("Language pack verification failed.");
        }
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllBytesAsync(temp, bytes);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
#endif
    }
}
