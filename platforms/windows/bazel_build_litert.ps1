<#
.SYNOPSIS
    PowerShell port of bazel_build_tflite_x86_64.bat - builds tfliteextern for Windows via Bazel.

.DESCRIPTION
    Based on bazel_build_tflite_x86_64.bat, retaining its toolchain quirks (the VS2022/VS2026
    redist fall-through, and the dead BUILDTOOLS branch that compares against a variable the
    original .bat never actually sets - see the comments at each spot below). It imports
    the vcvars*.bat environment into this process: a plain
    PowerShell `&` call to a .bat file does not persist environment changes back to the caller
    the way `call` does within another .bat file, so that import is done explicitly via a
    `cmd.exe /c "<vcvars> && set"` + parse, immediately after the point where the original does
    `call %ENV_SETUP_SCRIPT%`.

    Builds in the LiteRT-LM submodule's Bazel workspace rather than the `litert` submodule's -
    the same switch already made for bazel_build_macos and
    platforms/android/bazel_build_litert, and for the same reason: LiteRT-LM's WORKSPACE
    fetches LiteRT as the external repository @litert, pinned to a newer commit than the `litert`
    submodule's own v2.2.0 tag.

    For Arch "64" only, also builds liblitert-lm.dll (LiteRT-LM's C API), the same way
    bazel_build_macos and platforms/android/bazel_build_litert do: via
    //c:litert-lm with --define=litert_runtime_link_mode=dynamic (so it links against the
    libLiteRt.dll built above instead of bundling LiteRT's runtime itself), copied alongside
    LiteRT-LM's prebuilt libGemmaModelConstraintProvider.dll (prebuilt/windows_x86_64/, Git LFS -
    the one external dependency that restricts this to x64, same as the arm64-only/
    arm64-v8a+x86_64-only restrictions on macOS/Android). Skipped with a warning if that prebuilt
    is missing or looks like an un-pulled Git LFS pointer.

.PARAMETER Arch
    "32", "64" (default), "ARM", or "ARM64" - matches the .bat's %1.

.PARAMETER DisableXnn
    Disable XNNPACK with tflite_with_xnnpack=false.
    Without this switch, no XNNPACK flags are passed; upstream enables it by default.
    The pinned LiteRT also uses this define to disable its built-in CPU accelerator.

.PARAMETER Gpu
    Also build LiteRT's WebGPU accelerator (libLiteRtWebGpuAccelerator.dll) in the same Bazel invocation as liblitert-lm.dll,
    so it has the same compiler and class layouts as the TFLite objects inside liblitert-lm.dll (it reads private TFLite C++
    members across the DLL boundary). Copied to lib\runtimes\win-x64\native.

.PARAMETER NoLiteRtLmPatches
    By default liblitert-lm.dll, omniextern.dll (and the accelerator, with -Gpu) are built from a patched copy of the LiteRT-LM
    tree (the folder "p" next to the "o"/"u" build folders, built with its own output base "q"), made from the submodule with
    platforms\windows\litert_lm_patches\*.patch; the submodule is not edited. Two of the patches only make LiteRT-LM v0.20.1 compile
    with MSVC (ml-drift-msvc-narrowing, engine-fd-msvc; without them the build fails, see docs\native-builds.md). The other makes LiteRT-LM never read the words of
    a BitmapLogitMask that the prebuilt libGemmaModelConstraintProvider.dll made (its std::vector is laid out differently from
    the MSVC STL's: thinking with tools ended the process with a std::length_error); see docs\litert-lm.md. compiler-lib-dir
    adds litert_lm_engine_settings_set_litert_compiler_lib_dir to the C API, which the NPU backend (NVIDIA TensorRT-RTX,
    NvidiaTensorRt) needs; see platforms\windows\README.windows-tensorrt.md. This switch builds from the pristine submodule
    instead (then LiteRtLmChatClient.EnableConstrainedDecodingWithThinking must be off, and the NPU isn't available).

.PARAMETER StaticTfliteextern
    Build tfliteextern.dll the old way, with its own copy of the TFLite runtime (5 MB). By default (x64) it is a thin wrapper
    that imports libLiteRt.dll's TFLite C API, as on macOS and Android: the runtime is in libLiteRt.dll only.

.PARAMETER TfliteexternOnly
    Build only tfliteextern.dll and libLiteRt.dll: no liblitert-lm.dll, omniextern.dll, accelerator or TensorRT-RTX plugins.

.PARAMETER NoTensorRt
    Don't build NVIDIA's TensorRT-RTX plugins even when CUDA 12.9 and the TensorRT-RTX SDK are found. By default (x64) the
    script builds LiteRT's NVIDIA compiler plugin and dispatch library (libLiteRtCompilerPlugin_Nvidia.so,
    libLiteRtDispatch_Nvidia.so; LiteRT on Windows only finds plugins named .so) into lib\runtimes\win-x64\nvidia when it
    finds all of: CUDA 12.9 (CUDA_PATH_V12_9, else its default folder; the pinned LiteRT links cudart64_12.dll), the
    TensorRT-RTX 1.7 SDK in TENSORRT_RTX_ROOT (NVIDIA's Windows x64 zip for CUDA 12.9; LiteRT links tensorrt_rtx_1_7.dll),
    and an MSVC 14.4x toolset, preferably VS 2022's (CUDA 12.9's nvcc refuses MSVC 19.50 and later, i.e. VS 2026's default
    14.5x, and VS 2026's copy of 14.44 crashed CUDA's cudafe++). They are built
    in a mirror of the litert submodule ("r", next to "p", with its own output base "t"): the NVIDIA targets need LiteRT's
    own WORKSPACE (@local_cuda, @local_tensorrt_rtx). See platforms\windows\README.windows-tensorrt.md.
    One MSVC builds everything: with the plugins, their 14.4x toolset (VS 2022) builds tfliteextern, libLiteRt and liblitert-lm
    too, and the VS 2022 redist is copied; without them, the newest Visual Studio's own toolset (VS 2026: 14.5x). Switching
    between the two (setting or clearing TENSORRT_RTX_ROOT, -NoTensorRt) restarts the Bazel servers and rebuilds once.

.PARAMETER DockerFlag
    Pass "docker" as the second positional argument to use the Bazel docker/remote executor.

.EXAMPLE
    .\bazel_build_litert.ps1 64
.EXAMPLE
    .\bazel_build_litert.ps1 64 -DisableXnn
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter(Position = 0)][string]$Arch = "64",
    [Parameter(Position = 1)][ValidateSet('', 'docker')][string]$DockerFlag = "",
    [switch]$DisableXnn,
    [switch]$Gpu,
    [switch]$NoLiteRtLmPatches,
    [switch]$StaticTfliteextern,
    [switch]$TfliteexternOnly,
    [switch]$NoTensorRt
)
# liblitert-lm.dll, omniextern.dll and the accelerator are built from a patched copy of the LiteRT-LM tree, unless -NoLiteRtLmPatches.
$PatchLiteRtLm = -not $NoLiteRtLmPatches

