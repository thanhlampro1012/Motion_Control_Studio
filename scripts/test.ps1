param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $RepoRoot
try {
    $PythonExe = if (Test-Path ".\.venv\Scripts\python.exe") { ".\.venv\Scripts\python.exe" } else { "python" }

    Write-Host "==> [1/3] Static Blueprint Validation..."
    & $PythonExe tools/validate_blueprint.py
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "==> [2/3] .NET Unit & Integration Tests ($Configuration)..."
    dotnet test MotionControlStudio.sln -c $Configuration --no-build --disable-build-servers --verbosity minimal
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "==> [3/3] Python Worker Protocol & Model Tests..."
    & $PythonExe -m pytest worker/tests -q
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "ALL AUTOMATED CHECKS PASSED."
}
finally {
    Pop-Location
}
