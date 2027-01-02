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

# Both go in one folder, as they share the API and the runtime. ReadyToRun compiles them here, or each
# start of the app would do that while the user waits. It halves the time until a script is shown.
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
foreach ($project in 'gui', 'cli') {
    Invoke-Checked dotnet publish (Join-Path $root $project) -c Release -r win-x64 `
        --self-contained -p:SatelliteResourceLanguages=en -p:PublishReadyToRun=true -o $app
}

# The graphics packages bring debug files that are over 100 MB, and only of use in a native debugger.
# Ours are small and stay, as they put the line numbers in the crash reports.
Remove-Item (Join-Path $app 'lib*.pdb')

# The music and the other slow sounds of the examples take seconds to synthesize, so they come ready to
# play. They are made here and not kept in Git, so that they are always what this version of the
# synthesizer makes. This stops if a script has a mistake or a sound can't be kept. What comes after
# the comment below in a script is left out, as long sounds would make the setup much bigger. That is
# at the end, so that the app can make them while the user plays the rest.
#
# Even a quick sound is made in several times what it takes to read, which can be heard on a slow
# computer. Always include the opening of each synth example, even on a fast build machine.
# The plays are small enough to include all their sounds.
$longSounds = '// The sounds from here on are long.'
$quickEnds = @{
    'synthesized_music.s2a' = '### Woodwinds'
    'synthesized_sound_effects.s2a' = '### Steps left to chance'
}
$examples = Join-Path $app 'docs/example'
foreach ($name in $quickEnds.Keys) {
    if (-not (Test-Path -LiteralPath (Join-Path $examples $name))) { throw "Missing example: $name" }
}
foreach ($script in Get-ChildItem (Join-Path $examples '*.s2a')) {
    # It is cut in a copy beside it, where the paths of its files are still right.
    $text = [IO.File]::ReadAllText($script.FullName)
    $start = $text
    $quickEnd = $quickEnds[$script.Name]
    if ($quickEnd) {
        $end = $text.IndexOf($longSounds)
        if ($end -lt 0) { throw "Missing long sounds comment in $($script.Name)" }
        $text = $text.Substring(0, $end)
        $end = $text.IndexOf($quickEnd)
        if ($end -lt 0) { throw "Missing '$quickEnd' before long sounds in $($script.Name)" }
        $start = $text.Substring(0, $end)
    }
    $shipped = Join-Path $examples 'shipped.s2a'
    $speech = Join-Path $examples 'speech'
    try {
        [IO.File]::WriteAllText($shipped, $start)
        Invoke-Checked (Join-Path $app 'script2audio.exe') --keep-all-sounds $shipped -o $speech
        if ($quickEnd) {
            [IO.File]::WriteAllText($shipped, $text)
            Invoke-Checked (Join-Path $app 'script2audio.exe') --keep-sounds $shipped -o $speech
        }
    } finally {
        Remove-Item $shipped
    }
}
if (-not (Test-Path (Join-Path $examples 'speech/*.flac'))) { throw 'No sounds were kept.' }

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
