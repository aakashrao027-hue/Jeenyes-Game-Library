using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

sealed class LibraryAtmosphere : IDisposable {
    const int Count = 150, TrailCount = 18;
    readonly PointF[] gather = new PointF[Count], logo = new PointF[Count], burst = new PointF[Count];
    readonly PointF[] ball = new PointF[Count], current = new PointF[Count];
    readonly PointF[] trail = new PointF[TrailCount];
    readonly double[] ages = new double[TrailCount];
    readonly Bitmap orbTexture = new Bitmap(44, 44, PixelFormat.Format32bppPArgb);
    readonly Bitmap glow = new Bitmap(72, 72, PixelFormat.Format32bppPArgb);
    readonly SolidBrush[] ink = {
        new SolidBrush(Color.FromArgb(148, LibraryAppearance.Accent)),
        new SolidBrush(Color.FromArgb(209, LibraryAppearance.Tint)),
        new SolidBrush(Color.FromArgb(248, LibraryAppearance.Text))
    };
    readonly SolidBrush[] tails = new SolidBrush[12];
    readonly Stopwatch clock = Stopwatch.StartNew();
    PointF pointer, lastTrail, paintAnchor;
    Rectangle previousTarget;
    bool morphing;
    int trailIndex;
    bool initialized, settled;
    double lastPaint;
    float glowAmount = 1f;
    public PointF Pointer { get { return pointer; } }

