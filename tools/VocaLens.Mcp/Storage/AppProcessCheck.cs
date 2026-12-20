using System.Diagnostics;

namespace VocaLens.Mcp.Storage;

/// <summary>
/// Looks for the VocaLens app process. The app keeps the whole library in memory and writes it
/// back when it saves, so changes made while it is open could be overwritten. Writes are refused then.
/// </summary>
internal sealed class AppProcessCheck : IAppProcessCheck
{
    /// <summary>The process name of the app (VocaLens.exe).</summary>
    private const string AppProcessName = "VocaLens";

    /// <inheritdoc/>
    public bool IsAppRunning()
    {
        Process[] processes = Process.GetProcessesByName(AppProcessName);
        bool running = processes.Length > 0;
        foreach (Process process in processes)
        {
            process.Dispose();
        }
        return running;
    }
}
