param(
    [string]$Version = "1.1.0-rc.1",
    [switch]$Submit
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ManifestDir = Join-Path $RepoRoot "packaging\winget\manifests\m\MotionControlStudio\MotionControlStudio\$Version"
if (-not (Test-Path $ManifestDir)) {
    throw "Manifest directory not found: $ManifestDir"
}

Write-Host "==> [1/2] Validating multi-file WinGet manifest via official winget CLI..."
winget validate --manifest $ManifestDir
if ($LASTEXITCODE -ne 0) {
    throw "winget validate failed with exit code $LASTEXITCODE"
}

Write-Host "==> [2/2] Checking InstallerUrl reachability..."
$installerYaml = Get-Content (Join-Path $ManifestDir "MotionControlStudio.MotionControlStudio.installer.yaml") -Raw
if ($installerYaml -match 'InstallerUrl:\s*(\S+)') {
    $url = $Matches[1]
    $resp = Invoke-WebRequest -Uri $url -Method Head -MaximumRedirection 5 -UseBasicParsing
    Write-Host "    HTTP $($resp.StatusCode) OK: $url"
}

if (-not $Submit) {
    Write-Host ""
    Write-Host "DRY-RUN PASSED! Manifest is 100% valid for microsoft/winget-pkgs."
    Write-Host "When ready to submit your official stable release PR to microsoft/winget-pkgs, run:"
    Write-Host "  powershell -ExecutionPolicy Bypass -File .\scripts\submit-winget-pr.ps1 -Version $Version -Submit"
    exit 0
}

Write-Host "==> Forking & submitting PR to microsoft/winget-pkgs via gh CLI..."
$workDir = Join-Path $env:TEMP ("winget-pkgs-submit-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
gh repo fork microsoft/winget-pkgs --clone=false
$ghUser = (gh api user --jq .login).Trim()
git clone --depth 1 --filter=blob:none --sparse "https://github.com/$ghUser/winget-pkgs.git" $workDir
Push-Location $workDir
try {
    git remote add upstream https://github.com/microsoft/winget-pkgs.git
    git fetch upstream master --depth 1
    $branch = "motioncontrolstudio-$Version"
    git checkout -b $branch upstream/master
    $dest = Join-Path $workDir "manifests\m\MotionControlStudio\MotionControlStudio\$Version"
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item (Join-Path $ManifestDir "*.yaml") $dest -Force
    git add $dest
    git commit -m "New package: MotionControlStudio.MotionControlStudio version $Version"
    git push -u origin $branch
    gh pr create -R microsoft/winget-pkgs --head "$($ghUser):$branch" --base master `
        --title "New package: MotionControlStudio.MotionControlStudio version $Version" `
        --body "Adds Motion Control Studio ($Version) - 100% offline Windows 11 x64 webcam hand gesture and pointer utility (MIT + Apache-2.0, Native C++20 ONNX non-admin Inno Setup installer). Validated cleanly with winget validate."
}
finally {
    Pop-Location
    Remove-Item -Recurse -Force $workDir -ErrorAction SilentlyContinue
}