$ErrorActionPreference = "Continue"

# %~dp0 in the .bat always refers to the invoking script's own directory, regardless of later
# `cd`s. $PSScriptRoot has the same property, so capture it before changing location.
$ScriptDir = $PSScriptRoot

# Get-LatestVersionDir, Get-ProgramFilesPaths, Find-VisualStudioDevenv, Find-LegacyMSBuild -
# shared with build_emgu_litert.ps1 and cmake_build_litert.ps1 (see _common.ps1).
. (Join-Path $ScriptDir "_common.ps1")

# pushd %~p0 & cd ../..
Push-Location $ScriptDir
Set-Location (Join-Path $ScriptDir "..\..")
$RepoRoot = Get-Location

$BuildFolder = "build_$Arch"
$BuildToolsFolder = "C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools"

$CpuFlags = @()
$EnvSetupScript = $null

switch ($Arch) {
    "32" {
        Write-Host "BUILDING 32bit solution in $BuildFolder"
        $vcvars32 = Join-Path $BuildToolsFolder "vc\Auxiliary\Build\vcvars32.bat"
        if (Test-Path $vcvars32) { $EnvSetupScript = $vcvars32 }
        $CpuFlags = @("--host_cpu=x64_windows", "--cpu=x64_x86_windows", "--copt=/arch:IA32", "--linkopt=/MACHINE:x86", "--compiler=msvc-cl")
    }
    "64" {
        Write-Host "BUILDING 64bit solution in $BuildFolder"
        $vcvars64 = Join-Path $BuildToolsFolder "vc\Auxiliary\Build\vcvars64.bat"
        if (Test-Path $vcvars64) { $EnvSetupScript = $vcvars64 }
        # litert's .bazelrc has no win_clang config (only build:windows, targeting MSVC directly,
        # auto-applied via --enable_platform_specific_config). --config=windows is passed
        # explicitly for clarity even though Bazel would select it automatically on this host.
        $CpuFlags = @("--config=windows")
    }
    "ARM" {
        Write-Host "BUILDING ARM solution in $BuildFolder"
        $vcvarsArm = Join-Path $BuildToolsFolder "vc\Auxiliary\Build\vcvarsamd64_arm.bat"
        if (Test-Path $vcvarsArm) { $EnvSetupScript = $vcvarsArm }
        $CpuFlags = @("--config=win_clang")
    }
    "ARM64" {
        Write-Host "BUILDING ARM64 solution in $BuildFolder"
        $vcvarsArm64 = Join-Path $BuildToolsFolder "vc\Auxiliary\Build\vcvarsamd64_arm64.bat"
        if (Test-Path $vcvarsArm64) { $EnvSetupScript = $vcvarsArm64 }
        $CpuFlags = @("--host_cpu=x64_windows", "--cpu=x64_arm64_windows", "--linkopt=/MACHINE:ARM64", "--compiler=msvc-cl")
    }
    default {
        # Unrecognized arch: the .bat falls straight through to ENV_END with CPU_FLAGS empty
        # and no env setup script. Mirror that rather than erroring out.
    }
}