    public LibraryAtmosphere() {
        var random = new Random(472);
        using (var mark = JeenyesIntro.CreateMark()) {
            var bounds = mark.GetBounds();
            for (int i = 0; i < Count; i++) {
                float x, y;
                do {
                    x = bounds.Left + (float)random.NextDouble() * bounds.Width;
                    y = bounds.Top + (float)random.NextDouble() * bounds.Height;
                } while (!mark.IsVisible(x, y));
                logo[i] = new PointF(x-bounds.Left-bounds.Width/2, y-bounds.Top-bounds.Height/2);
                double angle = i * 2.39996323;
                float radial = (float)Math.Sqrt((i+.5)/Count);
                ball[i] = Polar(angle, radial);
                gather[i] = Polar(angle, .22f + .69f * (float)random.NextDouble());
                burst[i] = Polar(angle+.49, .43f + .57f * (float)random.NextDouble());
            }
        }
        using (var canvas = Graphics.FromImage(orbTexture)) {
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i=0;i<Count;i++) {
                float size = i%8==0 ? 3.9f : 2.3f;
                canvas.FillEllipse(ink[i%ink.Length],22+ball[i].X*16.5f-size/2,22+ball[i].Y*16.5f-size/2,size,size);
            }
        }
        for (int i = 0; i < tails.Length; i++) tails[i] = new SolidBrush(Color.FromArgb(14+i*15, LibraryAppearance.Accent));
        using (var graphics = Graphics.FromImage(glow))
        using (var shape = new GraphicsPath()) {
            shape.AddEllipse(0,0,glow.Width,glow.Height);
            using (var brush = new PathGradientBrush(shape)) {
                brush.CenterColor = Color.FromArgb(152, LibraryAppearance.Accent);
                brush.SurroundColors = new[] { Color.FromArgb(0, 47, 146, 136) };
                graphics.FillPath(brush, shape);
            }
        }
    }

    static PointF Polar(double angle, float r) { return new PointF((float)Math.Cos(angle)*r,(float)Math.Sin(angle)*r); }
    static PointF Clamp(PointF p, Rectangle area) {
        return new PointF(Math.Max(0,Math.Min(area.Width-1,p.X)),Math.Max(0,Math.Min(area.Height-1,p.Y)));
    }
    static PointF Mix(PointF a, PointF b, float t) { return new PointF(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t); }

    public void Reset(Rectangle area, PointF landing) {
        pointer = lastTrail = paintAnchor = Clamp(landing,area);
        previousTarget=Rectangle.Empty;
        morphing=false;
        Array.Clear(ages,0,ages.Length);
        trailIndex = 0;
        initialized = true;
        settled = false;
        lastPaint = 0;
        glowAmount = 1f;
    }
    public void Move(Rectangle area, PointF location) {
        if (!initialized) Reset(area,location);
        var next = Clamp(location,area);
        float dx = next.X-lastTrail.X, dy = next.Y-lastTrail.Y;
        if (LibraryAppearance.MotionIndex!=2 && dx*dx+dy*dy >= 16) {
            int steps = Math.Min(4,1+(int)(Math.Sqrt(dx*dx+dy*dy)/20));
            double time = clock.Elapsed.TotalSeconds;
            for (int i=0;i<steps;i++) {
                trail[trailIndex] = Mix(lastTrail,next,(float)i/steps);
                ages[trailIndex] = time - (steps-1-i)*.005;
                trailIndex = (trailIndex+1)%TrailCount;
            }
            lastTrail = next;
        }
        pointer = next;
    }

    public Rectangle DamageBounds(Rectangle target) {
        if (!initialized) return Rectangle.Empty;
        var zone = new Rectangle((int)pointer.X-40,(int)pointer.Y-40,81,81);
        double now=clock.Elapsed.TotalSeconds;
        for (int i=0;i<TrailCount;i++) {
            if (ages[i]<=0 || now-ages[i]>=.28) continue;
            zone=Rectangle.Union(zone,new Rectangle((int)trail[i].X-10,(int)trail[i].Y-10,21,21));
        }
        bool targetChanged=target!=previousTarget;
        if (!target.IsEmpty) {
            target.Inflate(12,12);
            zone=Rectangle.Union(zone,target);
        }
        if (morphing || targetChanged) {
            for (int i=0;i<Count;i++)
                zone=Rectangle.Union(zone,new Rectangle((int)current[i].X-6,(int)current[i].Y-6,13,13));
        }
        return zone;
    }

    static PointF Ring(Rectangle box, float fraction) {
        float r = Math.Min(16f,Math.Min(box.Width,box.Height)/3f);
        float w = box.Width-2*r, h = box.Height-2*r, arc = r*1.5707963f;
        float d = fraction*(2*w+2*h+4*arc);
        if (d<w) return new PointF(box.Left+r+d,box.Top);
        d-=w;
        if (d<arc) return Corner(box.Right-r,box.Top+r,r,d,-1.5707963f);
        d-=arc;
        if (d<h) return new PointF(box.Right,box.Top+r+d);
        d-=h;
        if (d<arc) return Corner(box.Right-r,box.Bottom-r,r,d,0);
        d-=arc;
        if (d<w) return new PointF(box.Right-r-d,box.Bottom);
        d-=w;
        if (d<arc) return Corner(box.Left+r,box.Bottom-r,r,d,1.5707963f);
        d-=arc;
        if (d<h) return new PointF(box.Left,box.Bottom-r-d);
        return Corner(box.Left+r,box.Top+r,r,d-h,3.1415926f);
    }
    static PointF Corner(float x,float y,float r,float d,float start) {
        var p=Polar(start+d/r,r);
        return new PointF(x+p.X,y+p.Y);
    }

    public void Paint(Graphics g, Rectangle area, double introTime, Rectangle target) {
        if (!initialized) Reset(area,new PointF(area.Width*.51f,area.Height*.50f));
        bool opening = introTime >= 0;
        double now = clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(.06,lastPaint == 0 ? .016 : now-lastPaint);
        lastPaint = now;
        float relax = LibraryAppearance.MotionIndex==2 ? 1f : 1f-(float)Math.Exp(-dt*(LibraryAppearance.MotionIndex==1 ? 36 : 19));
        var hub = new PointF(area.Width*.5f,area.Height*.455f);
        float scale = Math.Max(.72f,Math.Min(2.15f,area.Width/1430f));
        bool attached = !target.IsEmpty;
        Rectangle layoutTarget=target;
        if (!opening && layoutTarget!=previousTarget) morphing=true;
        if (attached) target.Inflate(4,4);
        if (!opening) {
            for (int i=0;i<TrailCount;i++) {
                double age=now-ages[i];
                if (ages[i]<=0 || age>=.24) continue;
                float t=(float)(1-age/.24), size=3.1f+5.8f*t;
                var point=trail[i];
                var brush=tails[(int)(t*(tails.Length-1))];
                g.FillEllipse(brush,point.X-size/2,point.Y-size/2,size,size);
                g.FillEllipse(brush,point.X+(i%2==0?4:-4),point.Y+4,size*.55f,size*.55f);
            }
        }
        glowAmount += ((attached ? 0f : 1f) - glowAmount) * relax;
        if (glowAmount>.025f && (!opening || introTime>=1460)) {
            float radius = opening ? 10+25*JeenyesIntro.Progress(introTime,1460,430) : 35;
            if (glowAmount>.97f && (!opening || introTime>=1840))
                g.DrawImageUnscaled(glow,(int)pointer.X-36,(int)pointer.Y-36);
            else using (var tint = new ImageAttributes()) {
                tint.SetColorMatrix(new ColorMatrix { Matrix33 = glowAmount });
                var bounds = Rectangle.Round(new RectangleF(pointer.X-radius,pointer.Y-radius,2*radius,2*radius));
                g.DrawImage(glow,bounds,0,0,glow.Width,glow.Height,GraphicsUnit.Pixel,tint);
            }
        }

        if (!opening && !attached && !morphing) {
            g.DrawImageUnscaled(orbTexture,(int)pointer.X-22,(int)pointer.Y-22);
            for (int i=0;i<Count;i++) current[i]=new PointF(pointer.X+ball[i].X*16.5f,pointer.Y+ball[i].Y*16.5f);
            paintAnchor=pointer;
            settled=true;
            return;
        }

        float anchorX = !opening && !attached && previousTarget.IsEmpty ? pointer.X-paintAnchor.X : 0;
        float anchorY = !opening && !attached && previousTarget.IsEmpty ? pointer.Y-paintAnchor.Y : 0;
        bool inMotion=false;
        for (int i=0;i<Count;i++) {
            var orb=new PointF(pointer.X+ball[i].X*16.5f,pointer.Y+ball[i].Y*16.5f);
            if (opening) {
                var mark=new PointF(hub.X+logo[i].X*scale,hub.Y+logo[i].Y*scale);
                var outside=new PointF(hub.X+gather[i].X*area.Width*.58f,hub.Y+gather[i].Y*area.Height*.56f);
                var scatter=new PointF(hub.X+burst[i].X*area.Width*.45f,hub.Y+burst[i].Y*area.Height*.46f);
                float delay=i%13*9;
                var pos=Mix(outside,mark,JeenyesIntro.Ease(JeenyesIntro.Progress(introTime,55+delay,660-delay)));
                if (introTime>=810) pos=Mix(mark,scatter,JeenyesIntro.Ease(JeenyesIntro.Progress(introTime,810,395)));
                if (introTime>=1160) {
                    var release=Mix(mark,scatter,JeenyesIntro.Ease(JeenyesIntro.Progress(1160,810,395)));
                    pos=Mix(release,orb,JeenyesIntro.Ease(JeenyesIntro.Progress(introTime,1160,725)));
                }
                current[i]=pos;
            } else {
                Rectangle band=target;
                if (attached && i%3==0) band.Inflate(3,3);
                PointF aim=attached ? Ring(band,(float)i/Count) : orb;
                if (!settled) current[i]=orb;
                current[i]=Mix(new PointF(current[i].X+anchorX,current[i].Y+anchorY),aim,relax);
                if (Math.Abs(current[i].X-aim.X)+Math.Abs(current[i].Y-aim.Y) > .65f) inMotion=true;
            }
            var p=current[i];
            bool formed = opening && introTime>=500 && introTime<870;
            float size=formed ? (i%7==0?6.2f:4.3f)
                : opening && introTime<1430 ? (i%7==0?5.1f:3.2f)
                : attached ? (i%6==0?4.8f:3.15f) : (i%8==0?3.9f:2.3f);
            g.FillEllipse(ink[formed && i%3!=0 ? 2 : i%ink.Length],p.X-size/2,p.Y-size/2,size,size);
        }
        settled=true;
        previousTarget=layoutTarget;
        paintAnchor=pointer;
        morphing=inMotion;
    }

    public void Dispose() {
        glow.Dispose();
        orbTexture.Dispose();
        foreach (var brush in ink) brush.Dispose();
        foreach (var brush in tails) brush.Dispose();
    }
}
