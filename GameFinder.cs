using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public sealed class FoundGame {
    public string Name { get; set; }
    public string Target { get; set; }
}

public sealed class DriveGameFinder {
    static readonly Regex Ignored = new Regex(@"^(windows|winsxs|system32|windowsapps|programdata|appdata|system volume information|\$recycle\.bin|node_modules|\.git|bower_components|_redist|__installer|redist|crashreports|engine|deriveddatacache|managedartifacts|steamvr|steamworks shared|vrwebhelper|shadercache|workshop|downloading|depotcache|temp|cache|\.cache|backup|backups)$",RegexOptions.IgnoreCase);
    static readonly Regex SkipExe = new Regex(@"(^unins|^setup|^install|launcher|crash|benchmark|server|editor|unitycrash|anticheat|updater|redistribut|dxsetup|vcredist|helper|reporter|overlay|cefclient|cefsimple|eadesktop|crack|trainer)",RegexOptions.IgnoreCase);
    static readonly Regex Unreal = new Regex(@"-(Win64|Win32)-Shipping$",RegexOptions.IgnoreCase);
    static readonly Regex GameArea = new Regex(@"(^|[\\/])(?:games|pc games|gog games|epic games|ubisoft games|steamapps[\\/]common)([\\/]|$)",RegexOptions.IgnoreCase);
    static readonly Regex NonTitle = new Regex(@"^(?:(?:ue|ue4|ue5)game|game|launch|start|win64|windows|binaries|project|client|app|release)$",RegexOptions.IgnoreCase);
    volatile string currentDrive="";
    int directoriesScanned;
    CancellationTokenSource cancellation;
    Task<FoundGame[]> scan;
    public string CurrentDrive { get { return currentDrive; } }
    public int DirectoriesScanned { get { return Volatile.Read(ref directoriesScanned); } }
    public bool Running { get { return scan!=null && !scan.IsCompleted; } }
    public bool Finished { get { return scan!=null && scan.IsCompleted; } }

    public void Start(string[] knownFolders,string[] knownTargets) {
        if (Running) return;
        var roots=DriveInfo.GetDrives().Where(d => {
            try { return d.IsReady && (d.DriveType==DriveType.Fixed || d.DriveType==DriveType.Removable); }
            catch (IOException) { return false; }
        }).Select(d=>d.RootDirectory.FullName).ToArray();
        currentDrive=""; directoriesScanned=0;
        if (cancellation!=null) cancellation.Dispose();
        cancellation=new CancellationTokenSource();
        var token=cancellation.Token;
        scan=Task.Run(()=>Find(roots,knownFolders,knownTargets,token));
    }
    public void Cancel() { if (cancellation!=null) cancellation.Cancel(); }
    public FoundGame[] Take() {
        if (!Finished) return null;
        var finished=scan;
        scan=null;
        return finished.GetAwaiter().GetResult();
    }

