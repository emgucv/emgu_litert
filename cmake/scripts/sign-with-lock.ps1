# Every signed .NET project's PostBuildEvent calls EmguSign.bat through this wrapper
# (see CMakeLists.txt's EMGU_LITERT_POST_PROCESS_BINARY / cmake/SignBinary.Targets.in).
# The hardware-backed signing token can't service concurrent SignerSign() calls, and
# fails with "An unexpected internal error has occurred" (0x8010006e / 0x8010001f) on
# whichever caller loses the race. dotnet build's own per-TargetFramework parallelism,
# a MAUI project's per-TargetFramework MSBuild nodes, and two unrelated top-level CMake
# custom targets built concurrently by MSBuild/devenv have each, independently, caused
# this collision (litert w/2, w/4, w/5) - a CMake-level fix (BuildInParallel=false,
# -maxCpuCount:1, a custom-target dependency chain) only ever closes one of those
# sources at a time. A session-wide named Mutex here serializes every signing call
# regardless of which MSBuild/devenv process makes it.
param(
    [Parameter(Mandatory = $true)][string]$SignExecutable,
    [Parameter(Mandatory = $true)][string]$InputFile,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [Parameter(Mandatory = $true)][string]$SignToolExecutable
)

$mutex = New-Object System.Threading.Mutex($false, "EmguLiteRTSignBinaryLock")
[void]$mutex.WaitOne()
try {
    & $SignExecutable $InputFile $OutputDir $SignToolExecutable
    exit $LASTEXITCODE
}
finally {
    $mutex.ReleaseMutex() | Out-Null
}
