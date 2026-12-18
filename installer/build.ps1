# SPDX-License-Identifier: LicenseRef-MIT-modified
#
# Builds the Windows setup, installer/out/Script2Audio-Setup-<version>-win-x64.exe, from the
# version in VERSION. It runs the tests, publishes the GUI and the command line app into one
# folder with their own .NET runtime, and has Inno Setup 6 make the setup from script2audio.iss.
#
#   powershell -File installer/build.ps1 [-SkipTests]

param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $PSScriptRoot 'out'
$app = Join-Path $out 'app'
$version = (Get-Content (Join-Path $root 'VERSION') -Raw).Trim()

# Inno Setup is installed for the user by winget, or for everyone by its own setup or Chocolatey.
$iscc = @(
    (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) {
    throw 'Inno Setup 6 was not found. Install it with: winget install JRSoftware.InnoSetup'
}

function Invoke-Checked {
    & $args[0] $args[1..($args.Count - 1)]
    if ($LASTEXITCODE -ne 0) { throw "$($args[0]) failed with exit code $LASTEXITCODE." }
}

if (-not $SkipTests) {
    Invoke-Checked dotnet test (Join-Path $root 'Script2Audio.slnx')
}

# Both go in one folder, as they share the API and the runtime.
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
foreach ($project in 'gui', 'cli') {
    Invoke-Checked dotnet publish (Join-Path $root $project) -c Release -r win-x64 `
        --self-contained -p:SatelliteResourceLanguages=en -o $app
}

Invoke-Checked $iscc /Q "/DAppVersion=$version" (Join-Path $PSScriptRoot 'script2audio.iss')
Write-Host "Made $(Join-Path $out "Script2Audio-Setup-$version-win-x64.exe")"
