# Jeenyes Game Library

A full-screen Windows game library for Steam, Epic Games, and standalone PC games. It supports mouse, keyboard, and controllers, with a glass interface, animated artwork, a virtual keyboard, and optional startup motion.

## Run locally

Open **Open Jeenyes Game Library.cmd** on Windows 10 or 11. Windows PowerShell 5.1 is included with Windows. Use **Add game** to select an executable, or **Find games** to review candidates found on connected drives. The app uses Steam cache artwork when available and downloads missing artwork for exact Steam matches.

## Controller

The app supports XInput controllers. Native DualSense support uses SDL3 from an existing Steam installation. The optional background listener in **DualSense Listener.ps1** opens the library on a PS-button press or reconnect.

## Build the launcher

From Windows PowerShell in the repository folder:

    & "$env:WINDIRMicrosoft.NETFramework644.0.30319csc.exe" /nologo /target:winexe /reference:System.Windows.Forms.dll /win32icon:Jeenyes.ico "/out:Jeenyes Game Library.exe" JeenyesLauncher.cs

Keep the launcher beside the scripts and Sounds folder. Game installs, user settings, and downloaded artwork are local to each PC.
