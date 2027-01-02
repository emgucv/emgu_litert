// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Linq;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.Models
{
    /// <summary>
    /// MediaPipe's Selfie Segmenter (square, 256 x 256) on LiteRT's CompiledModel: a 250 KB MobileNetV3-like network that tells, for
    /// every pixel of a picture of a person, how likely it is to be the person (1) and not the background (0). For background blur
    /// or replacement. The input is [1, 256, 256, 3] float32 NHWC, RGB scaled to 0..1; the output [1, 256, 256, 1] float32.
    /// Apache-2.0 (the model card of litert-community/MediaPipe-ImageSegmenter-Selfie-Square). Tuned for one person close to the
    /// camera, a selfie or a video call; a person far away or several people give weaker masks.
    /// </summary>
    public sealed class SelfieSegmenter : IDisposable
    {
        /// <summary>The width and the height of the model's input and of its mask, in pixels: 256.</summary>
        public const int InputSize = 256;

        private readonly Environment _environment;
        private readonly Model _model;
        private readonly CompiledModel _compiled;
        private readonly TensorBuffer[] _inputs, _outputs;
        private bool _disposed;

        /// <summary>
        /// MediaPipe's selfie_segmenter.tflite (249,537 bytes), pinned to the Hugging Face revision of 2026-12-21
        /// </summary>
        public static DownloadableFile ModelFile => new DownloadableFile(
            "https://huggingface.co/litert-community/MediaPipe-ImageSegmenter-Selfie-Square/resolve/051d3732aad8fd018433520029e00ade7463aaea/selfie_segmenter.tflite",
            "SelfieSegmenter",
            "191ac9529ae506ee0beefa6b2c945a172dab9d07d1e802a290a4e4038226658b");

        /// <summary>
        /// Load the model
        /// </summary>
        /// <param name="modelPath">The downloaded <see cref="ModelFile"/></param>
        /// <param name="numThreads">CPU threads</param>
        /// <param name="accelerators">The accelerators to use (the CPU by default)</param>
        public SelfieSegmenter(string modelPath, int numThreads = 2, HwAccelerators accelerators = HwAccelerators.Cpu)
        {
            if (numThreads < 1) throw new ArgumentOutOfRangeException(nameof(numThreads));
            try
            {
                _environment = new Environment();
                _model = new Model(_environment, modelPath);
                var signature = _model.GetSignature(0);
                var input = signature.GetInputTensorType(0);
                var output = signature.GetOutputTensorType(0);
                if (signature.InputCount != 1 || signature.OutputCount != 1 || input.ElementType != ElementType.Float32 ||
                    !input.Dimensions.SequenceEqual(new[] { 1, InputSize, InputSize, 3 }) ||
                    output.ElementType != ElementType.Float32 || !output.Dimensions.SequenceEqual(new[] { 1, InputSize, InputSize, 1 }))
                    throw new ArgumentException("Expected the Selfie Segmenter with a float32 [1,256,256,3] input and a [1,256,256,1] output.", nameof(modelPath));
                using (var options = new Options(accelerators))
                {
                    options.AddCpuOptions(new CpuOptions { NumThreads = numThreads });
                    _compiled = new CompiledModel(_environment, _model, options);
                }
                _inputs = _compiled.CreateInputBuffers();
                _outputs = _compiled.CreateOutputBuffers();
            }
            catch { Dispose(); throw; }
        }

        /// <summary>
        /// The input buffer: 256 x 256 x 3 floats, RGB, 0..1, row by row
        /// </summary>
        public TensorBuffer InputBuffer
        {
            get { CheckActive(); return _inputs[0]; }
        }

        /// <summary>
        /// Run the model on what is in <see cref="InputBuffer"/>
        /// </summary>
        /// <returns>256 x 256 person confidences, 0 (background) to 1 (person), row by row</returns>
        public float[] Run()
        {
            CheckActive();
            _compiled.Run(_inputs, _outputs);
            return _outputs[0].Read<float>();
        }

        private void CheckActive()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SelfieSegmenter));
        }

        /// <summary>Release the input and output buffers, the compiled model, the model and the environment. Does nothing the second time.</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_inputs != null) foreach (var b in _inputs) b?.Dispose();
            if (_outputs != null) foreach (var b in _outputs) b?.Dispose();
            _compiled?.Dispose();
            _model?.Dispose();
            _environment?.Dispose();
        }
    }
}
