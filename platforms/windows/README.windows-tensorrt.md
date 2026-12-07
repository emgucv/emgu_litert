# NVIDIA TensorRT-RTX on Windows

LiteRT has an NVIDIA backend (`litert/vendors/nvidia`): a compiler plugin that turns a model's
operations into TensorRT-RTX engines and a dispatch library that runs them on an RTX GPU through
CUDA. LiteRT-LM reaches it as its `npu` backend. The pinned sources (LiteRT-LM v0.20.1, LiteRT
`28e1e805`) already have it: nothing in the submodules needs changing.

**Status (2026-12-07): Gemma 4 E2B and E4B run on it from Emgu.LiteRT.LM and the Windows chat demo
("· NPU"); no package ships the plugins yet.** LiteRT-LM's command-line tool runs Gemma 4 E2B on it
3.5-4x faster than WebGPU at decoding (below). LiteRT-LM's C API (v0.20.1, and its 0.21.0 nightlies)
can set the dispatch folder but not the compiler-plugin folder, and without that folder LiteRT
doesn't compile the model for the GPU: the run silently stays on the CPU. The Windows build adds it
(`litert_lm_patches/compiler-lib-dir.patch`: `litert_lm_engine_settings_set_litert_compiler_lib_dir`),
see [In Emgu.LiteRT.LM](#in-emgulitertlm).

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

## In Emgu.LiteRT.LM

- **The C API addition**: `platforms/windows/litert_lm_patches/compiler-lib-dir.patch` adds
  `litert_lm_engine_settings_set_litert_compiler_lib_dir` to `c/engine.h`/`engine.cc` (the setting
  the CLI's `--litert_compiler_lib_dir` sets), in the patched tree `p` only, so only the Windows
  `liblitert-lm.dll` has it. `EngineSettings.LitertCompilerLibDir` sets it;
  `LiteRtLmInvoke.SupportsCompilerLibDir` says whether the loaded library has it (setting it with
  another one throws `NotSupportedException`).
- **`NvidiaTensorRt`** (`Emgu.LiteRT.LM`): `Find()` looks for the two plugins (in the app's folder,
  `nvidia\`, `runtimes\win-x64\native` or `runtimes\win-x64\nvidia`), `tensorrt_rtx_1_7.dll` (next to
  them or the app, or in `TENSORRT_RTX_ROOT\bin`) and `cudart64_12.dll` (also `CUDA_PATH_V12_9\bin`
  and CUDA 12.9's default folder), checks for an NVIDIA driver (`nvcuda.dll`) and the C API
  addition, and loads NVIDIA's two DLLs by their full paths, so the plugins' own loads find them;
  `Installation.Problem` says what is missing. `Configure(settings, modelPath, cacheFolder)` sets
  the plugin folders and NVIDIA's settings.
- **NVIDIA's settings go through the C runtime.** The plugins read them with `std::getenv`, which
  reads the C runtime's copy of the environment: variables .NET sets after the process started
  (`Environment.SetEnvironmentVariable`) don't reach it. The plugins use the shared Windows C runtime
  (`api-ms-win-crt-*`), so `Configure` sets them with ucrtbase's `_wputenv_s` too (process-wide: one
  TensorRT-RTX model at a time).
- **`Gemma4`** (`Init(backend: "npu")`): the NPU set-up, with its engines in
  `Gemma4.TensorRtCacheFolder(model)`, a folder next to the model named after it
  (`gemma-4-E2B-it_tensorrt_rtx`: `aot` 212 MB, `runtime` 8 MB; E4B: 383 MB of engines). CUDA's
  kernel cache stays in NVIDIA's own folder (`%APPDATA%\NVIDIA\ComputeCache`): CUDA reads
  `CUDA_CACHE_PATH` once per process, so a folder per model held every model's kernels after a
  switch (seen in the demo, fixed).
- **The chat** (`Emgu.LiteRT.LM.Chat`, `.Maui`): `ChatModelCatalog.For(..., npuAvailable)` offers
  Gemma 4 E2B and E4B on `npu` too on Windows (NVIDIA's partition policy is Gemma 4's),
  `ChatDevicePlatform.NpuAvailable` is `NvidiaTensorRt.Find().IsAvailable`; the choice is
  remembered (`use_npu_<platform>`, off by default), a failed NPU load offers the CPU as a failed GPU
  load does, the load card says when the first load is compiling, and the Storage page counts and
  deletes the engine folder with the model (`StorageFiles.ModelCacheFolders`).
- **The demo** copies the plugins from `lib\runtimes\win-x64\nvidia` into its `nvidia\` folder
  (`-p:EnableNvidiaTensorRt=false` leaves them out), not NVIDIA's DLLs: it runs on a machine with
  the SDKs installed (`TENSORRT_RTX_ROOT`, CUDA 12.9).
- **Checked 2026-12-07** (RTX 3070): `TestGemma4E2BChatNpu` (skipped without TensorRT-RTX) compiled
  the engines through the wrapper in 178 s, answered "Paris" then "Berlin", and loads in 2.9 s
  afterwards. In the demo, Gemma 4 E2B · NPU loaded in seconds and answered (8.0 s for its first
  reply with the chat's ~4k tokens of instructions and tools), including a calculator tool call
  (48729 × 3917 = 190,871,493). Gemma 4 E4B · NPU compiled (the load card's "Compiling the model
  for the NPU..."), loaded with the GPU's memory at 6.7-7.8 of 8 GB, and answered: the first reply
  took 69 s, the next ones about 8 and 4 s.
- **Two caches make the later starts fast** (2026-12-07, E4B on the RTX 3070, the demo with the
  WebGPU package too: CPU, GPU and NPU entries side by side):
  - *CUDA's kernel cache* (NVIDIA's `%APPDATA%\NVIDIA\ComputeCache`): the slow first reply was CUDA
    translating NVIDIA's kernels (built for compute capability 8.0/8.7/12.x) for the 3070's 8.6. Kept
    there, the next start's first reply took 6.1 s instead of 65-69 s.
  - *TensorRT-RTX's runtime cache* (`<engine folder>\runtime`): written when the engine is released,
    and only then. The demo's process ended without releasing it when its window was closed, so it
    stayed empty and E4B took about 105 s to load at every start. `ChatPage` now releases an idle
    model when its window closes (`Window.Destroying`; the page's `Window` is only set after
    `OnAppearing`, so it hooks again when it is set): the cache was written at the close (4 files,
    10 MB) and the next start loaded E4B in 9 s.

## Speculative decoding on the NPU (2026-12-07)

Gemma 4's files carry a small draft model (MTP): it guesses a few tokens, and the model checks them all
in one step, keeping the ones it would have chosen itself. The gain depends on how often the guesses
are right. The answer is not always word for word the same: the batched check computes slightly
differently from single steps, so a near-tie can go the other way and the answer goes on from
there (as valid, not identical: E4B on the NPU wrote 390 tokens instead of 383 for NVIDIA's prompt;
on WebGPU E2B 555 instead of 347). NVIDIA's backend runs it
("NVIDIA MTP GPU greedy sampling enabled for 4 rows"). `Gemma4.SpeculativeDecodingOnNpu` (true by
default) sets `EngineSettings.SpeculativeDecoding = On` for the `npu` backend.

| RTX 3070, the NPU, decode speed | Off | On | Gain | Drafts accepted |
|---|---:|---:|---:|---:|
| E2B, NVIDIA's real 1K-token prompt, 256 tokens (the CLI) | 226 tok/s | 307 tok/s | 1.36× | 75% |
| E4B, the same (the CLI) | 116 tok/s | 234 tok/s | 2.0× | 78% |
| E2B, the same prompt, 513 tokens (the wrapper) | 189 tok/s | 262 tok/s | 1.39× | 67% |
| E4B, the same prompt, ~390 tokens (the wrapper) | 109 tok/s | 220 tok/s | 2.0× | 78% |
| E2B, a short chat answer, 132 tokens (the wrapper) | 171 tok/s | 162 tok/s | 0.95× | ~30% |
| E4B, a short chat answer, 126 tokens (the wrapper) | 116 tok/s | 127 tok/s | 1.1× | ~30% |

- Long, predictable text (documents, code, summaries) gains most; a short free-form answer little
  (E2B's 5% loss there is ~0.04 s on 130 tokens). Single runs: small differences are noise.
- `Adaptive` ("only while it is measured to be faster") was no better: E2B's chat answer 149 tok/s,
  E4B's 115; NVIDIA's prompt 258 and 208. So `On`.
- The first load with it compiles the draft model's engines too (E2B: 10.6 s instead of 2.9, once).
  In the demo E4B · NPU with it loaded in 7 s (8K context), the GPU's memory peaked at 6.5 GB, and it
  wrote ~100 words in 8.3 s with thinking and the chat's ~4k tokens of instructions;
  `TestGemma4E2BChatNpu` passed with it.

### On the GPU (WebGPU) it doesn't pay for chat

The same probe on the RTX 3070's WebGPU (`Gemma4`'s 32-bit activations; `EngineSettings.SpeculativeDecoding
= On`, which `Gemma4` doesn't set for the GPU: LiteRT-LM's default is off):

| WebGPU, decode speed, 2nd run | Off | On | Gain | Drafts accepted |
|---|---:|---:|---:|---:|
| E2B, a short chat answer | 57.1 tok/s | 46.5 tok/s | 0.81× | 27% |
| E2B, NVIDIA's 1K-token prompt | 59.9 tok/s | 80.5 tok/s | 1.34× | 76% |
| E4B, a short chat answer | 47.9 tok/s | 37.8 tok/s | 0.79× | 32% |
| E4B, NVIDIA's 1K-token prompt | 44.3 tok/s | 58.3 tok/s | 1.32× | 78% |

Checking the drafts costs relatively more on WebGPU than on TensorRT-RTX, so at ~30% acceptance short
answers get ~20% slower; the GPU's memory barely changed (E4B ~6.9 GB either way). So it stays off on
the GPU. Phones (measured 2026-12-07 on the iPad Air M4, Metal, and the Pixel Fold, OpenCL; Google
reports up to 2.2×): the same picture. Short chat answers mostly didn't gain (only E2B on the iPad,
52.3 -> 59.0 tok/s, +13%); long, predictable text (NVIDIA's 1K-token prompt) gained 1.5-2× (E2B on
both, E4B on the iPad: 18.2 -> 37.6), with 56-68% of the drafts accepted; E4B on the Fold swung
between 4 and 9 tok/s from run to run, inconclusive. So it stays off on phone GPUs too. Details in
`docs/litert-lm.md`.

## Pictures and sound on the NPU (2026-12-07)

Gemma 4's image and audio encoders have their own backends (`Gemma4.VisionBackend`,
`AudioBackend`). Checked with Gemma 4 E2B, the main model on the NPU, LiteRT-LM's `apple.png` and
`audio_sample.wav` (a scratch console program, RTX 3070):

| Encoders | Picture | Audio clip |
|---|---|---|
| Both on the CPU (the demo's set-up) | 6.3 s, right ("two red apples ... in a wooden bowl") | 0.8 s, right |
| Image encoder on the NPU | 4.0 s warm, the same answer; 110 s the first time (compiling) | 0.7 s (CPU) |
| Audio encoder on the NPU | - | refused |

- **The image encoder runs on it.** NVIDIA's plugin took 1,438 of its 1,477 operations in each of
  its three signatures (`vision_70`, `vision_140`, `vision_280`), in 3 partitions each; Gemma 4's
  partition policy left 11 to the CPU. It adds about 690 MB to the engine folder (three engines of
  about 228 MB) and more of the GPU's memory, on top of the main model's.
- **The audio encoder can't.** The model file limits it to the CPU, and LiteRT-LM refuses the
  engine at once: "Audio backend constraint mismatch. Model requires one of [cpu] but Audio backend
  is NPU".
- **The demo keeps both encoders on the CPU** with the NPU: 2.3 s per picture don't pay for a
  two-minute first compile and 690 MB, and Gemma 4 E4B already uses 7.7 of the 3070's 8 GB. A
  "pictures on the NPU" choice could make sense on a GPU with more memory, measured first.

## MedGemma 2 E4B, Qwen 3.5 and the image generators (2026-12-07)

More models tried on the NPU, all with scratch console programs; none of these is offered on it: on
this card only the Gemma 4 models gain from it (E2B, E4B and 12B, below).

- **Qwen3.5 4B and 2B** (`litert-community`'s `Qwen3.5-4B_mixed_int4.litertlm`,
  `Qwen3.5-2B_int8.litertlm`), with NVIDIA's `qwen3_5` policy (`NvidiaTensorRt.Configure(...,
  "qwen3_5")`), against WebGPU and the CPU: the same ~120-word answer, second run, LiteRT-LM's
  benchmark figures; all six answers sensible and nearly the same.

  | Model | Backend | Load | Decode | Whole answer | Peak GPU memory |
  |---|---|---:|---:|---:|---:|
  | Qwen3.5 4B | NPU (`qwen3_5`) | 122 s | 2.2 tok/s | 64.0 s | 2.4 GB |
  | | WebGPU | 152 s | 37.4 tok/s | 4.4 s | 6.6 GB |
  | | CPU | 33 s | 5.0 tok/s | 31.6 s | - |
  | Qwen3.5 2B | NPU (`qwen3_5`) | 52 s | 3.9 tok/s | 36.2 s | 2.1 GB |
  | | WebGPU | 155 s | 50.2 tok/s | 2.5 s | 4.7 GB |
  | | CPU | 16 s | 8.4 tok/s | 20.2 s | - |

  The plugin took over 99% of the operations but cut every signature into 73-206 partitions (4B:
  98 for decode, 206 for each prefill; 2B: 73-74), so every token crosses between the GPU and the
  CPU dozens of times; the 4B also has 243 `tfl.fully_connected` it can't take (its 4-bit layers,
  likely). NVIDIA's policy expects each signature as one island, as Gemma 4's decode is; these
  files are much larger graphs (34,373 operations in the 4B's decode signature against 2,068 for
  Gemma 4 E2B's), so not the export NVIDIA tuned it for (its benchmark ran a Qwen 3.8 27B). Use
  WebGPU for them: 6x (2B) and 7.5x (4B) the CPU's decoding here (the demo offers Qwen3.5 2B on the CPU only on Windows).

- **MedGemma 2 E4B** (`MedGemma2E4B`, a `Gemma4`, so `Init(backend: "npu")` takes this path)
  answered right ("two red apples in a wooden bowl on a wooden table"; the sound sample transcribed
  word for word as on the CPU) but slowly: 42 s to load, 123 s for the picture and 23.5 s for the
  sound clip, warm (the CPU did both in under 2 minutes, WebGPU the picture in 31 s with the load).
  NVIDIA's `gemma4` policy took its decode signature whole (2,188 of 2,188 operations) but cut each
  prefill signature into 41 partitions (1,801 of 2,021), one of which fails to build at every load
  (a matrix multiply whose inputs have 2 and 3 dimensions: "failed to compile partition 3/83"), and
  the rest ran on the CPU: 91 MB of engines against 383 MB for Gemma 4 E4B, 3 GB of the GPU's
  memory against 7.7. MedGemma's export differs from the Gemma 4 E4B NVIDIA tuned the policy for
  (its decode signature has 2,188 operations against 2,068). Use WebGPU for it on Windows.
- **Bonsai Image 4B** (LiteRT-LM's OmniEngine, through `omniextern`): OmniEngine sets both plugin
  folders for `npu` (`omni/omni_registry.cc`), to `litert_dispatch_lib_dir` or the model's folder,
  but `omniextern` passes no folder; the test copied the plugins next to the model for the run.
  256×256, the same prompt and seed:

  | Backend | Load | Picture | Result |
  |---|---:|---:|---|
  | WebGPU | 44.7 s | 3.8-4.1 s | right (a red lighthouse at sunset) |
  | NPU, the default `safe` policy | 33 s | 47-49 s | the plugin took 0 of the text encoder's 2,063 operations and 80 of the transformer's 2,544: the CPU |
  | NPU, `all` | 296 s (compiling) | 9.9-12.4 s | black |

  With `all` it took nearly everything (2,503 of 2,544), but TensorRT reported build errors (a
  convolution with a bfloat16 input and a 32-bit kernel), and the picture came out black. NVIDIA's
  policies are for language models (`gemma4`, `qwen3_5`, besides `safe`, `compute` and `all`).
  FLUX.2-klein is the same kind of model; Z-Image-Turbo (Emgu.LiteRT's `CompiledModel`) can't name
  the plugin folders at all (`Environment` takes no options). The image generators stay on WebGPU.

## Gemma 4 12B on the NPU (2026-12-07)

NVIDIA tuned its `gemma4` policy with a 12B (on a 16 GB RTX 5080). On the 8 GB RTX 3070 it took every
signature whole (3,579 of 3,579 operations in one partition, and so on), and with speculative decoding
59% of the drafts were accepted. The same ~140-token answer (scratch console programs):

| Gemma 4 12B | Load | Decode | Whole answer | Pictures | Peak GPU memory |
|---|---:|---:|---:|---|---:|
| NPU | 182 s the first time (compiling), 7 s later | 7.5 tok/s | 22 s | right ("Two red apples covered in water droplets are in a wooden bowl on a table.", 23 s) | 7.9 GB |
| CPU | 17 s | 2.5 tok/s | 67 s | right | - |
| WebGPU | 15 s | 0.6 tok/s | 213 s | special tokens (`TestGemma4_12BImageAndAudioGpu`) | 7.6 GB |

- The model doesn't fit in the card's memory, so part of it is in shared system memory (the driver's
  fallback): hence 7.5 tok/s rather than E4B's 116-234, and WebGPU's 0.6. TensorRT-RTX copes with it far
  better; a card with more memory should be much faster, one with less may fail to load it.
- The sound sample: the 12B answered the clip's question instead of transcribing it, as it does on
  the CPU (GPU-MODEL-COMPATIBILITY.md, October): the model, not the NPU.
- So `ChatModelCatalog` offers "Gemma 4 12B · NPU" on Windows when TensorRT-RTX is found (beside its
  CPU entry; no GPU entry there, for its pictures). In the demo it loaded in 22 s with the chat's 8K
  context (7.9 of 8 GB) and answered "17 times 23 is 391." in 44 s with thinking and the chat's ~4k
  tokens of instructions.

## Shipping it

- **NuGet packages (2026-12-07, `docs/packaging.md`):** `Emgu.LiteRT.NVIDIA.runtime.windows` (the two
  plugins) depends on `Emgu.runtime.windows.tensorrt.rtx` (NVIDIA's `tensorrt_rtx_1_7.dll`, 1.7.1.116,
  NVIDIA's license agreement) and Emgu CV's `Emgu.runtime.windows.cuda.rt` (`cudart64_12.dll`; 12.9.79, the CUDA runtime's version, built here, else Emgu CV's published 12.8.100).
  An app referencing only it, without the SDKs, ran Gemma 4 E2B on the NPU (`NvidiaTensorRt.Find` takes
  NVIDIA's DLLs from `runtimes\win-x64\native`). The demo still takes the plugins from `lib` and NVIDIA's
  DLLs from the installed SDKs.
- The engine cache is per GPU, driver and TensorRT-RTX version, like the WebGPU caches: the first
  NPU load on a machine compiles for minutes, and the first reply after it is slow too. An app must
  release the engine before it exits, or every start loads slowly (above).
- NVIDIA's licenses allow distributing their runtimes as incorporated into an application; read
  them before shipping (`Emgu.runtime.windows.tensorrt.rtx`'s `LICENSE.txt`, the CUDA EULA).
- The C API addition is Windows-only and not upstream: a LiteRT-LM update has to carry the patch
  forward (or drop it if LiteRT-LM adds the setting).
