//----------------------------------------------------------------------------
//  Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System;

namespace Emgu.LiteRT.Util
{
    /// <summary>
    /// Hugging Face settings shared by every model file that is downloaded from huggingface.co. An app that asks its user for a
    /// Hugging Face token (to download a gated model such as MedGemma 2 E4B) sets <see cref="AccessToken"/> once, and every
    /// <see cref="DownloadableFile"/> on huggingface.co sends it, whichever model it belongs to.
    /// </summary>
    public static class HuggingFace
    {
        /// <summary>
        /// The Hugging Face user access token (read access, from huggingface.co/settings/tokens) that downloads of files on
        /// huggingface.co send, or null. A file's own <see cref="DownloadableFile.AccessToken"/> comes first, and the HF_TOKEN
        /// environment variable is used when this is null. It is sent to huggingface.co only (the rules of
        /// <see cref="DownloadableFile.AccessToken"/>), and never written to disk or logged here: an app keeps it in its own secure
        /// storage.
        /// </summary>
        public static String AccessToken { get; set; }

        /// <summary>Whether a url is on huggingface.co (or one of its subdomains).</summary>
        /// <param name="url">The url</param>
        /// <returns>True if <paramref name="url"/> is an absolute huggingface.co (or subdomain) url</returns>
        public static bool IsHuggingFaceUrl(String url)
        {
            Uri uri;
            return url != null && Uri.TryCreate(url, UriKind.Absolute, out uri)
                && (uri.Host == "huggingface.co" || uri.Host.EndsWith(".huggingface.co", StringComparison.OrdinalIgnoreCase));
        }
    }
}
