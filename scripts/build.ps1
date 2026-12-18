param(
    [string]$Configuration = "Release",
    [switch]$Locked
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $RepoRoot
try {
    if ($Locked) {
        dotnet restore MotionControlStudio.sln --locked-mode
    } else {
        dotnet restore MotionControlStudio.sln
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    dotnet build MotionControlStudio.sln -c $Configuration --no-restore --disable-build-servers -m:2
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}
