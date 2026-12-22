# SPDX-License-Identifier: LicenseRef-MIT-modified
#
# Writes docs/VOICES.md, the list of TaskAGI's library voices for AI agents that can't run
# script2audio. Run it before each release, and commit the file if it changed. It needs a TaskAGI
# key, and uses none of the account's minutes. The clones are left out, as they are the user's own.
#
#   powershell -File installer/update-voices.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$path = Join-Path $root 'docs\VOICES.md'
$languages = @{
    ar = 'Arabic'; de = 'German'; en = 'English'; es = 'Spanish'; fr = 'French'; he = 'Hebrew'
    hi = 'Hindi'; it = 'Italian'; ja = 'Japanese'; ko = 'Korean'; nl = 'Dutch'; pl = 'Polish'
    pt = 'Portuguese'; ro = 'Romanian'; ru = 'Russian'; sv = 'Swedish'; tr = 'Turkish'
    zh = 'Chinese'
}

# The names have accents, which Windows PowerShell would otherwise read in another encoding.
[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
$lines = & dotnet run --project (Join-Path $root 'cli') -- --list-voices
if ($LASTEXITCODE -ne 0) { throw "The voices couldn't be listed." }

$voices = foreach ($line in $lines) {
    $columns = $line.Split("`t")
    if ($columns.Count -ne 6 -or $columns[1] -ne 'library') { continue }
    $columns = $columns | ForEach-Object { $_.Replace('|', '\|') }
    $name = $languages[$columns[4]]
    [pscustomobject]@{
        Code     = $columns[4]
        Language = if ($name) { $name } else { "Other ($($columns[4]))" }
        Voice    = $columns[0]
        Row      = "| $($columns[0]) | $($columns[2]) | $($columns[3]) | $($columns[5]) |"
    }
}
if (-not $voices) { throw 'TaskAGI listed no library voices.' }

$date = (Get-Date).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
$text = @(
    '# TaskAGI voices'
    ''
    "The $(@($voices).Count) library voices that a script can use, as TaskAGI listed them on $date. They are for an AI agent that [turns a story into a script](STORY_TO_SCRIPT.md) and can't run ``script2audio --list-voices``, which has the newest list and the user's own clones."
    ''
    'Use the name in the first column as the voice of a character, exactly as it is written. Any of them can be given moods. The descriptions are TaskAGI''s.'
    ''
    '`installer/update-voices.ps1` writes this file, so don''t edit it by hand.'
)
$groups = $voices | Group-Object Language |
    Sort-Object @{ Expression = { $_.Name -ne 'English' } }, Name
foreach ($group in $groups) {
    $text += '', "## $($group.Name)", '', '| Voice | Gender | Age | Description |', '|---|---|---|---|'
    $text += ($group.Group | Sort-Object Voice).Row
}
[IO.File]::WriteAllText($path, ($text -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))
Write-Output "Wrote $(@($voices).Count) voices to $path"
