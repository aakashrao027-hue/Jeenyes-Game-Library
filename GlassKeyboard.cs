using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public sealed class GlassKeyboard {
    static readonly string[][] Rows = {
        new[] {"1","2","3","4","5","6","7","8","9","0"},
        new[] {"Q","W","E","R","T","Y","U","I","O","P"},
        new[] {"A","S","D","F","G","H","J","K","L","'"},
        new[] {"Z","X","C","V","B","N","M","-",".","Delete"},
        new[] {"Clear","Space","Search"}
    };
    readonly Control owner;
    readonly TextBox input;
    readonly Font title = new Font("Segoe UI Variable Display Light",21);
    int row, column;
    public bool IsOpen { get; private set; }
    public Rectangle Bounds { get; private set; }
    public event EventHandler Submitted;
    public event EventHandler Dismissed;
    public event EventHandler KeyActivated;
    public GlassKeyboard(Control owner,TextBox input) { this.owner=owner;this.input=input; }

    public void Open() {
        int width=Math.Min(700,owner.ClientSize.Width-38), height=435;
        Bounds=new Rectangle((owner.ClientSize.Width-width)/2,Math.Max(6,(owner.ClientSize.Height-height)/2),width,height);
        row=1; column=0;
        IsOpen=true;
        input.SetBounds(Bounds.Left+42,Bounds.Top+75,Bounds.Width-84,28);
        input.Visible=true;
        input.BringToFront();
        input.Focus();
        input.SelectAll();
        owner.Invalidate();
    }
    public void Close(bool submit) {
        if (!IsOpen) return;
        IsOpen=false; input.Visible=false;
        if (submit && Submitted!=null) Submitted(this,EventArgs.Empty);
        if (!submit && Dismissed!=null) Dismissed(this,EventArgs.Empty);
        owner.Invalidate();
    }
    public void Move(int x,int y) {
        row=(row+y+Rows.Length)%Rows.Length;
        int width=Rows[row].Length;
        column=(Math.Min(column,width-1)+x+width)%width;
        owner.Invalidate(Bounds);
    }
    Rectangle Key(int r,int c) {
        int gap=6, width=Bounds.Width-48, top=Bounds.Top+124+r*49;
        int start=Bounds.Left+24;
        if (r==4) {
            int edge=width/5;
            if (c==0) return new Rectangle(start,top,edge-gap,43);
            if (c==1) return new Rectangle(start+edge,top,width-2*edge-gap,43);
            return new Rectangle(start+width-edge,top,edge,43);
        }
        int step=width/10;
        return new Rectangle(start+c*step,top,step-gap,43);
    }
    public Rectangle TargetAt(Point point) {
        for (int r=0;r<Rows.Length;r++) for (int c=0;c<Rows[r].Length;c++) {
            Rectangle key=Key(r,c);
            if (key.Contains(point)) return key;
        }
        return Rectangle.Empty;
    }
    public void PointAt(Point location) {
        for (int r=0;r<Rows.Length;r++) for (int c=0;c<Rows[r].Length;c++) {
            if (!Key(r,c).Contains(location)) continue;
            if (row!=r || column!=c) { row=r;column=c;owner.Invalidate(Bounds); }
            return;
        }
    }
    public void Click(Point location) {
        for (int r=0;r<Rows.Length;r++) for (int c=0;c<Rows[r].Length;c++) {
            if (!Key(r,c).Contains(location)) continue;
            row=r;column=c;Press();return;
        }
        if (!Bounds.Contains(location)) Close(false);
    }
    public void Delete() {
        if (input.SelectionLength>0) input.SelectedText="";
        else if (input.SelectionStart>0) {
            int offset=input.SelectionStart-1;
            input.Text=input.Text.Remove(offset,1);
            input.SelectionStart=offset;
        }
        if (KeyActivated!=null) KeyActivated(this,EventArgs.Empty);
    }
    public void Press() {
        string value=Rows[row][column];
        switch(value) {
            case "Search": Close(true); return;
            case "Delete": Delete(); break;
            case "Clear": input.Clear(); break;
            case "Space": input.SelectedText=" "; break;
            default: input.SelectedText=value.ToLowerInvariant(); break;
        }
        if (value!="Delete" && KeyActivated!=null) KeyActivated(this,EventArgs.Empty);
        owner.Invalidate(Bounds);
    }
    internal void Paint(Graphics g) {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using (var shade=new SolidBrush(Color.FromArgb(145,LibraryAppearance.Background))) g.FillRectangle(shade,owner.ClientRectangle);
        using (var panel=LibraryWindow.Rounded(Bounds,25))
        using (var wash=new LinearGradientBrush(Bounds,LibraryAppearance.Surface,LibraryAppearance.Background,90f))
        using (var edge=new Pen(Color.FromArgb(145,LibraryAppearance.Tint))) { g.FillPath(wash,panel);g.DrawPath(edge,panel); }
        TextRenderer.DrawText(g,"Search games",title,new Point(Bounds.Left+26,Bounds.Top+17),LibraryAppearance.Text);
        var field=new Rectangle(Bounds.Left+24,Bounds.Top+61,Bounds.Width-48,45);
        using (var panel=LibraryWindow.Rounded(field,16))
        using (var wash=new SolidBrush(LibraryAppearance.Input))
        using (var edge=new Pen(Color.FromArgb(140,LibraryAppearance.Tint))) { g.FillPath(wash,panel);g.DrawPath(edge,panel); }
        for (int r=0;r<Rows.Length;r++) for (int c=0;c<Rows[r].Length;c++) {
            var key=Key(r,c);
            bool selected=r==row && c==column;
            using (var path=LibraryWindow.Rounded(key,11))
            using (var fill=new SolidBrush(Color.FromArgb(selected?100:30,LibraryAppearance.Tint)))
            using (var edge=new Pen(Color.FromArgb(selected?225:55,LibraryAppearance.Accent))) {
                g.FillPath(fill,path);g.DrawPath(edge,path);
            }
            TextRenderer.DrawText(g,Rows[r][c],owner.Font,key,LibraryAppearance.Text,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        }
        TextRenderer.DrawText(g,"D-pad  Move     \u00d7  Type     \u25a1  Delete     \u25cb  Close     Options  Search",owner.Font,
            new Point(Bounds.Left+24,Bounds.Bottom-33),LibraryAppearance.Tint);
        g.Restore(state);
    }
    public void Dispose() { title.Dispose(); }
}
