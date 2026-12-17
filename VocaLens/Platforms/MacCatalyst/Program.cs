using ObjCRuntime;
using UIKit;

namespace VocaLens
{
    /// <summary>Platform entry point from the .NET MAUI template.</summary>
    public class Program
    {
        // This is the main entry point of the application.
        static void Main(string[] args)
        {
            // if you want to use a different Application Delegate class from "AppDelegate"
            // you can specify it here.
            UIApplication.Main(args, null, typeof(AppDelegate));
        }
    }
}