# `call %ENV_SETUP_SCRIPT%` - import the vcvars environment (PATH/INCLUDE/LIB/etc.) into this
# process. A bare `& $EnvSetupScript` would not do this: cmd.exe's `call` only propagates
# environment changes back to its *own* caller when that caller is itself a .bat file, and even
# then only because both share the same cmd.exe instance. Route through cmd.exe here and apply
# its resulting environment to this PowerShell process instead.
if ($EnvSetupScript) {
    cmd.exe /c "`"$EnvSetupScript`" && set" | ForEach-Object {
        if ($_ -match '^([^=]+)=(.*)$') {
            [System.Environment]::SetEnvironmentVariable($matches[1], $matches[2])
        }
    }
}

# The pinned upstream TFLite target enables XNNPACK when no define is supplied.
$BazelXnnFlags = @()
if ($DisableXnn) {
    $BazelXnnFlags = @("--define=tflite_with_xnnpack=false")
}

if ($DockerFlag -eq "docker") {
    $DockerFlags = @("--define=EXECUTOR=remote", "--experimental_docker_verbose", "--experimental_enable_docker_sandbox")
    $OutputUserRootDir = "c:\bazel_output_user_root"
    $OutputBaseDir = "c:\bazel_output_base"
} else {
    $DockerFlags = @()
    $OutputUserRootDir = Join-Path $ScriptDir "output_user_root"
    $OutputBaseDir = Join-Path $ScriptDir "output_base"
}

if (-not (Test-Path $OutputUserRootDir)) { New-Item -ItemType Directory -Path $OutputUserRootDir | Out-Null }
if (-not (Test-Path $OutputBaseDir)) { New-Item -ItemType Directory -Path $OutputBaseDir | Out-Null }

# //c:litert-lm (see $BuildLitertLm below) needs its own, shorter output_base/output_user_root: it
# pulls in rules_rust's cargo_toml_variable_extractor as a host-exec-configured build tool, and that
# extra exec configuration inserts a "-exec-ST-<hash>" segment into its own bazel-out path (unlike the
# plain-target-configured tfliteextern/libLiteRt builds above) - verified that building it under
# $OutputBaseDir/$OutputUserRootDir (nested under platforms\windows\) fails with "LINK : fatal error
# LNK1181: cannot open input file ...cgu.00.rcgu.o" at 266 characters (rustc/link.exe silently losing
# the file past Windows' legacy 260-char MAX_PATH, even with the registry's LongPathsEnabled=1 set -
# link.exe itself has no long-path-aware manifest, so it enforces the limit regardless of that system
# policy). Kept directly under the repo root, as short as possible ("o"/"u", not e.g. "ebo"/"ebu" -
# every character here is shaved off a margin that's already razor-thin: a longer-named rules_rust
# dependency (crate_index__macro_rules_attribute-proc_macro) hit 261 characters - one over - with
# "ebo"/"ebu" at the repo root, while this same build succeeds comfortably under a short root one
# level further out (e.g. directly under a drive root). Kept as a second, separate output_base/root
# (its own Bazel server/cache) rather than changing the one above, so the already-warm cache for
# tfliteextern/libLiteRt isn't disturbed.
# LITERT_LM_BAZEL_ROOT puts "o"/"u" in a shorter folder than the repo root (CI: D:\, as the runner's checkout is
# D:\a\emgu_litert\emgu_litert - 261 characters, one over). A subst drive letter doesn't help: Bazel resolves it to the
# real path.
$LitertLmRoot = if ($env:LITERT_LM_BAZEL_ROOT) { $env:LITERT_LM_BAZEL_ROOT } else { $RepoRoot }
$LitertLmOutputUserRootDir = Join-Path $LitertLmRoot "u"
# The patched LiteRT-LM tree ("p", -PatchLiteRtLm) is a different workspace: its own output base (a single letter, as short as "o": see above).
$LitertLmOutputBaseDir = Join-Path $LitertLmRoot $(if ($PatchLiteRtLm) { "q" } else { "o" })
if (-not (Test-Path $LitertLmOutputUserRootDir)) { New-Item -ItemType Directory -Path $LitertLmOutputUserRootDir | Out-Null }
if (-not (Test-Path $LitertLmOutputBaseDir)) { New-Item -ItemType Directory -Path $LitertLmOutputBaseDir | Out-Null }

$ProgramFiles = Get-ProgramFilesPaths
$ProgramFilesX86 = $ProgramFiles.X86
$ProgramFilesDir = $ProgramFiles.Default

# Find Visual Studio or Msbuild
$Vs = Find-VisualStudioDevenv
$VS2017Dir = $Vs.VS2017Dir; $VS2017 = $Vs.VS2017
$VS2019Dir = $Vs.VS2019Dir; $VS2019 = $Vs.VS2019
$VS2022Dir = $Vs.VS2022Dir; $VS2022 = $Vs.VS2022
$VS2026Dir = $Vs.VS2026Dir; $VS2026 = $Vs.VS2026

$Legacy = Find-LegacyMSBuild
$MSBuild35 = $Legacy.MSBuild35
$MSBuild40 = $Legacy.MSBuild40

# NVIDIA's TensorRT-RTX plugins are built (near the end) when CUDA 12.9, the TensorRT-RTX 1.7 SDK (TENSORRT_RTX_ROOT) and an MSVC
# 14.4x toolset are all found; see -NoTensorRt above and platforms\windows\README.windows-tensorrt.md. Then that toolset builds
# everything (one MSVC for the whole build); otherwise the newest Visual Studio's own does (VS 2026: 14.5x).
function Find-TensorRtBuildTools {
    $cuda = if ($env:CUDA_PATH_V12_9) { $env:CUDA_PATH_V12_9 } else { Join-Path $ProgramFilesDir "NVIDIA GPU Computing Toolkit\CUDA\v12.9" }
    if (-not ((Test-Path (Join-Path $cuda "bin\nvcc.exe")) -and (Test-Path (Join-Path $cuda "bin\cudart64_12.dll")))) {
        return "CUDA 12.9 not found (CUDA_PATH_V12_9, or $cuda with bin\nvcc.exe and bin\cudart64_12.dll)"
    }
    $trt = $env:TENSORRT_RTX_ROOT
    if (-not $trt) { return "TENSORRT_RTX_ROOT is not set (the folder of NVIDIA's TensorRT-RTX 1.7 SDK for CUDA 12.9)" }
    $trtVersionHeader = Join-Path $trt "include\NvInferVersion.h"
    if (-not ((Test-Path (Join-Path $trt "bin\tensorrt_rtx_1_7.dll")) -and (Test-Path (Join-Path $trt "lib\tensorrt_rtx_1_7.lib")) -and (Test-Path $trtVersionHeader))) {
        return "TENSORRT_RTX_ROOT ($trt) is not a TensorRT-RTX 1.7 SDK (bin\tensorrt_rtx_1_7.dll, lib\tensorrt_rtx_1_7.lib, include\NvInferVersion.h)"
    }
    # nvcc 12.9 accepts MSVC up to 19.4x (toolset 14.4x). Preferably from a Visual Studio whose own toolset that is (VS 2022):
    # VS 2026's copy of 14.44 (its "MSVC v143" component) made cudafe++ die with an access violation in Bazel's actions
    # (2026-12-06; the same 14.44.35207, cl 19.44.35230, from VS 2022's folder compiled every kernel).
    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    $installs = if (Test-Path $vswhere) { @(& $vswhere -all -products * -property installationPath) } else { @() }
    $toolset = $installs | ForEach-Object {
        $install = $_
        $all = @(Get-ChildItem (Join-Path $install "VC\Tools\MSVC") -Directory -ErrorAction SilentlyContinue)
        $native = -not ($all | Where-Object { $_.Name -match '^\d+\.\d+' -and [version]$_.Name -ge [version]"14.50" })
        $all | Where-Object { $_.Name -like "14.4*" -and (Test-Path (Join-Path $install "VC\Auxiliary\Build\vcvars64.bat")) } |
            ForEach-Object { [pscustomobject]@{ Install = $install; Version = [version]$_.Name; Name = $_.Name; Native = $native } }
    } | Sort-Object @{ Expression = 'Native'; Descending = $true }, @{ Expression = 'Version'; Descending = $true } | Select-Object -First 1
    if (-not $toolset) { return "no MSVC 14.4x toolset found (CUDA 12.9's nvcc refuses MSVC 19.50 and later): install Visual Studio 2022's C++ build tools" }
    if (-not $toolset.Native) { Write-Warning "Using VS 2026's copy of MSVC $($toolset.Name) for the TensorRT-RTX plugins; with it CUDA 12.9's cudafe++ crashed (access violation) here. Visual Studio 2022's C++ build tools are known to work." }
    return [pscustomobject]@{ Cuda = $cuda; TensorRt = $trt; VsInstall = $toolset.Install; MsvcVersion = $toolset.Name }
}
$TrtTools = $null
if ($Arch -eq "64" -and -not $TfliteexternOnly -and -not $NoTensorRt) {
    $TrtFound = Find-TensorRtBuildTools
    if ($TrtFound -is [string]) { Write-Host "Not building the TensorRT-RTX plugins: $TrtFound." } else { $TrtTools = $TrtFound }
}

# Each check overwrites unconditionally if it matches - same cascading "last/highest found wins"
# behavior as the .bat's sequence of independent IF EXIST statements (not elseif).
$Devenv = $null
if ($MSBuild35 -and (Test-Path $MSBuild35)) { $Devenv = $MSBuild35 }
if ($MSBuild40 -and (Test-Path $MSBuild40)) { $Devenv = $MSBuild40 }
if (Test-Path $VS2017) { $Devenv = $VS2017 }
if (Test-Path $VS2019) { $Devenv = $VS2019 }
if (Test-Path $VS2022) { $Devenv = $VS2022 }
if (Test-Path $VS2026) { $Devenv = $VS2026 }
if (Test-Path $BuildToolsFolder) { $Devenv = $BuildToolsFolder }
# With the TensorRT-RTX plugins: the Visual Studio of their MSVC 14.4x toolset (VS 2022) for everything, and its redist below.
if ($TrtTools) { $Devenv = Join-Path $TrtTools.VsInstall "Common7\IDE\devenv.com" }

# Get full path to the running Python executable
$PyExe = (& python -c "import sys; print(sys.executable)" 2>$null)
# Split-Path throws on $null/empty input (unlike the .bat's FOR /F, which just leaves PYEXE/
# PYTHON_BASE_PATH blank when python isn't found) - guard it so a missing python doesn't abort
# the whole script here.
$PythonBasePath = if ($PyExe) { Split-Path $PyExe -Parent } else { "" }
$HermeticPythonVersion = $null

if (Test-Path "$ProgramFilesX86\Microsoft Visual Studio\Shared\Python37_64") { $PythonBasePath = "$ProgramFilesX86\Microsoft Visual Studio\Shared\Python37_64" }
if (Test-Path "C:\Python312") { $PythonBasePath = "C:\Python312"; $HermeticPythonVersion = "3.12" }
if (Test-Path "C:\python-virt\python312") { $PythonBasePath = "C:\python-virt\python312"; $HermeticPythonVersion = "3.12" }

Write-Host "PYTHON_BASE_PATH=$PythonBasePath"

$PythonBinPath = Join-Path $PythonBasePath "python.exe"
if (-not (Test-Path $PythonBinPath) -and (Test-Path (Join-Path $PythonBasePath "Scripts\python.exe"))) {
    $PythonBinPath = Join-Path $PythonBasePath "Scripts\python.exe"
}
$PythonLibPath = Join-Path $PythonBasePath "lib\site-packages"

$PythonBasePath = $PythonBasePath -replace '\\', '/'
$PythonBinPath = $PythonBinPath -replace '\\', '/'
$PythonLibPath = $PythonLibPath -replace '\\', '/'

# The .bat's SET PYTHON_BASE_PATH=... etc. create real process environment variables that
# bazel.exe (a child process in the same cmd.exe session) inherits automatically. Plain
# PowerShell `$Var = ...` assignments are local script variables only and have no effect on
# child processes, so they must be mirrored into $env: explicitly to actually reach Bazel.
$env:PYTHON_BASE_PATH = $PythonBasePath
$env:PYTHON_BIN_PATH = $PythonBinPath
$env:PYTHON_LIB_PATH = $PythonLibPath
if ($HermeticPythonVersion) { $env:HERMETIC_PYTHON_VERSION = $HermeticPythonVersion }

# LiteRT-LM's WORKSPACE configures the Android NDK (rules_android_ndk's @androidndk) whenever ANDROID_NDK_HOME is
# set - GitHub's Windows runners set it, as does an Android SDK install - and on Windows rules_android_ndk can't
# create its symlink tree: it strips the NDK path (backslashes) from the files' paths (forward slashes), so the
# links stay absolute and Bazel fails with "Cannot write outside of the repository directory". This build doesn't
# target Android, so it runs without it (LiteRT-LM then registers its placeholder NDK toolchain).
if ($env:ANDROID_NDK_HOME) {
    Write-Host "Ignoring ANDROID_NDK_HOME ($env:ANDROID_NDK_HOME) for the Windows build."
    Remove-Item Env:ANDROID_NDK_HOME
}

# SET_BAZEL_VS_VC
$BazelVs = $null
if ($Devenv -eq $VS2017) { $BazelVs = $VS2017 -replace '\\Common7\\IDE\\devenv\.com$', '' }
if ($Devenv -eq $VS2019) { $BazelVs = $VS2019 -replace '\\Common7\\IDE\\devenv\.com$', '' }
if ($Devenv -eq $VS2022) { $BazelVs = $VS2022 -replace '\\Common7\\IDE\\devenv\.com$', '' }
if ($Devenv -eq $VS2026) { $BazelVs = $VS2026 -replace '\\Common7\\IDE\\devenv\.com$', '' }
if ($Devenv -eq $BuildToolsFolder) { $BazelVs = $BuildToolsFolder }
if ($TrtTools) { $BazelVs = $TrtTools.VsInstall }

$BazelVc = $null
if ($BazelVs) { $BazelVc = Join-Path $BazelVs "VC" }
Write-Host "Using BAZEL_VC=$BazelVc"
# Bazel's MSVC: BAZEL_VC's Visual Studio, and in it BAZEL_VC_FULL_VERSION's toolset (unset: the newest it has). With the
# TensorRT-RTX plugins that is their 14.4x toolset, whose vcvars environment the whole build also runs in (CUDA's nvcc finds
# cl.exe on PATH).
if ($BazelVc) { $env:BAZEL_VC = $BazelVc }
if ($TrtTools) {
    $env:BAZEL_VC_FULL_VERSION = $TrtTools.MsvcVersion
    $VcvarsVersion = ($TrtTools.MsvcVersion -split '\.')[0..1] -join '.'
    $Vcvars = Join-Path $TrtTools.VsInstall "VC\Auxiliary\Build\vcvars64.bat"
    & "$env:SystemRoot\System32\cmd.exe" /d /s /c "`"$Vcvars`" -vcvars_ver=$VcvarsVersion >nul && set" | ForEach-Object {
        if ($_ -match '^([^=]+)=(.*)$') { [Environment]::SetEnvironmentVariable($matches[1], $matches[2]) }
    }
    if ($LASTEXITCODE -ne 0) { throw "$Vcvars -vcvars_ver=$VcvarsVersion failed" }
    Write-Host "Using MSVC $($TrtTools.MsvcVersion) for the whole build (the TensorRT-RTX plugins need 14.4x)"
} elseif ($env:BAZEL_VC_FULL_VERSION) {
    Remove-Item Env:BAZEL_VC_FULL_VERSION
}

