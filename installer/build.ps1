# SPDX-License-Identifier: LicenseRef-MIT-modified
#
# Builds the Windows setup, installer/out/Script2Audio-Setup-<version>-win-x64.exe, from the
# version in VERSION. It runs the tests, publishes the GUI and the command line app into one
# folder with their own .NET runtime, adds the licenses, and has Inno Setup 6 make
# the setup from script2audio.iss.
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
    # If a test never ends, this stops after a while and names it, instead of waiting for hours.
    Invoke-Checked dotnet test (Join-Path $root 'Script2Audio.slnx') `
        --blame-hang --blame-hang-timeout 3m --blame-hang-dump-type none
}

# Both go in one folder, as they share the API and the runtime.
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
foreach ($project in 'gui', 'cli') {
    Invoke-Checked dotnet publish (Join-Path $root $project) -c Release -r win-x64 `
        --self-contained -p:SatelliteResourceLanguages=en -o $app
}

# The music of the example takes seconds to synthesize, so it comes ready to play. It is made here
# and not kept in Git, so that it is always what this version of the synthesizer makes.
$example = Join-Path $app 'docs/example'
Invoke-Checked (Join-Path $app 'script2audio.exe') --keep-sounds `
    (Join-Path $example 'example_script.s2a') -o (Join-Path $example 'speech')
if (-not (Test-Path (Join-Path $example 'speech/*.flac'))) { throw 'No sounds were kept.' }

# The licenses: ours, the ones kept in the repository because their packages leave them out, and
# those that come with the packages that were published, including the .NET runtime.
$licenses = Join-Path $app 'licenses'
New-Item -ItemType Directory $licenses | Out-Null
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $licenses 'script2audio.txt')
Copy-Item (Join-Path $root 'licenses/*') $licenses
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages: ', ''
$libraries = (Get-Content (Join-Path $app 'script2audio-gui.deps.json') -Raw |
    ConvertFrom-Json).libraries.PSObject.Properties.Name
foreach ($library in $libraries) {
    $name, $number = ($library -replace '^runtimepack\.', '') -split '/'
    $package = Join-Path $packages "$($name.ToLowerInvariant())/$number"
    if (-not (Test-Path $package)) { continue }
    Get-ChildItem $package -File |
        Where-Object { $_.Name -match '^(LICENSE|THIRD-?PARTY-?NOTICES)(\.txt)?$' } |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $licenses "$name-$($_.BaseName).txt") }
}
# The notices say that these are there.
foreach ($name in 'LAME', 'Microsoft.NETCore.App.Runtime.win-x64-THIRD-PARTY-NOTICES',
                  'SkiaSharp.NativeAssets.Win32-THIRD-PARTY-NOTICES',
                  'HarfBuzzSharp.NativeAssets.Win32-THIRD-PARTY-NOTICES',
                  'Avalonia.Angle.Windows.Natives-LICENSE') {
    if (-not (Test-Path (Join-Path $licenses "$name.txt"))) { throw "No license: $name.txt" }
}

Invoke-Checked $iscc /Q "/DAppVersion=$version" (Join-Path $PSScriptRoot 'script2audio.iss')
Write-Host "Made $(Join-Path $out "Script2Audio-Setup-$version-win-x64.exe")"
