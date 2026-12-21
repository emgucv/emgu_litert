# NVIDIA TensorRT-RTX on Ubuntu (and WSL2)

The Linux counterpart of [`platforms/windows/README.windows-tensorrt.md`](../windows/README.windows-tensorrt.md),
which explains the backend, the measurements and the models: LiteRT's NVIDIA backend
(`litert/vendors/nvidia`) is LiteRT-LM's `npu` backend, a compiler plugin that turns the model into
TensorRT-RTX engines on its first load and a dispatch library that runs them on an RTX GPU. The same
pinned sources (LiteRT-LM v0.20.1, LiteRT `28e1e805`) build it on Linux x64; nothing in the submodules
changes.

**Status (2026-12-15): Gemma 4 E2B runs on it from Emgu.LiteRT.LM on Ubuntu 26.04 under WSL2**
(RTX 3070, Windows driver 617.42): `TestGemma4E2BChatNpu` compiled the engines through the wrapper,
answered "Paris" then "Berlin", and loads in 3.5 s afterwards (218 MB of engines, 8 MB of runtime cache).
The packages: `Emgu.LiteRT.NVIDIA.runtime.ubuntu-<version>-x64` (the plugins), `Emgu.runtime.linux.tensorrt.rtx` and
`Emgu.runtime.linux.cuda.rt` (NVIDIA's runtimes); see `docs/packaging.md`, "NVIDIA TensorRT-RTX packages (Ubuntu x64)".

## Requirements

- An NVIDIA RTX GPU (Turing and later; engines are built for Ampere and later) and NVIDIA's driver: on
  WSL2 the Windows driver provides `libcuda.so.1` (`/usr/lib/wsl/lib`); install no Linux driver there.
- **CUDA 12.9**, the toolkit only: NVIDIA's `cuda-toolkit-12-9` package (the `wsl-ubuntu` repository
  under WSL2: `cuda-keyring`, then `sudo apt-get install cuda-toolkit-12-9`; never `cuda` or
  `cuda-drivers` there; `platforms/ubuntu/26.04/apt_install_dependency.sh cuda` does this under WSL2, with `g++-14`,
  and warns about an installed `libnvidia-compute-*`), in `/usr/local/cuda-12.9` (else set `CUDA_HOME`). LiteRT links CUDA 12's
  runtime (`libcudart.so.12`). Ubuntu's own `nvidia-cuda-toolkit` (12.4) is too old for TensorRT-RTX 1.7.
- **TensorRT-RTX 1.7.1** (1.7.1.116), NVIDIA's *Linux x86_64 tarball for CUDA 12.9*
  (`TensorRT-RTX-1.7.1.116-Linux-x86_64-cuda-12.9-Release-external.tar.zst`, from
  developer.nvidia.com/tensorrt-rtx; an NVIDIA Developer Program account), unpacked anywhere (e.g.
  `~/sdk/TensorRT-RTX-1.7.1.116`, holding `include` and `lib`), named by `TENSORRT_RTX_ROOT`.
  NVIDIA lists Ubuntu 22.04 and 24.04; the tarball runs on 26.04 too.
- clang (as for the rest of the Ubuntu build) and, on Ubuntu 26.04, an older GCC for nvcc (below).

## Building

The Ubuntu `bazel_build_litert` (24.04 and 26.04) builds the two plugins after the other libraries
when it finds CUDA 12.9 and `TENSORRT_RTX_ROOT` (x86_64; `NO_TENSORRT=1` skips them), and says which
is missing otherwise:

```bash
export TENSORRT_RTX_ROOT=~/sdk/TensorRT-RTX-1.7.1.116
platforms/ubuntu/26.04/bazel_build_litert
```

- Targets `//litert/vendors/nvidia/compiler:compiler_plugin_so` and
  `//litert/vendors/nvidia/dispatch:dispatch_api_so`, built in LiteRT's own workspace (the `litert`
  submodule: LiteRT-LM's WORKSPACE declares no CUDA repository) with its own output base
  (`bazel_output/litert_nvidia`) and `--symlink_prefix=/`, so the submodule stays clean (checked: unlike
  on Windows, no mirror is needed).
- Output: `lib/runtimes/ubuntu-x64/nvidia/libLiteRtCompilerPlugin_Nvidia.so` and
  `libLiteRtDispatch_Nvidia.so` (about 78 MB each). They need `libtensorrt_rtx.so.1` and
  `libcudart.so.12` (their only non-system `NEEDED` entries).
- A cold build took about 31 minutes, nearly all of it one step: NVIDIA's CUDA kernels for Gemma 4's
  head (`//litert/vendors/nvidia/trtllm:gemma4_head_kernels_cuda`).
