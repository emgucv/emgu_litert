<#
.SYNOPSIS
    PowerShell port of cmake_build_tflite_x86.bat - configures and builds the tfliteextern
    native library via CMake + MSBuild/devenv (the Windows CMake path, as opposed to Bazel).

.DESCRIPTION
    Mirrors cmake_build_tflite_x86.bat line-for-line, including its quirks: the legacy
    VS2005-VS2015 / MSBuild 3.5/4.0/14.0 detection branches that will never match on a modern
    machine but are kept for fidelity (mirroring bazel_build_litert.ps1's MSBuild35/40
    handling), the $VSBuildTools and $CompileProcessCount variables the .bat computes but
    never actually uses, and the .bat's case-sensitive argument comparisons (IF without /I).

.PARAMETER ArchFlag
    "64" / "ARM" / "ARM64" (case-sensitive) select that architecture; anything else (including
    omitted) builds 32-bit x86 - matches the .bat's %1.

.PARAMETER XnnFlag
    Defaults to "xnn" (XNNPACK enabled). Pass "no_xnn" to disable it.

.PARAMETER ProcessCountFlag
    Optional MSBuild parallel compile process count (e.g. "4") - matches the .bat's %3.

.EXAMPLE
    .\cmake_build_litert.ps1 64
#>
param(
    [Parameter(Position = 0)][string]$ArchFlag = "",
    [Parameter(Position = 1)][string]$XnnFlag = "xnn",
    [Parameter(Position = 2)][string]$ProcessCountFlag = ""
)

$ErrorActionPreference = "Continue"

# %~p0 in the .bat always refers to the invoking script's own directory, regardless of later
# `cd`s. $PSScriptRoot has the same property, so capture it before changing location.
$ScriptDir = $PSScriptRoot

# Get-ProgramFilesPaths, Find-VisualStudioDevenv, Find-LegacyMSBuild - shared with
# build_emgu_litert.ps1 and bazel_build_litert.ps1 (see _common.ps1).
. (Join-Path $ScriptDir "_common.ps1")

# pushd %~p0 & cd ..\..
Push-Location $ScriptDir
Set-Location (Join-Path $ScriptDir "..\..")

$BuildFolder = "build"
$OsMode = ""
$BuildArch = @()

# The .bat's string comparisons (IF without /I) are case-sensitive, so e.g. "arm" would not
# match and would silently fall through to the x86 default below - mirrored with -CaseSensitive.
switch -CaseSensitive ($ArchFlag) {
    "64" {
        $BuildFolder = "${BuildFolder}_x64"
        $OsMode = " Win64"
        $BuildArch = @("-A", "x64")
        Write-Host "BUILDING 64bit solution in $BuildFolder"
    }
    "ARM" {
        $BuildFolder = "${BuildFolder}_ARM"
        $OsMode = " ARM"
        $BuildArch = @("-A", "ARM")
        Write-Host "BUILDING ARM solution in $BuildFolder"
    }
    "ARM64" {
        $BuildFolder = "${BuildFolder}_ARM64"
        $OsMode = " ARM64"
        $BuildArch = @("-A", "ARM64")
        Write-Host "BUILDING ARM64 solution in $BuildFolder"
    }
    default {
        $BuildFolder = "${BuildFolder}_x86"
        $OsMode = ""
        $BuildArch = @("-A", "Win32")
        Write-Host "BUILDING 32bit solution in $BuildFolder"
    }
}

$CmakeXnnFlags = @("-DTFLITE_ENABLE_XNNPACK:BOOL=OFF")
if ($XnnFlag -ceq "xnn") { $CmakeXnnFlags = @("-DTFLITE_ENABLE_XNNPACK:BOOL=ON") }

$Project = "tfliteextern"

# $CompileProcessCount is computed here exactly like the .bat's COMPILE_PROCESS_COUNT, but -
# same as the .bat - it's never actually referenced anywhere afterward. Kept for fidelity.
$CompileProcessCount = $null
$MsbuildMultiprocess = "/m"
if ($ProcessCountFlag -ne "") {
    $CompileProcessCount = $ProcessCountFlag
    $MsbuildMultiprocess = "/m:$ProcessCountFlag"
}

$ProgramFiles = Get-ProgramFilesPaths
$ProgramFilesX86 = $ProgramFiles.X86
$ProgramFilesDir = $ProgramFiles.Default

