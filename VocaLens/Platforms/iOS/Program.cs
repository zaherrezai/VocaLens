using ObjCRuntime;
using UIKit;

namespace VocaLens
{
    /// <summary>Platform entry point from the .NET MAUI template.</summary>
    public class Program
    {
        /// <summary>Name of the file that keeps the last crash message (in the app's Documents folder).</summary>
        public const string CrashFileName = "last-crash.txt";

        // This is the main entry point of the application.
        static void Main(string[] args)
        {
            // Save the error text before the app closes, so a crash at start-up can be read later.
            Runtime.MarshalManagedException += OnManagedExceptionMarshaled;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            // if you want to use a different Application Delegate class from "AppDelegate"
            // you can specify it here.
            UIApplication.Main(args, null, typeof(AppDelegate));
        }

        /// <summary>Called when a .NET error is passed on to iOS code (this ends the app).</summary>
        private static void OnManagedExceptionMarshaled(object sender, MarshalManagedExceptionEventArgs e)
        {
            SaveCrash(e.Exception);
        }

        /// <summary>Called when a .NET error is not caught anywhere.</summary>
        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception exception)
                SaveCrash(exception);
        }

        /// <summary>Writes the error to the console and to a file in the Documents folder.</summary>
        private static void SaveCrash(Exception exception)
        {
            string text = DateTime.Now.ToString("u") + Environment.NewLine + exception;
            Console.Error.WriteLine("VOCALENS CRASH: " + text);
            try
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                File.WriteAllText(Path.Combine(folder, CrashFileName), text);
            }
            catch (Exception)
            {
                // Nothing more can be done while the app is closing.
            }
        }
    }
}
