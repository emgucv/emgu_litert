# Building Windows GPU support

Run from the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File platforms/windows/bazel_build_windows_gpu.ps1
```

Since LiteRT-LM v0.19.0 (LiteRT `dcb657e8`) the script is a thin wrapper: the WebGPU
accelerator builds from the pinned sources, unpatched, in the same Bazel invocation as
`liblitert-lm.dll` (`bazel_build_litert.ps1 64 -Gpu`; the LiteRT-LM workspace now downloads
ML Drift itself and uses LiteRT-LM's prebuilt `webgpu_dawn.dll`), and the script collects
the six DLLs and their manifest. Building the accelerator in that invocation matters: it
reads private TFLite C++ members across the DLL boundary, so it must be compiled like the
TFLite objects it is handed (inside `liblitert-lm.dll` for the embedding models). Google's
prebuilt accelerator and `libLiteRt.dll` (`LiteRT-LM/prebuilt/windows_x86_64`) are built
differently, and `litert_lm_embedding_engine_create` on the GPU throws an SEHException with
them. Before v0.19.0 the script staged patched sources under `.tmp/wgpu` and built Dawn with
CMake (see [INVESTIGATION.md](INVESTIGATION.md)); those patches are gone. Source submodules are
not modified.

`-SkipBuild` only collects the bundle from `lib/runtimes/win-x64/native` (after a
`bazel_build_litert.ps1 64 -Gpu`).

## Prerequisites

Windows runtime packages use the ID `Emgu.LiteRT.runtime.windows` without an
`.xnn` suffix. Windows builds no longer generate or read `tflite_with_xnnpack.txt`.
The CMake wrapper also defaults to XNNPACK (`cmake_build_litert.ps1 64`); its
existing `no_xnn` argument remains available as an explicit opt-out.

The ordinary Windows Bazel build now uses `bazel_build_litert.ps1 64`, with no
XNNPACK flags; upstream enables the TFLite default delegate. Use
`bazel_build_litert.ps1 64 -DisableXnn` to pass `tflite_with_xnnpack=false`.
This opt-out also disables LiteRT's built-in CPU accelerator in the pinned source.
The separate GPU build script continues to enable its validated
XNNPACK configuration explicitly.

- Windows x64.
- Git for Windows, including Bash.
- Bazel **7.6.1** or Bazelisk, which selects the workspace's pinned version.
- Python **3.11 or later**, available as `python.exe` or supplied explicitly.
- Visual Studio **2022 or 2026** with Desktop development with C++.
- CMake, on PATH or installed with Visual Studio.
- Windows SDK with x64 `dxcompiler.dll`, `dxil.dll`, and `d3dcompiler_47.dll`.
  SDK **10.0.28000.0** was used for the validated source experiment.
- Network access and space for the source trees, dependency downloads, and native builds.

Initialize `litert` and `LiteRT-LM` at the repository's checked-in pins before
building (v0.20.1, LiteRT `28e1e805`). The manifest records both revisions, and CMake and
`validate_windows_gpu.ps1` reject a bundle built from other ones.

## Output

The default output folder is `.tmp/wgpu/artifacts`:

| File | Purpose |
|---|---|
| `libLiteRt.dll` | Matching LiteRT runtime with XNNPACK CPU support (the same build as the core package) |
| `libLiteRtWebGpuAccelerator.dll` | Source-built GPU accelerator (6.0 MB) |
| `webgpu_dawn.dll` | LiteRT-LM's prebuilt Dawn WebGPU / Direct3D 12 implementation |
| `dxcompiler.dll`, `dxil.dll`, `d3dcompiler_47.dll` | Windows SDK shader compilers |
| `gpu-build.json` | Source revisions, Windows SDK version and output DLL hashes |
| `licenses/*.txt` | LiteRT, ML Drift, Dawn, and DXC source license notices |

The script checks that every DLL is an x64 PE library before copying the bundle.
It exits on a failed download, patch, configuration, compile, or artifact check.
Step logs are under `.tmp/wgpu/logs`; a failure names the relevant log.

Deploy the runtime, accelerator, Dawn, and shader compiler DLLs together beside
the executable. Without `dxcompiler.dll` and `dxil.dll` the GPU engine fails to
create ("DynamicLib.Open: dxcompiler.dll", then "Device could not be created").
An existing compatible `liblitert-lm.dll` and `libGemmaModelConstraintProvider.dll`
from the normal Windows native build are still needed for chat. This script does
not build managed code.

Token sampling runs on the GPU too. Since LiteRT-LM v0.20.1 its WebGPU top-k sampler is
linked into `liblitert-lm.dll` (`//runtime/components:default_static_gpu_samplers`; it
calls the delay-loaded `webgpu_dawn.dll`), and a model on the GPU samples with it by
default. Only when it can't be created does LiteRT-LM log "GPU sampler unavailable.
Falling back to CPU sampling". There is no separate sampler DLL to ship: Google's
prebuilt `libLiteRtTopKWebGpuSampler.dll`, which the v0.18/v0.19 builds left out, is
no longer needed. The C API has no setting to force CPU sampling; LiteRT-LM's command-line tool
has one (`--sampler_backend=cpu`), and with it Gemma 4 E2B decoded as fast as with the GPU sampler
on the RTX 3070 (57.8 against 58.2 tokens/s; [README.windows-tensorrt.md](README.windows-tensorrt.md),
which also compares WebGPU with NVIDIA's TensorRT-RTX backend).

The script's default output is isolated; it does not replace
`lib/runtimes/win-x64/native`. Treat the bundle as the source-build candidate
documented in [INVESTIGATION.md](INVESTIGATION.md). Results for the Windows chat
catalog are in [GPU-MODEL-COMPATIBILITY.md](GPU-MODEL-COMPATIBILITY.md).

## NuGet package

The validated source bundle produces two packages:

- **Emgu.LiteRT.runtime.windows** contains the matching `libLiteRt.dll`, including
  XNNPACK CPU support. It can run CPU inference without the GPU add-on.
- **Emgu.LiteRT.WebGPU.runtime.windows** contains the five GPU DLLs and depends on
  the exact version of the core package. It excludes the core. (The GPU sampler is part
  of `liblitert-lm.dll`, in the LiteRT-LM runtime package.)

Both support Windows x64 desktop and MAUI applications. Their build targets
deploy the core and optional plugins beside the executable and select the paired
core over legacy XNN runtime assets. The ordinary native files in `lib/` are not replaced.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File platforms/windows/build_emgu_litert.ps1 -NugetFlag nuget
```

This produces both packages under `platforms/nuget/`
when `.tmp/wgpu/artifacts/gpu-build.json` exists. Use `-GpuBundleDirectory <path>`
for a custom source bundle. CMake validates source revisions and DLL checksums
at configure and before each package build. Without a GPU bundle, CPU packages
continue to build and the GPU package target is omitted.

The equivalent CMake option is `-DEMGU_WINDOWS_GPU_BUNDLE_DIR=<path>`; the targets
are `Emgu.LiteRT.runtime.windows.nuget` and `Emgu.LiteRT.WebGPU.runtime.windows.nuget`.
The GPU target builds its core package first. TF Lite and LiteRT-LM runtime
packages generated in the same build also depend on that paired core.

## Windows MAUI chat

After generating project properties and native NuGet packages with
`build_emgu_litert.ps1 -NugetFlag nuget`, build the demo:

```powershell
dotnet build Emgu.LiteRT.Example/Maui/Maui.Demo.Lite.csproj -f net10.0-windows10.0.22621.0 -p:WindowsPackageType=None -p:RestoreAdditionalProjectSources="$PWD/platforms/nuget"
```

The demo automatically references the GPU NuGet package when the default
`.tmp/wgpu/artifacts/gpu-build.json` exists. `WindowsGpuRuntimeDirectory` can
select another bundle directory for that detection. Build the package first;
the generated `WindowsGpuRuntimePackageVersion` selects the current repository
version. The package replaces the normal LiteRT core with the matching GPU core,
and keeps GPU output in a separate `webgpu` subfolder to avoid stale DLLs when
alternating CPU and GPU builds. Use `-p:EnableWindowsGpu=false` for a CPU-only
build, or `-p:EnableWindowsGpu=true` to require the GPU package even when the
source bundle is not on this machine. The CPU-only build displays the GPU setting as unavailable. The Debug
GPU executable is `Emgu.LiteRT.Example/Maui/bin/Debug/webgpu/net10.0-windows10.0.22621.0/win-x64/Maui.Demo.Lite.exe`.

In Chat's model picker, choose an entry under **CPU models** or **GPU models**.
The seven verified GPU chat models have GPU entries when the GPU runtime is included (Qwen3.5 2B and
MedGemma 2 E4B since 2026-12-07; with NVIDIA's TensorRT-RTX, Gemma 4 E2B and E4B have NPU entries too: README.windows-tensorrt.md).
Gemma 4 12B is available under CPU Models; its GPU text chat passed on the RTX 3070,
but image inference returned corrupted special tokens, so it is not offered as a Windows GPU model.
Windows defaults to CPU; the chosen backend is remembered per platform. Switching backend reloads
the model and retains the conversation. GPU initialization failure shows the reason and offers CPU fallback;
select the GPU entry again to retry. A Direct3D 12 GPU with enough memory is
required. The vision/audio encoders continue to use the CPU; token sampling runs on
the GPU (since LiteRT-LM v0.20.1, see [Output](#output)).

Settings → **Embedding model** also offers CPU and GPU entries for Text Vision
440M and Multimodal 740M. These Windows GPU entries use the matched source-built
runtime for the text and vision encoders, and for 740M's audio encoder. Both models
passed CPU/GPU vector comparisons and retrieval checks; the demo's search tools
currently use text and images. Embedding CPU remains the default. Z-Image-Turbo
image generation remains CPU-only.

## Options

```powershell
# Collect the bundle from an earlier build, into another folder.
powershell -NoProfile -ExecutionPolicy Bypass -File platforms/windows/bazel_build_windows_gpu.ps1 -SkipBuild -OutputDirectory E:\gpu-dlls

# Use another Windows SDK's shader compiler DLLs.
powershell -NoProfile -ExecutionPolicy Bypass -File platforms/windows/bazel_build_windows_gpu.ps1 -WindowsSdkVersion 10.0.28000.0
```

The build itself takes `bazel_build_litert.ps1`'s environment (`LITERT_LM_BAZEL_ROOT`, `BAZEL_COMMAND`).

## Validation

On December 6, 2026, on LiteRT-LM v0.20.1 (the bundle of `gpu-build.json` 2026-12-06, LiteRT
`28e1e805`), Gemma 4 E2B on the RTX 3070 (driver 617.42) sampled on the GPU: no "GPU sampler
unavailable" warning, and LiteRT-LM logged `Sampler handles decode input: false
(can_handle_input=true, ...)` - only the GPU samplers report `can_handle_input=true`. With its GPU
caches built, the engine loaded in 12.1 s; a 28-token prompt with a 145-token answer decoded at
48.8 tokens/s in the first conversation (5.1 s to the first token, the GPU warming up) and
71.6 tokens/s in the second (0.06 s to the first token). A scratch console program with
`EngineSettings.EnableBenchmark()`, not a test of the suite.

On November 2, 2026, on LiteRT-LM v0.19.0, the bundle built this way passed on an RTX 3070
(Direct3D 12): Gemma 4 E2B chat on the GPU (`TestGemma4E2BChatGpu`: "Paris", then "Berlin" from
the history), and the CPU/GPU embedding comparisons for EmbeddingGemma 2 Text Vision and
Multimodal (`...GpuMatchesCpu`: cosine 0.998 to 0.999 for text, image and audio). Run them with
`EMGU_LITERT_WEBGPU_DIR` set to the bundle folder and `-p:TestModels=true`.

The notes below are from the v0.18.0 build of October 14, 2026, which used the patched sources.

On October 14, 2026, a clean script build completed on Visual Studio 2026 with
Windows SDK 10.0.28000.0. Its six-DLL bundle passed Gemma 4 E2B CPU and RTX 3070
Direct3D 12 GPU chat controls: both returned `Hello!`, exited 0, and the GPU log
contained no shader validation errors. The GPU sampler was excluded.

A subsequent `-Jobs 24` run reused the prepared sources and native build caches;
Bazel completed with one internal action and no native compilation. Logs and
the build manifest are retained under `.tmp/wgpu`. The source-submodule build
folder guard and PowerShell syntax/help were also checked.

The Windows MAUI demo also passed Gemma 4 E2B GPU inference at its default 8k
context window, followed by switching to CPU with conversation history retained
and another successful reply. Removing the GPU plugin from the isolated test
output exercised CPU fallback successfully. GPU and CPU-only builds both passed;
an incompatible source revision in the bundle manifest was rejected. Temporary
app test code was removed from the final build.

The GPU NuGet package was restored together with the ordinary Windows and
LiteRT-LM runtime packages. Build and publish deployed the six matching DLLs;
the package and deployed DLL hashes matched the source manifest. The standalone
apphost and published app returned `Hello!` on GPU with no shader validation
errors, and a published CPU control also passed. The MAUI demo now restores this
package and its build passed with the same verified DLLs.

After splitting the packages, a fresh consumer of only the core and LiteRT-LM
runtime returned `Hello!` on CPU with none of the five GPU DLLs deployed. A GPU
consumer of both packages also returned `Hello!` with no shader validation
errors, including when the legacy `.xnn` package was referenced. Core-only and
GPU publishes and the MAUI build passed with the matching core checksum.