# Find Python executable
$PythonExecutable = "python.exe"
if (Test-Path (Join-Path $ProgramFilesX86 "Anaconda2\python.exe")) { $PythonExecutable = Join-Path $ProgramFilesX86 "Anaconda2\python.exe" }
if (Test-Path (Join-Path $ProgramFilesX86 "Anaconda3\python.exe")) { $PythonExecutable = Join-Path $ProgramFilesX86 "Anaconda3\python.exe" }
if (Test-Path (Join-Path $ProgramFilesDir "Anaconda2\python.exe")) { $PythonExecutable = Join-Path $ProgramFilesDir "Anaconda2\python.exe" }
if (Test-Path (Join-Path $ProgramFilesDir "Anaconda3\python.exe")) { $PythonExecutable = Join-Path $ProgramFilesDir "Anaconda3\python.exe" }
if (Test-Path (Join-Path $ProgramFilesX86 "Microsoft Visual Studio\Shared\Anaconda3_64\python.exe")) { $PythonExecutable = Join-Path $ProgramFilesX86 "Microsoft Visual Studio\Shared\Anaconda3_64\python.exe" }
if (Test-Path "C:\Python38") { $PythonExecutable = "C:\Python38\python.exe" }
if (Test-Path "C:\Python310") { $PythonExecutable = "C:\Python310\python.exe" }

# Find Visual Studio or MSBuild
$VS2005 = "$($env:VS80COMNTOOLS)..\IDE\devenv.com"
$VS2008 = "$($env:VS90COMNTOOLS)..\IDE\devenv.com"
$VS2010 = "$($env:VS100COMNTOOLS)..\IDE\devenv.com"
$VS2012 = "$($env:VS110COMNTOOLS)..\IDE\devenv.com"
$VS2013 = "$($env:VS120COMNTOOLS)..\IDE\devenv.com"
$VS2015 = "$($env:VS140COMNTOOLS)..\IDE\devenv.com"

# VS2017/2019/2022/2026 via Find-VisualStudioDevenv (shared with build_emgu_litert.ps1 /
# bazel_build_litert.ps1 - see _common.ps1). The original .bat predates VS2026; it is the
# newest, so it wins when installed (checked last below).
$Vs = Find-VisualStudioDevenv
$VS2017Dir = $Vs.VS2017Dir; $VS2017 = $Vs.VS2017
$VS2019Dir = $Vs.VS2019Dir; $VS2019 = $Vs.VS2019
$VS2022Dir = $Vs.VS2022Dir; $VS2022 = $Vs.VS2022
$VS2026Dir = $Vs.VS2026Dir; $VS2026 = $Vs.VS2026

# $VSBuildTools is computed here exactly like the .bat's VS_BUILDTOOLS, but - same as the .bat -
# it's never actually referenced anywhere afterward. Kept for fidelity.
$VSBuildTools = Find-VsWhereInstallPath -VsWhereArgs @("-products", "*")

# Find CMake
$Cmake = "cmake.exe"
if (Test-Path (Join-Path $VS2022Dir "Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe")) {
    $Cmake = Join-Path $VS2022Dir "Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
}
if (Test-Path (Join-Path $VS2026Dir "Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe")) {
    $Cmake = Join-Path $VS2026Dir "Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
}
if (Test-Path (Join-Path $ProgramFilesX86 "CMake 2.8\bin\cmake.exe")) { $Cmake = Join-Path $ProgramFilesX86 "CMake 2.8\bin\cmake.exe" }
if (Test-Path (Join-Path $ProgramFilesX86 "CMake\bin\cmake.exe")) { $Cmake = Join-Path $ProgramFilesX86 "CMake\bin\cmake.exe" }
if (Test-Path (Join-Path $ProgramFilesDir "CMake\bin\cmake.exe")) { $Cmake = Join-Path $ProgramFilesDir "CMake\bin\cmake.exe" }
if ($env:ProgramW6432 -and (Test-Path (Join-Path $env:ProgramW6432 "CMake\bin\cmake.exe"))) { $Cmake = Join-Path $env:ProgramW6432 "CMake\bin\cmake.exe" }

$Legacy = Find-LegacyMSBuild
$MSBuild35 = $Legacy.MSBuild35
$MSBuild40 = $Legacy.MSBuild40
$MSBuild140 = $null
$MSBuild150 = $null
if (Test-Path (Join-Path $ProgramFilesX86 "MSBuild\14.0\bin\MSBuild.exe")) { $MSBuild140 = Join-Path $ProgramFilesX86 "MSBuild\14.0\bin\MSBuild.exe" }
if (Test-Path (Join-Path $VS2017Dir "MSBuild\15.0\Bin\MSBuild.exe")) { $MSBuild150 = Join-Path $VS2017Dir "MSBuild\15.0\Bin\MSBuild.exe" }