    FoundGame[] Find(string[] roots,string[] knownFolders,string[] targets,CancellationToken cancel) {
        var known=new HashSet<string>(knownFolders.Where(s=>!String.IsNullOrWhiteSpace(s)).Select(s=>s.Replace('/','\\').TrimEnd('\\')),StringComparer.OrdinalIgnoreCase);
        var existing=new HashSet<string>(targets,StringComparer.OrdinalIgnoreCase);
        var results=new Dictionary<string,FoundGame>(StringComparer.OrdinalIgnoreCase);
        Parallel.ForEach(roots,new ParallelOptions {MaxDegreeOfParallelism=4},root=>{
            currentDrive=root;
            var folders=new Stack<string>();
            folders.Push(root);
            while (folders.Count>0 && !cancel.IsCancellationRequested) {
                string folder=folders.Pop();
                if (known.Contains(folder.TrimEnd('\\'))) continue;
                Interlocked.Increment(ref directoriesScanned);
                try {
                    var dir=new DirectoryInfo(folder);
                    if (dir.FullName!=root && (dir.Attributes&FileAttributes.ReparsePoint)!=0) continue;
                    var files=dir.GetFiles("*.exe");
                    bool unity=files.Length>0 && File.Exists(Path.Combine(folder,"UnityPlayer.dll"));
                    bool steam=files.Length>0 && (File.Exists(Path.Combine(folder,"steam_api64.dll")) ||
                        File.Exists(Path.Combine(folder,"steam_api.dll")));
                    bool inGames=GameArea.IsMatch(folder);
                    foreach (var file in files) {
                        if (!file.Extension.Equals(".exe",StringComparison.OrdinalIgnoreCase) || SkipExe.IsMatch(file.Name) ||
                            existing.Contains(file.FullName)) continue;
                        string exe=Path.GetFileNameWithoutExtension(file.Name);
                        bool unreal=Unreal.IsMatch(exe);
                        bool data=unity && Directory.Exists(Path.Combine(folder,exe+"_Data"));
                        string folderName=dir.Name;
                        bool matches=Normalize(exe)==Normalize(folderName);
                        if (!unreal && !data && !(steam && (matches || inGames)) && !(inGames && matches)) continue;
                        bool programFiles=folder.IndexOf("\\Program Files",StringComparison.OrdinalIgnoreCase)>=0;
                        if (programFiles && !inGames && !steam && !matches) continue;
                        if (unreal && dir.Parent!=null && dir.Parent.Parent!=null && dir.Parent.Name.Equals("Binaries",StringComparison.OrdinalIgnoreCase))
                            folderName=dir.Parent.Parent.Name;
                        string name=folderName;
                        try {
                            string product=FileVersionInfo.GetVersionInfo(file.FullName).ProductName;
                            if (!String.IsNullOrWhiteSpace(product) && !NonTitle.IsMatch(product.Trim()) &&
                                !product.Equals("Unreal Engine",StringComparison.OrdinalIgnoreCase) &&
                                !product.Equals("Unity",StringComparison.OrdinalIgnoreCase)) name=product.Trim();
                        } catch (IOException) { } catch (System.ComponentModel.Win32Exception) { } catch (UnauthorizedAccessException) { }
                        if (NonTitle.IsMatch(name)) name=Unreal.Replace(exe,"");
                        if (Regex.IsMatch(name,@"\b(studio|editor|launcher|runtime|sdk|driver|plugin|video player)\s*$",RegexOptions.IgnoreCase) && !inGames && !steam) continue;
                        var key=Normalize(name);
                        lock(results) {
                            if (!String.IsNullOrEmpty(key) && !results.ContainsKey(key))
                                results.Add(key,new FoundGame {Name=name,Target=file.FullName});
                        }
                    }
                    foreach (var child in dir.GetDirectories())
                        if (!Ignored.IsMatch(child.Name) && !child.Name.StartsWith("$") && (child.Attributes&FileAttributes.ReparsePoint)==0)
                            folders.Push(child.FullName);
                } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (System.Security.SecurityException) { }
            }
        });
        return results.Values.OrderBy(g=>g.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    static string Normalize(string value) { return Regex.Replace(value,@"[^\p{L}\p{N}]","").ToUpperInvariant(); }
}

public sealed class GlassGameFinder {
    const int Rows=7;
    readonly Control owner;
    readonly Font heading=new Font("Segoe UI Variable Display Light",22);
    readonly Font detail=new Font("Segoe UI",9);
    FoundGame[] results=new FoundGame[0];
    readonly HashSet<int> chosen=new HashSet<int>();
    int focus, page;
    public bool IsOpen { get; private set; }
    public bool Searching { get; private set; }
    public string Status { get; private set; }
    public Rectangle Bounds { get; private set; }
    public event EventHandler Stopped;
    public event EventHandler Accepted;
    public FoundGame[] Selected { get { return chosen.OrderBy(i=>i).Select(i=>results[i]).ToArray(); } }
    public GlassGameFinder(Control owner) {this.owner=owner;}
    public void Layout() {
        int width=Math.Min(720,owner.ClientSize.Width-34);
        Bounds=new Rectangle((owner.ClientSize.Width-width)/2,Math.Max(5,(owner.ClientSize.Height-493)/2),width,493);
        owner.Invalidate();
    }
    public void Open() {
        Searching=true; IsOpen=true; Status="Scanning connected drives...";
        results=new FoundGame[0]; chosen.Clear(); focus=page=0; Layout();
    }
    public void Progress(string status) {
        if (Status==status) return;
        Status=status; owner.Invalidate(Bounds);
    }
    public void Complete(FoundGame[] found) {
        Searching=false;
        results=found??new FoundGame[0];
        focus=page=0;
        Status=results.Length==0 ? "No new games found." : results.Length+" possible games. Select the ones you want to add.";
        owner.Invalidate(Bounds);
    }
    public void Close() {
        bool stop=Searching;
        Searching=false; IsOpen=false; owner.Invalidate();
        if (stop && Stopped!=null) Stopped(this,EventArgs.Empty);
    }
    public void Move(int delta) {
        if (results.Length==0) return;
        focus=Math.Max(0,Math.Min(results.Length-1,focus+delta));page=focus/Rows;owner.Invalidate(Bounds);
    }
    public void Toggle() {
        if (focus<0 || focus>=results.Length) return;
        if (!chosen.Add(focus)) chosen.Remove(focus);
        owner.Invalidate(Bounds);
    }
    public void AddSelected() {
        if (chosen.Count==0) return;
        if (Accepted!=null) Accepted(this,EventArgs.Empty);
        Close();
    }
    Rectangle Row(int i) {return new Rectangle(Bounds.Left+22,Bounds.Top+93+i*45,Bounds.Width-44,41);}
    Rectangle CloseButton() {return new Rectangle(Bounds.Right-103,Bounds.Bottom-48,80,32);}
    Rectangle AddButton() {return new Rectangle(Bounds.Right-253,Bounds.Bottom-48,141,32);}
    Rectangle PrevButton() {return new Rectangle(Bounds.Left+22,Bounds.Bottom-48,44,32);}
    Rectangle NextButton() {return new Rectangle(Bounds.Left+76,Bounds.Bottom-48,44,32);}
    public Rectangle TargetAt(Point p) {
        if (CloseButton().Contains(p)) return CloseButton();
        if (chosen.Count>0 && AddButton().Contains(p)) return AddButton();
        if (page>0 && PrevButton().Contains(p)) return PrevButton();
        if ((page+1)*Rows<results.Length && NextButton().Contains(p)) return NextButton();
        for(int i=0;i<Rows && i+page*Rows<results.Length;i++) if(Row(i).Contains(p)) return Row(i);
        return Rectangle.Empty;
    }
    public void Click(Point p) {
        if (CloseButton().Contains(p)) { Close();return; }
        if (AddButton().Contains(p)) { AddSelected();return; }
        if (PrevButton().Contains(p)) {Move(-Rows);return;}
        if (NextButton().Contains(p)) {Move(Rows);return;}
        for(int i=0;i<Rows && i+page*Rows<results.Length;i++) if(Row(i).Contains(p)) {focus=i+page*Rows;Toggle();return;}
    }
    internal void Paint(Graphics g) {
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var shade=new SolidBrush(Color.FromArgb(146,LibraryAppearance.Background)))g.FillRectangle(shade,owner.ClientRectangle);
        using(var panel=LibraryWindow.Rounded(Bounds,24))
        using(var fill=new LinearGradientBrush(Bounds,LibraryAppearance.Surface,LibraryAppearance.Background,90f))
        using(var border=new Pen(Color.FromArgb(145,LibraryAppearance.Tint))) {g.FillPath(fill,panel);g.DrawPath(border,panel);}
        TextRenderer.DrawText(g,"Find games",heading,new Point(Bounds.Left+24,Bounds.Top+15),LibraryAppearance.Text);
        TextRenderer.DrawText(g,Status,owner.Font,new Rectangle(Bounds.Left+25,Bounds.Top+57,Bounds.Width-50,27),
            LibraryAppearance.Tint,TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        for(int i=0;i<Rows && i+page*Rows<results.Length;i++) {
            int index=i+page*Rows;var row=Row(i);
            DrawPill(g,row,index==focus);
            TextRenderer.DrawText(g,chosen.Contains(index)?"\u2713":"\u25a1",owner.Font,new Point(row.Left+12,row.Top+10),LibraryAppearance.Accent);
            TextRenderer.DrawText(g,results[index].Name,owner.Font,new Rectangle(row.Left+39,row.Top+2,row.Width-48,21),
                LibraryAppearance.Text,TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g,results[index].Target,detail,new Rectangle(row.Left+39,row.Top+22,row.Width-48,16),
                LibraryAppearance.Tint,TextFormatFlags.SingleLine|TextFormatFlags.PathEllipsis);
        }
        DrawButton(g,CloseButton(),Searching?"Cancel":"Close",true);
        if (!Searching && results.Length>0) {
            DrawButton(g,AddButton(),"Add selected ("+chosen.Count+")",chosen.Count>0);
            DrawButton(g,PrevButton(),"\u2039",page>0);
            DrawButton(g,NextButton(),"\u203a",(page+1)*Rows<results.Length);
            TextRenderer.DrawText(g,"\u00d7 Toggle   Options Add   \u25cb Close",detail,new Point(Bounds.Left+134,Bounds.Bottom-40),LibraryAppearance.Tint);
        }
        g.Restore(state);
    }
    void DrawButton(Graphics g,Rectangle area,string label,bool enabled) {
        DrawPill(g,area,enabled);
        TextRenderer.DrawText(g,label,owner.Font,area,enabled?LibraryAppearance.Text:Color.Gray,
            TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
    }
    static void DrawPill(Graphics g,Rectangle area,bool active) {
        using(var path=LibraryWindow.Rounded(area,11))
        using(var fill=new SolidBrush(Color.FromArgb(active?63:23,LibraryAppearance.Tint)))
        using(var edge=new Pen(Color.FromArgb(active?140:51,LibraryAppearance.Tint))) {g.FillPath(fill,path);g.DrawPath(edge,path);}
    }
    public void Dispose() {heading.Dispose();detail.Dispose();}
}
