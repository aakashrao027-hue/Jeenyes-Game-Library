param([switch]$Scan, [switch]$SmokeTest, [switch]$AudioTest, [string]$PreviewPath)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Discovery.ps1')
if ($Scan) { Get-Games | Format-Table Name, Source, Target -AutoSize; return }

Add-Type -AssemblyName System.Windows.Forms, System.Drawing, PresentationCore, WindowsBase
Add-Type -Path @((Join-Path $PSScriptRoot 'LibraryView.cs'),(Join-Path $PSScriptRoot 'JeenyesIntro.cs'),(Join-Path $PSScriptRoot 'LibraryAtmosphere.cs'),(Join-Path $PSScriptRoot 'LibraryAppearance.cs'),(Join-Path $PSScriptRoot 'GlassKeyboard.cs'),(Join-Path $PSScriptRoot 'GameFinder.cs')) -ReferencedAssemblies System.Windows.Forms,System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'Controller.cs')
Add-Type -Path (Join-Path $PSScriptRoot 'GameProcessTracker.cs')
$steam=(Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
[LibraryPad]::Initialize($steam)
[Windows.Forms.Application]::EnableVisualStyles()
$settingsFolder=Join-Path $env:LOCALAPPDATA 'Jeenyes Game Library'
$settingsPath=Join-Path $settingsFolder 'appearance.json'
if (!$SmokeTest -and (Test-Path -LiteralPath $settingsPath -PathType Leaf)) {
    try {
        $saved=Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json -ErrorAction Stop
        foreach ($key in @('Accent','Background','Artwork','Speed','Motion','Startup')) {
            if ($null -ne $saved.$key) { [LibraryAppearance]::Set($key,[int]$saved.$key) }
        }
    } catch {}
}
function Save-LibraryAppearance {
    if ($SmokeTest) { return }
    $values=[ordered]@{
        Accent=[LibraryAppearance]::AccentIndex; Background=[LibraryAppearance]::BackgroundIndex
        Artwork=[LibraryAppearance]::TransitionIndex; Speed=[LibraryAppearance]::SpeedIndex
        Motion=[LibraryAppearance]::MotionIndex; Startup=[LibraryAppearance]::StartupIndex
    }
    try {
        [void][IO.Directory]::CreateDirectory($settingsFolder)
        $temp=$settingsPath+'.tmp'
        [IO.File]::WriteAllText($temp,($values | ConvertTo-Json))
        if ([IO.File]::Exists($settingsPath)) { [IO.File]::Replace($temp,$settingsPath,[NullString]::Value) }
        else { [IO.File]::Move($temp,$settingsPath) }
    } catch { [Diagnostics.Trace]::TraceWarning("Jeenyes settings: $($_.Exception.Message)") }
}
$ink=[Drawing.Color]::FromArgb(23,40,47)
$audio=@{}
foreach ($cue in @('startup','move','select','open','back','launch','error')) {
    $path=Join-Path $PSScriptRoot "Sounds\$cue.wav"
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { continue }
    $player=[Windows.Media.MediaPlayer]::new()
    $player.Volume=1.0
    $player.Add_MediaFailed({
        param($sender,$eventArgs)
        [Diagnostics.Trace]::TraceWarning("Jeenyes audio: $($eventArgs.ErrorException.Message)")
    })
    $player.Open([uri]$path)
    $audio[$cue]=$player
}
function Play-LibrarySound([string]$Cue) {
    if ($SmokeTest -or !$audio.ContainsKey($Cue)) { return }
    $player=$audio[$Cue]
    $player.Position=[TimeSpan]::Zero
    $player.Play()
}
$accent=[Drawing.Color]::FromArgb(153,250,216)
$muted=[Drawing.Color]::FromArgb(194,213,213)
$form = New-Object LibraryWindow -Property @{
    Text='Jeenyes Game Library'; FormBorderStyle='None'; StartPosition='Manual'
    Bounds=[Windows.Forms.Screen]::FromPoint([Windows.Forms.Cursor]::Position).Bounds
    ForeColor=[Drawing.Color]::White; Font=[Drawing.Font]::new('Segoe UI',11)
}
function New-LibraryButton([string]$Text) {
    New-Object GlassButton -Property @{Text=$Text}
}
function New-LibraryLabel([string]$Text,[int]$Size,[Drawing.Color]$Color) {
    New-Object LibraryLabel -Property @{
        Text=$Text; BackColor=[Drawing.Color]::Transparent; ForeColor=$Color
        Font=[Drawing.Font]::new('Segoe UI Semibold',$Size); AutoEllipsis=$true
    }
}
$heading=New-LibraryLabel 'Jeenyes Game Library' 23 ([Drawing.Color]::FromArgb(239,249,250))
$heading.Font=[Drawing.Font]::new('Segoe UI Variable Display Semil',23)
$filterButton=New-LibraryButton 'All games'
$searchButton=New-LibraryButton 'Search games'
$filter=New-Object Windows.Forms.ComboBox -Property @{
    DropDownStyle='DropDownList'; FlatStyle='Flat'; BackColor=$ink; ForeColor=[Drawing.Color]::White; AccessibleName='Game source'
}
[void]$filter.Items.AddRange(@('All games','Steam','Epic','Standalone','Xbox / Store'))
$filterMenu=[GlassSourceMenu]::new($form,[string[]]@('All games','Steam','Epic','Standalone','Xbox / Store'))
$form.Sources=$filterMenu
$filter.SelectedIndex=0
$search=New-Object Windows.Forms.TextBox -Property @{Visible=$false; BorderStyle='None'; AccessibleName='Search games'; BackColor=$ink; ForeColor=[Drawing.Color]::White}
$refresh=New-LibraryButton 'Refresh'
$add=New-LibraryButton '+ Add game'
$exit=New-LibraryButton 'Exit'
$settingsButton=New-LibraryButton 'Settings'
$findButton=New-LibraryButton 'Find games'
$finder=[DriveGameFinder]::new()
$scanPanel=[GlassGameFinder]::new($form)
$form.GameFinder=$scanPanel
$settings=[GlassSettings]::new($form)
$form.Settings=$settings
$carousel=New-Object LibraryRail -Property @{
    AutoScroll=$false; TabStop=$false
    BackColor=[Drawing.Color]::Transparent
}
$title=New-LibraryLabel '' 39 ([Drawing.Color]::FromArgb(242,251,252))
$title.Font=[Drawing.Font]::new('Segoe UI Variable Display Light',39)
$source=New-LibraryLabel '' 12 $accent
$play=New-LibraryButton 'Play game'
$play.Primary=$true
$hint=New-Object ControllerHintLabel -Property @{
    Text=''; ForeColor=$muted; Font=[Drawing.Font]::new('Segoe UI Variable Text',10)
}
$padStatus=New-LibraryLabel '' 10 $muted
$padStatus.TextAlign='MiddleRight'
$form.Controls.AddRange(@($heading,$filterButton,$searchButton,$search,$refresh,$findButton,$add,$settingsButton,$exit,$carousel,$title,$source,$play,$hint,$padStatus))
$search.BringToFront()
$form.UseCanvas([Windows.Forms.Control[]]@($heading,$filterButton,$searchButton,$refresh,$findButton,$add,$settingsButton,$exit,$carousel,$title,$source,$play,$hint,$padStatus))
$filterMenu.Add_Selected({
    $filter.SelectedIndex=$filterMenu.Selection
    Play-LibrarySound 'select'
    $form.ActiveControl=$null
})
$filterMenu.Add_HoverChanged({ Play-LibrarySound 'move' })
function Open-Sources {
    if ($filterMenu.IsOpen) { $filterMenu.CloseMenu(); Play-LibrarySound 'back'; return }
    $filterMenu.Open($filterButton.Bounds,$filter.SelectedIndex)
    Play-LibrarySound 'open'
}
$filterButton.Add_Click({ Open-Sources })
$keyboard=[GlassKeyboard]::new($form,$search)
$form.SearchKeyboard=$keyboard
function Open-Search {
    $filterMenu.CloseMenu()
    $settings.Close()
    $searchButton.Editing=$true
    $keyboard.Open()
    Play-LibrarySound 'open'
}
function Finish-Search {
    $searchButton.Editing=$false
    $searchButton.Text=if ($search.Text) { $search.Text } else { 'Search games' }
    $form.ActiveControl=$null
    $form.Invalidate()
}
function Close-Search {
    if ($keyboard.IsOpen) { $keyboard.Close($false) }
}
$keyboard.Add_Submitted({ Finish-Search; Play-LibrarySound 'select' })
$keyboard.Add_Dismissed({ Finish-Search; Play-LibrarySound 'back' })
$keyboard.Add_KeyActivated({ Play-LibrarySound 'move' })
$searchButton.Add_Click({ Open-Search })

function Apply-LibraryPalette {
    $heading.ForeColor=[LibraryAppearance]::Text
    $title.ForeColor=[LibraryAppearance]::Text
    $source.ForeColor=[LibraryAppearance]::Accent
    $hint.ForeColor=[LibraryAppearance]::Tint
    $padStatus.ForeColor=[LibraryAppearance]::Tint
    $search.BackColor=[LibraryAppearance]::Input
    $search.ForeColor=[LibraryAppearance]::Text
    foreach ($button in @($filterButton,$searchButton,$refresh,$findButton,$add,$settingsButton,$exit,$play)) {
        $button.ForeColor=[LibraryAppearance]::Text
    }
    $form.ApplyPalette()
}
function Open-LibrarySettings {
    if ($settings.IsOpen) { $settings.Close(); Play-LibrarySound 'back'; return }
    Close-Search
    $filterMenu.CloseMenu()
    $settings.Open()
    Play-LibrarySound 'open'
}
$settingsButton.Add_Click({ Open-LibrarySettings })
$settings.Add_Changed({
    if ($settings.ChangedKey -in @('Accent','Background')) { Apply-LibraryPalette }
    Save-LibraryAppearance
    Play-LibrarySound 'select'
})
Apply-LibraryPalette

function Layout-Library {
    $w=$form.ClientSize.Width
    $h=$form.ClientSize.Height
    if ($w -lt 640 -or $h -lt 400) { return }
    $left=[int]($w*.052)
    $top=[int]($h*.046)
    $row=$top+52
    $tileWidth=[Math]::Max(115,[Math]::Min(230,[int]($w*.102)))
    $tileHeight=[int]($tileWidth*.82)
    $heading.SetBounds($left,$top,344,42)
    $exit.SetBounds(($w-$left-66),($top+4),66,33)
    $settingsButton.SetBounds(($exit.Left-98),($top+4),90,33)
    $add.SetBounds(($settingsButton.Left-111),($top+4),102,33)
    $findButton.SetBounds(($add.Left-115),($top+4),106,33)
    $refresh.SetBounds(($findButton.Left-91),($top+4),82,33)

    $filterButton.SetBounds(($left+356),($top+4),135,34)
    $searchButton.SetBounds(($left+500),($top+4),190,34)

    if ($refresh.Left -lt $searchButton.Right+14) {
        $findButton.Top=$top+49
        $refresh.Top=$top+49
        $add.Top=$top+49
        $settingsButton.Top=$top+49
        $exit.Top=$top+49
        $row+=35
    }
    $carousel.SetBounds(0,($row+35),$w,($tileHeight+23))
    $selection=if ($null -eq $script:selected) { -1 } else { $script:selected }
    $carousel.SetLayout($tileWidth,$tileHeight,$selection,$false)
    $detailsY=[Math]::Max(($carousel.Bottom+14),[int]($h*.65))
    $source.SetBounds($left,$detailsY,470,30)
    $title.SetBounds($left,($detailsY+29),[int]($w*.74),78)
    $play.SetBounds($left,[Math]::Min(($detailsY+107),($h-91)),168,43)
    $hint.SetBounds($left,($h-46),[int]($w*.7),26)
    $padStatus.SetBounds([int]($w*.73),($h-46),[int]($w*.27-$left),26)
}
$form.Add_Resize({ Layout-Library; if ($settings.IsOpen) { $settings.Open() }; if ($keyboard.IsOpen) { $keyboard.Open() }; if ($scanPanel.IsOpen) { $scanPanel.Layout() } })
$form.Add_MouseWheel({
    param($sender,$eventArgs)
    if ($scanPanel.IsOpen) { $scanPanel.Move(-[Math]::Sign($eventArgs.Delta)); return }
    if ($keyboard.IsOpen) { return }
    if ($settings.IsOpen) { $settings.Move(-[Math]::Sign($eventArgs.Delta)); return }
    Select-Game ($script:selected-[Math]::Sign($eventArgs.Delta))
})
$carousel.Add_MouseClick({
    param($sender,$eventArgs)
    if ($eventArgs.Button -ne 'Left') { return }
    $index=$carousel.IndexAt($eventArgs.X,$eventArgs.Y)
    if ($index -ge 0) {
        $form.JumpGame($carousel,$index,$eventArgs.X)
        if ($index -eq $script:selected) { Play-LibrarySound 'select' }
        Select-Game $index
        $form.ActiveControl=$null
    }
})
$exit.Add_Click({ Play-LibrarySound 'back'; $form.Close() })
Layout-Library
$script:all = @()
$script:visible = @()
$script:selected = -1
$processes=[GameProcessTracker]::new()
$pendingLaunches=@{}

function Update-PlayingStatus {
    if ($script:selected -lt 0 -or $script:selected -ge $script:visible.Count) { return }
    $game=$script:visible[$script:selected]
    $running=[GameProcessTracker]::Matches($processes.Paths,$game.Source,$game.Target,$game.Folder)
    if ($running) {
        $pendingLaunches.Remove($game.Id)
        $label='Playing now'
    } elseif ($pendingLaunches.ContainsKey($game.Id) -and $pendingLaunches[$game.Id] -gt [DateTime]::UtcNow) {
        $label='Launching...'
    } else {
        $pendingLaunches.Remove($game.Id)
        $label='Play game'
    }
    $play.Enabled=$label -eq 'Play game'
    $play.Text=$label
    $source.Text=$game.Source
}

function Select-Game([int]$Index) {
    if (!$script:visible.Count) {
        $script:selected=-1
        $title.Text='No games found'
        $source.Text=''
        $play.Enabled=$false
        $form.SetHero($null)
        return
    }
    $Index=(($Index % $script:visible.Count)+$script:visible.Count)%$script:visible.Count
    if ($Index -eq $script:selected) { return }
    $animate=$script:selected -ge 0
    $script:selected=$Index
    $carousel.AnimateSelection($Index,$animate)
    if ($animate) { Play-LibrarySound 'move' }
    $game=$script:visible[$Index]
    $title.Text=$game.Name
    Update-PlayingStatus
    $form.SetHero($game.Hero)
}

function Paint-Games {
    $previous = if ($script:selected -ge 0) { $script:visible[$script:selected].Id }
    $script:visible=@($script:all | Where-Object {
        ($filter.SelectedIndex -eq 0 -or $_.Source -eq $filter.SelectedItem) -and
        $_.Name.IndexOf($search.Text,[StringComparison]::CurrentCultureIgnoreCase) -ge 0
    })
    $script:selected=-1
    $carousel.SuspendLayout()
    foreach ($old in @($carousel.Controls)) { $old.Dispose() }
    $index=0
    $next=0
    foreach ($game in $script:visible) {
        $tile=New-Object LibraryTile -Property @{
            Text=$game.Name; AccessibleName=$game.Name; Visible=$false
            Margin=[Windows.Forms.Padding]::new(0,0,10,0)
        }
        if ($game.Art) {
            try {
                $image=[Drawing.Image]::FromFile($game.Art)
                try { $tile.Artwork=[Drawing.Bitmap]::new($image); $tile.IsCover=$true } finally { $image.Dispose() }
            } catch {}
        }
        if (!$tile.Artwork) {
            try {
                $iconPath=if ($game.Source -eq 'Standalone') { $game.Target } elseif ($game.Folder) {
                    Get-ChildItem -LiteralPath $game.Folder -File -Filter '*.exe' -ErrorAction SilentlyContinue |
                        Where-Object Name -NotMatch '^(unins|setup|crash)' | Select-Object -First 1 -ExpandProperty FullName
                }
                if ($iconPath) {
                    $icon=[Drawing.Icon]::ExtractAssociatedIcon($iconPath)
                    if ($icon) { try { $tile.Artwork=$icon.ToBitmap() } finally { $icon.Dispose() } }
                }
            } catch {}
        }
        $carousel.Controls.Add($tile)
        if ($game.Id -eq $previous) { $next=$index }
        $index++
    }
    Layout-Library
    $carousel.ResumeLayout()
    Select-Game $next
}
function Refresh-Games {
    try { $script:all=@(Get-Games); Paint-Games }
    catch { [void][Windows.Forms.MessageBox]::Show($form,$_.Exception.Message,'Could not refresh games') }
}

$script:artJob=$null
$script:artResult=$null
$artAttempted=@{}
$artWorker=Join-Path $PSScriptRoot 'Artwork Lookup.ps1'
function Queue-ArtworkLookup {
    if ($SmokeTest -or $script:artJob) { return }
    $request=@(foreach ($game in $script:all) {
        if (($game.Art -and $game.Hero) -or $artAttempted.ContainsKey($game.Id)) { continue }
        $artAttempted[$game.Id]=$true
        [pscustomobject]@{Id=$game.Id;Name=$game.Name;Key=(Get-GameArtworkKey $game.Id);Art=$game.Art;Hero=$game.Hero}
    })
    if (!$request.Count) { return }
    $script:artJob=[PowerShell]::Create()
    [void]$script:artJob.AddCommand($artWorker).AddArgument($request).AddArgument($script:ArtworkCache)
    $script:artResult=$script:artJob.BeginInvoke()
}
function Update-ArtworkLookup {
    if (!$script:artJob -or !$script:artResult.IsCompleted) { return }
    $dirty=$false
    try {
        foreach ($resolved in $script:artJob.EndInvoke($script:artResult)) {
            $game=$script:all | Where-Object Id -EQ $resolved.Id | Select-Object -First 1
            if (!$game) { continue }
            if (!$game.Art -and $resolved.Art) { $game.Art=[string]$resolved.Art; $dirty=$true }
            if (!$game.Hero -and $resolved.Hero) { $game.Hero=[string]$resolved.Hero; $dirty=$true }
        }
    } catch { [Diagnostics.Trace]::TraceWarning($_.Exception.Message) }
    finally { $script:artJob.Dispose(); $script:artJob=$null; $script:artResult=$null }
    if ($dirty) { Paint-Games }
    Queue-ArtworkLookup
}
function Start-DriveSearch {
    if ($finder.Running) { return }
    Close-Search
    $filterMenu.CloseMenu()
    $settings.Close()
    Refresh-Games
    $scanPanel.Open()
    $finder.Start([string[]]@($script:all | Where-Object { $_.Source -ne 'Standalone' } | ForEach-Object Folder),
        [string[]]@($script:all | ForEach-Object Target))
    Play-LibrarySound 'open'
    Queue-ArtworkLookup
}
$findButton.Add_Click({ Start-DriveSearch })
$scanPanel.Add_Stopped({ $finder.Cancel() })
$scanPanel.Add_Accepted({
    try {
        Add-CustomGames $scanPanel.Selected
        Refresh-Games
        Queue-ArtworkLookup
        Play-LibrarySound 'select'
    } catch { Play-LibrarySound 'error'; [void][Windows.Forms.MessageBox]::Show($form,$_.Exception.Message,'Could not add games') }
})
function Update-DriveSearch {
    if ($finder.Finished) {
        try {
            $found=$finder.Take()
            if ($scanPanel.IsOpen) {
                $knownNames=@{}
                foreach ($game in $script:all) { $knownNames[([regex]::Replace($game.Name,'[^\p{L}\p{N}]',''))]=$true }
                $newGames=[FoundGame[]]@($found | Where-Object { !$knownNames.ContainsKey(([regex]::Replace($_.Name,'[^\p{L}\p{N}]',''))) })
                $scanPanel.Complete($newGames)
                Play-LibrarySound 'select'
            }
        } catch {
            if ($scanPanel.IsOpen) { $scanPanel.Complete($null); $scanPanel.Progress('The scan could not finish.') }
        }
    } elseif ($scanPanel.IsOpen -and $finder.Running) {
        $scanPanel.Progress(("Scanning drives   {0:N0} folders checked" -f $finder.DirectoriesScanned))
    }
}

function Start-Game {
    if ($script:selected -lt 0) { Play-LibrarySound 'error'; return }
    Update-PlayingStatus
    if (!$play.Enabled) { return }
    Play-LibrarySound 'launch'
    $game=$script:visible[$script:selected]
    try {
        $launch=[Diagnostics.ProcessStartInfo]::new($game.Target)
        $launch.UseShellExecute=$true
        if ($game.Source -eq 'Standalone') { $launch.WorkingDirectory=$game.Folder }
        $launched=[Diagnostics.Process]::Start($launch)
        if ($launched) { $launched.Dispose() }
        $pendingLaunches[$game.Id]=[DateTime]::UtcNow.AddSeconds(25)
        Update-PlayingStatus
    } catch { [void][Windows.Forms.MessageBox]::Show($form,$_.Exception.Message,"Could not start $($game.Name)") }
}

$refresh.Add_Click({ Play-LibrarySound 'select'; $artAttempted.Clear(); Refresh-Games; Queue-ArtworkLookup; $form.ActiveControl=$null })
$play.Add_Click({ Start-Game })
$filter.Add_SelectedIndexChanged({ $filterButton.Text=[string]$filter.SelectedItem; Paint-Games })
$search.Add_TextChanged({
    if (!$keyboard.IsOpen) { $searchButton.Text=if ($search.Text) { $search.Text } else { 'Search games' } }
    Paint-Games
})
$add.Add_Click({
    Play-LibrarySound 'open'
    $dialog=New-Object Windows.Forms.OpenFileDialog -Property @{Title='Choose the game executable'; Filter='Game executable (*.exe)|*.exe'}
    try {
        if ($dialog.ShowDialog($form) -ne 'OK') { Play-LibrarySound 'back'; return }
        Add-Type -AssemblyName Microsoft.VisualBasic
        $default=[IO.Path]::GetFileNameWithoutExtension($dialog.FileName)
        $name=[Microsoft.VisualBasic.Interaction]::InputBox('Game title','Add game',$default).Trim()
        if ($name) {
            Add-CustomGame $name $dialog.FileName
            Play-LibrarySound 'select'
            $filter.SelectedIndex=0
            $search.Clear()
            Refresh-Games
            Queue-ArtworkLookup
            for ($i=0; $i -lt $script:visible.Count; $i++) {
                if ($script:visible[$i].Target -eq $dialog.FileName) { Select-Game $i; break }
            }
        }
    } catch { [void][Windows.Forms.MessageBox]::Show($form,$_.Exception.Message,'Could not add game') }
    finally { $dialog.Dispose(); $form.ActiveControl=$null }
})
$form.Add_LibraryKey({
    param($sender,$eventArgs)
    if ($scanPanel.IsOpen) {
        switch ($eventArgs.KeyCode) {
            Up { $scanPanel.Move(-1) }
            Down { $scanPanel.Move(1) }
            PageUp { $scanPanel.Move(-7) }
            PageDown { $scanPanel.Move(7) }
            Space { $scanPanel.Toggle() }
            Enter { $scanPanel.AddSelected() }
            Escape { $scanPanel.Close(); Play-LibrarySound 'back' }
        }
        $eventArgs.Handled=$true
        return
    }
    if ($keyboard.IsOpen) {
        switch ($eventArgs.KeyCode) {
            Escape { $keyboard.Close($false); $eventArgs.Handled=$true }
            Enter { $keyboard.Close($true); $eventArgs.Handled=$true }
        }
        return
    }
    if ($settings.IsOpen) {
        switch ($eventArgs.KeyCode) {
            Up { $settings.Move(-1) }
            Down { $settings.Move(1) }
            Left { $settings.Change(-1) }
            Right { $settings.Change(1) }
            Enter { $settings.Confirm() }
            Escape { $settings.Close(); Play-LibrarySound 'back' }
            F3 { $settings.Close(); Play-LibrarySound 'back' }
        }
        $eventArgs.Handled=$true
        return
    }
    if ($filterMenu.IsOpen) {
        switch ($eventArgs.KeyCode) {
            Up { $filterMenu.Move(-1) }
            Down { $filterMenu.Move(1) }
            Enter { $filterMenu.Confirm() }
            Escape { $filterMenu.CloseMenu(); Play-LibrarySound 'back' }
        }
        $eventArgs.Handled=$true
        return
    }
    if ($eventArgs.Control -and $eventArgs.KeyCode -eq 'F') {
        Open-Search
        $eventArgs.Handled=$true
        return
    }
    if ($form.ActiveControl -eq $search) {
        if ($eventArgs.KeyCode -in @('Escape','Enter')) { Play-LibrarySound 'select'; Close-Search; $eventArgs.Handled=$true }
        return
    }
    switch ($eventArgs.KeyCode) {
        Escape { $form.Close() }
        F2 { Play-LibrarySound 'startup'; $form.StartStartup() }
        F3 { Open-LibrarySettings }
        F4 { Start-DriveSearch }
        Left  { Select-Game ($script:selected-1) }
        Right { Select-Game ($script:selected+1) }
        Home  { Select-Game 0 }
        End   { Select-Game ($script:visible.Count-1) }
        Enter { Start-Game }
        default { return }
    }
    $eventArgs.Handled=$true
})

function Update-ControllerStatus {
    $device=[LibraryPad]::Name
    if ($device -eq $script:lastDevice -and $hint.Text) { return }
    $script:lastDevice=$device
    $padStatus.Text=if ($device) { $device } else { 'Controller disconnected' }
    $hint.PlayStation=[LibraryPad]::PlayStation
    $hint.Text=if ($hint.PlayStation) {
        'Left stick   Pointer     D-pad   Browse     Cross   Select     L1 / R1   Jump     Square   Filter     Circle   Clear     Options   Refresh'
    } elseif ($device) {
        'Left stick   Pointer     D-pad   Browse     A   Select     LB / RB   Jump     X   Filter     B   Clear     Menu   Refresh'
    } else {
        'Left / Right   Browse     Enter   Play     Esc   Exit'
    }
}
$script:previousButtons=0
$script:direction=0
$script:repeatAt=[DateTime]::MinValue
$timer=New-Object Windows.Forms.Timer -Property @{Interval=30}
$timer.Add_Tick({
    Update-DriveSearch
    Update-ArtworkLookup
    if ($processes.Update() -or $pendingLaunches.Count) { Update-PlayingStatus }
    $state=[LibraryPad+State]::new()
    $found=[LibraryPad]::Poll([ref]$state)
    Update-ControllerStatus
    if (!$found -or $form.StartupActive -or [Windows.Forms.Form]::ActiveForm -ne $form) {
        $form.SetControllerPointer(0,0)
        $script:previousButtons=[int]$state.Buttons
        $script:direction=0
        return
    }
    $form.SetControllerPointer($state.X,$state.Y)
    $buttons=[int]$state.Buttons
    $pressed=$buttons -band (-bnot $script:previousButtons)
    $script:previousButtons=$buttons
    $direction=0
    if ($buttons -band 4) { $direction=-1 }
    elseif ($buttons -band 8) { $direction=1 }
    if ($scanPanel.IsOpen) {
        if ($pressed -band 1) { $scanPanel.Move(-1) }
        if ($pressed -band 2) { $scanPanel.Move(1) }
        if ($pressed -band 256) { $scanPanel.Move(-7) }
        if ($pressed -band 512) { $scanPanel.Move(7) }
        if ($pressed -band 4096) { $scanPanel.Toggle() }
        if ($pressed -band 16) { $scanPanel.AddSelected() }
        if ($pressed -band 8192) { $scanPanel.Close(); Play-LibrarySound 'back' }
        return
    }
    if ($keyboard.IsOpen) {
        if ($pressed -band 1) { $keyboard.Move(0,-1); Play-LibrarySound 'move' }
        if ($pressed -band 2) { $keyboard.Move(0,1); Play-LibrarySound 'move' }
        if ($pressed -band 4) { $keyboard.Move(-1,0); Play-LibrarySound 'move' }
        if ($pressed -band 8) { $keyboard.Move(1,0); Play-LibrarySound 'move' }
        if ($pressed -band 4096) { $keyboard.Press() }
        if ($pressed -band 16384) { $keyboard.Delete() }
        if ($pressed -band 8192) { $keyboard.Close($false) }
        if ($pressed -band 16) { $keyboard.Close($true) }
        return
    }
    if ($settings.IsOpen) {
        if ($pressed -band 1) { $settings.Move(-1) }
        if ($pressed -band 2) { $settings.Move(1) }
        if ($pressed -band 4) { $settings.Change(-1) }
        if ($pressed -band 8) { $settings.Change(1) }
        if ($pressed -band 4096) { if (!$form.ActivateParticleTarget()) { $settings.Confirm() } }
        if ($pressed -band 8192) { $settings.Close(); Play-LibrarySound 'back' }
        return
    }
    if ($filterMenu.IsOpen) {
        if ($pressed -band 5) { $filterMenu.Move(-1) }
        if ($pressed -band 10) { $filterMenu.Move(1) }
        if ($pressed -band 4096) { $filterMenu.Confirm() }
        if ($pressed -band 24576) { $filterMenu.CloseMenu(); Play-LibrarySound 'back' }
        return
    }
    $now=[DateTime]::UtcNow
    if ($direction -and ($direction -ne $script:direction -or $now -ge $script:repeatAt)) {
        Select-Game ($script:selected+$direction)
        $delay=if ($direction -ne $script:direction) { 340 } else { 115 }
        $script:repeatAt=$now.AddMilliseconds($delay)
    }
    $script:direction=$direction
    if ($pressed -band 256) { Select-Game ($script:selected-5) }
    if ($pressed -band 512) { Select-Game ($script:selected+5) }
    if ($pressed -band 4096) { if (!$form.ActivateParticleTarget()) { Start-Game } }
    if ($pressed -band 16384) { Open-Sources }
    if ($pressed -band 8192) { Play-LibrarySound 'back'; $filter.SelectedIndex=0; $search.Clear(); $form.ActiveControl=$null }
    if ($pressed -band 16) { Play-LibrarySound 'select'; Refresh-Games }
})
$form.Add_Shown({
    if ($AudioTest) {
        foreach ($cue in @('startup','move')) {
            Play-LibrarySound $cue
            $deadline=[DateTime]::UtcNow.AddMilliseconds($(if ($cue -eq 'startup') {2250} else {600}))
            do { [Windows.Forms.Application]::DoEvents(); [Threading.Thread]::Sleep(10) } while ([DateTime]::UtcNow -lt $deadline)
            $player=$audio[$cue]
            if (!$player.HasAudio -or $player.Position.TotalMilliseconds -le 0) { throw "Cue did not play: $cue" }
            [Console]::WriteLine(("{0} played through {1:F0} ms." -f $cue,$player.Position.TotalMilliseconds))
        }
        $form.Close()
        return
    }
    if (!$SmokeTest -and [LibraryAppearance]::StartupIndex -eq 0) { $form.Refresh() }
    Refresh-Games
    [void]$processes.Update()
    $form.ActiveControl=$null
    if ($SmokeTest) {
        $count=$script:visible.Count
        Select-Game ($count-1)
        if ($count -lt 1 -or $script:selected -ne $count-1) { throw 'Carousel selection failed.' }
        $filterMenu.Open($filterButton.Bounds,0)
        $filterMenu.Move(1)
        $filterMenu.Confirm()
        if ($filterMenu.IsOpen -or $filter.SelectedIndex -ne 1) { throw 'Glass source menu failed.' }
        if (!$script:visible.Count -or @($script:visible | Where-Object Source -NE 'Steam').Count) { throw 'Steam filter failed.' }
        $search.Text='nonexistent-game-smoke-test'
        if ($script:visible.Count -or $play.Enabled) { throw 'Empty search failed.' }
        $search.Clear()
        $filter.SelectedIndex=0
        if ($script:visible.Count -ne $count) { throw 'Reset failed.' }
        $controller=[LibraryPad+State]::new()
        $found=[LibraryPad]::Poll([ref]$controller)
        Update-ControllerStatus
        if ($form.FormBorderStyle -ne 'None' -or $form.Bounds -ne [Windows.Forms.Screen]::FromControl($form).Bounds) { throw 'Fullscreen bounds failed.' }
        $search.Text=$script:visible[0].Name
        if ($script:visible.Count -ne 1 -or [Math]::Abs($carousel.HitXForSelection-$carousel.Width/2) -gt 2) { throw 'Single search result is not centered.' }
        $search.Clear()
        if (![GameProcessTracker]::Matches([string[]]@('C:\Games\Example\bin\example.exe'),'Steam','steam://rungameid/123','C:\Games\Example')) { throw 'Game process recognition failed.' }
        if ([GameProcessTracker]::Matches([string[]]@('C:\Games\Example\launcher.exe','C:\Games\ExampleTwo\example.exe'),'Steam','steam://rungameid/123','C:\Games\Example')) { throw 'A launcher or neighboring installation was mistaken for the game.' }
        if ($audio.Count -ne 7) { throw 'An audio cue could not be loaded.' }
        $example=[FoundGame]::new()
        $example.Name='Example game'
        $example.Target='C:\Games\Example\example.exe'
        $scanPanel.Open()
        $scanPanel.Complete([FoundGame[]]@($example))
        $scanPanel.Toggle()
        if ($scanPanel.Selected.Count -ne 1 -or $scanPanel.Selected[0].Name -ne $example.Name) { throw 'Drive scan selection failed.' }
        $scanPanel.Close()
        $oldAccent=$source.ForeColor
        Open-LibrarySettings
        $settings.Change(1)
        if (!$settings.IsOpen -or [LibraryAppearance]::AccentIndex -ne 1 -or $source.ForeColor -eq $oldAccent) { throw 'Live palette failed.' }
        $settings.Move(2)
        $settings.Change(1)
        if ([LibraryAppearance]::TransitionIndex -ne 1) { throw 'Dark transition selection failed.' }
        Select-Game 2
        $settings.Change(1)
        if ([LibraryAppearance]::TransitionIndex -ne 2) { throw 'Cut transition selection failed.' }
        Select-Game 0
        $settings.Change(1)
        $settings.Move(-2)
        $settings.Change(-1)
        $settings.Close()
        if ($PreviewPath) {
            $settings.Open()
            $settings.Change(2)
            $settingsImage=[Drawing.Bitmap]::new($form.Width,$form.Height)
            try {
                $form.DrawToBitmap($settingsImage,[Drawing.Rectangle]::new(0,0,$settingsImage.Width,$settingsImage.Height))
                $settingsImage.Save([IO.Path]::Combine([IO.Path]::GetDirectoryName($PreviewPath),'Jeenyes Settings.png'),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $settingsImage.Dispose(); $settings.Change(-2); $settings.Close() }
            $filterMenu.Open($filterButton.Bounds,0)
            $menuImage=[Drawing.Bitmap]::new($form.Width,$form.Height)
            try {
                $form.DrawToBitmap($menuImage,[Drawing.Rectangle]::new(0,0,$menuImage.Width,$menuImage.Height))
                $menuImage.Save([IO.Path]::Combine([IO.Path]::GetDirectoryName($PreviewPath),'Jeenyes Glass Controls.png'),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $menuImage.Dispose(); $filterMenu.CloseMenu() }
            Open-Search
            if (!$searchButton.Editing -or !$search.Visible -or !$keyboard.IsOpen) { throw 'Glass search did not open.' }
            $keysImage=[Drawing.Bitmap]::new($form.Width,$form.Height)
            try {
                $form.DrawToBitmap($keysImage,[Drawing.Rectangle]::new(0,0,$keysImage.Width,$keysImage.Height))
                $keysImage.Save([IO.Path]::Combine([IO.Path]::GetDirectoryName($PreviewPath),'Jeenyes Virtual Keyboard.png'),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $keysImage.Dispose() }
            $keyboard.Press()
            $keyboard.Move(1,0)
            $keyboard.Press()
            if ($search.Text -ne 'qw') { throw 'Virtual keyboard did not enter text.' }
            $keyboard.Delete()
            if ($search.Text -ne 'q') { throw 'Virtual keyboard did not delete text.' }
            $search.Clear()
            Close-Search
            if ($searchButton.Editing -or $search.Visible -or $keyboard.IsOpen) { throw 'Glass search did not close.' }
            $form.JumpGame($carousel,$script:selected,$carousel.HitXForSelection)
            if (!$form.TileJumpActive) { throw 'The selected tile did not jump.' }
            foreach ($index in @(2,($count-1),6,1,0)) {
                Select-Game $index
                $until=[DateTime]::UtcNow.AddMilliseconds(85)
                do { [Windows.Forms.Application]::DoEvents(); [Threading.Thread]::Sleep(0) } while ([DateTime]::UtcNow -lt $until)
            }
            $until=[DateTime]::UtcNow.AddMilliseconds(560)
            do { [Windows.Forms.Application]::DoEvents(); [Threading.Thread]::Sleep(0) } while ([DateTime]::UtcNow -lt $until)
            if ($script:selected -ne 0 -or $title.Text -ne $script:visible[0].Name) { throw 'Selection after rapid browsing failed.' }
            if ($carousel.IndexAt($carousel.HitXForSelection,16) -ne 0 -or $carousel.Controls[0].Emphasis -ne 1 -or $carousel.Controls[1].Emphasis -ne 0) { throw 'Rail animation did not settle.' }
            [Console]::WriteLine(("Dissolve repaint rate: {0:F1} fps ({1} frames at {2}x{3})." -f $form.LastDissolveFps,$form.LastDissolveFrames,$form.Width,$form.Height))
            $bitmap=[Drawing.Bitmap]::new($form.Width,$form.Height)
            try {
                $form.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$bitmap.Width,$bitmap.Height))
                $bitmap.Save($PreviewPath,[Drawing.Imaging.ImageFormat]::Png)
            } finally { $bitmap.Dispose() }
            foreach ($sample in @(620,1060,2030)) {
                $form.PreviewStartup($sample)
                $frameImage=[Drawing.Bitmap]::new($form.Width,$form.Height)
                try {
                    $form.DrawToBitmap($frameImage,[Drawing.Rectangle]::new(0,0,$frameImage.Width,$frameImage.Height))
                    $name=[IO.Path]::Combine([IO.Path]::GetDirectoryName($PreviewPath),"Jeenyes Startup $sample.png")
                    $frameImage.Save($name,[Drawing.Imaging.ImageFormat]::Png)
                } finally { $frameImage.Dispose() }
            }
            $form.StartStartup()
            $deadline=[DateTime]::UtcNow.AddSeconds(5)
            while ($form.StartupActive -and [DateTime]::UtcNow -lt $deadline) {
                [Windows.Forms.Application]::DoEvents()
                [Threading.Thread]::Sleep(0)
            }
            if ($form.StartupActive) { throw 'The startup sequence did not finish.' }
            $form.SetParticlePointer($filterButton.Left-8,$filterButton.Top+12)
            if (!$form.ParticleAttached -or !$form.ActivateParticleTarget() -or !$filterMenu.IsOpen) { throw 'Particle button snap failed.' }
            $filterMenu.CloseMenu()
            $form.SetParticlePointer(($form.ClientSize.Width*.56),($form.ClientSize.Height*.54))
            if ($form.ParticleAttached) { throw 'Particle cursor did not detach.' }
            if ([Windows.Forms.Form]::ActiveForm -eq $form) {
                $before=$form.ParticlePosition
                $form.SetControllerPointer(24000,14000)
                $stickDeadline=[DateTime]::UtcNow.AddMilliseconds(140)
                while ([DateTime]::UtcNow -lt $stickDeadline) {
                    [Windows.Forms.Application]::DoEvents()
                    $form.Refresh()
                    [Threading.Thread]::Sleep(12)
                }
                $form.SetControllerPointer(0,0)
                $after=$form.ParticlePosition
                if ($after.X -le $before.X -or $after.Y -le $before.Y) { throw 'Analog pointer movement failed.' }
                [Console]::WriteLine('Analog pointer moved on both axes.')
            }
            $testX=$carousel.Left+$carousel.HitXForSelection
            $form.SetParticlePointer($testX,($carousel.Top+25))
            if (!$form.ParticleAttached) { throw 'Particle tile snap failed.' }
            $wait=[DateTime]::UtcNow.AddMilliseconds(240)
            while ([DateTime]::UtcNow -lt $wait) {
                $form.Refresh()
                [Threading.Thread]::Sleep(16)
            }
            $particleImage=[Drawing.Bitmap]::new($form.Width,$form.Height)
            try {
                $form.DrawToBitmap($particleImage,[Drawing.Rectangle]::new(0,0,$particleImage.Width,$particleImage.Height))
                $particleImage.Save([IO.Path]::Combine([IO.Path]::GetDirectoryName($PreviewPath),'Jeenyes Particle Focus.png'),[Drawing.Imaging.ImageFormat]::Png)
            } finally { $particleImage.Dispose() }
            [Console]::WriteLine(("Startup handoff repaint rate: {0:F1} fps." -f $form.StartupHandoffFps))
            Select-Game -1
            if ($script:selected -ne ($count-1)) { throw 'Previous game did not wrap.' }
            Select-Game $count
            if ($script:selected -ne 0) { throw 'Next game did not wrap.' }
        }
        [Console]::WriteLine("GUI checks passed for $count games. Controller: $([LibraryPad]::Name); detected: $found.")
        $form.Close()
        return
    }
    $controller=[LibraryPad+State]::new()
    [void][LibraryPad]::Poll([ref]$controller)
    Update-ControllerStatus
    if ($script:visible.Count -and !$script:visible[0].Hero) {
        for ($i=1; $i -lt $script:visible.Count; $i++) {
            if ($script:visible[$i].Hero) { Select-Game $i; break }
        }
    }
    if ([LibraryAppearance]::StartupIndex -eq 0) { $form.StartStartup() }
    Play-LibrarySound 'startup'
    Queue-ArtworkLookup
    $timer.Start()
})
if (!$SmokeTest -and !$AudioTest -and [LibraryAppearance]::StartupIndex -eq 0) { $form.PrepareStartup() }
try { [void]$form.ShowDialog() }
finally { $timer.Dispose(); $finder.Cancel(); if ($script:artJob) { $script:artJob.Dispose() }; foreach ($player in $audio.Values) { $player.Close() }; $filter.Dispose(); $form.Dispose(); [LibraryPad]::Shutdown() }
