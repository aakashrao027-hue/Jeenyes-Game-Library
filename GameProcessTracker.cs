using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Collections.Generic;

public sealed class GameProcessTracker {
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr handle,int flags,StringBuilder path,ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    Task<string[]> scan;
    DateTime next;
    public string[] Paths { get; private set; }

    public GameProcessTracker() { Paths=new string[0]; }
    public bool Update() {
        if (scan!=null && !scan.IsCompleted) return false;
        bool changed=false;
        if (scan!=null) {
            if (!scan.IsFaulted && !scan.IsCanceled) { Paths=scan.Result; changed=true; }
            scan=null;
        }
        if (DateTime.UtcNow>=next) {
            next=DateTime.UtcNow.AddSeconds(2);
            scan=Task.Run((Func<string[]>)ReadProcesses);
        }
        return changed;
    }

    static string[] ReadProcesses() {
        var results=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var buffer=new StringBuilder(4096);
        foreach (var process in Process.GetProcesses()) using (process) {
            IntPtr handle=OpenProcess(0x1000,false,process.Id);
            if (handle==IntPtr.Zero) continue;
            try {
                int size=buffer.Capacity;
                buffer.Length=0;
                if (QueryFullProcessImageName(handle,0,buffer,ref size)) results.Add(buffer.ToString());
            } finally { CloseHandle(handle); }
        }
        var paths=new string[results.Count];
        results.CopyTo(paths);
        return paths;
    }

    public static bool Matches(string[] paths,string source,string target,string folder) {
        if (paths==null) return false;
        if (source=="Standalone") {
            foreach (string path in paths) if (String.Equals(path,target,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        if (source=="Xbox / Store" && !String.IsNullOrEmpty(target)) {
            int start=target.LastIndexOf('\\')+1, end=target.LastIndexOf('_');
            if (end<=start) return false;
            string package=target.Substring(start,end-start)+"_";
            foreach (string path in paths) {
                if (path.IndexOf("\\WindowsApps\\"+package,StringComparison.OrdinalIgnoreCase)>=0 ||
                    path.IndexOf("\\XboxGames\\"+package,StringComparison.OrdinalIgnoreCase)>=0) return true;
            }
        }
        if (String.IsNullOrEmpty(folder)) return false;
        string prefix=folder.Replace('/','\\').TrimEnd('\\')+"\\";
        foreach (string path in paths) {
            if (!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
            string executable=Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (executable.Contains("launcher") || executable.Contains("crash") || executable.Contains("anticheat") ||
                executable.StartsWith("unins") || executable.StartsWith("setup") || executable.StartsWith("redist") ||
                executable=="playgtav" || executable=="start_protected_game") continue;
            return true;
        }
        return false;
    }
}
