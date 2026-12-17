using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace VocaLens
{
    /// <summary>Android entry activity; also opens the photo picker and camera.</summary>
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        private const int PickImageRequest = 4911;
        private TaskCompletionSource<Android.Net.Uri?>? pendingPhoto;

        /// <summary>Opens the system image chooser.</summary>
        internal async Task<(Stream Content, string Name)?> PickPhoto()
        {
            if (pendingPhoto != null) return null;
            var result = new TaskCompletionSource<Android.Net.Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
            pendingPhoto = result;
            try
            {
                // ACTION_OPEN_DOCUMENT grants access to the selected URI. Requesting broad media
                // permissions first is unnecessary and can stall the picker on newer Android versions.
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

        private const int CaptureRequest = 4912;
        private TaskCompletionSource<bool>? pendingCapture;

        /// <summary>Receives the camera's original photo.</summary>
        internal async Task<FileResult?> CaptureImage()
        {
            if (pendingCapture != null) return null;
            var folder = Directory.CreateDirectory(Path.Combine(FileSystem.CacheDirectory, "camera"));
            using var file = Java.IO.File.CreateTempFile("Capture-", ".jpg", new Java.IO.File(folder.FullName));
            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(this, PackageName + ".capture", file);
            var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            pendingCapture = result;
            bool received = false;
            try
            {
                using var intent = new Intent(Android.Provider.MediaStore.ActionImageCapture);
                intent.PutExtra(Android.Provider.MediaStore.ExtraOutput, uri);
                intent.ClipData = ClipData.NewRawUri("photo", uri);
                intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
                StartActivityForResult(intent, CaptureRequest);
                if (!await result.Task) return null;
                if (file.Length() == 0) throw new InvalidDataException("The camera returned an empty photo.");
                received = true;
                return new FileResult(file.AbsolutePath);
            }
            finally
            {
                pendingCapture = null;
                RevokeUriPermission(uri, ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
                if (!received) file.Delete();
            }
        }

        /// <summary>Receives the selected photo.</summary>
        protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode == CaptureRequest) pendingCapture?.TrySetResult(resultCode == Result.Ok);
            if (requestCode == PickImageRequest) pendingPhoto?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
        }
    }
}
