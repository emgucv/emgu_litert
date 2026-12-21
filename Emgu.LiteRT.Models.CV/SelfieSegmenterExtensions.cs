// Copyright (C) 2004-2026 by EMGU Corporation. All rights reserved.
using System;
using Emgu.CV;
using Emgu.CV.CvEnum;

namespace Emgu.LiteRT.Models;

/// <summary>
/// <see cref="SelfieSegmenter"/> on Emgu CV images
/// </summary>
public static class SelfieSegmenterExtensions
{
    /// <summary>
    /// Find the person in a picture
    /// </summary>
    /// <param name="segmenter">The segmenter</param>
    /// <param name="bgr">An 8-bit BGR image (not changed)</param>
    /// <returns>A new 32-bit float, one channel mask the size of the image: 0 is background, 1 is the person. The picture is
    /// stretched to 256 x 256 for the model (its aspect ratio isn't kept, as in MediaPipe's own selfie segmenter) and the mask
    /// is scaled back up (bilinear).</returns>
    public static Mat SegmentPerson(this SelfieSegmenter segmenter, Mat bgr)
    {
        if (segmenter == null) throw new ArgumentNullException(nameof(segmenter));
        if (bgr == null || bgr.IsEmpty || bgr.Depth != DepthType.Cv8U || bgr.NumberOfChannels != 3)
            throw new ArgumentException("Expected a nonempty 8-bit BGR image.", nameof(bgr));
        const int S = SelfieSegmenter.InputSize;
        using (var small = new Mat())
        using (var rgb = new Mat())
        {
            CvInvoke.Resize(bgr, small, new System.Drawing.Size(S, S), 0, 0, Inter.Linear);
            CvInvoke.CvtColor(small, rgb, ColorConversion.Bgr2Rgb);
            IntPtr pixels = segmenter.InputBuffer.Lock(TensorBufferLockMode.Write);
            try
            {
                using var floats = new Mat(S, S, DepthType.Cv32F, 3, pixels, S * 3 * sizeof(float));
                rgb.ConvertTo(floats, DepthType.Cv32F, 1.0 / 255.0);
            }
            finally { segmenter.InputBuffer.Unlock(); }
        }
        float[] values = segmenter.Run();
        using (var mask = new Mat(S, S, DepthType.Cv32F, 1))
        {
            mask.SetTo(values);
            var full = new Mat();
            CvInvoke.Resize(mask, full, bgr.Size, 0, 0, Inter.Linear);
            return full;
        }
    }
}