$BazelLlvm = $null
if (Test-Path "C:\Program Files\LLVM\bin") { $BazelLlvm = "C:\Program Files\LLVM" }
if ($BazelVc) { $BazelLlvm = Join-Path $BazelVc "Tools\Llvm\x64" }
Write-Host "Using BAZEL_LLVM=$BazelLlvm"

# Build in the LiteRT-LM submodule's Bazel workspace, against the LiteRT it pins (its WORKSPACE
# fetches LiteRT as the external repository @litert) - same as bazel_build_macos and
# platforms/android/bazel_build_litert. LiteRT-LM is a pristine third-party submodule (we
# don't own/patch it upstream), so the tfliteextern Bazel package can't live there in git either:
# stage our tracked source into it here instead, each run. Our BUILD file is written for the
# litert workspace, where LiteRT's packages are local (//tflite/..., //litert/...); rewrite those
# labels to @litert//... while staging, the same way the macOS/Android scripts do via sed.
$WorkspaceDir = "LiteRT-LM"

# liblitert-lm.dll (LiteRT-LM's C API) is built for x64 only: it needs LiteRT-LM's prebuilt
# libGemmaModelConstraintProvider.dll, which only exists for windows_x86_64 (prebuilt/windows_x86_64,
# stored with Git LFS) - same restriction as the macOS (arm64-only) and Android (arm64-v8a/x86_64-only)
# scripts, which depend on the equivalent per-platform prebuilt.
$BuildLitertLm = $false
$GemmaPrebuilt = Join-Path $WorkspaceDir "prebuilt\windows_x86_64\libGemmaModelConstraintProvider.dll"
# Its import library is linked into liblitert-lm.dll, and is a Git LFS file too: a pointer file in its place
# fails the link at the very end (LNK1107, "invalid or corrupt file").
$GemmaImportLib = Join-Path $WorkspaceDir "prebuilt\windows_x86_64\libGemmaModelConstraintProvider.lib"
if ($Arch -eq "64") {
    $GemmaMissing = @($GemmaPrebuilt, $GemmaImportLib) | Where-Object { -not ((Test-Path $_) -and ((Get-Item $_).Length -gt 1024)) }
    if (-not $GemmaMissing) {
        $BuildLitertLm = $true
    } else {
        Write-Warning "$($GemmaMissing -join ', ') missing or too small (a Git LFS pointer?) - run 'git -C $WorkspaceDir lfs pull'. Skipping liblitert-lm.dll."
    }
}

