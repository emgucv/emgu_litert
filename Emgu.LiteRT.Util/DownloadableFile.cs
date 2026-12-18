//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.       
//----------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Emgu.LiteRT.Util
{
    /// <summary>
    /// This represent a file that can be downloaded from the internet
    /// </summary>
    public class DownloadableFile
    {
        private String _url;
        private String _localSubfolder;
        private String _sha256Hash;
        private String _localFile = null;

        /// <summary>
        /// Create a downloadable file from the url
        /// </summary>
        /// <param name="url">The url where the file can be downloaded from</param>
        /// <param name="localSubfolder">The sub-folder to store the model</param>
        /// <param name="sha256Hash">The SHA256 has for the file.</param>
        public DownloadableFile(String url, String localSubfolder, String sha256Hash = null)
        {
            _url = url;
            _localSubfolder = localSubfolder;
            if (sha256Hash != null)
                _sha256Hash = sha256Hash.ToUpper();
            else
            {
                _sha256Hash = null;
            }
        }

        /// <summary>
        /// An access token for a download that needs one, e.g. a Hugging Face user access token for a gated repository (one whose
        /// terms the account has to accept: MedGemma's, for example); null for none. It is sent as a bearer token
        /// (<c>Authorization: Bearer ...</c>) to the file's own host only, and only over https (a loopback address may use
        /// http, for tests): a redirect to another host, such as the content network a Hugging Face file is served from, is
        /// followed without it. It is never written to disk, logged or put in an error message, and it is not part of the
        /// identity of a download that is resumed, so a partial download continues with another token.
        /// When it is null and the file is on huggingface.co, <see cref="HuggingFace.AccessToken"/> (an app's token for all its models) and then the
        /// HF_TOKEN environment variable (as the Hugging Face tools do) are used. A 401 or 403 answer without one stops the download with a
        /// <see cref="FileDownloadManager.DownloadNotAuthorizedException"/> that says what to do.
        /// </summary>
        public String AccessToken { get; set; }

        /// <summary>
        /// True to leave a file already at <see cref="LocalFile"/> alone while the download runs: it is an older version that still
        /// works (<c>ModelLoadState.UpdateAsync</c>), and it is replaced only when the new file is complete and verified. False
        /// (the default) deletes it first: a file there that doesn't match <see cref="Sha256Hash"/> is taken for a partial
        /// download an older version of the library made straight into the final path.
        /// </summary>
        public bool KeepExistingFile { get; set; }

        /// <summary>
        /// The token a download of this file sends: <see cref="AccessToken"/>, else (for a huggingface.co file)
        /// <see cref="HuggingFace.AccessToken"/>, else the HF_TOKEN environment variable, else null.
        /// </summary>
        public String EffectiveAccessToken
        {
            get
            {
                if (!String.IsNullOrWhiteSpace(AccessToken))
                    return AccessToken.Trim();
                if (HuggingFace.IsHuggingFaceUrl(_url))
                {
                    if (!String.IsNullOrWhiteSpace(HuggingFace.AccessToken))
                        return HuggingFace.AccessToken.Trim();
                    String fromEnvironment = Environment.GetEnvironmentVariable("HF_TOKEN");
                    if (!String.IsNullOrWhiteSpace(fromEnvironment))
                        return fromEnvironment.Trim();
                }
                return null;
            }
        }

        /// <summary>
        /// The url where this file can be downloaded from
        /// </summary>
        public String Url
        {
            get { return _url; }
        }

        /// <summary>The expected SHA-256, or null when no checksum was supplied.</summary>
        public String Sha256Hash { get { return _sha256Hash; } }

        /// <summary>The temporary download, published as LocalFile only after verification.</summary>
        public String PartialFile { get { return LocalFile + ".part"; } }

        /// <summary>Bytes retained from an interrupted download. Does not hash the file.</summary>
        public long PartialDownloadBytes
        {
            get
            {
                try { return File.Exists(PartialFile) ? new FileInfo(PartialFile).Length : 0; }
                catch (IOException) { return 0; }
                catch (UnauthorizedAccessException) { return 0; }
            }
        }

        /// <summary>The total download size recorded by the server, if known.</summary>
        public long? PartialDownloadTotalBytes
        {
            get
            {
                String[] metadata = ReadResumeMetadata();
                long length;
                return metadata != null && long.TryParse(metadata[2], out length) && length > 0 ? (long?)length : null;
            }
        }

        internal String ResumeMetadataFile { get { return PartialFile + ".etag"; } }
        internal String ResumeIdentity { get { return Convert.ToBase64String(Encoding.UTF8.GetBytes(Url ?? "")) + "|" + _sha256Hash; } }

        internal String[] ReadResumeMetadata()
        {
            try
            {
                String[] lines = File.ReadAllLines(ResumeMetadataFile);
                return lines.Length == 3 && lines[0] == ResumeIdentity ? lines : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static String ByteArrayToString(byte[] array)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < array.Length; i++)
            {
                sb.Append($"{array[i]:X2}");
            }
            return sb.ToString();
        }


        /// <summary>
        /// Return true if the local file exist and match the sha256hash (if specified in the constructor).
        /// </summary>
        /// <remarks>
        /// Computing the hash reads the whole file, which takes seconds for a large model, so once a file has matched,
        /// a marker next to it (the local file name plus ".sha256ok") records its size, modification time and hash;
        /// later checks of the unchanged file only compare those. Call it from a background thread when the file may
        /// not have been verified yet.
        /// </remarks>
        public bool IsLocalFileValid
        {
            get
            {
                String localFile = LocalFile;
                if (!File.Exists(localFile))
                    return false;

                FileInfo fi = new FileInfo(localFile);
                if (fi.Length == 0)
                    return false;

                if (_sha256Hash == null || IsVerifiedByMarker(fi))
                {
                    DiscardStalePartial();
                    return true;
                }

                using (SHA256 sha256 = SHA256.Create())
                {
                    try
                    {
                        using (FileStream fileStream = fi.Open(FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            byte[] hashValue = sha256.ComputeHash(fileStream);
                            String hashStr = ByteArrayToString(hashValue);
                            if (hashStr != _sha256Hash)
                                return false;
                        }
                    }
                    catch (IOException e)
                    {
                        Trace.WriteLine($"I/O Exception: {e.Message}");
                        return false;
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Trace.WriteLine($"Access Exception: {e.Message}");
                        return false;
                    }
                }
                WriteVerifiedMarker(fi);
                DiscardStalePartial();
                return true;
            }
        }

        // A partial download left beside a complete file (e.g. a download started before the file was copied in) would
        // show as a paused download: gone once the file is known to be good.
        private void DiscardStalePartial()
        {
            try
            {
                if (!File.Exists(PartialFile))
                    return;
                File.Delete(PartialFile);
                if (File.Exists(ResumeMetadataFile)) File.Delete(ResumeMetadataFile);
                if (File.Exists(PartialFile + ".sha256ok")) File.Delete(PartialFile + ".sha256ok");
            }
            catch (Exception e)
            {
                Trace.WriteLine($"Could not delete {PartialFile}: {e.Message}");
            }
        }

        /// <summary>
        /// True if the local file exists and, when a sha256 hash was given, has already been verified (see
        /// IsLocalFileValid) and not changed since. Cheap: it doesn't read the file, so it can be used on the UI thread,
        /// e.g. to tell whether a model still needs downloading. A file that was downloaded but not verified yet
        /// returns false.
        /// </summary>
        public bool IsLocalFileVerified
        {
            get
            {
                String localFile = LocalFile;
                if (localFile == null || !File.Exists(localFile))
                    return false;
                FileInfo fi = new FileInfo(localFile);
                if (fi.Length == 0)
                    return false;
                return _sha256Hash == null || IsVerifiedByMarker(fi);
            }
        }

        private String MarkerFile
        {
            get { return LocalFile + ".sha256ok"; }
        }

        private String MarkerContent(FileInfo fi)
        {
            return String.Format("{0}|{1}|{2}", fi.Length, fi.LastWriteTimeUtc.Ticks, _sha256Hash);
        }

        private bool IsVerifiedByMarker(FileInfo fi)
        {
            try
            {
                if (!File.Exists(MarkerFile))
                    return false;
                String marker = File.ReadAllText(MarkerFile).Trim();
                if (marker == MarkerContent(fi))
                    return true;
                // A copy that keeps the modification time to the second only (devicectl's copy to an iOS app, many tools): the
                // same size and hash, and the time within a second of the marker's, is the same file.
                String[] parts = marker.Split('|');
                long ticks;
                return parts.Length == 3 && parts[0] == fi.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    && parts[2] == _sha256Hash
                    && long.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ticks)
                    && Math.Abs(fi.LastWriteTimeUtc.Ticks - ticks) < TimeSpan.TicksPerSecond;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void WriteVerifiedMarker(FileInfo fi)
        {
            try
            {
                fi.Refresh();
                File.WriteAllText(MarkerFile, MarkerContent(fi));
            }
            catch (Exception e)
            {
                // Only an optimization: the next check hashes the file again.
                Trace.WriteLine($"Could not write {MarkerFile}: {e.Message}");
            }
        }

        /// <summary>
        /// The local file name
        /// </summary>
        public String LocalFile
        {
            get
            {
                if (_localFile != null)
                    return _localFile;
                else if (Url == null)
                    return null;
                else
                {
                    Uri uri = new Uri(Url);
                    string fileName = System.IO.Path.GetFileName(uri.LocalPath);
                    return GetLocalFileName(fileName);
                }
            }
            set
            {
                _localFile = value;
            }
        }

        /// <summary>
        /// Return the directory where the local file is
        /// </summary>
        public String LocalFolder
        {
            get
            {
                String localFile = LocalFile;
                System.IO.FileInfo fi = new FileInfo(localFile);
                return fi.DirectoryName;
            }
        }

        /// <summary>
        /// The local path to the local file given the file name
        /// </summary>
        /// <param name="fileName">The name of the file</param>
        /// <returns>The local path of the file</returns>
        public String GetLocalFileName(String fileName)
        {
#if  UNITY_EDITOR || UNITY_IOS || UNITY_ANDROID || UNITY_STANDALONE
            return System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, _localSubfolder, fileName);
#else
            return Path.Combine(DataFolder, _localSubfolder, fileName);
#endif
        }

        /// <summary>
        /// The folder downloaded files are kept under (each in its own subfolder): the local application data folder,
        /// except on Mac Catalyst. There that folder is the user's ~/Documents (as on iOS, where Documents is the app's
        /// own sandbox), so macOS asked the user to let the app read their Documents folder. Mac Catalyst uses
        /// ~/Library/Application Support instead (the app's own container when it is sandboxed), which needs no
        /// permission and is where .NET's LocalApplicationData points for a plain macOS app.
        /// </summary>
        public static String DataFolder
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Create("MACCATALYST")))
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
                return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
        }
    }

}
