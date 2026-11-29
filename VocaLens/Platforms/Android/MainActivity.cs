using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace VocaLens
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        private const int PickImageRequest = 4911;
        private TaskCompletionSource<Android.Net.Uri?>? pendingPhoto;

        internal async Task<(Stream Content, string Name)?> PickPhoto() // Opens the system image chooser
        {
            if (pendingPhoto != null) return null;
            var result = new TaskCompletionSource<Android.Net.Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
            pendingPhoto = result;
            try
            {
                using var intent = new Intent(Intent.ActionOpenDocument);
                intent.AddCategory(Intent.CategoryOpenable);
                intent.SetType("image/*");
                StartActivityForResult(intent, PickImageRequest);
                var uri = await result.Task;
                if (uri == null) return null;
                using var cursor = ContentResolver!.Query(uri, new[] { "_display_name" }, null, null, null);
                var name = cursor?.MoveToFirst() == true ? Path.GetFileName(cursor.GetString(0)) : null;
                var image = ContentResolver!.OpenInputStream(uri);
                if (image == null) return null;
                return (image, Path.GetFileNameWithoutExtension(name) ?? "Photo");
            }
            finally { pendingPhoto = null; }
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data) // Receives the selected photo
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode == PickImageRequest) pendingPhoto?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
        }
    }
}