if ($TfliteexternOnly) { $BuildLitertLm = $false }

$TfliteexternStageDir = Join-Path $WorkspaceDir "tfliteextern"
if (-not (Test-Path $TfliteexternStageDir)) { New-Item -ItemType Directory -Path $TfliteexternStageDir | Out-Null }
(Get-Content "litertextern\tfliteextern\bazel\BUILD" -Raw) `
    -replace '"//tflite', '"@litert//tflite' `
    -replace '"//litert', '"@litert//litert' |
    Set-Content -Path (Join-Path $TfliteexternStageDir "BUILD") -NoNewline
Copy-Item "litertextern\tfliteextern\bazel\tfliteextern.def" (Join-Path $TfliteexternStageDir "tfliteextern.def") -Force
Copy-Item "litertextern\tfliteextern\bazel\litert_windows_exports.def" (Join-Path $TfliteexternStageDir "litert_windows_exports.def") -Force
Copy-Item "litertextern\tfliteextern\bazel\headers_only.bzl" (Join-Path $TfliteexternStageDir "headers_only.bzl") -Force
Copy-Item "litertextern\tfliteextern\tfliteextern.cc" (Join-Path $TfliteexternStageDir "tfliteextern.cc") -Force
Copy-Item "litertextern\tfliteextern\tfliteextern.h" (Join-Path $TfliteexternStageDir "tfliteextern.h") -Force
Copy-Item "litertextern\imgproc\imgproc.cc" (Join-Path $TfliteexternStageDir "imgproc.cc") -Force
Copy-Item "litertextern\imgproc\imgproc.h" (Join-Path $TfliteexternStageDir "imgproc.h") -Force
# omniextern, our C API over LiteRT-LM's OmniEngine (omni/; speech recognition for now), staged the same way; its labels are LiteRT-LM's.
$OmniexternStageDir = Join-Path $WorkspaceDir "omniextern"
if (-not (Test-Path $OmniexternStageDir)) { New-Item -ItemType Directory -Path $OmniexternStageDir | Out-Null }
Copy-Item "litertextern\omniextern\bazel\BUILD" (Join-Path $OmniexternStageDir "BUILD") -Force
Copy-Item "litertextern\omniextern\bazel\omniextern.lds" (Join-Path $OmniexternStageDir "omniextern.lds") -Force
Copy-Item "litertextern\omniextern\omniextern.cc" (Join-Path $OmniexternStageDir "omniextern.cc") -Force
Copy-Item "litertextern\omniextern\omniextern.h" (Join-Path $OmniexternStageDir "omniextern.h") -Force
# liblitert-lm.dll holds omniextern too (//omniextern:liblitert-lm, one LiteRT-LM runtime for both C APIs), and libomniextern.dll
# only re-exports its omniextern_* functions (//omniextern:libomniextern): its .def lists every OMNIEXTERN_EXPORT function of omniextern.h.
Copy-Item "litertextern\omniextern\bazel\omniextern_forward.cc" (Join-Path $OmniexternStageDir "omniextern_forward.cc") -Force
$OmniexternExports = @([regex]::Matches((Get-Content "litertextern\omniextern\omniextern.h" -Raw),
    'OMNIEXTERN_EXPORT\s+[^;{]*?\b(omniextern_\w+)\s*\(') | ForEach-Object { $_.Groups[1].Value })
if ($OmniexternExports.Count -eq 0) { throw "No OMNIEXTERN_EXPORT functions found in omniextern.h" }
Set-Content -Path (Join-Path $OmniexternStageDir "omniextern_forward.def") -Encoding ascii -Value (
    @("EXPORTS") + ($OmniexternExports | ForEach-Object { "    $_" }))

Set-Location $WorkspaceDir

$BazelCommand = "bazel.exe"
$MsysPath = "C:\msys64"
$MsysBin = Join-Path $MsysPath "usr\bin"
if (Test-Path (Join-Path $MsysBin "bazel.exe")) { $BazelCommand = Join-Path $MsysBin "bazel.exe" }
# A particular Bazel (CI downloads LiteRT-LM's version).
if ($env:BAZEL_COMMAND) { $BazelCommand = $env:BAZEL_COMMAND }

$CommonBazelArgs = @(
    "--output_base=$OutputBaseDir",
    "--output_user_root=$OutputUserRootDir",
    "build",
    "--repo_env=BAZEL_LLVM=$BazelLlvm"
) + $CpuFlags + $BazelXnnFlags + $DockerFlags + @("-c", "opt")

# See $LitertLmOutputBaseDir/$LitertLmOutputUserRootDir above for why //c:litert-lm uses a separate,
# short output_base/root instead of $CommonBazelArgs's.
# LiteRT-LM's omni sources (Kokoro's G2P tables: char32 literals of Devanagari letters) are UTF-8; MSVC reads source as the system code page without /utf-8
# (C2015 "too many characters in constant", then C2196). Only this build needs it, so libLiteRt's cache is untouched.
$LitertLmBazelArgs = @(
    "--output_base=$LitertLmOutputBaseDir",
    "--output_user_root=$LitertLmOutputUserRootDir",
    "build",
    "--repo_env=BAZEL_LLVM=$BazelLlvm"
) + $CpuFlags + $BazelXnnFlags + $DockerFlags + @("--copt=/utf-8", "--host_copt=/utf-8") + @("-c", "opt")

# Stop at the first failed Bazel step: the copies below would otherwise deploy whatever an earlier build left in bazel-bin.
function Assert-BazelSucceeded([string]$What) {
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "Bazel failed to build $What (exit code $LASTEXITCODE)" }
}

