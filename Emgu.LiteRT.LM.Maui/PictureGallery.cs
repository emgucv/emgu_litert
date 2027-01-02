//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;
using System.IO;
using System.Threading.Tasks;

namespace Emgu.LiteRT.LM.Maui;

/// <summary>
/// Adding a picture or a video to the device's own photo collection: Android - MediaStore, in Pictures/&lt;app&gt; or
/// Movies/&lt;app&gt; (no permission needed to add one's own from Android 10); iOS and Mac Catalyst - the Photos library
/// through PhotoKit, add-only access (NSPhotoLibraryAddUsageDescription; the system asks the first time); Windows - the
/// Pictures folder (videos: the Videos folder).
/// </summary>
public static class PictureGallery
{
    /// <summary>The folder's name in the gallery (Pictures/&lt;name&gt;, Movies/&lt;name&gt;); the app's name by default.</summary>
    public static string FolderName { get; set; } = AppInfo.Current?.Name ?? "Pictures";

    /// <summary>
    /// Whether a file picker's or saver's failure was the user cancelling: the Windows file picker reports cancelling as a
    /// plain exception, "Operation cancelled or Path doesn't exist.", not an OperationCanceledException (Apple and Android do use that).
    /// </summary>
    /// <param name="exception">The result's exception, or null</param>
    /// <returns>True when the user cancelled; false for any other failure, and for null</returns>
    public static bool SaveWasCancelled(Exception exception)
    {
        return exception is OperationCanceledException
            || (exception != null && exception.Message.StartsWith("Operation cancelled", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What the destination is called in the app's buttons.</summary>
    public static string DestinationName =>
#if ANDROID
        "gallery";
#elif WINDOWS
        "Pictures folder";
#else
        "Photos";
#endif

#if ANDROID
    /// <summary>Add a video file to the gallery (Movies/&lt;app&gt;); returns a short description of where it went.</summary>
    /// <param name="path">The video file to add</param>
    /// <param name="fileName">The name it gets in the gallery</param>
    /// <returns>Where it went, in words for the user ("Saved to the gallery ...")</returns>
    public static Task<string> SaveVideoAsync(string path, string fileName) => Task.Run(() =>
    {
        Android.Content.ContentResolver resolver = Android.App.Application.Context.ContentResolver;
        var values = new Android.Content.ContentValues();
        values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, "video/mp4");
        values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, "Movies/" + FolderName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 1);
        Android.Net.Uri uri = resolver.Insert(Android.Provider.MediaStore.Video.Media.ExternalContentUri, values)
            ?? throw new IOException("The gallery wouldn't take the video.");
        try
        {
            using (Stream output = resolver.OpenOutputStream(uri) ?? throw new IOException("The gallery wouldn't take the video."))
            using (Stream input = File.OpenRead(path))
                input.CopyTo(output);
            values.Clear();
            values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, values, null, null);
        }
        catch
        {
            resolver.Delete(uri, null, null);
            throw;
        }
        return "Saved to the gallery (Movies/" + FolderName + ")";
    });

    /// <summary>Add a JPEG file to the gallery (Pictures/&lt;app&gt;) without reading it into memory; returns a short description of where it went.</summary>
    /// <param name="path">The JPEG file to add</param>
    /// <param name="fileName">The name it gets in the gallery</param>
    /// <returns>Where it went, in words for the user ("Saved to the gallery ...")</returns>
    public static Task<string> SavePhotoAsync(string path, string fileName) => Task.Run(() =>
    {
        Android.Content.ContentResolver resolver = Android.App.Application.Context.ContentResolver;
        var values = new Android.Content.ContentValues();
        values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, "image/jpeg");
        values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, "Pictures/" + FolderName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 1);
        Android.Net.Uri uri = resolver.Insert(Android.Provider.MediaStore.Images.Media.ExternalContentUri, values)
            ?? throw new IOException("The gallery wouldn't take the photo.");
        try
        {
            using (Stream output = resolver.OpenOutputStream(uri) ?? throw new IOException("The gallery wouldn't take the photo."))
            using (Stream input = File.OpenRead(path))
                input.CopyTo(output);
            values.Clear();
            values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, values, null, null);
        }
        catch
        {
            resolver.Delete(uri, null, null);
            throw;
        }
        return "Saved to the gallery (Pictures/" + FolderName + ")";
    });
