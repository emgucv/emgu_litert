# NVIDIA TensorRT-RTX on Windows

LiteRT has an NVIDIA backend (`litert/vendors/nvidia`): a compiler plugin that turns a model's
operations into TensorRT-RTX engines and a dispatch library that runs them on an RTX GPU through
CUDA. LiteRT-LM reaches it as its `npu` backend. The pinned sources (LiteRT-LM v0.20.1, LiteRT
`28e1e805`) already have it: nothing in the submodules needs changing.

**Status (2026-12-06): built and measured, not usable from Emgu.LiteRT.LM yet.** LiteRT-LM's
command-line tool runs Gemma 4 E2B on it, 3.5-4x faster than WebGPU at decoding (below). The C API
of v0.20.1 can set the dispatch folder (`litert_lm_engine_settings_set_litert_dispatch_lib_dir`)
but not the compiler-plugin folder, and without that folder LiteRT doesn't compile the model for the
GPU: the run silently stays on the CPU. So the wrapper needs a later LiteRT-LM, or a patch to the
patched tree `p`, before an app can use it. No package ships the plugins yet.

## Requirements

- An NVIDIA RTX GPU from Turing (RTX 20) on; engines are built for Ampere (RTX 30) and later by
  default. Measured on an RTX 3070 (8 GB, Ampere, compute capability 8.6), driver 617.42.
- **CUDA 12.9** (the toolkit, not only a driver): the pinned LiteRT links `cudart64_12.dll` on
  Windows x64 (`litert/third_party/nvidia_cuda/cuda.BUILD`). CUDA 13 can be installed beside it but
  isn't used. Install it with *Custom*, **without the display driver** (keep the newer one), with
  CUDA *Development* and *Runtime*. The installer sets `CUDA_PATH_V12_9`.
- **TensorRT-RTX 1.7.1** (1.7.1.116), NVIDIA's *Windows x64 zip for CUDA 12.9*, unzipped to a path
  without spaces (e.g. `D:\sdk\TensorRT-RTX-1.7.1.116`, holding `bin`, `include`, `lib`), named by
  `TENSORRT_RTX_ROOT`. The download needs an NVIDIA Developer Program account and the license
  accepted. LiteRT links `tensorrt_rtx_1_7.lib` / `tensorrt_rtx_1_7.dll` by name
  (`litert/third_party/nvidia_tensorrt_rtx/tensorrt_rtx.BUILD`), so 1.8 (early access) doesn't build
  without a change; 1.7 is also the minimum `litert/vendors/nvidia/tensorrt_features.h` checks for.
  Unblock the zip (file Properties) before unzipping.
- **Visual Studio 2022's C++ build tools** (MSVC 14.4x): CUDA 12.9's nvcc refuses MSVC 19.50 and
  later (`include\crt\host_config.h`), i.e. VS 2026's default 14.5x. VS 2026's own copy of 14.44 (its
  *MSVC v143* component) is not enough: with its compiler folder on the PATH, CUDA's front end
  (`cudafe++`) died with an access violation in Bazel's build steps, on any kernel; VS 2022's folder
  with the same version (14.44.35207, `cl` 19.44.35230) compiled them all (replayed outside Bazel,
  changing only that PATH entry). The script prefers VS 2022 and warns if it has to use VS 2026's copy.

## Building

`bazel_build_litert.ps1 64` builds the two plugins when it finds all three requirements (x64, not
with `-TfliteexternOnly`; `-NoTensorRt` skips them), and says which one is missing otherwise:

```powershell
$env:TENSORRT_RTX_ROOT = 'D:\sdk\TensorRT-RTX-1.7.1.116'
powershell -NoProfile -ExecutionPolicy Bypass -File platforms/windows/bazel_build_litert.ps1 64
```

- Targets `//litert/vendors/nvidia/compiler:compiler_plugin_so` and
  `//litert/vendors/nvidia/dispatch:dispatch_api_so`, built in LiteRT's own workspace (its WORKSPACE
  declares `@local_cuda` and `@local_tensorrt_rtx`, LiteRT-LM's doesn't): a mirror of the `litert`
  submodule in `r` with its own output base `t` (next to `p`/`q`), `--symlink_prefix=/`.
