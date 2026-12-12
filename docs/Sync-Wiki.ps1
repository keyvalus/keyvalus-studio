# Copies the user guide (docs/guide) into the GitHub wiki (a clone of <repo>.wiki.git).
# docs/guide stays the source: edit the guide, run this script, then commit and push the wiki clone.
#   git clone https://github.com/remlexon/remlexon-studio.wiki.git ..\remlexon-studio.wiki
#   .\docs\Sync-Wiki.ps1 -WikiDir ..\remlexon-studio.wiki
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

foreach ($file in $pages.Keys) {
    $page = $pages[$file]
    $text = [IO.File]::ReadAllText((Join-Path $GuideDir $file), $utf8) -replace "`r`n", "`n"

    # The "[Docs](README.md) / Section" breadcrumb: the wiki's Pages list and Home do that job.
    $text = $text -replace '^\[Docs\]\(README\.md\) / [^\n]+\n+', ''
    # The wiki shows the page name as its title, so the page's own H1 would repeat it.
    $text = $text -replace '^# [^\n]+\n+', ''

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

# No custom sidebar: with one, GitHub folds its own Pages list away. Remove one left by an older sync.
$sidebar = Join-Path $WikiDir '_Sidebar.md'
if (Test-Path $sidebar) { Remove-Item $sidebar; 'removed _Sidebar.md' }

[IO.File]::WriteAllText((Join-Path $WikiDir '_Footer.md'),
    "These pages are copied from [docs/guide](https://github.com/remlexon/remlexon-studio/tree/main/docs/guide). To suggest a change, [open an issue](https://github.com/remlexon/remlexon-studio/issues).`n", $utf8)
'_Footer.md'