#elif IOS || MACCATALYST
    /// <summary>Add a video file to Photos; returns a short description of where it went.</summary>
    /// <param name="path">The video file to add</param>
    /// <param name="fileName">Not used: Photos names it</param>
    /// <returns>Where it went, in words for the user ("Saved to Photos")</returns>
    public static Task<string> SaveVideoAsync(string path, string fileName) => AddFileAsync(path, video: true);

    /// <summary>Add a JPEG file to Photos without reading it into memory; returns a short description of where it went.</summary>
    /// <param name="path">The JPEG file to add</param>
    /// <param name="fileName">Not used: Photos names it</param>
    /// <returns>Where it went, in words for the user ("Saved to Photos")</returns>
    public static Task<string> SavePhotoAsync(string path, string fileName) => AddFileAsync(path, video: false);

    private static async Task<string> AddFileAsync(string path, bool video)
    {
        Photos.PHAuthorizationStatus status = await Photos.PHPhotoLibrary.RequestAuthorizationAsync(Photos.PHAccessLevel.AddOnly);
        if (status != Photos.PHAuthorizationStatus.Authorized && status != Photos.PHAuthorizationStatus.Limited)
            throw new UnauthorizedAccessException("Photos access is off. Allow adding photos to this app in the system settings.");
        var url = Foundation.NSUrl.FromFilename(path);
        var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Photos.PHPhotoLibrary.SharedPhotoLibrary.PerformChanges(
            () => { if (video) Photos.PHAssetChangeRequest.FromVideo(url); else Photos.PHAssetChangeRequest.FromImage(url); },
            (success, error) =>
            {
                if (success) changed.TrySetResult(true);
                else changed.TrySetException(new IOException(error?.LocalizedDescription ?? (video ? "Photos wouldn't take the video." : "Photos wouldn't take the photo.")));
            });
        await changed.Task;
        return "Saved to Photos";
    }
#elif WINDOWS
    /// <summary>Copy a video file to the Videos folder (Videos\&lt;app&gt;); returns where it went.</summary>
    /// <param name="path">The video file to copy</param>
    /// <param name="fileName">The name of the copy (one already there is replaced)</param>
    /// <returns>Where it went, in words for the user ("Saved to " and the copy's path)</returns>
    public static Task<string> SaveVideoAsync(string path, string fileName) =>
        Task.Run(() => CopyInto(Environment.SpecialFolder.MyVideos, path, fileName));

    /// <summary>Copy a JPEG file to the Pictures folder (Pictures\&lt;app&gt;); returns where it went.</summary>
    /// <param name="path">The JPEG file to copy</param>
    /// <param name="fileName">The name of the copy (one already there is replaced)</param>
    /// <returns>Where it went, in words for the user ("Saved to " and the copy's path)</returns>
    public static Task<string> SavePhotoAsync(string path, string fileName) =>
        Task.Run(() => CopyInto(Environment.SpecialFolder.MyPictures, path, fileName));

    private static string CopyInto(Environment.SpecialFolder library, string path, string fileName)
    {
        string folder = Path.Combine(Environment.GetFolderPath(library), FolderName);
        Directory.CreateDirectory(folder);
        string destination = Path.Combine(folder, fileName);
        File.Copy(path, destination, true);
        return "Saved to " + destination;
    }
#endif

    private static string ImageMediaType(string fileName) =>
        fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ? "image/jpeg" : "image/png";

    /// <summary>Add the picture to the gallery; returns a short description of where it went. Call on the UI thread.</summary>
    /// <param name="png">The picture's bytes (PNG, or JPEG by the file name)</param>
    /// <param name="fileName">The file name it is saved under</param>
    /// <returns>Where it went, in words for the user (e.g. "Saved to Photos")</returns>
    public static async Task<string> SaveAsync(byte[] png, string fileName)
    {
#if ANDROID
        await Task.CompletedTask;
        Android.Content.ContentResolver resolver = Android.App.Application.Context.ContentResolver;
        var values = new Android.Content.ContentValues();
        values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, ImageMediaType(fileName));
        values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, "Pictures/" + FolderName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 1);
        Android.Net.Uri uri = resolver.Insert(Android.Provider.MediaStore.Images.Media.ExternalContentUri, values)
            ?? throw new IOException("The gallery wouldn't take the picture.");
        try
        {
            using (Stream output = resolver.OpenOutputStream(uri) ?? throw new IOException("The gallery wouldn't take the picture."))
                output.Write(png, 0, png.Length);
            values.Clear();
            values.Put(Android.Provider.MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, values, null, null);
        }
        catch
        {
            resolver.Delete(uri, null, null);
            throw;
        }
        return "Saved to the gallery (Pictures/" + FolderName + ")";
#elif IOS || MACCATALYST
        Photos.PHAuthorizationStatus status = await Photos.PHPhotoLibrary.RequestAuthorizationAsync(Photos.PHAccessLevel.AddOnly);
        if (status != Photos.PHAuthorizationStatus.Authorized && status != Photos.PHAuthorizationStatus.Limited)
            throw new UnauthorizedAccessException("Photos access is off. Allow adding photos to this app in the system settings.");
        using var data = Foundation.NSData.FromArray(png);
        using UIKit.UIImage image = UIKit.UIImage.LoadFromData(data) ?? throw new IOException("The picture couldn't be read.");
        var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Photos.PHPhotoLibrary.SharedPhotoLibrary.PerformChanges(
            () => Photos.PHAssetChangeRequest.FromImage(image),
            (success, error) =>
            {
                if (success) changed.TrySetResult(true);
                else changed.TrySetException(new IOException(error?.LocalizedDescription ?? "Photos wouldn't take the picture."));
            });
        await changed.Task;
        return "Saved to Photos";
#else
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), FolderName);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, fileName);
        await File.WriteAllBytesAsync(path, png);
        return "Saved to " + path;
#endif
    }
}
