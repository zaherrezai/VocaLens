using Android.App;
using Android.Runtime;

namespace VocaLens
{
    /// <summary>Android application class that starts .NET MAUI.</summary>
    [Application]
    public class MainApplication : MauiApplication
    {
        public MainApplication(IntPtr handle, JniHandleOwnership ownership)
            : base(handle, ownership)
        {
        }

        /// <inheritdoc/>
        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }
}