- Output: `lib\runtimes\win-x64\nvidia\libLiteRtCompilerPlugin_Nvidia.so` and
  `libLiteRtDispatch_Nvidia.so` (about 99 MB each). They keep the `.so` names: LiteRT on Windows only
  finds plugins with that extension (`litert/core/dynamic_loading.cc`).
- **One MSVC for the whole build.** When the plugins are built, their MSVC 14.4x toolset (VS 2022)
  builds everything: the script sets `BAZEL_VC` and `BAZEL_VC_FULL_VERSION` and runs in that
  toolset's `vcvars64` environment from the start, so `tfliteextern.dll`, `libLiteRt.dll` and
  `liblitert-lm.dll` are built with it too, and the VS 2022 redist is copied. Without the plugins the
  newest Visual Studio's own toolset builds everything, as before (VS 2026: 14.5x). The
  plugin step only adds `CUDA_HOME`, `TENSORRT_RTX_ROOT` and their `bin` folders, for itself.
- A Bazel server keeps the environment it was started with and hands its PATH to the build steps,
  so a server left by a run with another MSVC kept building with that one (how VS 2026's 14.44,
  above, stayed in use after the script had switched to VS 2022's). So the script records the MSVC
  in each output base (`emgu-msvc.txt` in `o`/`q`) and restarts that server when it changed, and
  always restarts `t`'s. Switching (setting or clearing `TENSORRT_RTX_ROOT`, `-NoTensorRt`) rebuilds
  the C++ of every output base once.
- Checked 2026-12-07: `bazel_build_litert.ps1 64 -Gpu` with `TENSORRT_RTX_ROOT` set rebuilt everything
  with VS 2022's MSVC 14.44 in about 17 minutes (`o` 4, `q` 12, the plugins from `t`'s cache);
  `dumpbin /headers` shows linker 14.44 for `tfliteextern.dll`, `libLiteRt.dll`, `liblitert-lm.dll`,
  `libomniextern.dll`, the WebGPU accelerator and the NVIDIA plugins, and the VS 2022 runtime
  (14.44.35211) is copied. With them (the WebGPU bundle refreshed by `bazel_build_windows_gpu.ps1
  -SkipBuild`): the native tests (55 passed, 27 skipped), the model-free suite (950 passed),
  `TestGemma4E2BChat` on the CPU and `TestGemma4E2BChatGpu` on WebGPU passed. The other case (no
  plugins: VS 2026's 14.5x, as before the change) wasn't rebuilt to check.
- Checked 2026-12-06: `bazel_build_litert.ps1 64` built both plugins with VS 2022's MSVC 14.44, and
  with them, from an empty engine cache, Gemma 4 E2B compiled its engines (193 s), put every
  operation on TensorRT-RTX and answered "Paris". Without `TENSORRT_RTX_ROOT`, with it pointing to
  another folder, or without CUDA 12.9, the step prints what is missing and the build goes on.
- A cold build took 40 minutes (734 actions); the last one, NVIDIA's CUDA kernels for Gemma 4's
  head (`//litert/vendors/nvidia/trtllm:gemma4_head_kernels_cuda`), compiles for several minutes alone.

## Running

LiteRT-LM's command-line tool (`//runtime/engine:litert_lm_advanced_main`, built from the patched
tree `p` with the same toolchain) ran the measurements below:

```
litert_lm_advanced_main.exe --model_path=gemma-4-E2B-it.litertlm --backend=npu
    --litert_dispatch_lib_dir=<plugins> --litert_compiler_lib_dir=<plugins>
    --cache_dir=<engine cache> --max_num_tokens=2048 --prefill_batch_sizes=1024
    --enable_speculative_decoding=false
```

