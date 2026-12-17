# Every signed .NET project's PostBuildEvent calls EmguSign.bat through this wrapper
# (see CMakeLists.txt's EMGU_LITERT_POST_PROCESS_BINARY / cmake/SignBinary.Targets.in),
# and FindCodeSign.cmake's EMGU_SIGN_BINARY/EMGU_SIGN_NUGET route native/NuGet signing
# through it too. The hardware-backed signing token can't service concurrent
# SignerSign() calls and fails with "An unexpected internal error has occurred"
# (0x8010006e / 0x8010001f) on whichever caller loses the race. dotnet build's own
# per-TargetFramework parallelism, a MAUI project's per-TargetFramework MSBuild nodes,
# two unrelated top-level CMake custom targets built concurrently by MSBuild/devenv,
# and a native CMake target's own POST_BUILD signing step have each, independently,
# caused this collision (litert w/2, w/4, w/5, w/6). A session-wide named Mutex here
# serializes every signing call regardless of which MSBuild/devenv process makes it.
#
# Serializing alone isn't sufficient: C:\CodeSignTool\code_sign_yubikey_pin_v2.ahk only
# polls for the token's "Windows Security" PIN prompt every 5 seconds, so a sign call
# can still lose the race against that automation even with no concurrent caller at all
# (seen failing twice, back to back, in a fully serialized local w/6 verification run).
# EmguSign.bat also never checks SignerSign()'s exit code (no ERRORLEVEL check after its
# `call signtool.exe ...`), so it always exits 0 - dotnet/MSBuild actually notices the
# failure by pattern-matching signtool's own "SignTool error" text in the captured
# output, not the process exit code. That means retrying naively would still leak a
# failed attempt's error text into the build log and trip that same detection even if
# a later retry succeeds - so each attempt's output is captured and only replayed once
# we know whether it was the last one, and real success is verified independently via
# the file's actual Authenticode signature rather than trusted from EmguSign.bat's exit
# code.
#
# -SkipIfSigned (the native DLLs, FindCodeSign.cmake's EMGU_SIGN_BINARY): leave a file that
# already has a valid Authenticode signature alone. A native rebuild or a fresh copy from
# LiteRT-LM's prebuilt folder replaces it with an unsigned file, which is then signed again.
param(
    [Parameter(Mandatory = $true)][string]$SignExecutable,
    [Parameter(Mandatory = $true)][string]$InputFile,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [Parameter(Mandatory = $true)][string]$SignToolExecutable,
    [switch]$SkipIfSigned
)

if ($SkipIfSigned -and (Get-AuthenticodeSignature -LiteralPath $InputFile).Status -eq [System.Management.Automation.SignatureStatus]::Valid) {
    Write-Output "Already signed: $InputFile"
    exit 0
}

$mutex = New-Object System.Threading.Mutex($false, "EmguLiteRTSignBinaryLock")
try {
    [void]$mutex.WaitOne()
}
catch [System.Threading.AbandonedMutexException] {
    # A previous holder was killed mid-sign (e.g. a cancelled build). We own the mutex now.
}
try {
    $maxAttempts = 4
    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        $output = & $SignExecutable $InputFile $OutputDir $SignToolExecutable 2>&1 | Out-String
        $signature = Get-AuthenticodeSignature -LiteralPath $InputFile
        $succeeded = $signature.Status -eq [System.Management.Automation.SignatureStatus]::Valid

        if ($succeeded -or $attempt -eq $maxAttempts) {
            Write-Output $output
            if ($succeeded) { exit 0 }
            exit 1
        }

        # Longer than the PIN-prompt watcher's own 5-second poll interval, so a retry's
        # dialog isn't missed the same way. Output is swallowed here on purpose.
        Start-Sleep -Seconds 7
    }
}
finally {
    $mutex.ReleaseMutex() | Out-Null
}
