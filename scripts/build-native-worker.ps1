param(
    [string]$OrtVersion = "1.32.0",
    [string]$OrtSha256 = "aaa1d04fcf86bd31e84b90bc0cbde80e632bd0720dcc5d8ba05c4fe45c09d127",
    [string]$OnnxRuntimeDir = "",
    [switch]$SkipModelExport
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $RepoRoot
try {
    $CacheRoot = Join-Path $RepoRoot "artifacts\native-deps"
    $BuildDir = Join-Path $RepoRoot "native-worker\build"
    $ModelsOut = Join-Path $RepoRoot "native-worker\models"
    $StageDir = Join-Path $RepoRoot "artifacts\publish\native-worker"
    New-Item -ItemType Directory -Force -Path $CacheRoot | Out-Null

    # 1. Resolve or download pinned official Microsoft ONNX Runtime win-x64 (MIT) with strict SHA-256 check
    if ([string]::IsNullOrWhiteSpace($OnnxRuntimeDir)) {
        $ortExtractRoot = Join-Path $CacheRoot "onnxruntime-win-x64-$OrtVersion"
        if (-not (Test-Path (Join-Path $ortExtractRoot "include\onnxruntime_cxx_api.h"))) {
            $ortZip = Join-Path $CacheRoot "onnxruntime-win-x64-$OrtVersion.zip"
            $ortUrl = "https://github.com/microsoft/onnxruntime/releases/download/v$OrtVersion/onnxruntime-win-x64-$OrtVersion.zip"
            if (-not (Test-Path $ortZip)) {
                Write-Host "==> Downloading pinned Microsoft ONNX Runtime v$OrtVersion (MIT)..."
                Invoke-WebRequest -Uri $ortUrl -OutFile $ortZip -UseBasicParsing
            }
            $actualHash = (Get-FileHash -Algorithm SHA256 $ortZip).Hash.ToLowerInvariant()
            if ($actualHash -ne $OrtSha256.ToLowerInvariant()) {
                Remove-Item -Force $ortZip
                throw "ONNX Runtime ZIP SHA-256 mismatch! expected=$OrtSha256 actual=$actualHash"
            }
            Write-Host "    SHA-256 verified: $actualHash"
            Expand-Archive -Path $ortZip -DestinationPath $CacheRoot -Force
        }
        $OnnxRuntimeDir = $ortExtractRoot
    }

    if (-not (Test-Path (Join-Path $OnnxRuntimeDir "include\onnxruntime_cxx_api.h"))) {
        throw "Invalid OnnxRuntimeDir: $OnnxRuntimeDir"
    }

    # 2. Export verified Apache-2.0 ONNX models from worker/models/hand_landmarker.task
    if (-not $SkipModelExport -or -not (Test-Path (Join-Path $ModelsOut "hand_detector.onnx"))) {
        $convVenv = Join-Path $CacheRoot "onnx-export-venv"
        $convPy = Join-Path $convVenv "Scripts\python.exe"
        if (-not (Test-Path $convPy)) {
            Write-Host "==> Creating isolated build-time ONNX export venv (never shipped)..."
            python -m venv $convVenv
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
            & $convPy -m pip install --upgrade pip
            & $convPy -m pip install "tf2onnx>=1.16.1" "tensorflow-cpu>=2.18.0,<2.21.0" "onnxruntime>=1.20.0" "flatbuffers"
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
        Write-Host "==> Exporting hand_detector.onnx & hand_landmarks_detector.onnx from verified hand_landmarker.task..."
        & $convPy "tools\export_onnx_models.py" --task "worker\models\hand_landmarker.task" --task-manifest "worker\models\manifest.json" --out-dir $ModelsOut
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }

    # 3. Configure & build Native C++20 worker via CMake + MSVC x64 Release
    Write-Host "==> Configuring & building motion_worker_native.exe (C++20 / Release / x64)..."
    if (Test-Path $BuildDir) { Remove-Item -Recurse -Force $BuildDir }
    cmake -S "native-worker" -B $BuildDir -A x64 "-DONNXRUNTIME_DIR=$OnnxRuntimeDir"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    cmake --build $BuildDir --config Release --parallel
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $BuiltExe = Join-Path $BuildDir "Release\motion_worker_native.exe"
    $BuiltDll = Join-Path $BuildDir "Release\onnxruntime.dll"
    if (-not (Test-Path $BuiltExe) -or -not (Test-Path $BuiltDll)) {
        throw "Expected native build outputs missing under $BuildDir\Release"
    }

    # 4. Stage clean native-worker output directory
    if (Test-Path $StageDir) { Remove-Item -Recurse -Force $StageDir }
    New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "models") | Out-Null
    Copy-Item $BuiltExe (Join-Path $StageDir "motion_worker_native.exe") -Force
    Copy-Item $BuiltDll (Join-Path $StageDir "onnxruntime.dll") -Force
    Copy-Item (Join-Path $ModelsOut "hand_detector.onnx") (Join-Path $StageDir "models\hand_detector.onnx") -Force
    Copy-Item (Join-Path $ModelsOut "hand_landmarks_detector.onnx") (Join-Path $StageDir "models\hand_landmarks_detector.onnx") -Force
    Copy-Item (Join-Path $ModelsOut "manifest.json") (Join-Path $StageDir "models\manifest.json") -Force
    $ortLicense = Join-Path $OnnxRuntimeDir "LICENSE"
    if (Test-Path $ortLicense) {
        Copy-Item $ortLicense (Join-Path $StageDir "ONNXRUNTIME_LICENSE.txt") -Force
    }

    # 5. Real automated self-check, CPU benchmark, accented Vietnamese path test & stdio JSONL v1 smoke test!
    Write-Host "==> [1/4] Running native --self-check (SHA-256 CNG + ORT RAM load)..."
    $stagedExe = Join-Path $StageDir "motion_worker_native.exe"
    $scOut = & $stagedExe --self-check
    if ($LASTEXITCODE -ne 0 -or $scOut -notmatch "SELF_CHECK_OK:hand_detector\.onnx\+hand_landmarks_detector\.onnx:ORT_CPU_VERIFIED") {
        throw "Native --self-check failed! rc=$LASTEXITCODE out=$scOut"
    }
    Write-Host "    $scOut"

    Write-Host "==> [2/4] Running native --benchmark-dummy (real 2-stage ONNX CPU inference)..."
    $benchOut = & $stagedExe --benchmark-dummy
    if ($LASTEXITCODE -ne 0) { throw "Native --benchmark-dummy failed! rc=$LASTEXITCODE" }
    Write-Host "    $benchOut"

    Write-Host "==> [3/4] Verifying accented Vietnamese UTF-16 path execution..."
    $vnTestDir = Join-Path $RepoRoot "_temp\Kiểm Chứng Native Có Dấu 2026"
    if (Test-Path $vnTestDir) { Remove-Item -Recurse -Force $vnTestDir }
    Copy-Item -Path $StageDir -Destination $vnTestDir -Recurse -Force
    $vnOut = & (Join-Path $vnTestDir "motion_worker_native.exe") --self-check
    $vnRc = $LASTEXITCODE
    Remove-Item -Recurse -Force $vnTestDir -ErrorAction SilentlyContinue
    if ($vnRc -ne 0 -or $vnOut -notmatch "SELF_CHECK_OK") {
        throw "Vietnamese path native self-check failed! rc=$vnRc out=$vnOut"
    }
    Write-Host "    Vietnamese path PASS: $vnOut"

    Write-Host "==> [4/4] Verifying stdio JSONL v1 protocol (--synthetic-smoke)..."
    $smokePy = @"
import json, subprocess, sys, time
exe = sys.argv[1]
proc = subprocess.Popen([exe, "--synthetic-smoke"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
proc.stdin.write(json.dumps({"v":1,"type":"start","session":"nat-1","parentPid":0,"camera":{"index":0,"width":640,"height":480,"fps":15},"hand":"right"}) + "\n")
proc.stdin.flush()
got_ready = got_pong = got_result = got_stopped = False
deadline = time.monotonic() + 5.0
while time.monotonic() < deadline:
    line = proc.stdout.readline()
    if not line: break
    msg = json.loads(line)
    t = msg.get("type")
    if t == "ready":
        got_ready = True
        proc.stdin.write(json.dumps({"v":1,"type":"ping","session":"nat-1","pingId":7}) + "\n")
        proc.stdin.flush()
    elif t == "pong" and msg.get("pingId") == 7:
        got_pong = True
    elif t == "result" and len(msg.get("points", [])) == 21:
        got_result = True
        proc.stdin.write(json.dumps({"v":1,"type":"stop","session":"nat-1"}) + "\n")
        proc.stdin.flush()
    elif t == "stopped":
        got_stopped = True
        break
proc.wait(timeout=3)
assert got_ready and got_pong and got_result and got_stopped, (got_ready, got_pong, got_result, got_stopped)
print("NATIVE_JSONL_SMOKE_OK")
"@
    $smokePy | python - $stagedExe
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $totalBytes = (Get-ChildItem -Path $StageDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
    Write-Host ("==> Native C++20 ONNX Worker staged cleanly: {0:N2} MiB uncompressed at {1}" -f ($totalBytes / 1MB), $StageDir)
}
finally {
    Pop-Location
}
