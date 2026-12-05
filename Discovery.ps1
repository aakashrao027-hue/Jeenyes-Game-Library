$script:DataDir = Join-Path $env:LOCALAPPDATA 'PersonalGameLibrary'
$script:CustomFile = Join-Path $script:DataDir 'games.json'
$script:ArtworkCache = Join-Path $script:DataDir 'Artwork'

function Get-GameArtworkKey([string]$Id) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try {
        ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Id.ToLowerInvariant())))).Replace('-','')
    } finally { $sha.Dispose() }
}

function Read-VdfFields([string]$Path) {
    $fields = @{}
    foreach ($line in Get-Content -LiteralPath $Path -ErrorAction SilentlyContinue) {
        if ($line -match '^\s*"([^"]+)"\s+"((?:\\.|[^"\\])*)"\s*$') {
            $fields[$Matches[1]] = $Matches[2].Replace('\\','\').Replace('\"','"')
        }
    }
    $fields
}

function New-Game($Id, $Name, $Source, $Target, $Folder, $Art = $null, $Hero = $null) {
    $artworkIds=@{
        'Cyberpunk 2077'='1091500'
        'Alan Wake 2'='alanwake2'
        'DOOM (Ray Traced)'='doomrt'
        'Wolfenstein 3D'='2270'
        'Red Dead Redemption 2'='1174180'
        'The Last of Us Part II Remastered'='2531310'
        'Grand Theft Auto V Enhanced'='3240220'
        'Ghost Recon Wildlands'='460930'
        'Katana ZERO'='460950'
    }
    $artworkId=if ($Source -eq 'Steam' -and $Id -match '^steam:(\d+)$') { $Matches[1] } else { $artworkIds[$Name] }
    if ($artworkId) {
        $base=Join-Path $PSScriptRoot ("Artwork\" + $artworkId)
        $coverPath=$base + '_library_600x900.jpg'
        $heroPath=$base + '_library_hero.jpg'
        if (!$Art -and (Test-Path -LiteralPath $coverPath)) { $Art=$coverPath }
        if (!$Hero -and (Test-Path -LiteralPath $heroPath)) { $Hero=$heroPath }
    }
    if (!$Art -or !$Hero) {
        $key=Get-GameArtworkKey $Id
        $cachedCover=Join-Path $script:ArtworkCache ($key+'_cover.jpg')
        $cachedHero=Join-Path $script:ArtworkCache ($key+'_hero.jpg')
        if (!$Art -and [IO.File]::Exists($cachedCover)) { $Art=$cachedCover }
        if (!$Hero -and [IO.File]::Exists($cachedHero)) { $Hero=$cachedHero }
    }
    [pscustomobject]@{ Id=$Id; Name=$Name; Source=$Source; Target=$Target; Folder=$Folder; Art=$Art; Hero=$Hero }
}

function Get-CustomGames {
    if (Test-Path -LiteralPath $script:CustomFile) {
        @(Get-Content -LiteralPath $script:CustomFile -Raw | ConvertFrom-Json -ErrorAction Stop)
    }
}

function Add-CustomGame([string]$Name, [string]$Target) {
    Add-CustomGames @([pscustomobject]@{Name=$Name;Target=$Target})
}

function Add-CustomGames($Entries) {
    $byPath=@{}
    foreach ($game in Get-CustomGames) { $byPath[$game.Target]=$game }
    foreach ($entry in $Entries) {
        $target=[IO.Path]::GetFullPath($entry.Target)
        if (![IO.File]::Exists($target)) { continue }
        $byPath[$target]=New-Game "local:$target" $entry.Name 'Standalone' $target ([IO.Path]::GetDirectoryName($target))
    }
    $games=@($byPath.Values)
    [void](New-Item -ItemType Directory -Force -Path $script:DataDir)
    $temp = "$($script:CustomFile).tmp"
    ConvertTo-Json -InputObject $games | Set-Content -LiteralPath $temp -Encoding UTF8
    if ([IO.File]::Exists($script:CustomFile)) {
        [IO.File]::Replace($temp, $script:CustomFile, [NullString]::Value)
    } else {
        [IO.File]::Move($temp, $script:CustomFile)
    }
}

function Get-Games {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $roots = @()
    if ($steam -and (Test-Path -LiteralPath $steam)) {
        $roots += $steam
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        foreach ($line in Get-Content -LiteralPath $vdf -ErrorAction SilentlyContinue) {
            if ($line -match '^\s*"path"\s+"([^"]+)"') { $roots += $Matches[1].Replace('\\','\') }
        }
    }
    foreach ($drive in [IO.DriveInfo]::GetDrives()) {
        if ($drive.DriveType -eq 'Fixed' -and $drive.IsReady) { $roots += Join-Path $drive.RootDirectory.FullName 'SteamLibrary' }
    }

    $games = @{}
    foreach ($root in $roots | Select-Object -Unique) {
        $apps = Join-Path $root 'steamapps'
        foreach ($manifest in Get-ChildItem -LiteralPath $apps -Filter 'appmanifest_*.acf' -File -ErrorAction SilentlyContinue) {
            $data = Read-VdfFields $manifest.FullName
            if ($data.appid -notmatch '^\d+$' -or $data.appid -in @('228980','250820') -or !$data.name -or !$data.installdir) { continue }
            $folder = Join-Path $apps ('common\' + $data.installdir)
            if (!(Test-Path -LiteralPath $folder -PathType Container)) { continue }
            $art = $null
            if ($steam) {
                $cache = Join-Path $steam 'appcache\librarycache'
                $art = Get-ChildItem -LiteralPath (Join-Path $cache $data.appid) -Recurse -File -ErrorAction SilentlyContinue |
                    Where-Object Name -Match '^library_600x900(?:_2x)?\.(jpg|png)$' | Select-Object -First 1 -ExpandProperty FullName
                $legacy = Join-Path $cache ($data.appid + '_library_600x900.jpg')
                if (!$art -and (Test-Path -LiteralPath $legacy)) { $art = $legacy }
            }
            $hero=if ($steam) {
                $heroFile=Get-ChildItem -LiteralPath (Join-Path $cache $data.appid) -Recurse -File -ErrorAction SilentlyContinue |
                    Where-Object Name -Match '^library_hero(?:_2x)?\.(jpg|png)$' | Select-Object -First 1 -ExpandProperty FullName
                if ($heroFile) { $heroFile } else {
                    $legacyHero=Join-Path $cache ($data.appid + '_library_hero.jpg')
                    if (Test-Path -LiteralPath $legacyHero -PathType Leaf) { $legacyHero }
                }
            }
            $id = "steam:$($data.appid)"
            $games[$id] = New-Game $id $data.name 'Steam' "steam://rungameid/$($data.appid)" $folder $art $hero
        }
    }

    $epicManifests = Join-Path $env:ProgramData 'Epic\EpicGamesLauncher\Data\Manifests'
    foreach ($manifest in Get-ChildItem -LiteralPath $epicManifests -Filter '*.item' -File -ErrorAction SilentlyContinue) {
        try { $item = Get-Content -LiteralPath $manifest.FullName -Raw | ConvertFrom-Json -ErrorAction Stop } catch { continue }
        if (!$item -or !$item.LaunchExecutable -or !$item.AppName -or !$item.DisplayName -or !$item.InstallLocation -or $item.bIsIncompleteInstall) { continue }
        if ($item.CatalogNamespace -eq 'ue' -or $item.DisplayName -match '^(Unreal Engine|RealityCapture|RealityScan|Twinmotion)\b') { continue }
        $exe = Join-Path $item.InstallLocation $item.LaunchExecutable
        if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { continue }
        $epicId = (@($item.CatalogNamespace, $item.CatalogItemId, $item.AppName) | Where-Object { $_ }) -join ':'
        $uri = 'com.epicgames.launcher://apps/' + [uri]::EscapeDataString($epicId) + '?action=launch&silent=true'
        $id = "epic:$epicId"
        $games[$id] = New-Game $id $item.DisplayName 'Epic' $uri $item.InstallLocation
    }

    $installed = Import-Csv -LiteralPath (Join-Path $PSScriptRoot 'Local Games.csv')
    foreach ($entry in $installed) {
        if (Test-Path -LiteralPath $entry.Executable -PathType Leaf) {
            $id = "local:$($entry.Executable)"
            $games[$id] = New-Game $id $entry.Name 'Standalone' $entry.Executable ([IO.Path]::GetDirectoryName($entry.Executable))
        }
    }
    foreach ($game in Get-CustomGames) {
        if (Test-Path -LiteralPath $game.Target -PathType Leaf) {
            $art=if ($game.Art -and [IO.File]::Exists($game.Art)) { $game.Art }
            $hero=if ($game.Hero -and [IO.File]::Exists($game.Hero)) { $game.Hero }
            $games[$game.Id]=New-Game $game.Id $game.Name $game.Source $game.Target $game.Folder $art $hero
        }
    }

    if (Get-Command Get-StartApps -ErrorAction SilentlyContinue) {
        foreach ($app in Get-StartApps | Where-Object AppID -Match '^(BethesdaSoftworks\..+|Microsoft\.MinecraftUWP_.+)!') {
            $id = "xbox:$($app.AppID)"
            $games[$id] = New-Game $id $app.Name 'Xbox / Store' "shell:AppsFolder\$($app.AppID)" $null
        }
    }
    $games.Values | Sort-Object Name, Source
}
