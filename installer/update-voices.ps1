# SPDX-License-Identifier: LicenseRef-MIT-modified
#
# Writes docs/voices, the lists of TaskAGI's library voices for AI agents that can't run
# script2audio: a file for each language, as some agents can't read a long one, and VOICES.md, which
# lists them. Run it before each release, and commit what changed. It needs a TaskAGI key, and uses
# none of the account's minutes. The clones are left out, as they are the user's own.
#
#   powershell -File installer/update-voices.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$folder = Join-Path $root 'docs\voices'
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
$groups = $voices | Group-Object Language |
    Sort-Object @{ Expression = { $_.Name -ne 'English' } }, Name

# Everything in the folder is made here, so a language that TaskAGI no longer has goes too.
if (Test-Path $folder) { Remove-Item (Join-Path $folder '*.md') }
New-Item -ItemType Directory -Force $folder | Out-Null

# Each file ends by saying so, because some agents only get the first part of a long one.
function Write-List($name, $lines) {
    $text = ($lines + '', "End of $name.md") -join "`n"
    [IO.File]::WriteAllText((Join-Path $folder "$name.md"), $text + "`n",
                            (New-Object Text.UTF8Encoding $false))
}

$index = @(
    '# TaskAGI voices'
    ''
    "The $(@($voices).Count) library voices that a script can use, as TaskAGI listed them on $date, in a file for each language. They are for an AI agent that [turns a story into a script](../STORY_TO_SCRIPT.md) and can't run ``script2audio --list-voices``, which has the newest list and the user's own clones."
    ''
    'Read only the languages that the story needs. The code is what a script has as the `language`, but only those in the [script file format](../SCRIPT_FORMAT.md#voices) can be used there.'
    ''
    '<!-- installer/update-voices.ps1 writes these files, so don''t edit them by hand. -->'
    ''
    '| Language | Code | Voices |'
    '|---|---|---|'
)
foreach ($group in $groups) {
    $code = $group.Group[0].Code
    # An unknown language is called something like "Other (xx)", which wouldn't do in a link.
    $file = if ($languages[$code]) { $group.Name } else { "Other-$code" }
    $index += "| [$($group.Name)]($file.md) | ``$code`` | $($group.Count) |"
    $lines = @(
        "# $($group.Name) voices"
        ''
        "TaskAGI's $($group.Count) library voices for this language, as listed on $date. [Other languages](VOICES.md) have files of their own."
        ''
        'Use the name in the first column as the voice of a character, exactly as it is written. Any of them can be given moods. The descriptions are TaskAGI''s.'
        ''
        '| Voice | Gender | Age | Description |'
        '|---|---|---|---|'
    )
    Write-List $file ($lines + @(($group.Group | Sort-Object Voice).Row))
}
Write-List 'VOICES' $index
Write-Output "Wrote $(@($voices).Count) voices in $(@($groups).Count) languages to $folder"
