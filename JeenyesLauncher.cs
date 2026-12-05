using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Jeenyes Game Library")]
[assembly: AssemblyProduct("Jeenyes Game Library")]
[assembly: AssemblyDescription("Windows launcher for Jeenyes Game Library")]

static class JeenyesLauncher {
    [STAThread]
    static void Main() {
        try {
            string listener = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DualSense Listener.ps1");
            if (!File.Exists(listener)) throw new FileNotFoundException("The library files must be beside the launcher.", listener);
            var powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            var process = new ProcessStartInfo(powershell,
                "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"" + listener + "\" -OpenNow");
            process.UseShellExecute = false;
            process.CreateNoWindow = true;
            Process.Start(process);
        } catch (Exception error) {
            MessageBox.Show(error.Message, "Jeenyes Game Library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
