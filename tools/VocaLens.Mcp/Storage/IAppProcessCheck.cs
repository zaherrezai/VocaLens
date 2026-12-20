namespace VocaLens.Mcp.Storage;

/// <summary>Tells whether the VocaLens app is running right now.</summary>
internal interface IAppProcessCheck
{
    /// <summary>True when a VocaLens app window is open on this computer.</summary>
    bool IsAppRunning();
}
