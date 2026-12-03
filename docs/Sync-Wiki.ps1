# Copies the user guide (docs/guide) into the GitHub wiki (a clone of <repo>.wiki.git).
# docs/guide stays the source: edit the guide, run this script, then commit and push the wiki clone.
#   git clone https://github.com/keyvalus/studio.wiki.git ..\app.wiki
#   .\docs\Sync-Wiki.ps1 -WikiDir ..\app.wiki
param(
    [Parameter(Mandatory)] [string]$WikiDir,
    [string]$GuideDir
)
$ErrorActionPreference = 'Stop'
if (-not $GuideDir) { $GuideDir = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'guide' }

# Guide file -> wiki page name (the file name in the wiki; GitHub shows it with spaces for hyphens).
$pages = [ordered]@{
    'README.md'          = 'Home'
    'getting-started.md' = 'Getting-Started'
    'connections.md'     = 'Connections'
    'keys.md'            = 'Keys-and-Values'
    'console.md'         = 'Console'
    'streams.md'         = 'Streams'
    'pubsub.md'          = 'Pub-Sub'
    'import-export.md'   = 'Import-and-Export'
    'monitoring.md'      = 'Monitoring-and-Admin'
    'memory-analyzer.md' = 'Memory-Analyzer'
    'settings.md'        = 'Settings-and-Themes'
    'security.md'        = 'Security-and-Updates'
}

$utf8 = New-Object System.Text.UTF8Encoding $false
$sections = [ordered]@{}
$titles = @{}

foreach ($file in $pages.Keys) {
    $page = $pages[$file]
    $text = [IO.File]::ReadAllText((Join-Path $GuideDir $file), $utf8) -replace "`r`n", "`n"

    if ($file -ne 'README.md') {
        # "[Docs](README.md) / Section" breadcrumb: remember the section for the sidebar, then drop it.
        if ($text -match '^\[Docs\]\(README\.md\) / ([^\n]+)\n+') {
            $section = $Matches[1].Trim()
            if (-not $sections.Contains($section)) { $sections[$section] = New-Object System.Collections.Generic.List[string] }
            $sections[$section].Add($page)
            $text = $text.Substring($Matches[0].Length)
        }
        # The wiki shows the page name as its title, so the page's own H1 would repeat it.
        if ($text -match '^# ([^\n]+)') { $titles[$page] = $Matches[1].Trim() }
        $text = $text -replace '^# [^\n]+\n+', ''
    } else {
        $text = $text -replace '^# [^\n]+\n+', ''
    }

    # Links between guide pages: "keys.md#anchor" -> "Keys-and-Values#anchor".
    $text = [regex]::Replace($text, '\]\(([a-z\-]+\.md|README\.md)(#[^)]*)?\)', {
        param($m)
        $target = $pages[$m.Groups[1].Value]
        if (-not $target) { return $m.Value }
        "]($target$($m.Groups[2].Value))"
    })

    [IO.File]::WriteAllText((Join-Path $WikiDir "$page.md"), $text, $utf8)
    "$file -> $page.md"
}

# Screenshots: the pages link "images/x.png", which resolves the same way from a wiki page. Mirror the
# folder so an image removed from the guide goes from the wiki too.
$guideImages = Join-Path $GuideDir 'images'
$wikiImages = Join-Path $WikiDir 'images'
if (Test-Path $wikiImages) { Remove-Item $wikiImages -Recurse -Force }
if (Test-Path $guideImages) {
    Copy-Item $guideImages $wikiImages -Recurse
    "images -> images ($((Get-ChildItem $wikiImages -File).Count) files)"
}

# Sidebar: the guide's sections, in the order the pages appear above.
$sidebar = New-Object System.Text.StringBuilder
[void]$sidebar.Append("**[Keyvalus Studio](Home)**`n")
foreach ($section in $sections.Keys) {
    [void]$sidebar.Append("`n**$section**`n`n")
    foreach ($page in $sections[$section]) {
        $title = if ($titles[$page]) { $titles[$page] } else { $page -replace '-', ' ' }
        [void]$sidebar.Append("- [$title]($page)`n")
    }
}
[IO.File]::WriteAllText((Join-Path $WikiDir '_Sidebar.md'), $sidebar.ToString(), $utf8)
[IO.File]::WriteAllText((Join-Path $WikiDir '_Footer.md'),
    "These pages are copied from [docs/guide](https://github.com/keyvalus/studio/tree/main/docs/guide). To suggest a change, [open an issue](https://github.com/keyvalus/studio/issues).`n", $utf8)
'_Sidebar.md, _Footer.md'