- **The C API addition.** As on Windows, `liblitert-lm.so` needs
  `litert_lm_engine_settings_set_litert_compiler_lib_dir`, which LiteRT-LM's C API lacks: without the
  compiler plugin folder LiteRT doesn't compile the model for the GPU and runs it on the CPU, quietly.
  The script builds everything from a patched copy of the LiteRT-LM tree, `litert_lm_patched_ubuntu/`
  (`platforms/ubuntu/stage_patched_litert_lm`, applying Windows'
  `platforms/windows/litert_lm_patches/compiler-lib-dir.patch`; the submodule is not edited), with or
  without the plugins. `NO_LITERT_LM_PATCHES=1` builds the pristine submodule. The first build in the
  copy is a full one (13 minutes here, on 40 threads).

### Two compiler problems on Ubuntu 26.04

Both are about CUDA 12.9 being older than Ubuntu 26.04 (on 24.04 neither applies), and the script
handles both:

- **GCC 15.** CUDA 12.9's nvcc refuses host compilers newer than GCC 14 ("unsupported GNU version!
  gcc versions later than 14 are not supported"), and LiteRT's `cuda_library` runs nvcc with the
  default `gcc`. The script passes an older one through nvcc's `NVCC_CCBIN` environment variable
  (`--action_env=NVCC_CCBIN=/usr/bin/g++-14`, else 13 or 12; `sudo apt install g++-14` if none). The
  Windows build has the same problem with MSVC 19.50 (it uses VS 2022's 14.4x).
- **glibc 2.41 and later** (26.04 has 2.43) declare `sinpi`, `sinpif`, `cospi`, `cospif`, `rsqrt`
  and `rsqrtf` with `noexcept`; CUDA 12.9's `crt/math_functions.h` declares them without, so every
  `.cu` file that includes `<cmath>` fails ("exception specification is incompatible with that of
  previous function"). CUDA 13 fixed the header. Rather than editing the installed toolkit, the script
  builds against an overlay of it (`platforms/ubuntu/cuda_glibc_overlay`, in
  `bazel_output/cuda-12-glibc`): links to the toolkit, a copy of its `include` folder (34 MB) with
  the six declarations fixed, and a real copy of `nvcc` (LiteRT's rule resolves nvcc with
  `readlink -f`, and nvcc adds the include folder next to its real location).

## In Emgu.LiteRT.LM

Everything on Windows applies (`NvidiaTensorRt`, `Gemma4.Init(backend: "npu")`, the engine cache
next to the model, releasing the engine before exit, speculative decoding); on Linux:

- `NvidiaTensorRt.Find()` looks for the plugins in the app's folder, `nvidia/`,
  `runtimes/linux-x64/native`, `runtimes/ubuntu-x64/native` and `runtimes/ubuntu-x64/nvidia`; for
  `libtensorrt_rtx.so.1` next to them or the app, or in `TENSORRT_RTX_ROOT/lib`; for `libcudart.so.12`
  there, in `CUDA_HOME/lib64` or `/usr/local/cuda-12.9/lib64`. It checks for the driver
  (`libcuda.so.1`) and loads NVIDIA's two libraries by their full paths (`dlopen`, `RTLD_GLOBAL`): the
  dynamic loader then resolves the plugins' `NEEDED` entries to them, whatever `LD_LIBRARY_PATH` says.
- NVIDIA's settings go through libc's `setenv` as well as .NET's environment: .NET on Unix keeps its
  own copy of the environment and never changes libc's, which the plugins read with `getenv`.
- `TestGemma4E2BChatNpu` runs on Linux too (the test project copies `lib/runtimes/ubuntu-x64/nvidia`
  into `nvidia/`): set `TENSORRT_RTX_ROOT` (and `CUDA_HOME` if CUDA 12.9 is elsewhere) and run it with
  `-p:TestModels=true`.

## Results (2026-12-16, Gemma 4 E2B, RTX 3070, WSL2)

The Windows README's measurements, repeated on Ubuntu 26.04 under WSL2 on the same PC (2x Xeon Silver 4210, 40 threads
visible to WSL2, 93 GB) and the same model file (the pinned `0cf3bf1b` Gemma 4 E2B): LiteRT-LM's command-line tool
(`//runtime/engine:litert_lm_advanced_main`, built from the patched tree `litert_lm_patched_ubuntu` with
`bazel build -c opt --config=linux`, 7 minutes on top of the Ubuntu build's cache), NVIDIA's workloads and settings
(`litert/vendors/nvidia/benchmark`: `workloads.json`, `env.sh`): "1K" = a 1,024-token prompt, 256 tokens decoded, 2,048
context; "8K" = 8,192 / 256 / 9,216; prefill batch 1,024, no speculative decoding. One unmeasured preparation run per
backend and workload, then the median of 3 iterations (the CLI's own report). The GPU had no other compute work (2.5 GB in
use by the Windows desktop).

| Setup | 1K prefill | 1K decode | 1K first token | 8K prefill | 8K decode | 8K first token |
|---|---:|---:|---:|---:|---:|---:|
| **TensorRT-RTX** (`npu`), Ubuntu | **15,495 tok/s** | **232.7 tok/s** | **0.07 s** | **13,533 tok/s** | **196.5 tok/s** | **0.61 s** |
| TensorRT-RTX (`npu`), Windows (2026-12-06) | 13,161 | 225.3 | 0.08 s | 11,216 | 197.9 | 0.74 s |
| CPU, Ubuntu | 238 | 10.1 | 4.40 s | 139 | 7.3 | 59.0 s |
| CPU, Windows (2026-12-06) | 238 | 8.9 | 4.41 s | 137 | 7.1 | 60.0 s |

- TensorRT-RTX against the CPU on Ubuntu: prefill 65x (1K) and 97x (8K) faster, decoding 23x and 27x, the first token in
  0.07 s instead of 4.4 s, and 0.6 s instead of 59 s.
- WSL2 costs the NPU nothing measurable: prefill was 15-20% faster than on Windows, decoding within 4%. The CPU is
  the same on both (the CLI's default, 4 threads).
- The first 1K run compiled the engines in about 3 minutes; the 8K preparation run compiled those of the 9,216 context;
  the measured runs found them ("AOT cache hit").
- **The plugins search `/usr/lib/x86_64-linux-gnu` before `LD_LIBRARY_PATH`.** LiteRT links both with
  `-Wl,-rpath,/usr/lib/x86_64-linux-gnu` (`litert/vendors/nvidia/{compiler,dispatch}/BUILD`), as a DT_RPATH, which the
  dynamic loader tries before `LD_LIBRARY_PATH`. On this machine that folder holds Ubuntu's own CUDA 12.4 `libcudart.so.12`
  (`libcudart12`) and the native-Linux driver's `libcuda.so.1` (`libnvidia-compute-580`, which doesn't work under WSL2), so
  the CLI's first runs compiled nothing ("no CUDA-capable device is detected") and ran on the CPU, quietly. Loading the right
  libraries first fixed it: `LD_PRELOAD=/usr/lib/wsl/lib/libcuda.so.1:/usr/local/cuda-12.9/lib64/libcudart.so.12:<SDK>/lib/libtensorrt_rtx.so.1`.
  Emgu.LiteRT.LM does the same by itself (`NvidiaTensorRt` loads them by full path before the plugins), so it isn't affected.
  **Since 2026-12-21 the build rewrites the plugins' RPATH** (`platforms/ubuntu/set_nvidia_plugin_rpath.py`, after `strip`;
  in place, since neither `patchelf` nor `chrpath` is installed by default): `$ORIGIN:/usr/lib/wsl/lib`, then the
  absolute folders LiteRT gave (`/usr/lib/x86_64-linux-gnu` for the compiler plugin; LiteRT `e12b78b3`'s dispatch library
  no longer has it), with Bazel's own sandbox folders dropped. `$ORIGIN` finds the packages' `libcudart.so.12` and
  `libtensorrt_rtx.so.1` beside the plugins, and WSL2's `libcuda.so.1` now comes before the native driver's: `libcudart`
  loads `libcuda.so.1` with `dlopen`, and glibc searches the DT_RPATH of the libraries that loaded it, the plugin's
  included. Checked with `LD_DEBUG=libs`, without `LD_PRELOAD` or `LD_LIBRARY_PATH` (the plugins, CUDA 12.9's
  `libcudart` and TensorRT-RTX in one folder): `libcuda.so.1` was found in `/usr/lib/wsl/lib` "RPATH from file
  libLiteRtDispatch_Nvidia.so", and CUDA counted the RTX 3070. The native driver packages had been removed from this
  machine by then, so the old failure itself was not reproduced. Every build gets the same RPATH (the WSL folder doesn't
  exist elsewhere), so the packages don't depend on where they were built.
- A second LiteRT environment logs "NPU accelerator could not be loaded and registered" after the engines are loaded;
  the model still runs on TensorRT-RTX (the dispatch's log lines, "AOT cache hit", and the speeds).

## Not done yet

- Gemma 4 E4B and 12B, and speculative decoding, on Linux (Gemma 4 E2B's 1K and 8K measurements are above).
- The chat demo: `ChatModelCatalog` offers the NPU on Windows only (there is no MAUI on Linux); the
  console `CodingAgent` uses it wherever `NvidiaTensorRt.Find()` succeeds.
- Ubuntu 24.04 and a native (non-WSL) Linux machine weren't tried.
