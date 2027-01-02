# Packaging

The NuGet packages, the native runtime packages and their add-ons, and versioning. Moved here from CLAUDE.md, which keeps the short version.

## Packages

- **Packaging**: `Emgu.LiteRT`, `Emgu.TF.Lite` (csproj, `AssemblyName`, nuget `PackageId` and C# namespace all `Emgu.TF.Lite` — they briefly diverged, with the folder and then the csproj/AssemblyName/PackageId each renamed to `Emgu.LiteRT.Tflite` and later moved back) and `Emgu.LiteRT.Util` each produce their own nuget package (`IsPackable=True`/`GeneratePackageOnBuild=True` in their CMake-generated `Directory.Build.props`) — they used to ship bundled into a single `Emgu.LiteRT` package (via `PrivateAssets="all"` ProjectReferences plus an `IncludeReferencedProjectsInPackage` target), but were split so each can be installed independently.
- `Emgu.TF.Lite` and `Emgu.LiteRT` both `ProjectReference` `Emgu.LiteRT.Util.csproj` with no `PrivateAssets` (their `UnmanagedObject`-derived types need it to compile), which NuGet turns into a normal package dependency on `Emgu.LiteRT.Util` when packing since the referenced project is itself packable; `Emgu.LiteRT` has no reference to `Emgu.TF.Lite` at all, since its code never used it — that was only ever packaging-bundling, not a real dependency.
- Every package ID except `Emgu.TF.Lite`'s, `Emgu.TF.Lite.ImageIO`'s and `Emgu.TF.Lite.runtime.windows`'s (each a literal string, not derived from the `Emgu.LiteRT` root) comes from `EMGU_LITERT_NUGET_ID` (`Emgu.LiteRT`) in the top-level `CMakeLists.txt` — `Emgu.LiteRT.Util`, `Emgu.LiteRT.Tflite.Models`, `Emgu.LiteRT.runtime.{macos,windows,ubuntu,debian-*,maui.*}` — and their underlying projects mostly keep `Emgu.TF.Lite.*` names or namespaces too (e.g. `Emgu.TF.Lite.Models/NetStandard/Emgu.TF.Lite.Models.csproj`), same as `Emgu.TF.Lite/NetStandard/Emgu.TF.Lite.csproj` itself (no longer an exception now that its csproj/AssemblyName/PackageId moved back off `Emgu.LiteRT.Tflite`).
- Projects that use `Emgu.TF.Lite`/`Emgu.LiteRT.Util` types (`Emgu.TF.Lite.Models`, the MAUI runtime projects) now `ProjectReference` all three with no `PrivateAssets`, so their own packages correctly depend on all three.
- **Linux package ids carry the distro version, as Emgu CV's do** (since 2026-11-05): `Emgu.LiteRT.runtime.ubuntu-<version>-<arch>` / `Emgu.LiteRT.LM.runtime.ubuntu-<version>-<arch>` (e.g. `ubuntu-26.04-x64`; before, `ubuntu.24.04-x64` style, hard-coded to that when packaged off Ubuntu) and `Emgu.LiteRT.runtime.debian-<release>-<arch>` / `Emgu.LiteRT.LM.runtime.debian-<release>-arm64` (e.g. `debian-trixie-arm64`; before, `debian-arm64`). The old ids get no further versions. The folders inside the packages are portable RIDs: `runtimes/linux-x64/native` (Ubuntu x64; `runtimes/linux-arm64/native` for Ubuntu arm64) since 2026-12-15, `runtimes/ubuntu-x64/native` before; `runtimes/linux-arm64/native` and `runtimes/linux-arm/native` for Debian. The version comes from `ubuntu_version.txt` / `debian_version.txt`, which `platforms/ubuntu/*/bazel_build_litert` and `platforms/debian/*/bazel_build_litert` and `cmake_build_tflite` write next to the libraries (from `/etc/os-release`), so another machine can package them; without it, CMake asks `lsb_release` when it runs on that distro, else leaves the version out with a warning (`EMGU_READ_DISTRO_VERSION` in the top-level `CMakeLists.txt`). Ubuntu is one package named after the architecture it holds (x64 when both folders exist).
- **Each Linux package ships `build/<id>.props` with `<UseRidGraph>true</UseRidGraph>`** (`cmake/UseRidGraph.props.in`, as Emgu CV's packages do): since .NET 8 the SDK and the host only know portable RIDs, so without the full RID graph a portable app ignores `runtimes/ubuntu-x64/native`, and `DllImport("liblitert-lm")` etc. fail. Until 2026-11-05 the base Ubuntu package also packed its files into `runtimes/runtimes/ubuntu-*/native` (doubled since 2022), which NuGet doesn't treat as native assets.
- **The Ubuntu packages' files moved from `runtimes/ubuntu-x64/native` to `runtimes/linux-x64/native` (2026-12-15).** On
  Ubuntu 26.04 an app built without a runtime identifier found none of them: the app's RID is `ubuntu.26.04-x64`, and the RID
  graph of Ubuntu's own .NET 10 (`/usr/lib/dotnet`) knows only `ubuntu.26.04-x64 -> linux-x64 -> ...`, without `ubuntu-x64`, so
  the host matched nothing in `runtimes/ubuntu-x64/native` and `DllImport("liblitert-lm")` failed (`COREHOST_TRACE=1` showed
  "Filtering RID assets" with no match; Ubuntu's SDK also rejects `-r ubuntu-x64` unless `UseRidGraph` is set on the command
  line). `linux-x64` is matched by every .NET on Linux; the package ids still carry the Ubuntu version, so an app picks the
  build for its release by the package it references, as the Debian packages always did (`linux-arm64`). The `UseRidGraph`
  props are no longer needed and stay. The test project didn't show it: it copies `lib/runtimes/ubuntu-x64/native` (the build
  folder, unchanged) next to the tests. Emgu CV's Ubuntu packages (`runtimes/ubuntu-x64`) may have the same problem there
  (not tried).
- **`Emgu.TF.Lite.runtime.ubuntu.<version>-<arch>`** (2026-11-09; `EMGU_TFLITE_UBUNTU_NUGET_ID`, `cmake/Emgu.TF.Lite.runtime.ubuntu.Package.{nuspec,README.md}.in`, `platforms/nuget/Emgu.TF.Lite.runtime.ubuntu/`) holds `libtfliteextern.so`, as `Emgu.TF.Lite.runtime.windows` holds `tfliteextern.dll`; `Emgu.LiteRT.runtime.ubuntu-<version>-<arch>` keeps only `libLiteRt.so`. It is TFLite-versioned (`EMGU_TFLITE_PACKAGE_VERSION`, e.g. 2.23.0.N) and depends on that package (`libtfliteextern.so` links `libLiteRt.so`, which contains TensorFlow Lite) and on the managed `Emgu.TF.Lite`. Its id keeps the dot (`ubuntu.26.04-x64`, `NUGET_NATIVE_PLATFORM_ID_UBUNTU_TFLITE`), unlike the `Emgu.LiteRT.*` Linux ids, so it continues the packages already on nuget.org (`Emgu.TF.Lite.runtime.ubuntu.24.04-x64` 2.19/2.20, which held one self-contained 9.7 MB `libtfliteextern.so` under the doubled `runtimes/runtimes/ubuntu-x64/native` and depended on `Emgu.TF.Lite`). Checked with a console app restoring from `platforms/nuget/` on Ubuntu 26.04 (MobileNet loaded, TF Lite 2.23.0): a portable build works (the package's `UseRidGraph` props), and so does `-r ubuntu-x64` when the app itself sets `UseRidGraph` (otherwise NETSDK1083); `-r ubuntu.26.04-x64` and `-r linux-x64` don't find the libraries - the same for every Linux package here, since their files are under `runtimes/ubuntu-x64/native`.
- **`Emgu.TF.Lite.runtime.debian-<release>-arm64` / `-arm`** (2026-11-09; `EMGU_TFLITE_DEBIAN_{ARM64,ARM}_NUGET_ID`, one template for both, `cmake/Emgu.TF.Lite.runtime.debian.Package.{nuspec,README.md}.in`, `platforms/nuget/Emgu.TF.Lite.runtime.debian-{arm64,arm}/`) do the same for Debian: `libtfliteextern.so` in its own TFLite-versioned package, and `Emgu.LiteRT.runtime.debian-<release>-<arch>` keeps `libLiteRt.so`. The ids follow the other Debian ones (`debian-trixie-arm64`, dash, no dot: nothing earlier on nuget.org to continue). Each depends on the managed `Emgu.TF.Lite` and, when `libLiteRt.so` is in the folder, on the base Debian package (the Bazel build's `libtfliteextern.so` links `libLiteRt.so`; `cmake_build_tflite`'s links TensorFlow Lite in statically, so then there is no `libLiteRt.so` dependency). Checked on a Raspberry Pi 4 (Debian trixie arm64): `Emgu.TF.Lite.runtime.debian-trixie-arm64` holds `runtimes/linux-arm64/native/libtfliteextern.so` and its props, and a portable net10.0 console app referencing only it, restored from `platforms/nuget/`, got `libLiteRt.so` through the dependency and printed TF Lite 2.23.0.
- **`Emgu.TF.Lite.runtime.macos`** (2026-11-09; `EMGU_TFLITE_MACOS_NUGET_ID`, `cmake/Emgu.TF.Lite.runtime.macos.Package.{nuspec,README.md}.in`, `platforms/nuget/Emgu.TF.Lite.runtime.macos/`) holds the universal `libtfliteextern.dylib` (148 KB, a wrapper that links `@rpath/libLiteRt.dylib`), as the Windows and Ubuntu ones do; TFLite-versioned, depending on `Emgu.LiteRT.runtime.macos` and the managed `Emgu.TF.Lite`. `Emgu.LiteRT.runtime.macos` keeps only `libLiteRt.dylib`, and with LiteRT-LM in `Emgu.LiteRT.LM.runtime.macos` the macOS packages now split as on Windows and Ubuntu. The macOS packages are built only when `lib/runtimes/osx/native/libLiteRt.dylib` exists (`HAVE_MACOS_LITERT`; CMake warns otherwise). Neither id was on nuget.org before. Checked with a console app restoring from `platforms/nuget/` and referencing only this package: portable and `-r osx-arm64` builds load TF Lite 2.23.0 and create an `Interpreter`. The Mac Catalyst package (`Emgu.LiteRT.runtime.maui.macos`) still carries both dylibs.
- **`Emgu.TF.Lite.runtime.webassembly`** (2026-12-23; `EMGU_TFLITE_WEBASSEMBLY_NUGET_ID`, `Emgu.LiteRT.Runtime/WebAssembly/`, props/README from `cmake/Emgu.TF.Lite.runtime.webassembly.*.in`) is for Blazor WebAssembly apps: `build/native/tfliteextern.a` and a `build/*.targets` file that adds it to the app's `NativeFileReference`, as Emgu CV's `Emgu.CV.runtime.webassembly`. TFLite-versioned, depending on `Emgu.TF.Lite`. Built by `platforms/emscripten/cmake_build_litert` (`docs/native-builds.md`, "WebAssembly"); its target framework is the .NET version whose Emscripten compiled the library.
- `Emgu.LiteRT.LM.Server` (2026-11-05, TODO item 29): its own package (`EMGU_LITERT_LM_SERVER_NUGET_ID`, `netstandard2.0;net8.0`, props/README from `cmake/Emgu.LiteRT.LM.Server.*.in`), depending only on `Microsoft.Extensions.AI.Abstractions` - no LiteRT, so any app can serve any `IChatClient`; `Emgu.LiteRT.LM.Maui.OpenAI` references it for the Mac's serving feature.
- `Emgu.TF.Lite/Toolbox.cs`'s tfliteextern image helpers (`Pixel32ToPixelFloat` etc.) are in `Emgu.TF.Lite.Toolbox`, not `Emgu.LiteRT.Util.Toolbox` — a partial class can't span the two assemblies.

## LiteRT-LM native libraries

- `liblitert-lm` (no `libGemmaModelConstraintProvider` since LiteRT-LM v0.21.0) is packaged, when present, in its own `Emgu.LiteRT.LM.runtime.macos` nuget package (top-level `CMakeLists.txt`; depending on `Emgu.LiteRT.runtime.macos` for `libLiteRt.dylib`, built only when `lib/runtimes/osx/native/liblitert-lm.dylib` exists - `HAVE_MACOS_LITERT_LM`; until 2026-11-09 these dylibs were in `Emgu.LiteRT.runtime.macos` itself), `Emgu.LiteRT.Runtime/Mac`'s `.projitems`, the MAUI Android runtime (`arm64-v8a`/`x86_64`), and - on Windows, where it's built separately by `bazel_build_litert.ps1` rather than bundled with `libLiteRt.dll`/`tfliteextern.dll` - its own `Emgu.LiteRT.LM.runtime.windows` nuget package (depending on `Emgu.LiteRT.runtime.windows` for `libLiteRt.dll`), built only when `lib/runtimes/win-x64/native/liblitert-lm.dll` exists (`HAVE_WINDOWS_LITERT_LM`).
- `libomniextern` (Emgu's C API over LiteRT-LM's OmniEngine: speech recognition, Emgu.LiteRT.LM's `SpeechToTextEngine`; `libasrextern` before LiteRT-LM v0.19.0) goes next to `liblitert-lm` wherever that is packaged, each guarded on its own file existing: `Emgu.LiteRT.LM.runtime.macos` and `Emgu.LiteRT.Runtime/Mac`'s `.projitems` (`libomniextern.dylib`), `Emgu.LiteRT.LM.runtime.maui.android` (`libomniextern.so`, arm64-v8a/x86_64; since 2026-11-20 it links dynamically against `liblitert-lm.so` through its `$ORIGIN` RUNPATH, as on iOS, instead of carrying its own copy of the runtime, so the two are in the same package and the same ABI folder or the app fails to load it; the pair is 3.9 MB smaller, see `docs/native-builds.md`), `Emgu.LiteRT.LM.runtime.maui.ios` (`omniextern.xcframework`), `Emgu.LiteRT.LM.runtime.maui.macos` (Mac Catalyst, the macOS dylib), `Emgu.LiteRT.LM.runtime.windows`, `Emgu.LiteRT.LM.runtime.ubuntu-*` (excluded from the base Ubuntu package's `*.so` glob) and `Emgu.LiteRT.LM.runtime.debian-<release>-arm64` (likewise excluded from the base Debian package; with `liblitert-lm.so`, and with the two prebuilts only from a `LITERT_LM_PREBUILTS=1` build, each file guarded on existing - the default Debian build has none, see `docs/native-builds.md`). Parakeet's weights it runs are CC-BY-4.0 (downloaded by the app, not packaged).
- On macOS (and Mac Catalyst) `liblitert-lm.dylib` links `libwebgpu_dawn.dylib` since LiteRT-LM v0.19.0 (Google's prebuilt Dawn, 15 MB, for its WebGPU sampler), but loads without it since 2026-11-29 (`platforms/macos/weak_dawn_dependency.py`, `docs/native-builds.md`): Dawn ships with the WebGPU accelerator in the optional `Emgu.LiteRT.WebGPU.runtime.macos` / `.maui.macos` packages (below), not in the LM ones. So does `liblitert-lm.so` on Linux (`libwebgpu_dawn.so`, shipped in `Emgu.LiteRT.LM.runtime.ubuntu` and left out of `Emgu.LiteRT.runtime.ubuntu`). Android and iOS don't link it. On Windows `liblitert-lm.dll` only delay-loads `webgpu_dawn.dll` (LiteRT-LM's prebuilt, 13 MB), for GPU sampling: it loads and runs on the CPU without it, so `Emgu.LiteRT.LM.runtime.windows` leaves it out and only the optional `Emgu.LiteRT.WebGPU.runtime.windows` ships it (before 2026-11-03 both did, so an app with both packages got two copies of it). `bazel_build_litert.ps1` still copies it next to the library, for local runs and the GPU bundle. (`Emgu.LiteRT.WebGPU.runtime.windows` was `Emgu.LiteRT.GPU.runtime.windows` until 2026-11-29, renamed to match the macOS `WebGPU` packages; the old id was never published.)

## The LiteRT-LM add-ons for iOS and Mac Catalyst

- Like Android's LM natives, they ship in a separate add-on rather than the base `Emgu.LiteRT.runtime.maui.ios`: `Emgu.LiteRT.Runtime/Maui/LM/iOS/Emgu.LiteRT.LM.runtime.maui.ios.csproj` (an iOS binding project with nothing to bind, `NoBindingEmbedding`, depending on the base iOS runtime; package `Emgu.LiteRT.LM.runtime.maui.ios`, props/README from `cmake/Emgu.LiteRT.LM.runtime.maui.ios.*.in`) embeds the xcframeworks (`NativeReference Kind=Framework`, when present; the package carries them in its `.resources.zip`), and the `Emgu.LiteRT.LM.runtime.maui` aggregator gets an ios TargetFramework and a PackageReference to it only when `lib/ios/LiteRtLm.xcframework` exists (`EMGU_LITERT_LM_MAUI_IOS_TFM`), so hosts that never built it don't try to restore it.
- **Mac Catalyst** has no LiteRT-LM build (Bazel has no Catalyst platform, and LiteRT-LM ships prebuilt libraries only for macOS, iOS and Android), but dyld lets a Catalyst process load (not link) a macOS dylib, so the add-on `Emgu.LiteRT.Runtime/Maui/LM/Mac/Emgu.LiteRT.LM.runtime.maui.macos.csproj` (a plain maccatalyst library, package `Emgu.LiteRT.LM.runtime.maui.macos`, depending on the base `Emgu.LiteRT.runtime.maui.macos`) ships the macOS arm64 `liblitert-lm.dylib` plus `libGemmaModelConstraintProvider.dylib` from `lib/runtimes/osx/native/` as `None` items copied to output/publish (so a referencing app puts them in `Contents/MonoBundle`) and packed under `runtimes/maccatalyst-arm64/native`; `Emgu.LiteRT.LM`'s `LiteRtLmLibrary` is `liblitert-lm` on Catalyst (which also defines `__IOS__`).
- The base `Emgu.LiteRT.runtime.maui.macos` ships the macOS `libtfliteextern.dylib` and `libLiteRt.dylib` (universal) the same way, under `runtimes/maccatalyst-arm64/native` and `maccatalyst-x64/native`, so the add-on's `liblitert-lm.dylib` finds `libLiteRt.dylib` beside it. Until 2026-11-09 the base package force-loaded a static Catalyst `tfliteextern` (`DllImport("__Internal")`) with its own TFLite, and the add-on carried `libLiteRt.dylib`.
- The aggregator's maccatalyst TFM/PackageReference is likewise only generated when `lib/runtimes/osx/native/liblitert-lm.dylib` exists (`EMGU_LITERT_LM_MAUI_MACCATALYST_TFM`).
- Apple Silicon only, like `liblitert-lm.dylib`.
- Verified (with the static `tfliteextern`, before 2026-11-09): the Catalyst demo ran Qwen3 multi-turn while its `tfe*` API kept working in the same process, and `Emgu.LiteRT.LM`'s iOS `DllImport("__Internal")` resolves against the linked framework - verified in an iOS 27 simulator: the MAUI demo downloaded and ran Qwen3, streaming and multi-turn.

## Versioning

- **Each package's README and release notes say what it is based on**, the version its own number starts with: `Emgu.LiteRT.LM*` and `Emgu.LiteRT.NVIDIA.*` "the 0.21.0 release of Emgu LiteRT LM" (`EMGU_LITERT_LM_BASED_ON`), the other `Emgu.LiteRT*` "the 2.5.0 release of Emgu LiteRT" (`EMGU_LITERT_BASED_ON`), `Emgu.TF.Lite*` "the 2.23.0 version of Emgu TF Lite" (`EMGU_TFLITE_BASED_ON`). All of them link to the same documentation and release note, those of the LiteRT version (2.5.0): `EMGU_LITERT_DOCUMENT_URL` and `EMGU_LITERT_RELEASE_NOTE_URL`. The top-level `CMakeLists.txt` sets all five, the only place the wording, versions and addresses are written.
- There is no `tensorflow/` submodule — it was removed once the Windows CMake path was proven to work without it (LiteRT downloads the TF source it needs itself). The overall package version (`CPACK_PACKAGE_VERSION_*` in the top-level `CMakeLists.txt`, and `litertextern/tfliteextern/CMakeLists.txt`'s own version) is read from `litert/litert/version.bzl` (`LITERT_EXPERIMENTAL_VERSION`) via `cmake/modules/LitertVersion.cmake`, plus the git commit count. Exception: the TFLite-versioned packages (every `Emgu.TF.Lite*`: `Emgu.TF.Lite`, `.Models`, `.ImageIO` - LiteRT-versioned until 2026-12-30 - and `.runtime.*`) use the TFLite version, i.e. TensorFlow's `TF_VERSION` (`EMGU_TFLITE_PACKAGE_VERSION` = `<TF_VERSION>.<commit count>`, e.g. 2.22.0.N). Every native build writes a `tflite_version.txt` next to its libraries (the Bazel scripts from `$(bazel info output_base)/external/org_tensorflow/tensorflow/tf_version.bzl`, the CMake build from the TensorFlow it downloads), the same way as `tflite_with_xnnpack.txt`; the top-level `CMakeLists.txt` reads all of them under `lib/` (highest wins, with a warning if they differ - e.g. a CMake-built 2.21.0 next to Bazel-built 2.22.0) and falls back to the LiteRT version when there are none. The root `Directory.Build.props` (from `cmake/Directory.Build.props.in`, imported at the end of each project's own props) only sets `Version` when the project hasn't, so the Tflite projects' version isn't overridden. The MAUI runtime's `PackageReference` to `Emgu.TF.Lite.runtime.windows` uses that version too; `ProjectReference`s to the Tflite projects pick it up automatically.

## NVIDIA TensorRT-RTX packages (Windows, the "npu" backend)

- **`Emgu.LiteRT.NVIDIA.runtime.windows`** (`EMGU_LITERT_NVIDIA_WINDOWS_NUGET_ID`, versioned with the LiteRT-LM packages):
  LiteRT's NVIDIA compiler plugin and dispatch library from `lib\runtimes\win-x64\nvidia` (`bazel_build_litert.ps1` builds them
  when it finds CUDA 12.9 and `TENSORRT_RTX_ROOT`), in `runtimes/win-x64/native`. It depends on the matching
  `Emgu.LiteRT.LM.runtime.windows` (whose patched `liblitert-lm.dll` can set the compiler plugin folder), and on NVIDIA's runtimes:
- **`Emgu.runtime.windows.tensorrt.rtx`** (`EMGU_TENSORRT_RTX_NUGET_ID`): NVIDIA's `tensorrt_rtx_1_7.dll` from the SDK in
  `TENSORRT_RTX_ROOT` (or `-DEMGU_TENSORRT_RTX_ROOT`), versioned as TensorRT-RTX (1.7.1.116, from `NvInferVersion.h`), named and
  laid out like Emgu CV's `Emgu.runtime.windows.cuda.*` packages (versioned as CUDA): the DLL in `runtimes/win-x64/native`, NVIDIA's
  license agreement as `LICENSE.txt` (`platforms/nuget/Emgu.runtime.windows.tensorrt.rtx/LICENSE.txt`, saved from NVIDIA's page:
  the SDK zip has none), a `build/net461` targets file for .NET Framework projects, and `_._` placeholders under
  `build/netstandard2.0` so modern .NET doesn't take it for a .NET Framework-only package (NU1701). 83 MB.
- **`cudart64_12.dll`** comes from Emgu CV's **`Emgu.runtime.windows.cuda.rt`**. Emgu CV publishes it for CUDA 11.1 to 13.5 but
  not 12.9, which the plugins are built with, so this repository builds **12.9.79** too (`EMGU_CUDART_VERSION`; the CUDA 12.9
  toolkit, found through `CUDA_PATH_V12_9` or its default folder: `HAVE_WINDOWS_CUDART_12`): the same id, title, description and
  files as Emgu CV's published 12.8.100 (`cudart64_12.dll`, `curand64_10.dll`, NVIDIA's CUDA EULA as `CUDA_EULA.txt`, which
  CMake copies from the toolkit's `LICENSE`: nuget can't rename an extensionless file in a nuspec), plus the `net461` targets
  and `_._` placeholders. 66 MB. It is versioned as the CUDA runtime library itself: the toolkit's `version.json`, `cuda_cudart`
  (12.9.79 in CUDA 12.9 Update 2, whose toolkit is 12.9.2; `cudart64_12.dll` describes itself as "NVIDIA CUDA Runtime, Version
  12.9.79"). Emgu CV versions its builds of this package with NPP's build number instead (`NPP_VER_BUILD` in `npp.h`: CUDA
  13.2's 44 and 13.5's 93 give its 13.2.44 and 13.5.93; CUDA 12.9's would be 12.9.87), which says nothing about the runtime.
  The NVIDIA package depends on `[12.9.79,13.0)` when it is built, else on Emgu CV's published `[12.8.100,13.0)`, whose 12.8
  runtime also ran the plugins (the CUDA runtime is compatible within a major version).
- `build_emgu_litert.ps1 -NugetFlag nuget` builds the CUDA runtime package when CUDA 12.9 is installed, and the other two when
  `TENSORRT_RTX_ROOT` names the SDK (and the plugins exist for the plugin package); CMake only defines their targets then
  (`HAVE_WINDOWS_CUDART_12`, `HAVE_WINDOWS_TENSORRT_RTX`, `HAVE_WINDOWS_LITERT_NVIDIA`).
- Checked 2026-12-07: a new console app referencing only `Emgu.LiteRT.NVIDIA.runtime.windows` (the local packages and nuget.org),
  with `TENSORRT_RTX_ROOT` unset, got every native file in `runtimes\win-x64\native`, `cudart64_12.dll` from 12.9.79;
  `NvidiaTensorRt.Find` took NVIDIA's DLLs from there, and Gemma 4 E2B answered on the NPU. With Emgu CV's published 12.8.100
  instead, it answered too.
- NVIDIA's licenses: TensorRT-RTX's agreement and the CUDA EULA allow distributing their runtimes as incorporated into an
  application with material functionality of its own (the CUDA EULA lists the CUDA runtime as redistributable); neither speaks
  of packages for other developers. Emgu CV ships its CUDA packages the same way.

## NVIDIA TensorRT-RTX packages (Ubuntu x64)

The same three packages for Ubuntu x64 (2026-12-15), built by CMake on Linux when their files are there (`HAVE_LINUX_CUDART_12`,
`HAVE_LINUX_TENSORRT_RTX`, `HAVE_UBUNTU_LITERT_NVIDIA`; see `platforms/ubuntu/README.ubuntu-tensorrt.md` for building the plugins):

- **`Emgu.LiteRT.NVIDIA.runtime.ubuntu-<version>-x64`** (`EMGU_LITERT_NVIDIA_UBUNTU_NUGET_ID`, versioned with the LiteRT-LM
  packages): the two plugins from `lib/runtimes/ubuntu-x64/nvidia` in `runtimes/linux-x64/native`, like the other Ubuntu
  packages. It depends on the matching `Emgu.LiteRT.LM.runtime.ubuntu-<version>-x64` (the patched
  `liblitert-lm.so`) and on NVIDIA's runtimes, which aren't tied to a distro, so their packages are named `linux` and put their
  files in `runtimes/linux-x64/native`:
- **`Emgu.runtime.linux.tensorrt.rtx`** (`EMGU_TENSORRT_RTX_LINUX_NUGET_ID`): `libtensorrt_rtx.so.1` (221 MB, 88 MB packed)
  from the SDK's `lib` folder (`TENSORRT_RTX_ROOT` or `-DEMGU_TENSORRT_RTX_ROOT`), versioned as TensorRT-RTX (1.7.1.116); it
  needs no other NVIDIA library. NVIDIA's agreement is the Windows package's `LICENSE.txt` (one agreement for every platform),
  copied by CMake.
- **`Emgu.runtime.linux.cuda.rt`** (`EMGU_CUDART_LINUX_NUGET_ID`): `libcudart.so.12` from `CUDA_HOME` or
  `/usr/local/cuda-12.9`, versioned as the runtime library (`version.json`'s `cuda_cudart`, 12.9.79), with the toolkit's
  `EULA.txt` as `CUDA_EULA.txt`; the plugin package depends on `[12.9.79,13.0)`.
- `NvidiaTensorRt.Find` looks for NVIDIA's libraries in the plugin folder, the app's folder and `runtimes/linux-x64/native`
  before `TENSORRT_RTX_ROOT` and CUDA's folders.
- Checked 2026-12-15 on Ubuntu 26.04 (WSL2, RTX 3070, Ubuntu's .NET 10): a new console app referencing only
  `Emgu.LiteRT.LM.Models` and the plugin package (local packages and nuget.org), with `TENSORRT_RTX_ROOT` and `CUDA_HOME` unset,
  built without a runtime identifier: all nine native files in `runtimes/linux-x64/native`, `NvidiaTensorRt.Find` took NVIDIA's
  from there, and Gemma 4 E2B answered "Paris" on the NPU (3.9 s to load from the engine cache). Before the move to `linux-x64`
  (above) it worked only when built with `-r ubuntu-x64 -p:UseRidGraph=true`.

## GPU accelerator packages (OpenCL, Metal)

- **Android, OpenCL.** LiteRT's OpenCL accelerator `libLiteRtOpenClAccelerator.so` is a LiteRT-LM prebuilt
  (`prebuilt/android_{arm64,x86_64}`; self-contained, using only Android system libraries). `platforms/android/bazel_build_litert`
  copies it to `lib/android/<abi>/`, and the optional `Emgu.LiteRT.OpenCL.runtime.maui.android` package embeds it
  (`Emgu.LiteRT.Runtime/Maui/OpenCL/Android/`; props and README from `cmake/Emgu.LiteRT.OpenCL.runtime.maui.android.*.in`;
  `EMGU_LITERT_OPENCL_MAUI_ANDROID_NUGET_ID`). It has arm64-v8a and x86_64 only and depends on
  `Emgu.LiteRT.runtime.maui.android`; nothing depends on it. It is a LiteRT plugin, so `CompiledModel` can use it with
  `HwAccelerators.Gpu` too, though only LiteRT-LM was tested. The demo references it.
- **Duplicate native libraries in the Android add-ons.** When an add-on is packed, .NET for Android unpacks the referenced
  base project's `.aar` (`obj/.../lp/<n>/jl/jni/`) and adds its `libLiteRt.so` and `libtfliteextern.so` to the add-on's
  `EmbeddedNativeLibrary` items (with `%(OriginalFile)` set), which put another copy of them for every ABI into the add-on's
  `.aar`. So both add-ons - this one and `Emgu.LiteRT.LM.runtime.maui.android` - have an
  `EmguExcludeReferencedNativeLibraries` target (before `_CreateAarCache`) that removes the items with `%(OriginalFile)`; the
  base package they depend on provides them. Verified: the OpenCL package went from 16 to 4.1 MB, the LM package from 37 to
  26 MB, and an Android app referencing only the two add-on packages gets one copy of each library.
- **Mac Catalyst, Metal.** LiteRT's Metal accelerator `libLiteRtMetalAccelerator.dylib` is a LiteRT-LM prebuilt
  (`prebuilt/macos_arm64`; arm64, macOS 14+, using only system frameworks). `bazel_build_macos darwin_arm64` copies it
  to `lib/runtimes/osx/native/`, and the optional `Emgu.LiteRT.Metal.runtime.maui.macos` package puts it in
  `Contents/MonoBundle` (`Emgu.LiteRT.Runtime/Maui/Metal/Mac/`; `EMGU_LITERT_METAL_MAUI_MACOS_NUGET_ID`; props and README from
  `cmake/Emgu.LiteRT.Metal.runtime.maui.macos.*.in`). It depends on `Emgu.LiteRT.LM.runtime.maui.macos` (Apple Silicon only, like
  the plugin); the `libLiteRt.dylib` of `Emgu.LiteRT.runtime.maui.macos` loads the plugin by name from its own folder - verified in the test runner and in the
  Catalyst app.
- **iOS, Metal.** LiteRT's Metal accelerator for iOS is a LiteRT-LM prebuilt too (`prebuilt/ios_{arm64,sim_arm64}`, 8 MB,
  iOS 15+), wrapped by `platforms/ios/bazel_build_xcframework` into `lib/ios/LiteRtMetalAccelerator.xcframework`; the
  `LiteRt.framework` of `Emgu.LiteRT.runtime.maui.ios` finds it by name through its rpath (`docs/native-builds.md`, iOS).
  Since 2026-11-09 it is the optional `Emgu.LiteRT.Metal.runtime.maui.ios` package (`Emgu.LiteRT.Runtime/Maui/Metal/iOS/`, an
  iOS binding project with nothing to bind like the LM one; `EMGU_LITERT_METAL_MAUI_IOS_NUGET_ID`; props and README from
  `cmake/Emgu.LiteRT.Metal.runtime.maui.ios.*.in`), depending on `Emgu.LiteRT.runtime.maui.ios` only, as the OpenCL add-on
  depends on the Android base package, so `Emgu.LiteRT` can use the GPU without LiteRT-LM. From 2026-11-04 until then it was
  embedded by `Emgu.LiteRT.LM.runtime.maui.ios`, which no longer carries it (37.7 MB down to 32.6 MB; the Metal package is 5.5 MB). The demo references it. Checked on an
  iPad Air M4 (2026-11-10): a clean demo build embeds `LiteRtMetalAccelerator.framework` through it, and the chat on
  "Gemma 4 E2B · GPU" drew a picture with "Bonsai Image 4B 512 · GPU" in 27 s (the CPU takes about a minute).
- **Plain macOS .NET apps, Metal.** The same plugin ships in the optional `Emgu.LiteRT.Metal.runtime.macos` package
  (`cmake/Emgu.LiteRT.Metal.runtime.macos.Package.{nuspec,README.md}.in`, generated into
  `platforms/nuget/Emgu.LiteRT.Metal.runtime.macos/` and packed by its `CMakeLists.txt` like `Emgu.LiteRT.runtime.macos`, only
  when `lib/runtimes/osx/native/libLiteRtMetalAccelerator.dylib` exists - `HAVE_MACOS_LITERT_METAL`; it goes in
  `runtimes/osx/native` and depends on `Emgu.LiteRT.runtime.macos`). `Emgu.LiteRT.Runtime/Mac`'s `.projitems` copies the
  plugin to in-repo projects' output when it exists.
- **macOS, WebGPU (2026-11-29).** The optional `Emgu.LiteRT.WebGPU.runtime.macos` (plain apps: `runtimes/osx/native`; `cmake/Emgu.LiteRT.WebGPU.runtime.macos.Package.{nuspec,README.md}.in`, `platforms/nuget/Emgu.LiteRT.WebGPU.runtime.macos/`, `HAVE_MACOS_LITERT_WEBGPU`) and `Emgu.LiteRT.WebGPU.runtime.maui.macos` (Mac Catalyst: `Contents/MonoBundle`; `Emgu.LiteRT.Runtime/Maui/WebGPU/Mac/`, depends on `Emgu.LiteRT.LM.runtime.maui.macos`) packages carry LiteRT's WebGPU accelerator `libLiteRtWebGpuAccelerator.dylib` (8.9 MB) and the Dawn it links, `libwebgpu_dawn.dylib` (15 MB): LiteRT-LM prebuilts, arm64 only, copied by `bazel_build_macos`. An alternative to the Metal accelerator, not an addition to it: LiteRT tries the WebGPU one first, so an app with both packages uses WebGPU (on an M1 with Gemma 4 E2B about 10% slower at generating than Metal and quicker to create the engine once cached, so Metal stays the recommendation). No iOS package: LiteRT-LM has no Dawn for iOS. The in-repo projects' `.projitems` copy neither file, so tests keep using Metal.
- **Finding the plugin on macOS.** libLiteRt dlopens its plugins by bare file name, which on macOS only finds them on the
  library search path or in the current folder: a console app using these packages couldn't load the plugin unless it was
  started from `runtimes/osx/native`. So `Emgu.LiteRT.Util.AcceleratorPlugins.Load()` (`Emgu.LiteRT.Util/AcceleratorPlugins.cs`,
  once per process) dlopens `libLiteRtMetalAccelerator.dylib` by full path from the app folder or
  `runtimes/{osx,osx-arm64,maccatalyst-arm64}/native` on macOS and Mac Catalyst, and LiteRT's later dlopen then returns the
  loaded library. `Emgu.LiteRT`'s `Environment` calls it before `LiteRtCreateEnvironment` (LiteRT registers its accelerators
  when the environment is created), and `Emgu.LiteRT.LM`'s `Engine` before creating an engine with a "gpu" backend. Verified
  with a console app started from `/`, both a portable build (`runtimes/osx/native`) and an `-r osx-arm64` build.


## API documentation (DocFX, Windows)

- `platforms\windows\build_emgu_litert.ps1 doc` (CMake's `EMGU_LITERT_DOCUMENTATION_BUILD`) builds the `Emgu.LiteRT.DocFX` target
  (`miscellaneous/CMakeLists.txt`, `miscellaneous/docfx/`): one web site in `Help/docfx` for every library - the 17 with a
  .NET Standard build and the 9 MAUI libraries (their Windows build, so members that only exist on Android, iOS or Mac Catalyst
  are not listed) - and `Help/docfx/api/Emgu.LiteRT.Documentation.pdf`. `docfx serve Help/docfx` shows the site.
- DocFX reads the built assemblies and their XML files (`lib/Build/<project>/AnyCPU/Release/...`), so the target depends on
  the library projects. Given the `.csproj` files it forced the MAUI projects' target framework on the .NET Standard projects
  they reference, which then failed to compile (DocFX 2.82, 2027-01-01).
- DocFX is a .NET global tool; the target installs it when it is missing (`miscellaneous/docfx/EnsureDocFX.cmake`:
  `dotnet tool install -g docfx`, from nuget.org). `docfx pdf` drives a headless Chromium through Playwright and downloads it
  the first time. Measured on 2027-01-01 with DocFX 2.82.0: 731 pages, about two minutes for the site and three more for the
  PDF (91 to 96 MB).
- `docfx.json` is generated from `miscellaneous/docfx/docfx.json.in` at CMake time (the list of assemblies, the MAUI target
  framework of the installed .NET SDK), and `namespaces.md` from the `NamespaceSummaryItem`s of
  `miscellaneous/Directory.Build.props`: add a namespace's summary there. A new library goes into the two project lists in
  `miscellaneous/CMakeLists.txt`.
- The package's documentation component is the PDF; `package\Help.zip` is the site.
- Sandcastle (`Emgu.LiteRT.Document`: the `.chm`, its own web site and a Word file, from `Solution/Windows.Desktop/Emgu.LiteRT.sln`)
  is only built with `-DEMGU_LITERT_SANDCASTLE_BUILD:BOOL=TRUE` as well. It documents the .NET Standard libraries only: Sandcastle
  2026.1.20 reads no `net10.0`/`net11.0` project and does not mix .NET Standard and .NET 5+ assemblies in one help project. Its
  missing-comment check is what found the 1,500 missing `<param>`/`<returns>` tags added on 2027-01-01; DocFX has no such check.