# A Bazel server keeps the environment it was started with (the vcvars PATH its build steps get): when the MSVC changed since an
# output base's last build (the TensorRT-RTX plugins came or went), shut its server down so it starts again with this one.
# Switching rebuilds that output base's C++ (another compiler), once.
$MsvcStamp = "$env:BAZEL_VC|$env:BAZEL_VC_FULL_VERSION"
function Reset-BazelServerOnMsvcChange([string]$OutputBase, [string]$UserRoot, [string]$Workspace) {
    $stampFile = Join-Path $OutputBase "emgu-msvc.txt"
    $previous = if (Test-Path $stampFile) { (Get-Content $stampFile -Raw).Trim() } else { $null }
    if ($previous -eq $MsvcStamp) { return }
    if ($previous) { Write-Host "MSVC changed for $OutputBase ($previous -> $MsvcStamp): restarting its Bazel server" }
    # From the output base's own workspace (the patched tree "p" doesn't exist before its first build: then no server either).
    if (Test-Path $Workspace) {
        Push-Location $Workspace
        try { & $BazelCommand "--output_base=$OutputBase" "--output_user_root=$UserRoot" shutdown } finally { Pop-Location }
    }
    Set-Content -Path $stampFile -Value $MsvcStamp
}
Reset-BazelServerOnMsvcChange $OutputBaseDir $OutputUserRootDir (Get-Location).Path
Reset-BazelServerOnMsvcChange $LitertLmOutputBaseDir $LitertLmOutputUserRootDir $(if ($PatchLiteRtLm) { Join-Path $LitertLmRoot "p" } else { (Get-Location).Path })

& $BazelCommand @CommonBazelArgs "@litert//tflite:version" "--verbose_failures"
Assert-BazelSucceeded "@litert//tflite:version"

# x64: tfliteextern.dll is a thin wrapper that imports libLiteRt.dll (the TFLite runtime is in libLiteRt.dll only, as on
# macOS and Android; the ":tfliteextern_thin" target). The other architectures, and -StaticTfliteextern, link the TFLite C
# API into tfliteextern.dll (the ":tfliteextern" target).
$ThinTfliteextern = ($Arch -eq "64") -and -not $StaticTfliteextern
$TfliteexternTarget = if ($ThinTfliteextern) { "tfliteextern_thin" } else { "tfliteextern" }
& $BazelCommand @CommonBazelArgs "//tfliteextern:$TfliteexternTarget" "--verbose_failures"
Assert-BazelSucceeded "//tfliteextern:$TfliteexternTarget"

# LiteRT's own runtime (LiteRT's C API plus the TensorFlow Lite C API), P/Invoked directly by the
# Emgu.LiteRT classes - same purpose as libLiteRt.dylib/.so on macOS/Android, and what the thin tfliteextern.dll imports.
& $BazelCommand @CommonBazelArgs "//tfliteextern:libLiteRt" "--verbose_failures"
Assert-BazelSucceeded "//tfliteextern:libLiteRt"

Set-Location ".."

$NativeOutDir = "lib\runtimes\win-x64\native"
if (-not (Test-Path $NativeOutDir)) { New-Item -ItemType Directory -Path $NativeOutDir -Force | Out-Null }
Copy-Item (Join-Path $WorkspaceDir "bazel-bin\tfliteextern\$TfliteexternTarget.dll") "$NativeOutDir\tfliteextern.dll" -Force
Copy-Item (Join-Path $WorkspaceDir "bazel-bin\tfliteextern\libLiteRt.dll") "$NativeOutDir\libLiteRt.dll" -Force

