using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public static class LibraryAppearance {
    public static readonly string[] Accents = { "Mint", "Sky", "Lavender", "Rose", "Amber", "Ivory" };
    public static readonly string[] Backgrounds = { "Deep sea", "Midnight", "Plum", "Graphite", "Espresso" };
    public static readonly string[] Transitions = { "Dissolve", "Fade through dark", "Cut" };
    public static readonly string[] Speeds = { "Fast", "Standard", "Slow" };
    public static readonly string[] Motions = { "Full", "Reduced", "Off" };
    public static readonly string[] StartupModes = { "Animated", "Instant" };
    static readonly Color[] AccentColors = { Color.FromArgb(153,250,216), Color.FromArgb(135,210,255),
        Color.FromArgb(197,173,255), Color.FromArgb(255,151,194), Color.FromArgb(255,199,114), Color.FromArgb(237,229,205) };
    static readonly Color[] BackgroundColors = { Color.FromArgb(8,18,23), Color.FromArgb(10,16,35),
        Color.FromArgb(28,14,34), Color.FromArgb(19,20,24), Color.FromArgb(31,20,15) };
    public static int AccentIndex, BackgroundIndex, TransitionIndex, SpeedIndex=1, MotionIndex, StartupIndex;
    public static int FadeMilliseconds { get { return SpeedIndex==0 ? 250 : SpeedIndex==2 ? 740 : 480; } }
    public static Color Accent { get { return AccentColors[AccentIndex]; } }
    public static Color Background { get { return BackgroundColors[BackgroundIndex]; } }
    public static Color Tint { get { return Mix(Accent,Color.White,.51f); } }
    public static Color Text { get { return Mix(Accent,Color.White,.87f); } }
    public static Color Input { get { return Mix(Background,Accent,.11f); } }
    public static Color Surface { get { return Mix(Background,Accent,.20f); } }
    public static Color Mix(Color from, Color to, float t) {
        return Color.FromArgb((int)(from.R+(to.R-from.R)*t), (int)(from.G+(to.G-from.G)*t), (int)(from.B+(to.B-from.B)*t));
    }

    public static void Set(string key,int value) {
        switch(key) {
            case "Accent": AccentIndex=Limit(value,Accents); break;
            case "Background": BackgroundIndex=Limit(value,Backgrounds); break;
            case "Artwork": TransitionIndex=Limit(value,Transitions); break;
            case "Speed": SpeedIndex=Limit(value,Speeds); break;
            case "Motion": MotionIndex=Limit(value,Motions); break;
            case "Startup": StartupIndex=Limit(value,StartupModes); break;
        }
    }
    static int Limit(int value,string[] options) { return Math.Max(0,Math.Min(options.Length-1,value)); }
}

public sealed class GlassSettings {
    static readonly string[] Keys={"Accent","Background","Artwork","Speed","Motion","Startup"};
    static readonly string[] Labels={"Accent color","Background color","Artwork transition","Transition speed","Interface motion","Startup"};
    static readonly string[][] Options={LibraryAppearance.Accents,LibraryAppearance.Backgrounds,
        LibraryAppearance.Transitions,LibraryAppearance.Speeds,LibraryAppearance.Motions,LibraryAppearance.StartupModes};
    readonly Control owner;
    readonly int[] values=new int[Keys.Length];
    readonly Font titleFont = new Font("Segoe UI Variable Display Light",22);
    int active;
    public bool IsOpen { get; private set; }
    public Rectangle Bounds { get; private set; }
    public string ChangedKey { get; private set; }
    public event EventHandler Changed;
    public GlassSettings(Control owner) { this.owner=owner; }

