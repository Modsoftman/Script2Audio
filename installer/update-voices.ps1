# SPDX-License-Identifier: LicenseRef-MIT-modified
#
# Writes docs/agents/voices, the lists of TaskAGI's library voices for AI agents that can't run
# script2audio: a file for each language, as some agents can't read a long one, and VOICES.md, which
# lists them. The descriptions are cut down to what helps to cast a story, so that an agent has more
# room for the story itself. Run it before each release, and commit what changed. It needs a TaskAGI
# key, and uses none of the account's minutes. The clones are left out, as they are the user's own.
#
#   powershell -File installer/update-voices.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$folder = Join-Path $root 'docs\agents\voices'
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

# The uses of a voice that say something about the parts that it suits. TaskAGI's descriptions also
# have many others, such as customer support.
$parts = 'villain|antagonist|character|child|kid|teen|adolescen|coming-of-age|stor(y|ies)|tale|' +
    'audiobook|memoir|detective|crime|noir|horror|suspense|gothic|fantasy|goblin|anime|animat|' +
    'cartoon|drama|romantic|whisper|robot|monster|announce|news'

# Returns what is left of a description: how the voice sounds, and the uses that help to cast it.
# Its gender is left out, as the list is divided by that.
function Get-ShortText($text) {
    $text = $text.Trim().TrimEnd('.')
    $uses = ''
    $use = '[,.;]?\s*(-\s*)?\b(ideal|perfect|great|suitable|(well-)?suited|designed) (for|to) '
    if ($text -match "^(?<sound>.+?)$use(?<uses>.+)$") {
        $text = $Matches.sound
        $kept = @($Matches.uses -split ',\s*(?:and\s+)?|\s+and\s+' |
        Where-Object { 
            $_ -match $parts -and $_ -notmatch 'content|brand|commercial|self-help| ads?$|media' })
        if ($kept) { $uses = '; for ' + ($kept -join ', ') }
    }
    $text = $text -replace '^(An?|The) ', '' -replace '\b(fe)?male voice\b', 'voice'
    if ($text -notmatch '\bwith\b') { $text = $text -replace ',? voice$', '' }
    $text.Substring(0, 1).ToUpperInvariant() + $text.Substring(1) + $uses
}

$voices = foreach ($line in $lines) {
    $columns = $line.Split("`t")
    if ($columns.Count -ne 6 -or $columns[1] -ne 'library') { continue }
    $name = $languages[$columns[4]]
    [pscustomobject]@{
        Code     = $columns[4]
        Language = if ($name) { $name } else { "Other ($($columns[4]))" }
        Voice    = $columns[0]
        Gender   = $columns[2]
        Age      = $columns[3]
        Text     = Get-ShortText $columns[5]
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
    'Read only the languages that the story needs. The code is what a script has as the `language`, but only those in the [script file format](../../SCRIPT_FORMAT.md#voices) can be used there.'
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
        "TaskAGI's $($group.Count) library voices for this language on $date. Write a name exactly as it is here. Any of them can have moods. The ages are TaskAGI's, and some are wrong: trust the description."
    )
    foreach ($part in $group.Group | Group-Object Age, Gender | Sort-Object Name) {
        $lines += @('', "## $($part.Group[0].Age), $($part.Group[0].Gender.ToLowerInvariant())", '')
        $lines += @($part.Group | Sort-Object Voice | ForEach-Object { "- $($_.Voice): $($_.Text)" })
    }
    Write-List $file $lines
}
Write-List 'VOICES' $index
Write-Output "Wrote $(@($voices).Count) voices in $(@($groups).Count) languages to $folder"