if ($BuildLitertLm) {
    $LmWorkspaceDir = $WorkspaceDir
    if ($PatchLiteRtLm) {
        $PatchedDir = Join-Path $LitertLmRoot "p"
        $PatchFiles = @(Get-ChildItem (Join-Path $RepoRoot "platforms\windows\litert_lm_patches") -Filter *.patch | Sort-Object Name)
        $LmHead = (& git -C $WorkspaceDir rev-parse HEAD).Trim()
        $PatchState = "$LmHead " + (($PatchFiles | ForEach-Object { (Get-FileHash $_.FullName -Algorithm SHA256).Hash }) -join " ")
        $PatchStateFile = Join-Path $PatchedDir ".patch-state"
        # Copy and patch again only when the pinned commit or a patch changed: new modification times would rebuild the patched files.
        if (-not ((Test-Path $PatchStateFile) -and ((Get-Content $PatchStateFile -Raw).Trim() -eq $PatchState))) {
            Write-Host "Staging the patched LiteRT-LM tree in $PatchedDir"
            # /XD bazel-* and /XJ: Bazel's convenience links in the patched tree (bazel-bin, bazel-out, and "bazel-p", named after
            # the folder) are junctions into the output base. /MIR purges what the source doesn't have and follows junctions to do
            # it, so without these it emptied the output base's external repositories and Bazel's install folder in "u" through them.
            robocopy $WorkspaceDir $PatchedDir /MIR /XJ /XD .git "bazel-*" tfliteextern omniextern /XF .git .patch-state /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "robocopy of $WorkspaceDir to $PatchedDir failed ($LASTEXITCODE)" }
            # Inside a repository (the usual case: "p" next to "o"/"u" in the repo root) git apply only touches paths relative to the
            # repository root, and silently skips the rest: give the directory explicitly. Then check that the patch is really in.
            if ($PatchedDir.StartsWith($RepoRoot.Path + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
                $ApplyRoot = $RepoRoot.Path
                $ApplyDirectory = @("--directory=" + $PatchedDir.Substring($RepoRoot.Path.Length + 1).Replace([IO.Path]::DirectorySeparatorChar, '/'))
            } else {
                $ApplyRoot = $PatchedDir
                $ApplyDirectory = @()
            }
            foreach ($PatchFile in $PatchFiles) {
                & git -C $ApplyRoot apply @ApplyDirectory $PatchFile.FullName
                if ($LASTEXITCODE -ne 0) { throw "Could not apply $($PatchFile.Name) to $PatchedDir (is the LiteRT-LM pin the one the patch was made for?)" }
                & git -C $ApplyRoot apply @ApplyDirectory --check --reverse $PatchFile.FullName
                if ($LASTEXITCODE -ne 0) { throw "$($PatchFile.Name) was not applied to $PatchedDir" }
            }
            Set-Content -Path $PatchStateFile -Value $PatchState
        }
        $PatchedOmniextern = Join-Path $PatchedDir "omniextern"
        if (-not (Test-Path $PatchedOmniextern)) { New-Item -ItemType Directory -Path $PatchedOmniextern | Out-Null }
        Copy-Item (Join-Path $OmniexternStageDir "*") $PatchedOmniextern -Force
        $LmWorkspaceDir = $PatchedDir
    }
    Set-Location $LmWorkspaceDir
    $GpuTargets = @()
    if ($Gpu) { $GpuTargets = @("@litert//litert/runtime/accelerators/gpu:libLiteRtWebGpuAccelerator") }
    # --define=litert_runtime_link_mode=dynamic makes litert-lm.dll link against libLiteRt.dll instead of
    # containing LiteRT's runtime; the libLiteRt.dll built above (same LiteRT source) is deployed next to it
    # in place of the LiteRt*-only one this build produces. The define isn't part of Bazel's output folder
    # name, so --platform_suffix keeps this from colliding with a non-dynamic build of the same target
    # under the same (short) output_base - same approach as bazel_build_macos and
    # platforms/android/bazel_build_litert. Uses $LitertLmBazelArgs (a separate, short
    # output_base/root - see above), not $CommonBazelArgs.
    # //omniextern:liblitert-lm is LiteRT-LM's C API (//c:engine, what //c:litert-lm is built from) and omniextern in one DLL, so
    # the runtime is linked once; //omniextern:libomniextern only re-exports its omniextern_* functions (see
    # litertextern/omniextern/bazel/BUILD). Both targets carry the "lib" prefix in their names (Bazel's Windows shared-library
    # naming doesn't add it, as on Linux/macOS), so they are already liblitert-lm.dll and libomniextern.dll - the names
    # Emgu.LiteRT.LM P/Invokes on every platform, and the one libomniextern.dll imports liblitert-lm.dll by.
    & $BazelCommand @LitertLmBazelArgs "//omniextern:liblitert-lm" "//omniextern:libomniextern" @GpuTargets "--define=litert_runtime_link_mode=dynamic" "--platform_suffix=-litert_lm_dynamic" "--verbose_failures"
    Assert-BazelSucceeded "liblitert-lm.dll, libomniextern.dll$(if ($Gpu) { ' and the WebGPU accelerator' })"
    Set-Location $RepoRoot

    Copy-Item (Join-Path $LmWorkspaceDir "bazel-bin\omniextern\liblitert-lm.dll") "$NativeOutDir\liblitert-lm.dll" -Force
    Copy-Item $GemmaPrebuilt "$NativeOutDir\libGemmaModelConstraintProvider.dll" -Force
    # Since LiteRT-LM v0.19.0 liblitert-lm.dll delay-loads webgpu_dawn.dll (Google's prebuilt Dawn, for its WebGPU sampler; Git LFS
    # like the Gemma library): it loads and runs on the CPU without it, and needs it for the GPU. Copied for local runs and
    # for bazel_build_windows_gpu.ps1, whose bundle (Emgu.LiteRT.WebGPU.runtime.windows) ships it.
    $WebGpuDawn = Join-Path $WorkspaceDir "prebuilt\windows_x86_64\webgpu_dawn.dll"
    if ((Test-Path $WebGpuDawn) -and ((Get-Item $WebGpuDawn).Length -gt 1024)) {
        Copy-Item $WebGpuDawn "$NativeOutDir\webgpu_dawn.dll" -Force
    } else {
        Write-Warning "$WebGpuDawn missing or too small (a Git LFS pointer?) - run 'git -C $WorkspaceDir lfs pull'. Without it liblitert-lm.dll runs on the CPU only, and the GPU bundle can't be built."
    }
    if ($Gpu) {
        $GpuAccelerator = Join-Path $LmWorkspaceDir "bazel-bin\external\litert\litert\runtime\accelerators\gpu\libLiteRtWebGpuAccelerator.dll"
        if (Test-Path $GpuAccelerator) { Copy-Item $GpuAccelerator "$NativeOutDir\libLiteRtWebGpuAccelerator.dll" -Force }
        else { Write-Warning "$GpuAccelerator was not built." }
    }
    # libomniextern.dll, for DllImport("libomniextern"): only jump stubs into liblitert-lm.dll's omniextern_* functions.
    Copy-Item (Join-Path $LmWorkspaceDir "bazel-bin\omniextern\libomniextern.dll") "$NativeOutDir\libomniextern.dll" -Force
    # The link would already fail on a function liblitert-lm.dll doesn't export; checked again on the deployed files.
    $Vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    $VsInstall = if (Test-Path $Vswhere) { & $Vswhere -latest -products * -property installationPath } else { $null }
    $Dumpbin = if ($VsInstall) { Get-ChildItem (Join-Path $VsInstall "VC\Tools\MSVC\*\bin\Hostx64\x64\dumpbin.exe") -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1 } else { $null }
    if ($Dumpbin) {
        $LmExports = @(& $Dumpbin.FullName /exports "$NativeOutDir\liblitert-lm.dll" | ForEach-Object { if ($_ -match '^\s+\d+\s+[0-9A-F]+\s+[0-9A-F]{8}\s+(omniextern_\w+)') { $Matches[1] } })
        $Unresolved = @($OmniexternExports | Where-Object { $LmExports -notcontains $_ })
        if ($Unresolved.Count -gt 0) { throw "liblitert-lm.dll doesn't export $($Unresolved -join ', '), which libomniextern.dll forwards to it" }
        Write-Host "libomniextern.dll forwards $($OmniexternExports.Count) functions, all exported by liblitert-lm.dll"
    } else {
        Write-Warning "dumpbin.exe not found: libomniextern.dll's forwarders were not checked against liblitert-lm.dll's exports"
    }
}
# NVIDIA's TensorRT-RTX plugins (LiteRT's litert/vendors/nvidia: the compiler plugin and the dispatch library), when
# Find-TensorRtBuildTools found CUDA 12.9, the TensorRT-RTX 1.7 SDK and an MSVC 14.4x toolset (see the compiler choice above).
if ($TrtTools) {
        Write-Host "Building the TensorRT-RTX plugins: CUDA $($TrtTools.Cuda), TensorRT-RTX $($TrtTools.TensorRt), MSVC $($TrtTools.MsvcVersion) of $($TrtTools.VsInstall)"
        # A mirror of the litert submodule (the submodule stays pristine; Bazel writes lock files into its workspace), with its
        # own output base. /XJ /XD bazel-*: see the patched LiteRT-LM tree above; --symlink_prefix=/ makes no bazel-* links.
        $TrtTree = Join-Path $LitertLmRoot "r"
        $TrtOutputBase = Join-Path $LitertLmRoot "t"
        robocopy (Join-Path $RepoRoot "litert") $TrtTree /MIR /XJ /XD .git "bazel-*" /XF .git /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "robocopy of litert to $TrtTree failed ($LASTEXITCODE)" }
        # This step's environment only: the SDKs (the MSVC 14.4x environment - nvcc runs cl.exe from PATH - is the whole build's).
        $SavedEnvironment = [Environment]::GetEnvironmentVariables('Process')
        try {
            $env:CUDA_HOME = $TrtTools.Cuda
            $env:CUDA_PATH = $TrtTools.Cuda
            $env:TENSORRT_RTX_ROOT = $TrtTools.TensorRt
            $env:PATH = (Join-Path $TrtTools.Cuda "bin") + ";" + (Join-Path $TrtTools.TensorRt "bin") + ";" + $env:PATH
            $TrtTargets = @("//litert/vendors/nvidia/compiler:compiler_plugin_so", "//litert/vendors/nvidia/dispatch:dispatch_api_so")
            # litert's own .bazelrc (build:windows) names C:/Program Files/Python312: use the Python found above instead.
            $TrtBazelArgs = @("-c", "opt", "--config=windows", "--symlink_prefix=/", "--verbose_failures",
                "--repo_env=BAZEL_LLVM=$(Join-Path $env:BAZEL_VC 'Tools\Llvm\x64')",
                "--action_env=PYTHON_BIN_PATH=$PythonBinPath", "--python_path=$PythonBinPath")
            if ($HermeticPythonVersion) { $TrtBazelArgs += "--repo_env=HERMETIC_PYTHON_VERSION=$HermeticPythonVersion" }
            $TrtStartup = @("--output_base=$TrtOutputBase", "--output_user_root=$LitertLmOutputUserRootDir")
            Push-Location $TrtTree
            try {
                # A Bazel server keeps the environment it was started with and gives it to the build steps (nvcc's PATH):
                # one left by an earlier run with another MSVC would build with that one. NVIDIA's build.ps1 does the same.
                & $BazelCommand @TrtStartup shutdown
                & $BazelCommand @TrtStartup build @TrtBazelArgs @TrtTargets
                if ($LASTEXITCODE -ne 0) { throw "Bazel failed to build the TensorRT-RTX plugins (exit code $LASTEXITCODE)" }
                $TrtExecRoot = (& $BazelCommand @TrtStartup info @TrtBazelArgs execution_root | Select-Object -Last 1).Trim()
                $TrtFiles = @(& $BazelCommand @TrtStartup cquery @TrtBazelArgs "set($($TrtTargets -join ' '))" --output=files) |
                    Where-Object { $_.Trim() }
            } finally { Pop-Location }
        } finally {
            # Back to the environment before this step, for the steps below.
            foreach ($name in @([Environment]::GetEnvironmentVariables('Process').Keys)) {
                if (-not $SavedEnvironment.Contains($name)) { [Environment]::SetEnvironmentVariable($name, $null) }
            }
            foreach ($entry in $SavedEnvironment.GetEnumerator()) { [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value) }
        }
        # Their own folder, the one an app passes as the dispatch and compiler-plugin folder; not part of any package yet.
        $NvidiaOutDir = "lib\runtimes\win-x64\nvidia"
        if (-not (Test-Path $NvidiaOutDir)) { New-Item -ItemType Directory -Path $NvidiaOutDir -Force | Out-Null }
        if ($TrtFiles.Count -ne 2) { throw "Expected the two TensorRT-RTX plugin files, Bazel reported: $($TrtFiles -join ', ')" }
        foreach ($f in $TrtFiles) {
            $Built = Join-Path $TrtExecRoot $f.Trim()
            Copy-Item $Built $NvidiaOutDir -Force
            Set-ItemProperty -LiteralPath (Join-Path $NvidiaOutDir (Split-Path $Built -Leaf)) -Name IsReadOnly -Value $false
        }
        Write-Host "TensorRT-RTX plugins copied to $NvidiaOutDir"
}