    public void Open() {
        values[0]=LibraryAppearance.AccentIndex; values[1]=LibraryAppearance.BackgroundIndex;
        values[2]=LibraryAppearance.TransitionIndex; values[3]=LibraryAppearance.SpeedIndex;
        values[4]=LibraryAppearance.MotionIndex; values[5]=LibraryAppearance.StartupIndex;
        active=0;
        int width=Math.Min(585,owner.ClientSize.Width-36),height=385;
        Bounds=new Rectangle((owner.ClientSize.Width-width)/2,(owner.ClientSize.Height-height)/2,width,height);
        IsOpen=true;
        owner.Invalidate();
    }
    public void Close() { IsOpen=false; owner.Invalidate(); }
    Rectangle Row(int index) { return new Rectangle(Bounds.Left+22,Bounds.Top+76+index*44,Bounds.Width-44,39); }
    Rectangle Done() { return new Rectangle(Bounds.Right-119,Bounds.Bottom-42,95,29); }
    public Rectangle TargetAt(Point point) {
        for (int i=0;i<Keys.Length;i++) if (Row(i).Contains(point)) return Row(i);
        return Done().Contains(point) ? Done() : Rectangle.Empty;
    }
    public void Move(int delta) { active=(active+delta+Keys.Length+1)%(Keys.Length+1); owner.Invalidate(Bounds); }
    public void Change(int delta) {
        if (active>=Keys.Length) return;
        int count=Options[active].Length;
        values[active]=(values[active]+delta+count)%count;
        ChangedKey=Keys[active];
        LibraryAppearance.Set(ChangedKey,values[active]);
        if (Changed!=null) Changed(this,EventArgs.Empty);
        owner.Invalidate();
    }
    public void Confirm() { if (active==Keys.Length) Close(); else Change(1); }
    public void Click(Point point) {
        if (Done().Contains(point)) { Close(); return; }
        for (int i=0;i<Keys.Length;i++) {
            var row=Row(i);
            if (!row.Contains(point)) continue;
            active=i;
            Change(point.X>=row.Right-170 && point.X<row.Right-126 ? -1 : 1);
            return;
        }
        if (!Bounds.Contains(point)) Close();
    }
    internal void Paint(Graphics g) {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using (var shade=new SolidBrush(Color.FromArgb(130,LibraryAppearance.Background))) g.FillRectangle(shade,owner.ClientRectangle);
        using (var path=LibraryWindow.Rounded(Bounds,25))
        using (var fill=new LinearGradientBrush(Bounds,Color.FromArgb(247,LibraryAppearance.Surface),Color.FromArgb(251,LibraryAppearance.Background),90f))
        using (var edge=new Pen(Color.FromArgb(145,LibraryAppearance.Tint))) {
            g.FillPath(fill,path);
            g.DrawPath(edge,path);
        }
        TextRenderer.DrawText(g,"Settings",titleFont,new Point(Bounds.Left+26,Bounds.Top+20),LibraryAppearance.Text);
        for (int i=0;i<Keys.Length;i++) {
            var row=Row(i);
            PaintRow(g,row,i==active);
            TextRenderer.DrawText(g,Labels[i],owner.Font,new Rectangle(row.Left+13,row.Top,row.Width-155,row.Height),
                LibraryAppearance.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            var value=new Rectangle(row.Right-189,row.Top,171,row.Height);
            TextRenderer.DrawText(g,"‹    "+Options[i][values[i]]+"    ›",owner.Font,value,LibraryAppearance.Tint,
                TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
        }
        var done=Done();
        PaintRow(g,done,active==Keys.Length);
        TextRenderer.DrawText(g,"Done",owner.Font,done,LibraryAppearance.Text,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
        g.Restore(state);
    }
    static void PaintRow(Graphics g,Rectangle row,bool active) {
        using (var path=LibraryWindow.Rounded(row,13))
        using (var fill=new SolidBrush(Color.FromArgb(active?60:27,LibraryAppearance.Tint)))
        using (var edge=new Pen(Color.FromArgb(active?155:55,LibraryAppearance.Tint))) {
            g.FillPath(fill,path);g.DrawPath(edge,path);
        }
    }
    public void Dispose() { titleFont.Dispose(); }
}
