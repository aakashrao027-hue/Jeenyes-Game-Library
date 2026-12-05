param([switch]$Probe, [switch]$OpenNow)
$ErrorActionPreference='Stop'

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class LibraryActivation {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);

    public static bool Restore() {
        var window = FindWindow(null, "Jeenyes Game Library");
        if (window == IntPtr.Zero) window = FindWindow(null, "Game Library");
        if (window == IntPtr.Zero) return false;
        if (IsIconic(window)) ShowWindowAsync(window, 9);
        SetForegroundWindow(window);
        return true;
    }
}
"@
function Open-Library {
    if ([LibraryActivation]::Restore()) { return }
    $path=Join-Path $PSScriptRoot 'Game Library.ps1'
    Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -WindowStyle Hidden -ArgumentList (
        '-NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -File "{0}"' -f $path
    )
}
if ($OpenNow) { Open-Library; return }

$lock=$null
$ownsLock=$false
try {
    if (!$Probe) {
        $lock=[Threading.Mutex]::new($false,'Local\PersonalGameLibraryDualSenseListener')
        try { $ownsLock=$lock.WaitOne(0) } catch [Threading.AbandonedMutexException] { $ownsLock=$true }
        if (!$ownsLock) { return }
    }
    Add-Type -Path (Join-Path $PSScriptRoot 'Controller.cs')
    $steam=(Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    [LibraryPad]::Initialize($steam,$true)
    $state=[LibraryPad+State]::new()
    if ($Probe) {
        [void][LibraryPad]::Poll([ref]$state)
        "DualSense detected: $([LibraryPad]::PlayStation); device: $([LibraryPad]::Name)"
        return
    }

    $wasConnected=$null
    $wasPressed=$false
    $lastOpen=[DateTime]::MinValue
    while ($true) {
        [void][LibraryPad]::Poll([ref]$state)
        $connected=[LibraryPad]::PlayStation
        $pressed=$connected -and (($state.Buttons -band 1024) -ne 0)
        $reconnected=$connected -and ($wasConnected -eq $false)
        if (($reconnected -or ($pressed -and !$wasPressed)) -and ([DateTime]::UtcNow-$lastOpen).TotalSeconds -ge 3) {
            Open-Library
            $lastOpen=[DateTime]::UtcNow
        }
        $wasConnected=$connected
        $wasPressed=$pressed
        Start-Sleep -Milliseconds 45
    }
} finally {
    if ('LibraryPad' -as [type]) { [LibraryPad]::Shutdown() }
    if ($lock) {
        if ($ownsLock) { $lock.ReleaseMutex() }
        $lock.Dispose()
    }
}