# Record the TFLite version - TensorFlow's TF_VERSION, from the TensorFlow source Bazel built against - next to the
# dll. The top level CMakeLists.txt reads it to version the Emgu.TF.Lite, Emgu.LiteRT.Tflite.Models and Emgu.TF.Lite.runtime.windows nuget packages.
$TfVersionBzl = Join-Path $OutputBaseDir "external\org_tensorflow\tensorflow\tf_version.bzl"
$TfliteVersion = $null
if (Test-Path $TfVersionBzl) {
    $TfVersionMatch = Select-String -Path $TfVersionBzl -Pattern '^TF_VERSION = "([0-9][0-9.]*)"' | Select-Object -First 1
    if ($TfVersionMatch) { $TfliteVersion = $TfVersionMatch.Matches[0].Groups[1].Value }
}
if ($TfliteVersion) {
    Set-Content -Path "$NativeOutDir\tflite_version.txt" -Value $TfliteVersion -NoNewline:$false
} else {
    Write-Warning "Could not read TF_VERSION from $TfVersionBzl; $NativeOutDir\tflite_version.txt not written"
}

# START_OF_MSVC_DEPENDENCY
if ($BazelVc) {
    if ($Devenv -eq $VS2017) {
        $latestDir = Get-LatestVersionDir -Path (Join-Path $BazelVc "Redist\MSVC")
        $vs2017Redist = if ($latestDir) { Join-Path $latestDir.FullName "x64\Microsoft.VC141.CRT" }
        if ($vs2017Redist) {
            Copy-Item (Join-Path $vs2017Redist "*140.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
            Copy-Item (Join-Path $vs2017Redist "*140_1.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
            Copy-Item (Join-Path $vs2017Redist "*140_2.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
        }
    }
    elseif ($Devenv -eq $VS2019) {
        $latestDir = Get-LatestVersionDir -Path (Join-Path $BazelVc "Redist\MSVC") -Filter "14*"
        $vs2019Redist = if ($latestDir) { Join-Path $latestDir.FullName "x64\Microsoft.VC142.CRT" }
        if ($vs2019Redist) {
            Copy-Item (Join-Path $vs2019Redist "*.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
        }
    }
    elseif ($Devenv -eq $VS2022) {
        # No GOTO between the VS2022 and VS2026 blocks in the original .bat - VS2022 falls
        # through and copies the VS2026 (VC145.CRT) redist too. Mirrored, not fixed.
        $latestDir = Get-LatestVersionDir -Path (Join-Path $BazelVc "Redist\MSVC") -Filter "14*"
        $vs2022Redist = if ($latestDir) { Join-Path $latestDir.FullName "x64\Microsoft.VC143.CRT" }
        if ($vs2022Redist) {
            Copy-Item (Join-Path $vs2022Redist "*.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
        }
        $vs2026Redist = if ($latestDir) { Join-Path $latestDir.FullName "x64\Microsoft.VC145.CRT" }
        if ($vs2026Redist) {
            Copy-Item (Join-Path $vs2026Redist "*.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
        }
    }
    elseif ($Devenv -eq $VS2026) {
        $latestDir = Get-LatestVersionDir -Path (Join-Path $BazelVc "Redist\MSVC") -Filter "14*"
        $vs2026Redist = if ($latestDir) { Join-Path $latestDir.FullName "x64\Microsoft.VC145.CRT" }
        if ($vs2026Redist) {
            Copy-Item (Join-Path $vs2026Redist "*.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
        }
    }
    elseif ($Devenv -eq $BuildTools) {
        # The .bat's last check here is "IF %DEVENV%==%BUILDTOOLS% GOTO VS2019_DEPENDENCY", but
        # %BUILDTOOLS% is never actually set anywhere in it (the real variable is
        # %BUILD_TOOLS_FOLDER%), so that comparison is always against an empty string and this
        # branch is dead in the original too. $BuildTools is deliberately left unassigned
        # (always $null) here to mirror that exactly, rather than "fixing" it.
        $latestDir = Get-LatestVersionDir -Path (Join-Path $BazelVc "Redist\MSVC") -Filter "14*"
        $vs2019Redist = if ($latestDir) { Join-Path $latestDir.FullName "x64\Microsoft.VC142.CRT" }
        if ($vs2019Redist) {
            Copy-Item (Join-Path $vs2019Redist "*.dll") $NativeOutDir -Force -ErrorAction SilentlyContinue
        }
    }
    # else: DEVENV matched none of the above -> no-op, same as GOTO END_OF_MSVC_DEPENDENCY
}
# END_OF_MSVC_DEPENDENCY

Pop-Location