# Each check overwrites unconditionally if it matches - same cascading "last/highest found
# wins" behavior as the .bat's sequence of independent IF EXIST statements (not elseif). Note
# the order (legacy MSBuild checked before the devenv.com paths, VS2005 through VS2022 in
# ascending order) matches the .bat exactly.
$Devenv = $null
if ($MSBuild35 -and (Test-Path $MSBuild35)) { $Devenv = $MSBuild35 }
if ($MSBuild40 -and (Test-Path $MSBuild40)) { $Devenv = $MSBuild40 }
if ($MSBuild140 -and (Test-Path $MSBuild140)) { $Devenv = $MSBuild140 }
if ($MSBuild150 -and (Test-Path $MSBuild150)) { $Devenv = $MSBuild150 }
if (Test-Path $VS2005) { $Devenv = $VS2005 }
if (Test-Path $VS2008) { $Devenv = $VS2008 }
if (Test-Path $VS2010) { $Devenv = $VS2010 }
if (Test-Path $VS2012) { $Devenv = $VS2012 }
if (Test-Path $VS2013) { $Devenv = $VS2013 }
if (Test-Path $VS2015) { $Devenv = $VS2015 }
if (Test-Path $VS2017) { $Devenv = $VS2017 }
if (Test-Path $VS2019) { $Devenv = $VS2019 }
if (Test-Path $VS2022) { $Devenv = $VS2022 }
if ($VS2026Dir -and (Test-Path $VS2026)) { $Devenv = $VS2026 }

# SET_BUILD_TYPE
$BuildTypeArgs = @()
if ($Devenv -eq $MSBuild35) { $BuildTypeArgs = @("/property:Configuration=Release", "/p:PreferredToolArchitecture=x64", $MsbuildMultiprocess, "/t:$Project") }
if ($Devenv -eq $MSBuild40) { $BuildTypeArgs = @("/property:Configuration=Release", "/p:PreferredToolArchitecture=x64", $MsbuildMultiprocess, "/t:$Project") }
if ($Devenv -eq $MSBuild140) { $BuildTypeArgs = @("/property:Configuration=Release", "/p:PreferredToolArchitecture=x64", $MsbuildMultiprocess, "/t:$Project") }
if ($Devenv -eq $MSBuild150) { $BuildTypeArgs = @("/property:Configuration=Release", "/p:PreferredToolArchitecture=x64", $MsbuildMultiprocess, "/t:$Project") }
if ($Devenv -eq $VS2005) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2008) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2010) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2012) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2013) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2015) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2017) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2019) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2022) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }
if ($Devenv -eq $VS2026) { $BuildTypeArgs = @("/Build", "Release", "/project", $Project) }

# SET_CLEAN_TYPE - $CleanTypeArgs is computed here exactly like the .bat's CLEAN_TYPE, but -
# same as the .bat, whose protobuf clean/rebuild steps that would have used it are commented
# out - it's never actually referenced anywhere afterward. Kept for fidelity.
$CleanTypeArgs = @()
if ($Devenv -eq $MSBuild35) { $CleanTypeArgs = @("/property:Configuration=Release", "/t:clean", $MsbuildMultiprocess) }
if ($Devenv -eq $MSBuild40) { $CleanTypeArgs = @("/property:Configuration=Release", "/t:clean", $MsbuildMultiprocess) }
if ($Devenv -eq $MSBuild140) { $CleanTypeArgs = @("/property:Configuration=Release", "/t:clean", $MsbuildMultiprocess) }
if ($Devenv -eq $MSBuild150) { $CleanTypeArgs = @("/property:Configuration=Release", "/t:clean", $MsbuildMultiprocess) }
if ($Devenv -eq $VS2005) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2008) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2010) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2012) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2013) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2015) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2017) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2019) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2022) { $CleanTypeArgs = @("/Clean", "Release") }
if ($Devenv -eq $VS2026) { $CleanTypeArgs = @("/Clean", "Release") }

