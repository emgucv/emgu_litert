# LiteRT-LM chat performance

Measurements behind the chat page's context window, compaction and GPU settings (`LiteRtLmChatPage.cs`), taken on
2026-10-11 with LiteRT-LM v0.18.0, on the CPU backend (4 threads, LiteRT-LM's default) unless marked GPU.

Devices:

- **Mac:** Apple M1, 16 GB RAM. Tests run with `dotnet test` (`Emgu.TF.Lite.Test.Net`) or in the Mac Catalyst
  demo.
- **Phone:** Google Pixel Fold (Tensor G2, 12 GB RAM, Android 17). Tests run inside the demo app (Debug build).

## Context window

The context window is how many tokens a conversation can hold: system message, history, the new message and the reply
(`LanguageModel.MaxNumTokens`).

| Model | What the model file allows | LiteRT-LM's default |
|---|---|---|
| Qwen3 0.6B, Qwen3.5 0.8B / 4B | 4,096 (fixed) | 4,096 |
| Gemma 4 E2B | up to ~32k (adjustable, 32,003) | 4,096 |
| Gemma 4 E4B | the file reports 0, but the model has the same 32,003 limit and accepted 8k and 16k | 4,096 |

A conversation longer than the window fails with LiteRT-LM's `Input token ids are too long. Exceeding the maximum
number of tokens allowed: 5136 >= 4096` (new conversation) or `Prefill input length exceeds available state entries`
(continued conversation). A reply that runs into the limit just stops.

### Re-reading a full conversation

Method: a history that fills the window minus ~1,200 tokens is loaded (`Chat.LoadHistory`). It starts with a fact
("the secret code is 7341") followed by filler text. The model is then asked for the fact (32 output tokens at most).
The time is for reading the whole history and answering. Each window size ran in a fresh process. The model recalled
the fact correctly in every run.

This is what opening a saved chat or compacting a chat costs, since LiteRT-LM has to read the whole conversation
again.

| Device | Model | 4k (~3,000 tokens) | 8k (~7,400) | 16k (~15,500) | 32k (~31,000) |
|---|---|---|---|---|---|
| Mac M1 | Gemma 4 E2B | 12 s | 27 s | 82 s | 262 s |
| Mac M1 | Gemma 4 E4B | 28 s | 61 s | 168 s | - |
| Pixel Fold | Gemma 4 E2B | 123 s | 342 s | - | - |

Memory (resident size of the process, including the memory-mapped model) with the window full:

| Device | Model | 4k | 8k | 16k | 32k |
|---|---|---|---|---|---|
| Mac M1 | Gemma 4 E2B | 2.9 GB | 4.1 GB | 4.6 GB | 5.2 GB |
| Mac M1 | Gemma 4 E4B | 5.0 GB | 5.5 GB | 6.9 GB | - |
| Pixel Fold | Gemma 4 E2B | 2.6 GB (2.0 GB of the phone's RAM left) | 4.9 GB (1.5 GB left) | - | - |

Neither 16k nor 32k was tried on the phone: with 1.5 GB left at 8k, Android would likely close the app, and a run
would take over 15 minutes.

### Normal messages

Within an open Gemma 4 conversation, LiteRT-LM only processes the new message. A short follow-up ("what is the code
plus one?") in a full conversation took **6.4 s at 4k and 7.6 s at 8k** on the Pixel Fold, so the window size hardly
affects normal back-and-forth.

### What the demo uses

| | Window | Backend |
|---|---|---|
| Gemma 4 E2B / E4B / 12B on Mac Catalyst | 8,192 (`ModelOption.DesktopContextTokens`) | GPU (Metal), fp32 (`ModelOption.GpuOnMac`, Settings → "Use the GPU") |
| Gemma 4 E2B / E4B on Windows | 8,192 | CPU |
| Gemma 4 E2B on Android | 4,096 | GPU (OpenCL), fp32 (`ModelOption.GpuOnAndroid`, Settings → "Use the GPU"), CPU if unavailable |
| Everything else | 4,096 | CPU |

Gemma 4 12B is only offered on Mac Catalyst: it needs about 8 GB of memory and is practical only on a GPU.

On a phone's CPU, even a 4k conversation takes about 2 minutes to read again (about 25 tokens per second). At 8k,
opening a long saved chat or compacting would take about 6 minutes. On Android, Gemma 4 E2B therefore runs on the GPU
(next section), where a full 4k conversation takes 8 s. Phones keep the 4k window anyway: at 8k it would still take
about 30 s.

## GPU (Android, Pixel Fold)

LiteRT runs models on an Android GPU through its OpenCL accelerator, `libLiteRtOpenClAccelerator.so`. This is a
LiteRT-LM prebuilt that our `libLiteRt.so` loads at run time, shipped in the optional
`Emgu.LiteRT.OpenCL.runtime.maui.android` package. The app must declare the device's `libOpenCL.so` with
`<uses-native-library>`. The Pixel Fold's Mali GPU (Tensor G2) has a public OpenCL driver.

### fp16 or fp32

LiteRT-LM's GPU backend computes activations in 16-bit floating point (fp16) by default. They can be set to 32-bit (fp32)
with `EngineSettings.ActivationDataType`. Gemma 4 E2B on the Pixel Fold, compared with its CPU:

| | CPU | GPU, fp16 (default) | GPU, fp32 |
|---|---|---|---|
| Re-reading a full 4k chat (~3,000 tokens) | 123 s | 5.3 s | 8.0 s |
| Re-reading a full 8k chat (~7,400 tokens) | 342 s | 16.4 s | 29.2 s |
| Re-reading a full 16k chat (~15,500 tokens) | - | 51 s | - |
| Short follow-up in a full 4k chat | 6.4 s | 0.7 s | 1.0 s |
| Short follow-up in a full 8k chat | 7.6 s | 0.9 s | 1.7 s |
| "What is the code plus one?" after a full 4k chat | 7342 ✓ | **73342 ✗** | 7342 ✓ |
| The same after a full 8k chat | 7342 ✓ | **73341 ✗** | 7342 ✓ |
| "What is the secret code?" after a full 16k chat | - | **73411 ✗** | - |
| Short chats (3 turns, no long history) | correct | correct | correct |
| App memory (resident), full 4k chat | 2.6 GB | 2.2–2.4 GB | 2.9 GB |
| App memory, full 8k chat | 4.9 GB | 2.4–2.6 GB | 3.3 GB |
| First load (builds the GPU cache) | under 3 s | 29.5 s | 26.9 s |
| Later loads | under 3 s | 2.6 s | 2.6 s |
| GPU cache next to the model | - | 0.75 GB | 0.75 GB |

The GPU cache files hold compiled GPU programs and converted weights (`<model>_..._mldrift_program_cache.bin` and
`_mldrift_weight_cache.bin`). They grow when the window size changes: probe runs at several sizes in a row left 2.35 GB
and 3.9 GB. The app always uses one size.

**Why fp32:** with fp16, Gemma 4 E2B gave wrong answers once a long conversation had been loaded: it doubled digits
("73342" for 7342, "73411" for 7341), at every window size tried. Short conversations were correct. The CPU, and the GPU
with fp32, answered every one of these correctly. The likely cause is fp16's limited precision over a long context: in
attention, each new token is weighed against thousands of earlier ones, and rounding errors add up. fp32 costs about 1.5×
the time and ~0.5–0.7 GB more memory. It is still 15× faster than the CPU at reading a conversation and about 6× faster
per reply. A model that is fast but misremembers numbers and codes from earlier in the chat is not useful, so the demo
uses fp32. The cache is the same size either way.

### Other findings

- LiteRT-LM's GPU top-k sampler (`libLiteRtTopKOpenClSampler.so`) added about 25 s to every model load (3 s → 30 s even
  with a warm cache). It didn't change speed or fix the wrong answers, so it isn't shipped: LiteRT-LM then picks the next
  token on the CPU.
- In the demo, with the GPU cache in place, Gemma 4 E2B loads in 2 s. Replies in a short chat took 1.1–1.8 s (the CPU
  takes ~6 s).
- Turning "Use the GPU" off reloads the model on the CPU in 1.3 s, continues the chat, and deletes the GPU cache.
  Turning it on again rebuilds the cache (31.5 s).
- Only Gemma 4 E2B was tested on the GPU. Gemma 4 E4B, the Qwen models, and images and audio (whose encoders stay on
  the CPU) were not, nor were other phones.

## GPU (Mac, Apple M1)

On macOS, LiteRT's GPU accelerator is the Metal one, `libLiteRtMetalAccelerator.dylib` (a LiteRT-LM prebuilt: arm64,
macOS 14+, only system frameworks), in the optional `Emgu.LiteRT.Metal.runtime.maui.macos` (Mac Catalyst) and
`Emgu.LiteRT.Metal.runtime.macos` (plain macOS apps) packages. Our `libLiteRt.dylib` loads it with dlopen and just its
file name, which on macOS only finds it on the library search path or in the current folder; a plain console app
started from another folder couldn't use the GPU, so `Emgu.LiteRT.LM` loads the plugin by its full path before
creating a GPU engine. Apple M1, 16 GB, 4k window, measured with `dotnet test`:

| Gemma 4 E2B | CPU | GPU, fp16 | GPU, fp32 |
|---|---|---|---|
| Re-reading a full 4k chat (~3,000 tokens) | 12 s | 2.7 s | 3.4 s |
| Writing a long answer | - | ~42 tokens/s | ~37 tokens/s |
| Short follow-up in the full chat | - | 0.2 s | 0.3 s |
| "What is the code plus one?" after the full chat | - | **732 ✗** (twice) | 7342 ✓ (twice) |
| Later loads (GPU cache in place) | - | 1.0 s | 1.0 s |

| Gemma 4 12B, GPU | fp16 | fp32 |
|---|---|---|
| Re-reading a full 4k chat | 37.5 s | 37.6 s |
| Writing a long answer | ~7 tokens/s | ~8.6 tokens/s |
| Short follow-up in the full chat | 2.2 s | 2.2 s |
| "What is the code plus one?" after the full chat | **7341 ✗** | 7342 ✓ |
| First load (download, hash check, GPU cache) | - | 231 s |
| Later loads | - | 3.3 s |
| GPU cache next to the model | - | 6.0 GB |

In the Mac Catalyst demo, with the model already downloaded, Gemma 4 12B's first load on the GPU (building the cache) took
41.7 s. Asked to write a C# palindrome check with "Think" on, it answered in 138 s with a two-pointer solution, an
explanation and examples; Gemma 4 E2B took 51 s and built a cleaned copy of the string with LINQ instead.

The Mac's GPU shows the same fp16 problem as the Pixel Fold's, and on the M1 fp32 costs little or nothing. So the
`Gemma4` classes themselves now use fp32 on the GPU (`Gemma4.CreateEngineSettings`), for every app, not just the demo.
Google's own numbers for Gemma 4 12B on a GPU are 15 tokens/s (M4 MacBook Air 16 GB) and 29 tokens/s (M4 Pro).

## GPU (Windows, RTX 3070)

Measured on 2026-10-17 with LiteRT-LM v0.18.0 and the source-built WebGPU bundle (`platforms/windows/README.windows-gpu.md`;
Direct3D 12), on a Windows 11 workstation with an Intel Xeon Silver 4210 (4 CPU threads used), 191 GB RAM and an NVIDIA
GeForce RTX 3070 (8 GB, driver 610.88). Gemma 4 E2B, thinking off, one fresh process per row
(`UnitTestLongChatBenchmark`, `EMGU_LONGCHAT=<cpu|gpu32|gpu16>:<window>`): the history (a fact, then filler) fills the
window less ~1,200 tokens, then the model is asked for the secret code, for the code plus one, and for a ~120-word story.

| Gemma 4 E2B | CPU 4k | CPU 8k | GPU fp32 4k | GPU fp32 8k | GPU fp16 4k | GPU fp16 8k |
|---|---|---|---|---|---|---|
| History read and recalled | 15.4 s | 46.6 s | 5.9 s | 4.1 s | 5.7 s | 3.2 s |
| "What is the secret code?" | 7341 ✓ | 7341 ✓ | 7341 ✓ | 7341 ✓ | 7341 ✓ | **734141** ✗ |
| "What is the code plus one?" | 7342 ✓ | 7342 ✓ | 7342 ✓ | 7342 ✓ | **73412** ✗ | **7341** ✗ |
| Short follow-up | 1.4 s | 1.6 s | 0.2 s | 0.2 s | 0.2 s | 0.2 s |
| Writing a long answer | 7.8 tokens/s | 7.1 tokens/s | 50 tokens/s | 48 tokens/s | 47 tokens/s | 44 tokens/s |
| Process memory at the peak (GPU memory not counted) | 2.8 GB | 5.6 GB | 1.1 GB | 1.2 GB | 1.1 GB | 1.4 GB |
| Load (GPU: cache already built for another size) | 0.5-0.7 s | 0.7 s | 11.4 s | 3.7 s | 10.7 s | 12.5 s |

- **fp16 has the same problem as on the Pixel Fold and the M1:** the GPU with 16-bit activations repeated or garbled the
  digits in both window sizes, while the CPU and the GPU with fp32 answered every question correctly. Windows therefore
  keeps `Gemma4`'s fp32 default (set by `Gemma4.CreateEngineSettings`).
- fp32 costs nothing measurable here: reading the history took 4-6 s against 3-6 s, and decode speed was 48-50 tokens/s
  against 44-47. The GPU reads a full 8k conversation 11 times faster than the CPU and writes 6-7 times faster.
- These are single runs on one machine, with the model and its caches already on disk; the loads include building the
  GPU cache the first time a window size is used. The CPU numbers use 4 threads, like the rest of this file.
- Not measured: Gemma 4 E4B and 12B (the 12B is CPU-only on Windows, see `platforms/windows/GPU-MODEL-COMPATIBILITY.md`),
  16k and 32k windows, images and audio, or other GPUs.

### The 2026-12-14 Gemma 4 E2B file: fp16, fp32 and the NPU

Measured on 2026-12-16 on the same machine (LiteRT-LM v0.20.1, the source-built WebGPU accelerator, NVIDIA's TensorRT-RTX
1.7.1 plugins for the "npu" backend, driver unchanged), `UnitTestLongChatBenchmark` as above (`EMGU_LONGCHAT=npu:<window>`
for the NPU; `EMGU_LONGCHAT_FILE=<path>` loads a file other than the pinned one). The new file is the one litert-community
published on 2026-12-14 ("Fixed the model quality issue when running on GPU"; TODO.md item 64); the old one, the pinned
file, is the control. One fresh process per run; ranges are over several runs: the new file's GPU rows twice (the second
time to sample GPU memory), the NPU rows four times (the first compiling the engines, then three with them compiled, old
and new alternating). GPU memory is the peak `nvidia-smi` reported during the run less what was in use before it (other
programs held ~4 GB), sampled every 0.25 s.

| E2B file | Backend | Window | "Secret code?" | "Plus one?" | History read and recalled | Writing a long answer | GPU memory |
|---|---|---|---|---|---|---|---|
| new | GPU fp32 | 4k | 7341 ✓ | 7342 ✓ | 3.6-4.0 s | 60-63 tokens/s | 1,651 MB |
| new | GPU fp16 | 4k | 7341 ✓ | 7342 ✓ | 4.2-7.4 s | 60-63 tokens/s | 1,435 MB |
| new | GPU fp32 | 8k | 7341 ✓ | 7342 ✓ | 3.7-4.1 s | 60-62 tokens/s | 2,420 MB |
| new | GPU fp16 | 8k | 7341 ✓ | 7342 ✓ | 3.8-4.3 s | 61-66 tokens/s | 1,802 MB |
| new | NPU (bf16) | 4k | 7341 ✓ | 7342 ✓ | 0.6-0.8 s | 141-153 tokens/s | 1,272-1,299 MB |
| new | NPU (bf16) | 8k | 7341 ✓ | 7342 ✓ | 0.8 s | 128-139 tokens/s | 1,317-1,366 MB |
| old | GPU fp32 | 4k | 7341 ✓ | 7342 ✓ | 3.8 s | 49 tokens/s | |
| old | GPU fp16 | 4k | 7341 ✓ | **73442** ✗ | 3.6 s | 54 tokens/s | |
| old | GPU fp32 | 8k | 7341 ✓ | 7342 ✓ | 3.5 s | 57 tokens/s | |
| old | GPU fp16 | 8k | **734141** ✗ | **7341** ✗ | 3.3 s | 49 tokens/s | |
| old | NPU (bf16) | 4k | 7341 ✓ | 7342 ✓ | 0.5-0.7 s | 138-149 tokens/s | 1,244-1,322 MB |
| old | NPU (bf16) | 8k | 7341 ✓ | 7342 ✓ | 0.8 s | 134-152 tokens/s | 1,318-1,366 MB |

- **The new file fixes fp16 on this GPU:** it answered every question at 4k and 8k, while the old file garbled the
  digits again as in October. One GPU, so `Gemma4` keeps its fp32 default until the others are checked (TODO.md item 64).
- **fp16 is not faster here, but smaller:** the same writing speed as fp32 (60-66 tokens/s), and 13% less GPU memory at
  4k (216 MB), 26% at 8k (618 MB): the saving grows with the window, as the conversation's cache halves. Process
  memory was the same (1.2-1.4 GB).
- **The NPU is 16-bit already:** `NvidiaTensorRt.Configure` sets NVIDIA's `LITERT_NVIDIA_TENSORRT_FP16_ACTIVATIONS=bf16`, as
  their benchmark does. bf16 keeps fp32's exponent range (the plugin's comment: "sidestepping overflow in reductions and
  exp-heavy regions"); it answered correctly with both files. The plugin's other choices are fp16 (any other value) and
  32-bit (unset), but its fast paths (the CUDA weight GEMV, windowed cache reads, the local-attention plugin) need 16-bit
  activations, so 32-bit isn't a practical option; fp16 wasn't tried.
- **The NPU against the GPU:** it read the history about 5 times faster (0.5-0.8 s against 3.6-4.3 s), wrote 2-2.5 times
  faster (128-153 tokens/s against 60-66) and used the least GPU memory (1.2-1.4 GB). Its first load of a file compiled
  the engines (183-200 s, 447 MB on disk for the new file); later loads, 8k included, took 3.1-3.7 s without compiling
  again. Each file has its own engine folder (named after the file), so the two files' engines didn't mix.
- **On the NPU the new file uses no less memory, and writes slower.** The three runs with the engines compiled, averaged
  (new against old): GPU memory 1,277 against 1,301 MB at 4k and 1,333 against 1,321 MB at 8k (the same, within the
  spread); process memory 1.13 against 1.04 GB (90 MB more, the same in every run); writing 143 against 148 tokens/s at
  4k (3% slower) and 130 against 148 at 8k (12% slower, no run overlapping). The file is 96 MB smaller on disk
  (2.48 against 2.59 GB). The first, compiling, runs had suggested the opposite speed order: single runs mislead here.
- **On the GPU the new file wrote faster:** 60-66 against 49-57 tokens/s (one or two runs each); loading took the same time.
- Not measured: windows above 8k, images and audio. E4B: the next section.

### The 2026-12-14 Gemma 4 E4B file

The same test, the same day and machine, with Gemma 4 E4B (`EMGU_LONGCHAT_MODEL=e4b`): the new file (revision `80a37bb0`,
3.49 GB) and the pinned one (`f254b5ba`, 3.66 GB) as the control. One run per GPU row; the NPU three times per window (the
range; the first run of the new file at each window compiled its engines). Other programs held ~4.2 GB of the 8 GB GPU.

| E4B file | Backend | Window | "Secret code?" | "Plus one?" | History read and recalled | Writing a long answer | GPU memory | Process memory |
|---|---|---|---|---|---|---|---|---|
| new | GPU fp32 | 4k | 7341 ✓ | 7342 ✓ | 2.8 s | 55 tokens/s | 3,532 MB | 1.8 GB |
| new | GPU fp16 | 4k | 7341 ✓ | 7342 ✓ | 2.9 s | 53 tokens/s | 3,144 MB | 1.9 GB |
| new | GPU fp32 | 8k | 7341 ✓ | 7342 ✓ | 4.7 s | 54 tokens/s | 4,366 MB | 2.3 GB |
| new | GPU fp16 | 8k | 7341 ✓ | 7342 ✓ | 4.1 s | 47 tokens/s | 3,690 MB | 2.1 GB |
| new | NPU (bf16) | 4k | 7341 ✓ | 7342 ✓ | 0.9 s (22.4 s the first time) | 109-115 tokens/s | 2,917-2,983 MB | 1.5 GB |
| new | NPU (bf16) | 8k | 7341 ✓ | 7342 ✓ | 1.4 s (62.2 s the first time) | 114-117 tokens/s | 3,069-3,089 MB | 1.4 GB |
| old | GPU fp32 | 4k | 7341 ✓ | 7342 ✓ | 2.8 s | 38 tokens/s | 3,233 MB | 1.6 GB |
| old | GPU fp16 | 4k | 7341 ✓ | 7342 ✓ | 4.6 s | 47 tokens/s | 3,205 MB | 1.6 GB |
| old | GPU fp32 | 8k | 7341 ✓ | 7342 ✓ | 3.9 s | 46 tokens/s | 3,716 MB | 2.4 GB |
| old | GPU fp16 | 8k | 7341 ✓ | **734** ✗ | 4.0 s | 50 tokens/s | 3,827 MB | 2.0 GB |
| old | NPU (bf16) | 4k | 7341 ✓ | 7342 ✓ | 0.9-1.1 s | 107-118 tokens/s | 2,889-3,004 MB | 1.3 GB |
| old | NPU (bf16) | 8k | 7341 ✓ | 7342 ✓ | 1.4 s | 105-109 tokens/s | 3,064-3,094 MB | 1.3 GB |

- **The old file's fp16 error is E4B's too, but rarer:** only the 8k "plus one" ("734"), where E2B's old file failed at
  both windows. The new file answered every question, fp16 included. As with E2B, one GPU: `Gemma4` keeps fp32.
- **fp16 saves GPU memory with the new file only:** 388 MB (11%) at 4k and 676 MB (15%) at 8k, at about the same speed
  (47-53 against 54-55 tokens/s). With the old file fp16 saved nothing (3,205 against 3,233 MB; 3,827 against 3,716).
- **The new file on the GPU:** faster with fp32 (54-55 against 38-46 tokens/s) but larger with it (3,532 against 3,233 MB at
  4k, 4,366 against 3,716 at 8k), about the same with fp16. Single runs.
- **The NPU:** the fastest and smallest again, about 2x the GPU's writing speed (105-117 tokens/s) with 2.9-3.1 GB of GPU
  memory. The two files are about the same there: writing 109-115 against 107-118 tokens/s at 4k and 114-117 against
  105-109 at 8k, the same GPU memory, the new file 0.1-0.2 GB more process memory.
- **E4B compiles its engines per window, E2B didn't:** the new file's first load at 4k and at 8k each compiled (262-267 s,
  793 MB on disk for both); E2B's 8k runs reused its 4k engines. The first reply after a compile was slow too (22 s and
  62 s to read the history, against 0.9-1.4 s afterwards). The old file's 8k engines were already on disk (from the coding
  agent's runs, 2026-12-07), so only its 4k load compiled (249 s).
- Not measured: windows above 8k, images and audio, the 12B (not updated on 2026-12-14).

## GPU (Ubuntu, Intel UHD 630)

Measured on 2026-12-16 with LiteRT-LM v0.20.1 and LiteRT's WebGPU accelerator built from source (`docs/native-builds.md`,
Linux; Dawn on Mesa's Vulkan driver), on Ubuntu 26.04 x64 with an Intel Core i5-10400 (4 CPU threads used) and its
integrated Intel UHD Graphics 630 (Comet Lake GT2). Gemma 4 E2B, thinking off, one fresh process per column
(`UnitTestLongChatBenchmark`, as above).

| Gemma 4 E2B | CPU 4k | CPU 8k | GPU fp32 8k |
|---|---|---|---|
| History read and recalled | 10.1 s | 29.2 s | 74.2 s |
| "What is the secret code?" | 7341 ✓ | 7341 ✓ | **garbage** ✗ |
| "What is the code plus one?" | 7342 ✓ | 7342 ✓ | **garbage** ✗ |
| Short follow-up | 0.6 s | 0.8 s | 7.4 s |
| Writing a long answer | 25.1 tokens/s | 20.3 tokens/s | 7.9 tokens/s |
| Process memory at the peak (GPU memory not counted) | 3.0 GB | 5.7 GB | 0.9 GB |
| Load | 0.5 s | 0.7 s | 9.4 s (GPU cache present) |

- **Don't use this GPU for Gemma 4.** It is 2.5x slower than the CPU to read a conversation and 2.6x slower to write, and
  after a ~7,000-token history its answers were nonsense in mixed languages (a short chat, `TestGemma4E2BChatGpu`, did
  answer Paris and Berlin correctly).
- **It mostly fails to load.** Only once did it compile the model for the GPU (the first `TestGemma4E2BChatGpu`, at the
  default 8k window, with no GPU cache yet); every later compile - another window (4k), fp32 or fp16, with or without
  the vision and audio encoders, 4 threads or the default, the GPU caches moved away - lost the device while the engine
  was created (Dawn: "vkQueueSubmit failed with VK_ERROR_DEVICE_LOST"; Mesa: "i915_queue_exec_locked ... failed: Bad
  address"). Loads that found that first run's GPU cache (same settings) worked. The cause wasn't found (Mesa's Gen9
  driver, or Dawn's host-mapped buffers, `enable_host_mapped_pointer=1`, are the suspects).
- The vision models do run on it (MobileNet, YOLOX-Nano, PicoDet and MediaPipe's face, hand and holistic trackers pass
  their GPU tests), but weren't timed.
- Not measured: a discrete GPU on Linux (Vulkan on an NVIDIA or AMD card), other Intel generations.

## Token costs

Method: a single message sent with the window set to 128 tokens, so that LiteRT-LM's error reports the message's exact
size.

| Input | Tokens |
|---|---|
| Text | `LanguageModel.CountTokens` (the model's tokenizer). For a ~5,100-token history it estimated 5,100 against LiteRT-LM's 5,136 |
| Chat template, per message | ~8 |
| Image, 1024×1024, Gemma 4 E2B | ~260 (269 with "Hi" and the template) |
| Image, 1024×1024, Qwen3.5 0.8B VL | ~260 (271 with "Hi" and the template) |
| Audio, Gemma 4 E2B | ~25 per second (`audio_sample.wav`, 5.8 s: 156 with "Hi" and the template) |

The chat page's estimate uses 270 per image, 25 per second of audio, and 8 per message. It also counts 450 per web
search step and, until the conversation is rebuilt, the reply's thinking. It sets aside 1,024 tokens for the reply,
plus 50 for the chat template or 600 for the agent's instructions and tools.

## Compaction (Mac Catalyst, Gemma 4 E2B, 4k window)

Two ~1,700-token messages after a message with three facts (name, cat, project codename) took the chat over the
limit:

- The model summarized the first exchange, and the second message was answered within about 10 s, including the
  summary.
- Asked afterwards, the model answered "Your cat is called Miso, and your project codename is BLUE HERON." After the
  saved chat was reopened, it answered "Your name is Kenji."
- Qwen3 0.6B wrote poor summaries: it copied the instructions' example and repeated itself. The small models drop
  earlier messages instead of summarizing them.

## Model loading (Pixel Fold, Gemma 4 E2B)

| | Time |
|---|---|
| First load after download | 11 s (9 s of it is a one-time SHA-256 check of the 2.6 GB file) |
| Later loads | under 3 s |
| Engine creation on the Mac (file already checked) | 0.2–1.6 s |
