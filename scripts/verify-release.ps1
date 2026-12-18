$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $RepoRoot
$TempVerifyRoot = Join-Path $RepoRoot "_temp\Kiểm Chứng Phát Hành Có Dấu 2026\Motion Control Studio"

try {
    Write-Host "==> [1/5] Validating blueprint integrity..."
    python tools\validate_blueprint.py
    if ($LASTEXITCODE -ne 0) { throw "Blueprint validation failed." }

    $ZipDir = Join-Path $RepoRoot "artifacts\publish\zips"
    $LiteZip = Join-Path $ZipDir "MotionControlStudio-win-x64-lite.zip"
    $StandaloneZip = Join-Path $ZipDir "MotionControlStudio-win-x64-standalone.zip"
    $ShaFile = Join-Path $ZipDir "SHA256SUMS.txt"

    if (-not (Test-Path $StandaloneZip) -or -not (Test-Path $LiteZip)) {
        throw "Release ZIPs missing in $ZipDir. Run .\scripts\package.ps1 first."
    }

    Write-Host "==> [2/5] Auditing ZIP sizes, SHA-256 checksums, and zero-bloat rules..."
    $liteMiB = [math]::Round((Get-Item $LiteZip).Length / 1MB, 2)
    $standaloneMiB = [math]::Round((Get-Item $StandaloneZip).Length / 1MB, 2)
    if ($liteMiB -gt 140.0) { throw "Lite ZIP ($liteMiB MiB) exceeds 140 MiB budget." }
    if ($standaloneMiB -gt 220.0) { throw "Standalone ZIP ($standaloneMiB MiB) exceeds 220 MiB budget." }

    $shaContent = Get-Content $ShaFile -Raw
    $actualLiteHash = (Get-FileHash -Algorithm SHA256 $LiteZip).Hash.ToLowerInvariant()
    $actualStandaloneHash = (Get-FileHash -Algorithm SHA256 $StandaloneZip).Hash.ToLowerInvariant()
    if ($shaContent -notmatch $actualLiteHash -or $shaContent -notmatch $actualStandaloneHash) {
        throw "SHA256SUMS.txt mismatch against generated ZIP archives!"
    }

    Write-Host "==> [3/5] Extracting Standalone ZIP to accented Vietnamese + whitespace path..."
    if (Test-Path (Join-Path $RepoRoot "_temp")) {
        Remove-Item -Recurse -Force (Join-Path $RepoRoot "_temp")
    }
    New-Item -ItemType Directory -Force -Path $TempVerifyRoot | Out-Null
    Expand-Archive -Path $StandaloneZip -DestinationPath $TempVerifyRoot -Force

    $installedBytes = (Get-ChildItem -Path $TempVerifyRoot -Recurse -File | Measure-Object -Property Length -Sum).Sum
    $installedMiB = [math]::Round($installedBytes / 1MB, 2)
    if ($installedMiB -gt 450.0) { throw "Installed Standalone size ($installedMiB MiB) exceeds 450 MiB budget." }

    $pdbCount = (Get-ChildItem -Path $TempVerifyRoot -Filter "*.pdb" -Recurse | Measure-Object).Count
    $ffmpegCount = (Get-ChildItem -Path $TempVerifyRoot -Filter "*opencv_videoio_ffmpeg*" -Recurse | Measure-Object).Count
    if ($pdbCount -ne 0) { throw "Found $pdbCount .pdb files inside release archive!" }
    if ($ffmpegCount -ne 0) { throw "Found $ffmpegCount prohibited FFmpeg DLLs inside release archive!" }

    foreach ($reqDoc in @("LICENSE", "SECURITY.md", "QUICKSTART_VI.md", "KNOWN_ISSUES_VI.md", "BETA_TEST_GUIDE_VI.md", "THIRD_PARTY_NOTICES.md", "SBOM.json")) {
        if (-not (Test-Path (Join-Path $TempVerifyRoot $reqDoc))) {
            throw "Missing required release document: $reqDoc"
        }
    }

    Write-Host "==> [4/5] Running clean-room stripped-PATH smoke, worker self-check & SYS-07 zero-network audit..."
    $ExePath = Join-Path $TempVerifyRoot "MotionControlStudio.exe"
    $WorkerExePath = Join-Path $TempVerifyRoot "worker\motion_worker\motion_worker.exe"

    $psiWorker = New-Object System.Diagnostics.ProcessStartInfo
    $psiWorker.FileName = $WorkerExePath
    $psiWorker.Arguments = "--self-check"
    $psiWorker.WorkingDirectory = Split-Path $WorkerExePath
    $psiWorker.UseShellExecute = $false
    $psiWorker.RedirectStandardOutput = $true
    $psiWorker.RedirectStandardError = $true
    $psiWorker.EnvironmentVariables["PATH"] = "C:\Windows\System32;C:\Windows"

    $procW = [System.Diagnostics.Process]::Start($psiWorker)
    $workerOut = $procW.StandardOutput.ReadToEnd().Trim()
    $workerErr = $procW.StandardError.ReadToEnd().Trim()
    $procW.WaitForExit()
    if ($procW.ExitCode -ne 0 -or $workerOut -notmatch "SELF_CHECK_OK") {
        throw "Frozen worker self-check failed in Vietnamese path (code $($procW.ExitCode)): $workerOut $workerErr"
    }

    $psiHost = New-Object System.Diagnostics.ProcessStartInfo
    $psiHost.FileName = $ExePath
    $psiHost.Arguments = "--smoke-off-check"
    $psiHost.WorkingDirectory = $TempVerifyRoot
    $psiHost.UseShellExecute = $false
    $psiHost.RedirectStandardOutput = $true
    $psiHost.EnvironmentVariables["PATH"] = "C:\Windows\System32;C:\Windows"

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $procH = [System.Diagnostics.Process]::Start($psiHost)
    $tcpSockets = 0
    try {
        $conns = Get-NetTCPConnection -OwningProcess $procH.Id -ErrorAction SilentlyContinue
        if ($null -ne $conns) { $tcpSockets = @($conns).Count }
    } catch { }
    $hostOut = $procH.StandardOutput.ReadToEnd().Trim()
    $procH.WaitForExit()
    $sw.Stop()
    if ($procH.ExitCode -ne 0) {
        throw "Host --smoke-off-check failed in Vietnamese path (exit $($procH.ExitCode))"
    }
    if ($tcpSockets -ne 0) {
        throw "SYS-07 VIOLATION: Detected $tcpSockets active TCP sockets on MotionControlStudio.exe!"
    }

    $psiHealth = New-Object System.Diagnostics.ProcessStartInfo
    $psiHealth.FileName = $ExePath
    $psiHealth.Arguments = "--health-check"
    $psiHealth.WorkingDirectory = $TempVerifyRoot
    $psiHealth.UseShellExecute = $false
    $psiHealth.RedirectStandardOutput = $true
    $psiHealth.EnvironmentVariables["PATH"] = "C:\Windows\System32;C:\Windows"
    $procHealth = [System.Diagnostics.Process]::Start($psiHealth)
    $healthOut = $procHealth.StandardOutput.ReadToEnd().Trim()
    $procHealth.WaitForExit()
    if ($procHealth.ExitCode -ne 0) {
        throw "Host --health-check failed in Vietnamese path (exit $($procHealth.ExitCode)): $healthOut"
    }

    Write-Host "==> [5/5] Writing pre_release_gate_report.json..."
    $gateReport = [ordered]@{
        verifiedUtc = (Get-Date).ToUniversalTime().ToString("o")
        vietnameseAccentedPathTested = $true
        testedFolder = "_temp\Kiểm Chứng Phát Hành Có Dấu 2026\Motion Control Studio"
        strippedPathVerified = "C:\Windows\System32;C:\Windows"
        liteZipMiB = $liteMiB
        standaloneZipMiB = $standaloneMiB
        standaloneInstalledMiB = $installedMiB
        pdbCount = $pdbCount
        ffmpegDllCount = $ffmpegCount
        activeTcpSocketsDetected = $tcpSockets
        workerSelfCheckOutput = $workerOut
        smokeOffDurationMs = [math]::Round($sw.Elapsed.TotalMilliseconds, 1)
        healthCheckExitCode = $procHealth.ExitCode
        allAutomatedPreReleaseChecksPassed = $true
    }
    $gateJson = $gateReport | ConvertTo-Json -Depth 4
    $gatePath = Join-Path $RepoRoot "artifacts\qa\pre_release_gate_report.json"
    [System.IO.File]::WriteAllText($gatePath, $gateJson, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host $gateJson
}
finally {
    if (Test-Path (Join-Path $RepoRoot "_temp")) {
        Remove-Item -Recurse -Force (Join-Path $RepoRoot "_temp") -ErrorAction SilentlyContinue
    }
    Pop-Location
}