# CMAKE_CONF: legacy devenv/MSBuild generators use the single-string "Visual Studio NN[ mode]"
# form; VS2019/2022 use the modern form (a plain generator name plus a separate -A <arch> flag)
# - kept as an array either way so it splats correctly into the cmake command line below.
$CmakeConf = @()
if ($Devenv -eq $MSBuild35) { $CmakeConf = @("Visual Studio 12$OsMode") }
if ($Devenv -eq $MSBuild40) { $CmakeConf = @("Visual Studio 12$OsMode") }
if ($Devenv -eq $MSBuild140) { $CmakeConf = @("Visual Studio 14$OsMode") }
if ($Devenv -eq $MSBuild150) { $CmakeConf = @("Visual Studio 15$OsMode") }
if ($Devenv -eq $VS2005) { $CmakeConf = @("Visual Studio 8 2005$OsMode") }
if ($Devenv -eq $VS2008) { $CmakeConf = @("Visual Studio 9 2008$OsMode") }
if ($Devenv -eq $VS2010) { $CmakeConf = @("Visual Studio 10$OsMode") }
if ($Devenv -eq $VS2012) { $CmakeConf = @("Visual Studio 11$OsMode") }
if ($Devenv -eq $VS2013) { $CmakeConf = @("Visual Studio 12$OsMode") }
if ($Devenv -eq $VS2015) { $CmakeConf = @("Visual Studio 14$OsMode") }
if ($Devenv -eq $VS2017) { $CmakeConf = @("Visual Studio 15$OsMode") }
if ($Devenv -eq $VS2019) { $CmakeConf = @("Visual Studio 16") + $BuildArch }
if ($Devenv -eq $VS2022) { $CmakeConf = @("Visual Studio 17") + $BuildArch }
if ($Devenv -eq $VS2026) {
    $CmakeConf = @("Visual Studio 18 2026") + $BuildArch
    # The VS2026 generator needs CMake 4.2 or later. If the CMake found above is older (it doesn't list the generator),
    # use the one Visual Studio 2026 ships.
    $CmakeHelp = (& $Cmake --help 2>$null) -join "`n"
    $Vs2026Cmake = Join-Path $VS2026Dir "Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
    if (($CmakeHelp -notmatch 'Visual Studio 18 2026') -and (Test-Path $Vs2026Cmake)) {
        Write-Host "$Cmake has no Visual Studio 18 2026 generator; using $Vs2026Cmake"
        $Cmake = $Vs2026Cmake
    }
}
Write-Host "Using $Devenv, CMake generator: $($CmakeConf -join ' ')"

Set-Location "litertextern\tfliteextern"

if (-not (Test-Path $BuildFolder)) { New-Item -ItemType Directory -Path $BuildFolder | Out-Null }
Set-Location $BuildFolder

# A build folder configured with another Visual Studio (e.g. VS2022 before VS2026 was installed) makes CMake stop with
# "Generator ... does not match the generator used previously". Say what to do instead of failing in the middle.
$CacheGenerator = if (Test-Path "CMakeCache.txt") { (Select-String -Path "CMakeCache.txt" -Pattern '^CMAKE_GENERATOR:INTERNAL=(.*)$' | Select-Object -First 1).Matches.Groups[1].Value } else { $null }
if ($CacheGenerator -and $CmakeConf.Count -gt 0 -and -not $CacheGenerator.StartsWith($CmakeConf[0])) {
    $BuildPath = (Get-Location).Path
    Set-Location "..\..\.."
    Pop-Location
    throw "$BuildPath was configured with '$CacheGenerator', not '$($CmakeConf[0])'. Delete its CMakeCache.txt and CMakeFiles folder (or the whole folder) and run again."
}

& $Cmake ".." "-DCMAKE_BUILD_TYPE=Release" "-G" @CmakeConf @CmakeXnnFlags "-DPYTHON_EXECUTABLE=$PythonExecutable" "-DTFLITE_ENABLE_MMAP:BOOL=OFF" "-DTFLITE_ENABLE_NNAPI:BOOL=OFF" "-Dtensorflow_BUILD_PYTHON_BINDINGS:BOOL=OFF"
if ($LASTEXITCODE -ne 0) { throw "cmake configure of tfliteextern ($BuildFolder) failed ($LASTEXITCODE)" }

# build tfliteextern
if ($Devenv -eq $VS2026) {
    # CMake's "Visual Studio 18 2026" generator writes tfliteextern.slnx (the new XML solution format VS2026
    # prefers), not tfliteextern.sln - confirmed by generating into an empty directory with this exact
    # cmake.exe/generator and inspecting the output, with no CMake-level flag found to force the old format.
    # Invoking devenv.com with the hardcoded "tfliteextern.sln" name is therefore a silent no-op on VS2026:
    # devenv.com prints its own version banner, reports "These files could not be found and will not be
    # loaded", and still exits 0, with nothing built. cmake --build locates the right project file itself
    # regardless of which solution format the generator wrote, so use that instead for this one generator.
    & $Cmake "--build" "." "--config" "Release" "--target" $Project
    if ($LASTEXITCODE -ne 0) { throw "cmake --build --target $Project failed ($LASTEXITCODE)" }
} else {
    & $Devenv @BuildTypeArgs "tfliteextern.sln"
    if ($LASTEXITCODE -ne 0) { throw "$Devenv build of tfliteextern.sln failed ($LASTEXITCODE)" }
}

Set-Location "..\..\.."

Pop-Location
