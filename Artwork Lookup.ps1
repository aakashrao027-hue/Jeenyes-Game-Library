param($Games,[string]$Cache)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
[void][IO.Directory]::CreateDirectory($Cache)

function Normalize-Title([string]$Title) {
    [regex]::Replace($Title,'[^\p{L}\p{N}]','').ToUpperInvariant()
}
function Save-SteamArt([string]$AppId,[string[]]$Assets,[string]$Destination) {
    if (Test-Path -LiteralPath $Destination -PathType Leaf) { return $Destination }
    foreach ($asset in $Assets) {
        $staged=$Destination+'.download'
        try {
            Invoke-WebRequest -UseBasicParsing -TimeoutSec 5 -Uri "https://cdn.cloudflare.steamstatic.com/steam/apps/$AppId/$asset" -OutFile $staged
            $image=[Drawing.Image]::FromFile($staged)
            try {
                if ($image.Width -lt 200 -or $image.Height -lt 100) { continue }
            } finally { $image.Dispose() }
            if (!(Test-Path -LiteralPath $Destination)) { [IO.File]::Move($staged,$Destination) }
            return $Destination
        } catch {} finally {
            if ([IO.File]::Exists($staged)) { [IO.File]::Delete($staged) }
        }
    }
}
foreach ($game in $Games) {
    $id=$null
    if ($game.Id -match '^steam:(\d+)$') {
        $id=$Matches[1]
    } else {
        try {
            $encoded=[uri]::EscapeDataString($game.Name)
            $results=Invoke-RestMethod -TimeoutSec 7 -Uri "https://store.steampowered.com/api/storesearch/?term=$encoded&l=english&cc=US"
            $expected=Normalize-Title $game.Name
            $matchesExact=@($results.items | Where-Object { $_.type -eq 'app' -and (Normalize-Title $_.name) -ceq $expected })
            if ($matchesExact.Count -eq 1 -and $matchesExact[0].id -match '^\d+$') { $id=[string]$matchesExact[0].id }
        } catch {}
    }
    if (!$id) { continue }
    $cover=if (!$game.Art) { Save-SteamArt $id @('library_600x900.jpg','header.jpg') (Join-Path $Cache ($game.Key+'_cover.jpg')) }
    $hero=if (!$game.Hero) { Save-SteamArt $id @('library_hero.jpg','library_hero.png','header.jpg') (Join-Path $Cache ($game.Key+'_hero.jpg')) }
    if ($cover -or $hero) { [pscustomobject]@{Id=$game.Id;Art=$cover;Hero=$hero} }
}
