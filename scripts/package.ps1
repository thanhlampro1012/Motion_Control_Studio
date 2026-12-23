param(
    [switch]$SkipWorkerPyInstaller
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $RepoRoot
try {
    $PublishRoot = Join-Path $RepoRoot "artifacts\publish"
    $QaRoot = Join-Path $RepoRoot "artifacts\qa"
    New-Item -ItemType Directory -Force -Path $PublishRoot, $QaRoot | Out-Null

    $WorkerDistRoot = Join-Path $PublishRoot "worker-dist"
    $WorkerBuildRoot = Join-Path $PublishRoot "worker-build"
    $PackagedWorkerDir = Join-Path $WorkerDistRoot "motion_worker"

    if (-not $SkipWorkerPyInstaller) {
        if (-not (Test-Path ".\.venv\Scripts\pyinstaller.exe")) {
            throw "Missing .venv\Scripts\pyinstaller.exe. Initialize Python 3.12 .venv first."
        }
        if (Test-Path $WorkerDistRoot) { Remove-Item -Recurse -Force $WorkerDistRoot }
        if (Test-Path $WorkerBuildRoot) { Remove-Item -Recurse -Force $WorkerBuildRoot }

        Write-Host "==> Building PyInstaller --onedir CPU worker..."
        .\.venv\Scripts\pyinstaller.exe worker\packaging\motion_worker.spec `
            --noconfirm --clean `
            --distpath $WorkerDistRoot `
            --workpath $WorkerBuildRoot
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    $HostOnlyDir = Join-Path $PublishRoot "host-lite"
    $FullLiteDir = Join-Path $PublishRoot "lite"
    $StandaloneDir = Join-Path $PublishRoot "standalone"

    foreach ($d in @($HostOnlyDir, $FullLiteDir, $StandaloneDir)) {
        if (Test-Path $d) { Remove-Item -Recurse -Force $d }
    }

    Write-Host "==> Publishing .NET 10 Host (Framework-Dependent / Lite)..."
    dotnet publish src\MotionControl.App\MotionControl.App.csproj -c Release -r win-x64 --self-contained false --disable-build-servers -m:2 -o $HostOnlyDir
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "==> Publishing .NET 10 Host (Self-Contained / Standalone)..."
    dotnet publish src\MotionControl.App\MotionControl.App.csproj -c Release -r win-x64 --self-contained true --disable-build-servers -m:2 -o $StandaloneDir
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    # Remove any accidental .pdb files from release directories
    Get-ChildItem -Path $HostOnlyDir, $StandaloneDir -Filter "*.pdb" -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force

    Copy-Item -Path $HostOnlyDir -Destination $FullLiteDir -Recurse

    # Generate offline CycloneDX 1.5 SBOM.json dynamically from worker/requirements.lock & verified SHA-256 model
    $modelFile = Get-Item "worker\models\hand_landmarker.task"
    $modelHash = (Get-FileHash -Algorithm SHA256 $modelFile.FullName).Hash.ToLowerInvariant()
    $lockMap = @{}
    if (Test-Path "worker\requirements.lock") {
        foreach ($line in (Get-Content "worker\requirements.lock")) {
            if ($line -match "^([A-Za-z0-9._\-]+)==([^\s]+)$") {
                $lockMap[$Matches[1].ToLowerInvariant()] = $Matches[2]
            }
        }
    }
    $mpVer = if ($lockMap.ContainsKey("mediapipe")) { $lockMap["mediapipe"] } else { "pinned" }
    $cvVer = if ($lockMap.ContainsKey("opencv-contrib-python")) { $lockMap["opencv-contrib-python"] } else { "pinned" }
    $npVer = if ($lockMap.ContainsKey("numpy")) { $lockMap["numpy"] } else { "pinned" }

    $sbomObj = [ordered]@{
        bomFormat = "CycloneDX"
        specVersion = "1.5"
        version = 1
        metadata = [ordered]@{
            timestamp = (Get-Date).ToUniversalTime().ToString("o")
            component = [ordered]@{
                type = "application"
                name = "MotionControlStudio"
                version = "1.2.0-rc.1"
                description = "Local-first Windows 11 x64 webcam hand gesture & pointer utility (0 cloud, 0 network, 0 telemetry)"
            }
        }
        components = @(
            [ordered]@{
                type = "framework"
                name = "Microsoft.NETCore.App / Microsoft.WindowsDesktop.App"
                version = "10.0"
                licenses = @([ordered]@{ license = [ordered]@{ id = "MIT" } })
            },
            [ordered]@{
                type = "library"
                name = "mediapipe"
                version = $mpVer
                licenses = @([ordered]@{ license = [ordered]@{ id = "Apache-2.0" } })
            },
            [ordered]@{
                type = "library"
                name = "opencv-contrib-python (FFmpeg stripped)"
                version = $cvVer
                licenses = @([ordered]@{ license = [ordered]@{ id = "Apache-2.0" } })
            },
            [ordered]@{
                type = "library"
                name = "numpy"
                version = $npVer
                licenses = @([ordered]@{ license = [ordered]@{ id = "BSD-3-Clause" } })
            },
            [ordered]@{
                type = "machine-learning-model"
                name = "hand_landmarker.task (float16)"
                version = "1.0"
                hashes = @([ordered]@{ alg = "SHA-256"; content = $modelHash })
                licenses = @([ordered]@{ license = [ordered]@{ id = "Apache-2.0" } })
            },
            [ordered]@{
                type = "library"
                name = "Microsoft ONNX Runtime (win-x64 CPU, Native v2.0 worker)"
                version = "1.32.0"
                licenses = @([ordered]@{ license = [ordered]@{ id = "MIT" } })
            }
        )
    }
    $sbomJson = $sbomObj | ConvertTo-Json -Depth 6
    $sbomStagePath = Join-Path $QaRoot "SBOM.json"
    [System.IO.File]::WriteAllText($sbomStagePath, $sbomJson, (New-Object System.Text.UTF8Encoding($false)))

    foreach ($target in @($HostOnlyDir, $FullLiteDir, $StandaloneDir)) {
        Copy-Item -Path "THIRD_PARTY_NOTICES.md" -Destination (Join-Path $target "THIRD_PARTY_NOTICES.md") -Force
        Copy-Item -Path "README.md" -Destination (Join-Path $target "README.md") -Force
        Copy-Item -Path $sbomStagePath -Destination (Join-Path $target "SBOM.json") -Force
        foreach ($docName in @("LICENSE", "SECURITY.md", "QUICKSTART_VI.md", "KNOWN_ISSUES_VI.md", "BETA_TEST_GUIDE_VI.md")) {
            if (Test-Path $docName) {
                Copy-Item -Path $docName -Destination (Join-Path $target $docName) -Force
            }
        }
        New-Item -ItemType Directory -Force -Path (Join-Path $target "licenses") | Out-Null
        Copy-Item -Path "src\MotionControl.App\Fonts\*-OFL.txt" -Destination (Join-Path $target "licenses") -Force
        if (Test-Path "browser-extension") {
            Copy-Item -Path "browser-extension" -Destination (Join-Path $target "browser-extension") -Recurse -Force
        }
    }

    # Add non-admin .NET 10 Desktop Runtime checker helper into Lite packages (never auto-installs!)
    $liteHelperCmd = @"
@echo off
chcp 65001 >nul
echo === KIEM TRA .NET 10 DESKTOP RUNTIME CHO GOI LITE ===
where dotnet >nul 2>&1
if %ERRORLEVEL% NEQ 0 (
    echo [THONG BAO] Khong tim thay lenh dotnet tren PATH.
    echo Goi Lite can cai san Microsoft .NET Desktop Runtime 10.0 x64:
    echo   https://dotnet.microsoft.com/download/dotnet/10.0
    echo Hoac ban co the tai goi MotionControlStudio-win-x64-standalone.zip de chay ngay khong can cai them runtime.
    pause
    exit /b 1
)
dotnet --list-runtimes | findstr /I "Microsoft.WindowsDesktop.App 10." >nul
if %ERRORLEVEL% NEQ 0 (
    echo [CHUA CAI] May chua co Microsoft.WindowsDesktop.App 10.x x64.
    echo Tai chinh thuc tu Microsoft tai: https://dotnet.microsoft.com/download/dotnet/10.0
    pause
    exit /b 1
)
echo [OK] Da tim thay Microsoft .NET 10 Desktop Runtime! Ban co the mo MotionControlStudio.exe ngay.
pause
"@
    foreach ($liteTarget in @($HostOnlyDir, $FullLiteDir)) {
        [System.IO.File]::WriteAllText((Join-Path $liteTarget "KIEM_TRA_RUNTIME_LITE.cmd"), $liteHelperCmd, (New-Object System.Text.UTF8Encoding($false)))
    }

    # Stage ultra-light v2.0 Native C++20 ONNX bundles BEFORE Python worker is copied (0 Python, 0 OpenCV, 0 FFmpeg!)
    $NativeWorkerSrc = Join-Path $PublishRoot "native-worker"
    $NativeLiteDir = Join-Path $PublishRoot "native-lite"
    $NativeStandaloneDir = Join-Path $PublishRoot "native-standalone"
    $HasNativeWorker = Test-Path (Join-Path $NativeWorkerSrc "motion_worker_native.exe")
    if (Test-Path $NativeLiteDir) { Remove-Item -Recurse -Force $NativeLiteDir }
    if (Test-Path $NativeStandaloneDir) { Remove-Item -Recurse -Force $NativeStandaloneDir }
    if ($HasNativeWorker) {
        Write-Host "==> Staging Ultra-Light v2.0 Native C++20 + ONNX Runtime bundles (0 Python)..."
        Copy-Item -Path $FullLiteDir -Destination $NativeLiteDir -Recurse -Force
        Copy-Item -Path $StandaloneDir -Destination $NativeStandaloneDir -Recurse -Force
        foreach ($natTarget in @($NativeLiteDir, $NativeStandaloneDir)) {
            Copy-Item -Path $NativeWorkerSrc -Destination (Join-Path $natTarget "native-worker") -Recurse -Force
        }
    }

    if (Test-Path $PackagedWorkerDir) {
        foreach ($target in @($FullLiteDir, $StandaloneDir)) {
            $destWorkerParent = Join-Path $target "worker"
            New-Item -ItemType Directory -Force -Path $destWorkerParent | Out-Null
            Copy-Item -Path $PackagedWorkerDir -Destination (Join-Path $destWorkerParent "motion_worker") -Recurse -Force
        }
    }

    $ZipOut = Join-Path $PublishRoot "zips"
    if (Test-Path $ZipOut) { Remove-Item -Recurse -Force $ZipOut }
    New-Item -ItemType Directory -Force -Path $ZipOut | Out-Null

    $HostZip = Join-Path $ZipOut "MotionControlStudio-win-x64-host-only.zip"
    $LiteZip = Join-Path $ZipOut "MotionControlStudio-win-x64-lite.zip"
    $StandaloneZip = Join-Path $ZipOut "MotionControlStudio-win-x64-standalone.zip"
    $ExtZip = Join-Path $ZipOut "MotionControlStudio-browser-extension-v1.0.2.zip"
    $InstallerExe = Join-Path $ZipOut "MotionControlStudio-Setup-win-x64.exe"
    $NativeLiteZip = Join-Path $ZipOut "MotionControlStudio-v2.0-native-win-x64-lite.zip"
    $NativeStandaloneZip = Join-Path $ZipOut "MotionControlStudio-v2.0-native-win-x64-standalone.zip"
    $NativeInstallerExe = Join-Path $ZipOut "MotionControlStudio-v2.0-Native-Setup-win-x64.exe"

    Write-Host "==> Compressing release ZIP archives..."
    Compress-Archive -Path "$HostOnlyDir\*" -DestinationPath $HostZip -CompressionLevel Optimal
    Compress-Archive -Path "$FullLiteDir\*" -DestinationPath $LiteZip -CompressionLevel Optimal
    Compress-Archive -Path "$StandaloneDir\*" -DestinationPath $StandaloneZip -CompressionLevel Optimal
    if ($HasNativeWorker) {
        Compress-Archive -Path "$NativeLiteDir\*" -DestinationPath $NativeLiteZip -CompressionLevel Optimal
        Compress-Archive -Path "$NativeStandaloneDir\*" -DestinationPath $NativeStandaloneZip -CompressionLevel Optimal
    }
    if (Test-Path "browser-extension") {
        Compress-Archive -Path "browser-extension\*" -DestinationPath $ExtZip -CompressionLevel Optimal
    }

    # Build Non-Admin Per-User Inno Setup Installer (.exe) automatically whenever ISCC.exe is installed
    $isccCmd = Get-Command iscc -ErrorAction SilentlyContinue
    $isccPath = if ($null -ne $isccCmd) { $isccCmd.Source } else {
        @("C:\Program Files (x86)\Inno Setup 6\ISCC.exe", "C:\Program Files\Inno Setup 6\ISCC.exe") |
            Where-Object { Test-Path $_ } | Select-Object -First 1
    }
    if (-not [string]::IsNullOrWhiteSpace($isccPath) -and (Test-Path "packaging\installer\MotionControlStudio.iss")) {
        Write-Host "==> Building Non-Admin Per-User Inno Setup Installer via $isccPath..."
        & $isccPath "packaging\installer\MotionControlStudio.iss" "/O$ZipOut"
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        if ($HasNativeWorker -and (Test-Path "packaging\installer\MotionControlStudio-Native.iss")) {
            Write-Host "==> Building Ultra-Light v2.0 Native C++20 Inno Setup Installer via $isccPath..."
            & $isccPath "packaging\installer\MotionControlStudio-Native.iss" "/O$ZipOut"
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
    }

    function Get-FolderBytes([string]$p) {
        if (-not (Test-Path $p)) { return 0 }
        $sum = (Get-ChildItem -Path $p -Recurse -File | Measure-Object -Property Length -Sum).Sum
        if ($null -eq $sum) { return 0 }
        return [int64]$sum
    }

    $report = [ordered]@{
        generatedUtc = (Get-Date).ToUniversalTime().ToString("o")
        hostOnlyInstalledBytes = (Get-FolderBytes $HostOnlyDir)
        hostOnlyZipBytes = (Get-Item $HostZip).Length
        hostOnlyZipSha256 = (Get-FileHash -Algorithm SHA256 $HostZip).Hash.ToLowerInvariant()
        workerInstalledBytes = (Get-FolderBytes $PackagedWorkerDir)
        modelBytes = (Get-Item "worker\models\hand_landmarker.task").Length
        fullLiteInstalledBytes = (Get-FolderBytes $FullLiteDir)
        fullLiteZipBytes = (Get-Item $LiteZip).Length
        fullLiteZipMiB = [math]::Round((Get-Item $LiteZip).Length / 1MB, 2)
        fullLiteZipSha256 = (Get-FileHash -Algorithm SHA256 $LiteZip).Hash.ToLowerInvariant()
        fullStandaloneInstalledBytes = (Get-FolderBytes $StandaloneDir)
        fullStandaloneInstalledMiB = [math]::Round((Get-FolderBytes $StandaloneDir) / 1MB, 2)
        fullStandaloneZipBytes = (Get-Item $StandaloneZip).Length
        fullStandaloneZipMiB = [math]::Round((Get-Item $StandaloneZip).Length / 1MB, 2)
        fullStandaloneZipSha256 = (Get-FileHash -Algorithm SHA256 $StandaloneZip).Hash.ToLowerInvariant()
        browserExtensionZipSha256 = if (Test-Path $ExtZip) { (Get-FileHash -Algorithm SHA256 $ExtZip).Hash.ToLowerInvariant() } else { $null }
        installerExeMiB = if (Test-Path $InstallerExe) { [math]::Round((Get-Item $InstallerExe).Length / 1MB, 2) } else { $null }
        installerExeSha256 = if (Test-Path $InstallerExe) { (Get-FileHash -Algorithm SHA256 $InstallerExe).Hash.ToLowerInvariant() } else { $null }
        nativeLiteZipMiB = if (Test-Path $NativeLiteZip) { [math]::Round((Get-Item $NativeLiteZip).Length / 1MB, 2) } else { $null }
        nativeLiteZipSha256 = if (Test-Path $NativeLiteZip) { (Get-FileHash -Algorithm SHA256 $NativeLiteZip).Hash.ToLowerInvariant() } else { $null }
        nativeStandaloneZipMiB = if (Test-Path $NativeStandaloneZip) { [math]::Round((Get-Item $NativeStandaloneZip).Length / 1MB, 2) } else { $null }
        nativeStandaloneZipSha256 = if (Test-Path $NativeStandaloneZip) { (Get-FileHash -Algorithm SHA256 $NativeStandaloneZip).Hash.ToLowerInvariant() } else { $null }
        nativeInstallerExeMiB = if (Test-Path $NativeInstallerExe) { [math]::Round((Get-Item $NativeInstallerExe).Length / 1MB, 2) } else { $null }
        nativeInstallerExeSha256 = if (Test-Path $NativeInstallerExe) { (Get-FileHash -Algorithm SHA256 $NativeInstallerExe).Hash.ToLowerInvariant() } else { $null }
    }

    $jsonReport = $report | ConvertTo-Json -Depth 4
    $reportPath = Join-Path $QaRoot "package_sizes.json"
    [System.IO.File]::WriteAllText($reportPath, $jsonReport, (New-Object System.Text.UTF8Encoding($false)))

    $shaLines = [System.Collections.Generic.List[string]]::new()
    $shaLines.Add("$($report.fullLiteZipSha256)  MotionControlStudio-win-x64-lite.zip")
    $shaLines.Add("$($report.fullStandaloneZipSha256)  MotionControlStudio-win-x64-standalone.zip")
    $shaLines.Add("$($report.hostOnlyZipSha256)  MotionControlStudio-win-x64-host-only.zip")
    if ($null -ne $report.browserExtensionZipSha256) {
        $shaLines.Add("$($report.browserExtensionZipSha256)  MotionControlStudio-browser-extension-v1.0.2.zip")
    }
    if ($null -ne $report.installerExeSha256) {
        $shaLines.Add("$($report.installerExeSha256)  MotionControlStudio-Setup-win-x64.exe")
    }
    if ($null -ne $report.nativeLiteZipSha256) {
        $shaLines.Add("$($report.nativeLiteZipSha256)  MotionControlStudio-v2.0-native-win-x64-lite.zip")
    }
    if ($null -ne $report.nativeStandaloneZipSha256) {
        $shaLines.Add("$($report.nativeStandaloneZipSha256)  MotionControlStudio-v2.0-native-win-x64-standalone.zip")
    }
    if ($null -ne $report.nativeInstallerExeSha256) {
        $shaLines.Add("$($report.nativeInstallerExeSha256)  MotionControlStudio-v2.0-Native-Setup-win-x64.exe")
    }
    [System.IO.File]::WriteAllLines((Join-Path $ZipOut "SHA256SUMS.txt"), $shaLines, (New-Object System.Text.UTF8Encoding($false)))

    Write-Host $jsonReport
}
finally {
    Pop-Location
}