with `tensorrt_rtx_1_7.dll` and CUDA 12.9's `bin` on `PATH`, and NVIDIA's settings from
`litert/vendors/nvidia/benchmark/windows/bench.tool` (`LITERT_NVIDIA_TENSORRT_PARTITION_POLICY=gemma4`,
`..._FP16_ACTIVATIONS=bf16`, `..._PREDEQUANTIZE_FC_WEIGHTS=cuda_gemv`, `..._SHARED_WEIGHTS=1`,
`..._WEIGHT_STORE=1`, `..._JIT_HANDLE=0`, `..._AOT_MODEL_PATH=<model>`, `..._AOT_CACHE_DIR`,
`LITERT_NVIDIA_DISPATCH_RUNTIME_CACHE_DIR`, `..._SHARED_WEIGHT_SEGMENTS=1`, `..._LAZY_AOT_ENGINES=0`).

- `--litert_compiler_lib_dir` is required with v0.20.1: NVIDIA's scripts (written for a later
  LiteRT-LM) pass only the dispatch folder, and then the model, which carries no precompiled
  engines ("TF_LITE_AUX is not packaged in the model"), ran on the CPU, quietly.
- With it, the plugin took every operation of Gemma 4 E2B (decode 2,068, each prefill 1,107; one
  partition each) and answered "Paris" correctly. The first run compiled the engines in 197 s
  (294 MB of cache); later runs load them in a few seconds ("AOT cache hit"), the 8K context too.

## Results (2026-12-06, Gemma 4 E2B, RTX 3070)

The same command-line tool and model for every setup; NVIDIA's workloads: "1K" = a 1,024-token
prompt, 256 tokens decoded, 2,048 context; "8K" = 8,192 / 256 / 9,216. One unmeasured preparation run
per setup and workload, then the median of 3 iterations. No errors in any run. The GPU had no other
work (a first attempt, while another LLM held 6.8 GB of the GPU's memory, was discarded).

| Setup | 1K prefill | 1K decode | 1K first token | 8K prefill | 8K decode | 8K first token |
|---|---:|---:|---:|---:|---:|---:|
| **TensorRT-RTX** (`npu`) | **13,161 tok/s** | **225.3 tok/s** | **0.08 s** | **11,216 tok/s** | **197.9 tok/s** | **0.74 s** |
| WebGPU, GPU sampler (`gpu`) | 5,627 | 58.2 | 0.20 s | 5,514 | 57.2 | 1.50 s |
| WebGPU, CPU sampler (`gpu --sampler_backend=cpu`) | 5,895 | 57.8 | 0.19 s | 5,495 | 60.6 | 1.51 s |
| CPU (2x Xeon Silver 4210, 20 cores) | 238 | 8.9 | 4.41 s | 137 | 7.1 | 60.0 s |

- TensorRT-RTX against WebGPU: decoding 3.9x (1K) and 3.5x (8K) faster, prefill 2.0-2.3x, the first
  token in half the time. A whole run (load, preparation, 3 iterations) took 8-11 s against 20-25 s.
- The WebGPU GPU sampler (`README.windows-gpu.md`) makes no measurable difference here: within the
  runs' noise either way.
- Not measured: speculative decoding (NVIDIA's backend supports Gemma 4's MTP drafter), other models
  (NVIDIA's benchmark covers E4B, 12B, the 26B MoE), longer contexts, the 8 GB limit with bigger models.
- The tool runs WebGPU with 16-bit activations; Emgu.LiteRT.LM runs Gemma on the Windows GPU with
  32-bit ones (16-bit went wrong in long chats), so the demo's WebGPU is somewhat slower than this.

## Shipping it (not done)

- The C API's missing compiler-plugin folder, above.
- An app would ship `tensorrt_rtx_1_7.dll` (219 MB), CUDA 12's `cudart64_12.dll`, and the two
  plugins: NVIDIA's license terms apply to the first two. An optional package like the WebGPU one
  (`Emgu.LiteRT.WebGPU.runtime.windows`) would keep them out of the other packages.
- The engine cache (`LITERT_NVIDIA_TENSORRT_AOT_CACHE_DIR`, the runtime cache) is per GPU, driver
  and TensorRT-RTX version, like the WebGPU caches: an app has to keep it somewhere writable and
  expect a compile of several minutes on first use.
