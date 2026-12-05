using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class LibraryWindow : Form {
    public event KeyEventHandler LibraryKey;
    int fadeDuration = 480;
    ArtworkSurface darkFade;
    System.Threading.Timer animation;
    int framePending;
    double nextFrameAt;
    readonly Stopwatch clock = new Stopwatch();
    bool preciseTimer;
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
    ArtworkSurface frame, incoming, outgoing;
    int paintedFrames, frameNumber, lastPaintedFrame = -1;
    public int LastDissolveFrames { get; private set; }
    public double LastDissolveFps { get; private set; }
    string heroPath;
    Control[] chrome = new Control[0];

    public GlassSourceMenu Sources { get; set; }
    public GlassSettings Settings { get; set; }
    public GlassKeyboard SearchKeyboard { get; set; }
    public GlassGameFinder GameFinder { get; set; }
    Bitmap jumpingCover;
    Rectangle jumpFrom;
    readonly Stopwatch jumpClock= new Stopwatch();
    public bool TileJumpActive { get { return jumpingCover!=null; } }

    public void JumpGame(LibraryRail rail,int index,int clickX) {
        if (LibraryAppearance.MotionIndex==2) return;
        var from=rail.TileAt(index,clickX);
        if (from.IsEmpty) return;
        var cover=rail.Snapshot(index);
        if (cover==null) return;
        if (jumpingCover!=null) jumpingCover.Dispose();
        jumpingCover=cover;
        jumpFrom=from;
        jumpClock.Restart();
        Invalidate();
    }

    void PaintJump(Graphics g) {
        if (jumpingCover==null) return;
        float motion=LibraryAppearance.MotionIndex==1 ? .38f : 1f;
        float t=Math.Min(1f,(float)jumpClock.Elapsed.TotalMilliseconds/(motion<1 ? 210f : 410f));
        float progress=JeenyesIntro.Ease(t);
        float scale=1+progress*1.55f*motion;
        float width=jumpFrom.Width*scale,height=jumpFrom.Height*scale;
        float x=jumpFrom.Left+jumpFrom.Width/2f + (ClientSize.Width*.5f-jumpFrom.Left-jumpFrom.Width/2f)*progress*.66f*motion;
        float y=jumpFrom.Top+jumpFrom.Height/2f + (ClientSize.Height*.36f-jumpFrom.Top-jumpFrom.Height/2f)*progress*.67f*motion
            - (float)Math.Sin(Math.PI*t)*54*motion;
        var area=Rectangle.Round(new RectangleF(x-width/2,y-height/2,width,height));
        using (var alpha=new ImageAttributes()) {
            float fade=1-JeenyesIntro.Ease(JeenyesIntro.Progress(t,.22,.78));
            alpha.SetColorMatrix(new ColorMatrix { Matrix33=fade });
            g.DrawImage(jumpingCover,area,0,0,jumpingCover.Width,jumpingCover.Height,GraphicsUnit.Pixel,alpha);
        }
    }

    void UpdateJump() {
        if (jumpingCover==null) return;
        if (jumpClock.ElapsedMilliseconds >= (LibraryAppearance.MotionIndex==1 ? 210 : 410)) {
            jumpingCover.Dispose();
            jumpingCover=null;
            jumpClock.Reset();
        }
        Invalidate();
    }
    JeenyesIntro intro;
    LibraryAtmosphere particles = new LibraryAtmosphere();
    bool foreground;
    readonly Stopwatch introClock = new Stopwatch();
    double introFrameTime;
    double previousIntroPaint, handoffFirstPaint, handoffLastPaint;
    int handoffPaints;
    public double StartupHandoffFps { get; private set; }
    public bool StartupActive { get { return intro != null; } }

    Rectangle magnet, previousCursorDamage;
    PointF stickVelocity;
    readonly Stopwatch pointerClock = Stopwatch.StartNew();
    double previousPointerTick, nextCursorFrame;
    public bool ParticleAttached { get { return !magnet.IsEmpty; } }
    public PointF ParticlePosition { get { return particles.Pointer; } }

    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr cursor);

    protected override void WndProc(ref Message message) {
        if (message.Msg == 0x20 && (message.LParam.ToInt64() & 0xFFFF) == 1) {
            SetCursor(IntPtr.Zero);
            message.Result = new IntPtr(1);
            return;
        }
        base.WndProc(ref message);
    }

    public void ApplyPalette() {
        var cursor=particles.Pointer;
        particles.Dispose();
        particles=new LibraryAtmosphere();
        particles.Reset(ClientRectangle,cursor);
        foreach (var control in chrome) {
            var rail=control as LibraryRail;
            if (rail!=null) rail.InvalidateAppearance();
            var hint=control as ControllerHintLabel;
            if (hint!=null) hint.ClearGlyphs();
        }
        if (frame!=null) OnSizeChanged(EventArgs.Empty);
        Invalidate();
    }

    public void SetControllerPointer(short x, short y) {
        float vx=x/32768f, vy=y/32768f;
        double length=Math.Sqrt(vx*vx+vy*vy);
        if (length<=.22) { stickVelocity=PointF.Empty; return; }
        double speed=Math.Min(1,(length-.22)/.78);
        float pixels=(float)((.18*speed+.82*speed*speed)*ClientSize.Width*.55/length);
        stickVelocity=new PointF(vx*pixels,vy*pixels);
    }

    public void SetParticlePointer(float x, float y) {
        MovePointer(new PointF(x,y));
        ResolveMagnet();
        RepaintCursor();
    }

    void RepaintCursor() {
        var damage=particles.DamageBounds(magnet);
        Rectangle redraw=previousCursorDamage.IsEmpty ? damage : damage.IsEmpty ? previousCursorDamage : Rectangle.Union(previousCursorDamage,damage);
        previousCursorDamage=damage;
        if (!redraw.IsEmpty) Invalidate(Rectangle.Intersect(ClientRectangle,redraw));
    }

    void MovePointer(PointF location) {
        particles.Move(ClientRectangle,location);
        if (SearchKeyboard!=null && SearchKeyboard.IsOpen) SearchKeyboard.PointAt(Point.Round(particles.Pointer));
        if (Sources!=null && Sources.IsOpen) {
            var point=Point.Round(particles.Pointer);
            if (Sources.Bounds.Contains(point)) Sources.PointAt(point);
        }
    }

    void UpdatePointer() {
        double now=pointerClock.Elapsed.TotalSeconds;
        float delta=(float)Math.Min(.05,now-previousPointerTick);
        previousPointerTick=now;
        if (foreground && !StartupActive && !stickVelocity.IsEmpty) {
            var point=particles.Pointer;
            MovePointer(new PointF(point.X+stickVelocity.X*delta,point.Y+stickVelocity.Y*delta));
        }
        if (!StartupActive) ResolveMagnet();
    }

    static int DistanceSquared(Rectangle rect, Point point) {
        int dx=Math.Max(rect.Left-point.X,Math.Max(0,point.X-rect.Right));
        int dy=Math.Max(rect.Top-point.Y,Math.Max(0,point.Y-rect.Bottom));
        return dx*dx+dy*dy;
    }

    void ResolveMagnet() {
        var pointer=Point.Round(particles.Pointer);
        Rectangle nearest=Rectangle.Empty;
        int best=17*17;
        if (GameFinder!=null && GameFinder.IsOpen) {
            nearest=GameFinder.TargetAt(pointer);
        } else if (SearchKeyboard!=null && SearchKeyboard.IsOpen) {
            nearest=SearchKeyboard.TargetAt(pointer);
        } else if (Settings!=null && Settings.IsOpen) {
            nearest=Settings.TargetAt(pointer);
        } else if (Sources!=null && Sources.IsOpen) {
            nearest=Sources.TargetAt(pointer);

        } else {
            foreach (var control in chrome) {
                if (!control.Enabled) continue;
                var button=control as GlassButton;
                var rail=control as LibraryRail;
                Rectangle candidate=button!=null ? control.Bounds : rail!=null ? rail.TargetAt(pointer) : Rectangle.Empty;
                if (candidate.IsEmpty) continue;
                int distance=DistanceSquared(candidate,pointer);
                if (distance<best) { best=distance; nearest=candidate; }
            }
        }
        magnet=nearest;
    }

    public bool ActivateParticleTarget() {
        if (StartupActive || magnet.IsEmpty) return false;
        var middle=new Point(magnet.Left+magnet.Width/2,magnet.Top+magnet.Height/2);
        DispatchClick(middle);
        return true;
    }

    protected override void OnActivated(EventArgs args) {
        base.OnActivated(args);
        foreground = true;
        if (!StartupActive && incoming == null && animation != null) animation.Change(0, 8);
    }

    protected override void OnDeactivate(EventArgs args) {
        base.OnDeactivate(args);
        foreground = false;
        stickVelocity = PointF.Empty;
        if (!StartupActive && incoming == null && animation != null) animation.Change(-1, -1);
    }

    public void PrepareStartup() {
        if (intro == null) intro = new JeenyesIntro();
        Invalidate();
    }

    public void StartStartup() {
        if (incoming != null) {
            frame.Dispose();
            outgoing.Dispose();
            frame = incoming;
            outgoing = incoming = null;
        }
        PrepareStartup();
        foreach (var control in chrome) {
            var rail = control as LibraryRail;
            if (rail != null) rail.WarmArtwork();
        }
        introFrameTime = 0;
        var landing=PointToClient(MousePosition);
        if (!ClientRectangle.Contains(landing)) landing=new Point(ClientSize.Width/2,ClientSize.Height/2);
        particles.Reset(ClientRectangle,landing);
        magnet=Rectangle.Empty;
        previousIntroPaint = -1;
        handoffFirstPaint = handoffLastPaint = 0;
        handoffPaints = 0;
        introClock.Restart();
        nextFrameAt = 0;
        if (!preciseTimer) preciseTimer = timeBeginPeriod(1) == 0;
        animation.Change(0, 3);
    }

    public void PreviewStartup(double milliseconds) {
        PrepareStartup();
        introFrameTime = milliseconds;
    }

    void FinishStartup() {
        StartupHandoffFps = handoffPaints > 1 ? (handoffPaints - 1) * 1000.0 / (handoffLastPaint - handoffFirstPaint) : 0;
        intro.Dispose();
        intro = null;
        introClock.Reset();
        StopAnimation();
        if (foreground) animation.Change(0, 8);
        Invalidate();
    }

    public void UseCanvas(Control[] controls) {
        chrome = controls;
        foreach (var control in chrome) {
            control.Visible = false;
            control.TextChanged += (sender, args) => Invalidate(control.Bounds);
            control.EnabledChanged += (sender, args) => Invalidate(control.Bounds);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        double elapsed = introFrameTime;
        if (StartupActive && introClock.IsRunning && elapsed != previousIntroPaint) {
            previousIntroPaint = elapsed;
            if (elapsed >= JeenyesIntro.RevealAt && elapsed < JeenyesIntro.ArrivalAt + 660) {
                double paintedAt = introClock.Elapsed.TotalMilliseconds;
                if (handoffPaints++ == 0) handoffFirstPaint = paintedAt;
                handoffLastPaint = paintedAt;
            }
        }
        if (!StartupActive) ResolveMagnet();
        if (intro == null || elapsed >= JeenyesIntro.ArrivalAt) {
            for (int i = 0; i < chrome.Length; i++) {
                var control = chrome[i];
                var bounds = control.Bounds;
                var rail = control as LibraryRail;
                if (intro != null && rail == null) {
                    int entrance = JeenyesIntro.ArrivalAt + 95 + i * 38;
                    if (elapsed < entrance) continue;
                    bounds.Offset(0, JeenyesIntro.Drop(elapsed, entrance, i > 6 ? 82 : 46));
                }
                if (!e.ClipRectangle.IntersectsWith(bounds)) continue;
                var state = e.Graphics.Save();
                var clip = bounds;
                if (intro != null && rail != null) { clip.Y = Math.Max(0, bounds.Y - 120); clip.Height = bounds.Bottom - clip.Y; }
                e.Graphics.SetClip(clip, CombineMode.Intersect);
                var label = control as LibraryLabel;
                var button = control as GlassButton;
                if (rail != null) {
                    if (intro == null) rail.PaintRail(e.Graphics, bounds.Left, bounds.Top);
                    else rail.PaintArrival(e.Graphics, bounds, elapsed);
                }
                if (label != null) label.PaintLabel(e.Graphics, bounds);
                if (button != null) button.PaintGlass(e.Graphics, bounds, control.Bounds == magnet);
                e.Graphics.Restore(state);
            }
        }
        PaintJump(e.Graphics);
        if (Sources != null && Sources.IsOpen) Sources.PaintMenu(e.Graphics);
        if (Settings != null && Settings.IsOpen) Settings.Paint(e.Graphics);
        if (SearchKeyboard != null && SearchKeyboard.IsOpen) SearchKeyboard.Paint(e.Graphics);
        if (GameFinder != null && GameFinder.IsOpen) GameFinder.Paint(e.Graphics);
        if (intro != null) intro.Paint(e.Graphics, ClientRectangle, elapsed);
        particles.Paint(e.Graphics, ClientRectangle, intro != null ? elapsed : -1, intro != null ? Rectangle.Empty : magnet);
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if (StartupActive) return;
        SetParticlePointer(e.X,e.Y);
    }

    protected override void OnMouseClick(MouseEventArgs e) {
        base.OnMouseClick(e);
        if (StartupActive || e.Button!=MouseButtons.Left) return;
        SetParticlePointer(e.X,e.Y);
        if (Settings!=null && Settings.IsOpen) { Settings.Click(e.Location); return; }
        if (!ActivateParticleTarget()) DispatchClick(e.Location);
    }

    void DispatchClick(Point location) {
        if (GameFinder!=null && GameFinder.IsOpen) { GameFinder.Click(location); return; }
        if (SearchKeyboard!=null && SearchKeyboard.IsOpen) { SearchKeyboard.Click(location); return; }
        if (Settings!=null && Settings.IsOpen) { Settings.Click(location); return; }
        if (Sources!=null && Sources.IsOpen) {
            if (Sources.Bounds.Contains(location)) Sources.Choose(location);
            else Sources.CloseMenu();
            return;
        }
        foreach (var control in chrome) {
            if (!control.Bounds.Contains(location) || !control.Enabled) continue;
            var button=control as GlassButton;
            if (button!=null) { button.ClickFromCanvas(); return; }
            var rail=control as LibraryRail;
            if (rail!=null) {
                rail.ClickFromCanvas(location.X-rail.Left,location.Y-rail.Top);
                return;
            }
        }
    }

    public LibraryWindow() {
        DoubleBuffered = true;
        ResizeRedraw = true;
        animation = new System.Threading.Timer(QueueFrame, null, -1, -1);
    }

    void QueueFrame(object state) {
        if (!IsHandleCreated || System.Threading.Interlocked.Exchange(ref framePending, 1) != 0) return;
        try {
            BeginInvoke((Action)delegate {
                try {
                    RenderFrame();

                } finally { System.Threading.Interlocked.Exchange(ref framePending, 0); }
            });
        } catch (InvalidOperationException) {
            System.Threading.Interlocked.Exchange(ref framePending, 0);
        }
    }

    public void SetHero(string path) {
        if (String.Equals(heroPath, path, StringComparison.OrdinalIgnoreCase) && frame != null) return;
        heroPath = path;
        if (ClientSize.Width < 1 || ClientSize.Height < 1) return;
        var next = BuildScene();
        if (frame == null || StartupActive || LibraryAppearance.TransitionIndex==2) {
            if (incoming!=null) { incoming.Dispose(); incoming=null; }
            if (outgoing!=null) { outgoing.Dispose(); outgoing=null; }
            if (darkFade!=null) { darkFade.Dispose(); darkFade=null; }
            if (!StartupActive) { StopAnimation(); if (foreground) animation.Change(0,8); }
            if (frame != null) frame.Dispose();
            frame = next;
        } else {
            if (darkFade!=null) { darkFade.Dispose(); darkFade=null; }
            if (outgoing != null) outgoing.Dispose();
            if (incoming != null) incoming.Dispose();
            // Keep the exact displayed blend when navigation interrupts a fade.
            outgoing = frame;
            frame = new ArtworkSurface(outgoing.Width, outgoing.Height);
            frame.Copy(outgoing);
            incoming = next;
            fadeDuration = LibraryAppearance.FadeMilliseconds;
            if (LibraryAppearance.TransitionIndex==1) {
                if (darkFade!=null) darkFade.Dispose();
                darkFade=new ArtworkSurface(outgoing.Width,outgoing.Height);
                using (var background=Graphics.FromImage(darkFade.Image)) background.Clear(LibraryAppearance.Background);
            }
            paintedFrames = 0;
            if (!preciseTimer) preciseTimer = timeBeginPeriod(1) == 0;
            clock.Restart();
            nextFrameAt = 0;
            animation.Change(0, 3);
        }
        Invalidate();
    }

    void RenderFrame() {
        UpdateJump();
        if (StartupActive) {
            double startupTime = introClock.Elapsed.TotalMilliseconds;
            if (startupTime < nextFrameAt) return;
            nextFrameAt = (Math.Floor(startupTime * .06) + 1) / .06;
            introFrameTime = startupTime;
            if (startupTime >= JeenyesIntro.Duration) FinishStartup();
            else Invalidate();
            return;
        }
        if (incoming == null) {
            if (foreground) {
                double now=pointerClock.Elapsed.TotalMilliseconds;
                if (now >= nextCursorFrame) {
                    nextCursorFrame=(Math.Floor(now * .06) + 1) / .06;
                    UpdatePointer();
                    RepaintCursor();
                }
            }
            return;
        }
        UpdatePointer();
        double elapsed = clock.Elapsed.TotalMilliseconds;
        if (elapsed < nextFrameAt && elapsed < fadeDuration) return;
        nextFrameAt = (Math.Floor(elapsed * .06) + 1) / .06;
        float t = Math.Min(1f, (float)elapsed / fadeDuration);
        if (t >= 1f) {
            LastDissolveFrames = paintedFrames;
            LastDissolveFps = paintedFrames / clock.Elapsed.TotalSeconds;
            StopAnimation();
            clock.Reset();
            frame.Dispose();
            frame = incoming;
            incoming = null;
            outgoing.Dispose();
            outgoing = null;
            if (darkFade!=null) { darkFade.Dispose(); darkFade=null; }
            if (foreground) animation.Change(0, 8);
        } else {
            float eased = t * t * (3f - 2f * t);
            if (darkFade!=null) {
                frame.Copy(eased<.5f ? outgoing : darkFade);
                frame.Overlay(eased<.5f ? darkFade : incoming,(byte)Math.Round(255*(eased<.5f ? eased*2 : (eased-.5f)*2)));
            } else {
                frame.Copy(outgoing);
                frame.Overlay(incoming, (byte)Math.Round(255 * eased));
            }
        }
        frameNumber++;
        Invalidate();
    }

    void StopAnimation() {
        if (animation != null) animation.Change(-1, -1);
        if (preciseTimer) { timeEndPeriod(1); preciseTimer = false; }
    }

    protected override void OnSizeChanged(EventArgs e) {
        base.OnSizeChanged(e);
        if (animation == null || ClientSize.Width < 1 || ClientSize.Height < 1) return;
        if (!StartupActive) StopAnimation();
        if (frame != null) frame.Dispose();
        if (incoming != null) incoming.Dispose();
        if (outgoing != null) outgoing.Dispose();
        incoming = outgoing = null;
        if (darkFade!=null) { darkFade.Dispose(); darkFade=null; }
        frame = BuildScene();
        if (foreground && !StartupActive) animation.Change(0,8);
        Invalidate();
    }

    internal static void PaintBackdrop(Control control, Graphics graphics) {
        var window = control.FindForm() as LibraryWindow;
        if (window == null) {
            graphics.Clear(LibraryAppearance.Background);
            return;
        }
        Point offset = Point.Empty;
        for (var parent = control; parent != null && parent != window; parent = parent.Parent) {
            offset.Offset(parent.Left, parent.Top);
        }
        window.DrawFrame(graphics, offset);
    }

    void DrawFrame(Graphics graphics, Point offset) {
        if (frame == null) {
            graphics.Clear(LibraryAppearance.Background);
        } else {
            // Draw just this invalidated slice, with the same screen-space sampling for every control.
            var target = Rectangle.Intersect(Rectangle.Ceiling(graphics.ClipBounds),
                new Rectangle(-offset.X, -offset.Y, ClientSize.Width, ClientSize.Height));
            if (target.Width < 1 || target.Height < 1) return;
            frame.Paint(graphics, target, offset);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) {
        if (incoming != null && lastPaintedFrame != frameNumber) {
            lastPaintedFrame = frameNumber;
            paintedFrames++;
        }
        double elapsed = introFrameTime;
        if (StartupActive && elapsed < JeenyesIntro.RevealAt) {
            e.Graphics.Clear(LibraryAppearance.Background);
            return;
        }
        DrawFrame(e.Graphics, Point.Empty);
    }
    internal static GraphicsPath Rounded(Rectangle rect, int radius) {
        int arc = 2 * Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2);
        var outline = new GraphicsPath();
        outline.AddArc(rect.Left, rect.Top, arc, arc, 180, 90);
        outline.AddArc(rect.Right - arc, rect.Top, arc, arc, 270, 90);
        outline.AddArc(rect.Right - arc, rect.Bottom - arc, arc, arc, 0, 90);
        outline.AddArc(rect.Left, rect.Bottom - arc, arc, arc, 90, 90);
        outline.CloseFigure();
        return outline;
    }

    internal static void FillImage(Graphics g, Image image, Rectangle area) {
        float scale = Math.Max((float)area.Width / image.Width, (float)area.Height / image.Height);
        float width = area.Width / scale, height = area.Height / scale;
        g.DrawImage(image, area, (image.Width - width) / 2, (image.Height - height) / 2, width, height, GraphicsUnit.Pixel);
    }

    ArtworkSurface BuildScene() {
        var bounds = ClientRectangle;
        var scene = new ArtworkSurface(bounds.Width, bounds.Height);
        Image hero = null;
        try {
            if (!String.IsNullOrEmpty(heroPath)) hero = Image.FromFile(heroPath);
        } catch (System.IO.IOException) { }
          catch (ArgumentException) { }
          catch (OutOfMemoryException) { }
        using (hero)
        using (var graphics = Graphics.FromImage(scene.Image)) {
            PaintScene(graphics, bounds, hero);
        }
        return scene;
    }

    static void PaintScene(Graphics graphics, Rectangle bounds, Image hero) {
        var ink = LibraryAppearance.Background;
        graphics.Clear(ink);
        if (hero != null) {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            FillImage(graphics, hero, bounds);
            using (var shade = new LinearGradientBrush(bounds, Color.FromArgb(211, ink), Color.FromArgb(6, ink), 0f))
                graphics.FillRectangle(shade, bounds);
        } else {
            using (var fill = new LinearGradientBrush(bounds, ink, LibraryAppearance.Surface, 340f))
                graphics.FillRectangle(fill, bounds);
        }
        using (var shade = new LinearGradientBrush(bounds, Color.Transparent, ink, 90f)) {
            shade.InterpolationColors = new ColorBlend {
                Colors = new[] { Color.FromArgb(173, ink), Color.FromArgb(15, ink), Color.FromArgb(17, ink), Color.FromArgb(243, ink) },
                Positions = new[] { 0f, .28f, .55f, 1f }
            };
            graphics.FillRectangle(shade, bounds);
        }
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key) {
        if (StartupActive && key != Keys.Escape && key != (Keys.Alt | Keys.F4)) return true;
        var args = new KeyEventArgs(key);
        if (LibraryKey != null) LibraryKey(this, args);
        return args.Handled || base.ProcessCmdKey(ref message, key);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            StopAnimation();
            if (intro != null) { intro.Dispose(); intro = null; }
            particles.Dispose();
            if (darkFade!=null) darkFade.Dispose();
            if (Settings!=null) Settings.Dispose();
            if (SearchKeyboard!=null) SearchKeyboard.Dispose();
            if (GameFinder!=null) GameFinder.Dispose();
            if (jumpingCover!=null) jumpingCover.Dispose();
            animation.Dispose();
            if (frame != null) frame.Dispose();
            if (outgoing != null) outgoing.Dispose();
            if (incoming != null) incoming.Dispose();
        }
        base.Dispose(disposing);
    }
}

public class LibraryTile : Control {
    public Image Artwork;
    public bool IsCover;
    public float Emphasis { get; set; }
    Bitmap coverPreview, arrivalPreview;
    float arrivalEmphasis = -1;

    static readonly Font TitleFont = new Font("Segoe UI Semibold", 9.5f);

    public LibraryTile() {
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint, true);
        TabStop = false;
        Cursor = Cursors.Hand;
    }

    internal void ClearArrival() {
        if (arrivalPreview!=null) { arrivalPreview.Dispose(); arrivalPreview=null; }
    }

    internal void WarmArrival(int width, int height) {
        if (arrivalPreview != null && arrivalPreview.Width == width && arrivalPreview.Height == height && arrivalEmphasis == Emphasis) return;
        if (arrivalPreview != null) arrivalPreview.Dispose();
        arrivalEmphasis = Emphasis;
        arrivalPreview = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(arrivalPreview)) PaintTile(graphics, 0, 0, width, height);
    }

    internal void DrawArrival(Graphics graphics, int x, int y, int width, int height) {
        WarmArrival(width, height);
        graphics.DrawImageUnscaled(arrivalPreview, x, y);
    }

    internal void PaintTile(Graphics g, int x, int y, int width, int height) {
        if (width < 10 || height < 10) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;
        int inset = 4 + (int)Math.Round(5f * (1f - Emphasis));
        var art = new Rectangle(x + inset, y + inset, width - 2 * inset - 1, height - 2 * inset - 1);
        if (art.Width < 4 || art.Height < 4) return;
        using (var shape = LibraryWindow.Rounded(art, 17)) {
            var state = g.Save();
            g.SetClip(shape);
            using (var fill = new LinearGradientBrush(art, Color.FromArgb(103, LibraryAppearance.Tint), Color.FromArgb(108, LibraryAppearance.Background), 70f))
                g.FillRectangle(fill, art);
            if (Artwork != null && IsCover) {
                if (coverPreview == null || coverPreview.Width != width || coverPreview.Height != height) {
                    if (coverPreview != null) coverPreview.Dispose();
                    coverPreview = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                    using (var preview = Graphics.FromImage(coverPreview)) {
                        preview.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        LibraryWindow.FillImage(preview, Artwork, new Rectangle(0, 0, width, height));
                    }
                }
                g.DrawImage(coverPreview, art);
                using (var shade = new SolidBrush(Color.FromArgb((int)(28 * (1f - Emphasis)), LibraryAppearance.Background))) g.FillRectangle(shade, art);
            } else {
                if (Artwork != null) {
                    int side = Math.Min(46, height / 3);
                    g.DrawImage(Artwork, x + (width - side) / 2, y + (height - side) / 3, side, side);
                }
                var caption = new Rectangle(art.Left + 9, art.Bottom - 36, art.Width - 18, 27);
                TextRenderer.DrawText(g, Text, TitleFont, caption, Color.White, TextFormatFlags.EndEllipsis |
                    TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            g.Restore(state);
            using (var edge = new Pen(Color.FromArgb(45, Color.White))) g.DrawPath(edge, shape);
        }
        if (Emphasis > .005f) {
            var bounds = art;
            bounds.Inflate(2, 2);
            using (var ring = LibraryWindow.Rounded(bounds, 19))
            using (var glow = new Pen(Color.FromArgb((int)(58 * Emphasis), LibraryAppearance.Accent), 4f))
            using (var border = new Pen(Color.FromArgb((int)(230 * Emphasis), LibraryAppearance.Accent), 1.25f)) {
                g.DrawPath(glow, ring);
                g.DrawPath(border, ring);
            }
        }
    }
    protected override void Dispose(bool disposing) {
        if (disposing && Artwork != null) { Artwork.Dispose(); Artwork = null; }
        if (disposing && coverPreview != null) { coverPreview.Dispose(); coverPreview = null; }
        if (disposing && arrivalPreview != null) { arrivalPreview.Dispose(); arrivalPreview = null; }
        base.Dispose(disposing);
    }
}

public class GlassButton : Button {
    public bool Primary { get; set; }
    public bool Editing { get; set; }
    bool hovering;

    public GlassButton() {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        ForeColor = Color.White;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = false; Invalidate(); }

    protected override void OnPaintBackground(PaintEventArgs e) { LibraryWindow.PaintBackdrop(this, e.Graphics); }

    public void ClickFromCanvas() { OnClick(EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e) {
        PaintGlass(e.Graphics, ClientRectangle, hovering);
    }

    internal void PaintGlass(Graphics g, Rectangle bounds, bool hovered) {
        if (bounds.Width < 6 || bounds.Height < 6) return;
        var area = new Rectangle(bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = LibraryWindow.Rounded(area, 24))
        using (var wash = new LinearGradientBrush(area,
            Color.FromArgb(Primary ? (hovered ? 165 : 112) : (hovered ? 85 : 43), LibraryAppearance.Tint),
            Color.FromArgb(Primary ? 57 : 16, LibraryAppearance.Accent), 90f))
        using (var edge = new Pen(Color.FromArgb(Focused ? 190 : (Primary ? 150 : 58), LibraryAppearance.Tint))) {
            g.FillPath(wash, shape);
            g.DrawPath(edge, shape);
        }
        if (Editing) {
            var inset = new Rectangle(area.Left + 10, area.Top + 5, area.Width - 20, area.Height - 10);
            using (var inner = LibraryWindow.Rounded(inset, 8))
            using (var fill = new SolidBrush(LibraryAppearance.Input)) g.FillPath(fill, inner);
        }
        TextRenderer.DrawText(g, Text, Font, area, Enabled ? ForeColor : Color.Gray,
            TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

public class LibraryRail : Panel {

    readonly Timer motion = new Timer { Interval = 16 };
    readonly Stopwatch clock = new Stopwatch();
    float offset, initialOffset, destination;
    float[] initialEmphasis;
    Bitmap railCache;
    bool railDirty = true;
    int selection = -1, tileWidth, tileHeight;
    int[] edgePixels;
    bool Loop { get { return Controls.Count > 1 && Controls.Count * (tileWidth + 10) > Width; } }

    static int Wrap(int value, int count) { return ((value % count) + count) % count; }

    public int HitXForSelection {
        get {
            if (selection < 0 || Controls.Count == 0) return -1;
            int stride = tileWidth + 10;
            int x = selection * stride - (int)Math.Round(offset);
            if (Loop) {
                int period = Controls.Count * stride;
                x += (int)Math.Round((Width * .28f - x) / period) * period;
            }
            return x + tileWidth / 2;
        }
    }

    public LibraryRail() {
        DoubleBuffered = true;
        ResizeRedraw = true;
        motion.Tick += (sender, args) => {
            float t = Math.Min(1f, (float)clock.Elapsed.TotalMilliseconds / (LibraryAppearance.MotionIndex==1 ? 110 : 220));
            float eased = t * t * (3f - 2f * t);
            RenderRail(eased);
            if (t >= 1f) motion.Stop();
        };
    }

    public void SetLayout(int width, int height, int index, bool animate) {
        motion.Stop();
        if (width < 24 || height < 24) return;
        tileWidth = width;
        tileHeight = height;
        selection = index;
        initialOffset = offset;
        int stride = tileWidth + 10;
        int contentWidth = Math.Max(0, Controls.Count * stride - 10);
        float anchor = Width * .24f;
        destination = contentWidth < Width ? -(Width - contentWidth) / 2f : 0;
        if (Loop) {
            int period = Controls.Count * stride;
            destination = Math.Max(0, index) * stride - anchor;
            if (animate) destination += (float)Math.Round((offset - destination) / period) * period;
        }
        initialEmphasis = new float[Controls.Count];
        for (int i = 0; i < Controls.Count; i++) initialEmphasis[i] = ((LibraryTile)Controls[i]).Emphasis;
        if (animate && Controls.Count > 0 && LibraryAppearance.MotionIndex!=2) {
            clock.Restart();
            motion.Start();
        } else {
            RenderRail(1);
        }
    }

    void RenderRail(float progress) {
        if (initialEmphasis == null || initialEmphasis.Length != Controls.Count) { motion.Stop(); return; }
        offset = initialOffset + (destination - initialOffset) * progress;
        for (int i = 0; i < Controls.Count; i++) {
            float target = i == selection ? 1f : 0f;
            ((LibraryTile)Controls[i]).Emphasis = initialEmphasis[i] + (target - initialEmphasis[i]) * progress;
        }
        railDirty = true;
        if (Parent != null) Parent.Invalidate(Bounds); else Invalidate();
    }

    public void AnimateSelection(int index, bool animate) { SetLayout(tileWidth, tileHeight, index, animate); }

    public Rectangle TargetAt(Point point) {
        if (Controls.Count==0 || tileWidth<=0 || point.Y<Top-17 || point.Y>Top+tileHeight+17 ||
            point.X<Left+18 || point.X>Right-18) return Rectangle.Empty;
        int stride=tileWidth+10;
        int position=point.X-Left+(int)Math.Round(offset);
        int slot=(int)Math.Floor((position+5)/(double)stride);
        if (!Loop && (slot<0 || slot>=Controls.Count)) return Rectangle.Empty;
        int left=Left+slot*stride-(int)Math.Round(offset);
        if (left+tileWidth/2<Left+35 || left+tileWidth/2>Right-35) return Rectangle.Empty;
        return Rectangle.Intersect(new Rectangle(left+5,Top+5,tileWidth-10,tileHeight-10),
            new Rectangle(Left,Top,Width,tileHeight));
    }

    public Rectangle TileAt(int index,int x) {
        if (index<0 || index>=Controls.Count || tileWidth<1) return Rectangle.Empty;
        int stride=tileWidth+10;
        int position=index*stride-(int)Math.Round(offset);
        if (Loop) {
            int period=Controls.Count*stride;
            position+=(int)Math.Round((x-position-tileWidth/2f)/period)*period;
        }
        return new Rectangle(Left+position,Top,tileWidth,tileHeight);
    }

    public Bitmap Snapshot(int index) {
        if (index<0 || index>=Controls.Count || tileWidth<1 || tileHeight<1) return null;
        var bitmap=new Bitmap(tileWidth,tileHeight,PixelFormat.Format32bppPArgb);
        using (var graphics=Graphics.FromImage(bitmap)) {
            var tile=(LibraryTile)Controls[index];
            tile.DrawArrival(graphics,0,0,tileWidth,tileHeight);
        }
        return bitmap;
    }

    public int IndexAt(int x, int y) {
        if (tileHeight <= 0 || y < 0 || y >= tileHeight || x < 0 || x >= Width) return -1;
        int position = x + (int)Math.Round(offset);
        int stride = tileWidth + 10;
        if (Controls.Count == 0 || (!Loop && position < 0)) return -1;
        int slot = (int)Math.Floor(position / (double)stride);
        int index = Loop ? Wrap(slot, Controls.Count) : slot;
        return index >= 0 && index < Controls.Count && position - slot * stride < tileWidth ? index : -1;
    }

    public void ClickFromCanvas(int x, int y) {
        OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
    }

    protected override void OnPaint(PaintEventArgs e) { PaintRail(e.Graphics, 0, 0); }

    internal void PaintRail(Graphics graphics, int left, int top) {
        if (Width <= 0 || Height <= 0) return;
        if (railDirty || railCache == null || railCache.Size != Size) {
            if (railCache != null) railCache.Dispose();
            railCache = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (var canvas = Graphics.FromImage(railCache)) {
                PaintSlots(canvas, 0, 0, -1);
            }
            if (Loop) FadeEdges(railCache);
            railDirty = false;
        }
        graphics.DrawImageUnscaled(railCache, left, top);
    }

    public void InvalidateAppearance() {
        railDirty=true;
        foreach (LibraryTile tile in Controls) tile.ClearArrival();
        if (Parent!=null) Parent.Invalidate(Bounds);
    }

    internal void WarmArtwork() {
        if (Width < 1 || Height < 1 || tileWidth < 1 || tileHeight < 1) return;
        foreach (LibraryTile tile in Controls) tile.WarmArrival(tileWidth, tileHeight);
        using (var preview = new Bitmap(Width, Height))
        using (var graphics = Graphics.FromImage(preview)) PaintRail(graphics, 0, 0);
    }

    internal void PaintArrival(Graphics graphics, Rectangle bounds, double elapsed) {
        PaintSlots(graphics, bounds.Left, bounds.Top, elapsed);
    }

    void PaintSlots(Graphics graphics, int left, int top, double elapsed) {
        if (Controls.Count == 0 || tileWidth <= 0) return;
        int pixels = (int)Math.Round(offset);
        int stride = tileWidth + 10;
        int first = (int)Math.Floor(pixels / (double)stride);
        int last = (int)Math.Floor((pixels + Width - 1) / (double)stride);
        for (int slot = first, visible = 0; slot <= last; slot++) {
            if (!Loop && (slot < 0 || slot >= Controls.Count)) continue;
            int x = slot * stride - pixels;
            int y = 0;
            if (elapsed >= 0) {
                double cue = JeenyesIntro.ArrivalAt + visible++ * 35;
                if (elapsed < cue) continue;
                y = JeenyesIntro.Drop(elapsed, cue, 102);
                x += (int)(18 * (1 - JeenyesIntro.Ease(JeenyesIntro.Progress(elapsed, cue, 460))));
            }
            var tile = (LibraryTile)Controls[Wrap(slot, Controls.Count)];
            if (elapsed >= 0) tile.DrawArrival(graphics, left + x, top + y, tileWidth, tileHeight);
            else tile.PaintTile(graphics, left + x, top + y, tileWidth, tileHeight);
        }
    }

    void FadeEdges(Bitmap bitmap) {
        int width = Math.Min(128, bitmap.Width / 6);
        int height = Math.Min(tileHeight, bitmap.Height);
        if (width < 2 || height < 1) return;
        if (edgePixels == null || edgePixels.Length != width) edgePixels = new int[width];
        for (int side = 0; side < 2; side++) {
            var region = new Rectangle(side == 0 ? 0 : bitmap.Width - width, 0, width, height);
            var bits = bitmap.LockBits(region, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try {
                for (int y = 0; y < height; y++) {
                    var row = IntPtr.Add(bits.Scan0, y * bits.Stride);
                    Marshal.Copy(row, edgePixels, 0, width);
                    for (int x = 0; x < width; x++) {
                        int distance = side == 0 ? x : width - 1 - x;
                        uint alpha = (uint)(distance * 256 / (width - 1));
                        uint color = unchecked((uint)edgePixels[x]);
                        uint rb = (((color & 0x00ff00ffu) * alpha) >> 8) & 0x00ff00ffu;
                        uint ag = ((((color >> 8) & 0x00ff00ffu) * alpha) & 0xff00ff00u);
                        edgePixels[x] = unchecked((int)(rb | ag));
                    }
                    Marshal.Copy(edgePixels, 0, row, width);
                }
            } finally { bitmap.UnlockBits(bits); }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        Cursor = IndexAt(e.X, e.Y) >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnPaintBackground(PaintEventArgs e) { LibraryWindow.PaintBackdrop(this, e.Graphics); }
    protected override void Dispose(bool disposing) {
        if (disposing) {
            motion.Dispose();
            if (railCache != null) railCache.Dispose();
        }
        base.Dispose(disposing);
    }
}

public class LibraryLabel : Label {
    public LibraryLabel() { DoubleBuffered = true; }
    protected override void OnPaintBackground(PaintEventArgs e) { LibraryWindow.PaintBackdrop(this, e.Graphics); }
    protected override void OnPaint(PaintEventArgs e) { PaintLabel(e.Graphics, ClientRectangle); }
    internal virtual void PaintLabel(Graphics graphics, Rectangle bounds) {
        var flags = TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        if (TextAlign == ContentAlignment.MiddleRight)
            flags |= TextFormatFlags.VerticalCenter | TextFormatFlags.Right;
        TextRenderer.DrawText(graphics, Text, Font, bounds, ForeColor, flags);
    }
}

public sealed class ControllerHintLabel : LibraryLabel {
    enum Glyph { Dpad, Cross, L1, R1, Square, Circle, Options, Stick }

    static readonly string[] Labels = { "Pointer", "Browse", "Select", "Jump", "Filter", "Clear", "Refresh" };
    static readonly Glyph[][] Symbols = {
        new[] { Glyph.Stick }, new[] { Glyph.Dpad }, new[] { Glyph.Cross }, new[] { Glyph.L1, Glyph.R1 },
        new[] { Glyph.Square }, new[] { Glyph.Circle }, new[] { Glyph.Options }
    };
    readonly Font bumperType = new Font("Segoe UI Semibold", 6.5f);
    readonly Bitmap[] glyphCache = new Bitmap[8];
    Color glassEdge { get { return Color.FromArgb(136,LibraryAppearance.Tint); } }
    Color glyphColor { get { return LibraryAppearance.Text; } }

    public bool PlayStation { get; set; }

    internal override void PaintLabel(Graphics g, Rectangle bounds) {
        if (!PlayStation) { base.PaintLabel(g, bounds); return; }
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int left = bounds.Left + 2, y = bounds.Top + (bounds.Height - 20) / 2;
        for (int i = 0; i < Labels.Length; i++) {
            int labelWidth = TextRenderer.MeasureText(g, Labels[i], Font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
            int groupWidth = 0;
            foreach (Glyph glyph in Symbols[i]) groupWidth += WidthFor(glyph) + 4;
            if (left + groupWidth + labelWidth > bounds.Right) break;
            foreach (Glyph glyph in Symbols[i]) {
                int width = WidthFor(glyph);
                var icon = glyphCache[(int)glyph];
                if (icon == null) {
                    icon = new Bitmap(width, 20, PixelFormat.Format32bppPArgb);
                    using (var canvas = Graphics.FromImage(icon)) {
                        canvas.SmoothingMode = SmoothingMode.AntiAlias;
                        DrawGlyph(canvas, new Rectangle(0, 0, width, 20), glyph);
                    }
                    glyphCache[(int)glyph] = icon;
                }
                g.DrawImageUnscaled(icon, left, y);
                left += width + 4;
            }
            TextRenderer.DrawText(g, Labels[i], Font, new Rectangle(left + 3, y, labelWidth + 4, 20), ForeColor,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            left += labelWidth + 22;
        }
        g.Restore(state);
    }

    static int WidthFor(Glyph glyph) { return glyph == Glyph.L1 || glyph == Glyph.R1 ? 26 : 20; }

    void DrawGlyph(Graphics g, Rectangle bounds, Glyph glyph) {
        var shape = new Rectangle(bounds.Left + 1, bounds.Top + 1, bounds.Width - 2, bounds.Height - 2);
        using (var outline = LibraryWindow.Rounded(shape, glyph == Glyph.L1 || glyph == Glyph.R1 ? 6 : 9))
        using (var fill = new LinearGradientBrush(shape, Color.FromArgb(64, LibraryAppearance.Tint), Color.FromArgb(24, LibraryAppearance.Accent), 90f))
        using (var edge = new Pen(glassEdge))
        using (var mark = new Pen(glyphColor, 1.25f)) {
            g.FillPath(fill, outline);
            g.DrawPath(edge, outline);
            mark.StartCap = mark.EndCap = LineCap.Round;
            int x = bounds.Left + bounds.Width / 2, y = bounds.Top + bounds.Height / 2;
            switch (glyph) {
                case Glyph.Cross:
                    g.DrawLine(mark, x - 3, y - 3, x + 3, y + 3);
                    g.DrawLine(mark, x + 3, y - 3, x - 3, y + 3);
                    break;
                case Glyph.Stick:
                    g.DrawEllipse(mark, x - 5, y - 5, 10, 10);
                    using (var core = new SolidBrush(glyphColor)) g.FillEllipse(core, x - 2, y - 2, 4, 4);
                    break;
                case Glyph.Circle: g.DrawEllipse(mark, x - 4, y - 4, 8, 8); break;
                case Glyph.Square: g.DrawRectangle(mark, x - 3, y - 3, 6, 6); break;
                case Glyph.Options:
                    for (int i = -2; i <= 2; i += 2) g.DrawLine(mark, x - 3, y + i, x + 3, y + i);
                    break;
                case Glyph.Dpad:
                    g.DrawPolygon(mark, new[] { new Point(x-2,y-5), new Point(x+2,y-5), new Point(x+2,y-2),
                        new Point(x+5,y-2), new Point(x+5,y+2), new Point(x+2,y+2), new Point(x+2,y+5),
                        new Point(x-2,y+5), new Point(x-2,y+2), new Point(x-5,y+2), new Point(x-5,y-2), new Point(x-2,y-2) });
                    break;
                default:
                    TextRenderer.DrawText(g, glyph == Glyph.L1 ? "L1" : "R1", bumperType, bounds, glyphColor,
                        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                    break;
            }
        }
    }

    public void ClearGlyphs() {
        for (int i=0;i<glyphCache.Length;i++) {
            if (glyphCache[i]!=null) glyphCache[i].Dispose();
            glyphCache[i]=null;
        }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            bumperType.Dispose();
            ClearGlyphs();
        }
        base.Dispose(disposing);
    }
}

public sealed class GlassSourceMenu {
    const int RowHeight = 36, Padding = 8;
    readonly Control owner;
    readonly string[] labels;
    int chosen, highlight;
    public bool IsOpen { get; private set; }
    public Rectangle Bounds { get; private set; }
    public event EventHandler Selected;
    public event EventHandler HoverChanged;
    public int Selection { get { return highlight; } }

    public GlassSourceMenu(Control owner, string[] labels) { this.owner = owner; this.labels = labels; }
    public void Open(Rectangle anchor, int selected) {
        Bounds = new Rectangle(anchor.Left, anchor.Bottom + 8, Math.Max(170, anchor.Width),
            labels.Length * RowHeight + Padding * 2);
        chosen = highlight = selected;
        IsOpen = true;
        owner.Invalidate(Bounds);
    }
    public void CloseMenu() { IsOpen = false; owner.Invalidate(Bounds); }
    public void Move(int delta) { Focus((highlight + delta + labels.Length) % labels.Length); }
    void Focus(int index) {
        if (index < 0 || index >= labels.Length || index == highlight) return;
        highlight = index;
        owner.Invalidate(Bounds);
        if (HoverChanged != null) HoverChanged(this, EventArgs.Empty);
    }
    public Rectangle TargetAt(Point p) {
        if (p.X<Bounds.Left-8 || p.X>Bounds.Right+8) return Rectangle.Empty;
        int index=(p.Y-Bounds.Top-Padding)/RowHeight;
        if (p.Y<Bounds.Top+Padding || index<0 || index>=labels.Length) return Rectangle.Empty;
        return new Rectangle(Bounds.Left+Padding,Bounds.Top+Padding+index*RowHeight,Bounds.Width-Padding*2,RowHeight-2);
    }

    public void PointAt(Point p) {
        if (p.Y >= Bounds.Top + Padding && p.Y < Bounds.Bottom - Padding)
            Focus((p.Y - Bounds.Top - Padding) / RowHeight);
    }
    public void Choose(Point p) {
        if (p.Y < Bounds.Top + Padding || p.Y >= Bounds.Bottom - Padding) return;
        PointAt(p);
        Confirm();
    }
    public void Confirm() {
        CloseMenu();
        if (Selected != null) Selected(this, EventArgs.Empty);
    }
    internal void PaintMenu(Graphics g) {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var panel = LibraryWindow.Rounded(Bounds, 19))
        using (var glass = new LinearGradientBrush(Bounds, Color.FromArgb(245, LibraryAppearance.Surface), Color.FromArgb(244, LibraryAppearance.Background), 90f))
        using (var edge = new Pen(Color.FromArgb(94, LibraryAppearance.Tint))) {
            g.FillPath(glass, panel);
            g.DrawPath(edge, panel);
        }
        int y = Bounds.Top + Padding;
        for (int i = 0; i < labels.Length; i++, y += RowHeight) {
            var row = new Rectangle(Bounds.Left + Padding, y, Bounds.Width - Padding * 2, RowHeight - 2);
            if (i == highlight) using (var pill = LibraryWindow.Rounded(row, 14))
            using (var glow = new SolidBrush(Color.FromArgb(48, LibraryAppearance.Accent))) g.FillPath(glow, pill);
            row.Inflate(-12, 0);
            TextRenderer.DrawText(g, labels[i], owner.Font, row, Color.White,
                TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
            if (i == chosen) TextRenderer.DrawText(g, "•", owner.Font, row, LibraryAppearance.Accent,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        g.Restore(state);
    }
}

sealed class ArtworkSurface : IDisposable {
    const uint CopyPixels = 0x00CC0020;
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Blend {
        public byte Operation, Flags, Opacity, Format;
    }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint operation);
    [DllImport("msimg32.dll")] static extern bool AlphaBlend(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, Blend blend);

    IntPtr dc, bitmap, previous;
    public Bitmap Image { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    public ArtworkSurface(int width, int height) {
        Width = width;
        Height = height;
        dc = CreateCompatibleDC(IntPtr.Zero);
        var header = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        IntPtr pixels;
        bitmap = CreateDIBSection(dc, ref header, 0, out pixels, IntPtr.Zero, 0);
        if (dc == IntPtr.Zero || bitmap == IntPtr.Zero) {
            Dispose();
            throw new InvalidOperationException("Could not allocate the game artwork surface.");
        }
        previous = SelectObject(dc, bitmap);
        Image = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, pixels);
    }

    public void Copy(ArtworkSurface source) {
        BitBlt(dc, 0, 0, Width, Height, source.dc, 0, 0, CopyPixels);
    }

    public void Overlay(ArtworkSurface source, byte opacity) {
        AlphaBlend(dc, 0, 0, Width, Height, source.dc, 0, 0, Width, Height, new Blend { Opacity = opacity });
    }

    public void Paint(Graphics graphics, Rectangle target, Point offset) {
        IntPtr dest = graphics.GetHdc();
        try { BitBlt(dest, target.X, target.Y, target.Width, target.Height, dc, target.X + offset.X, target.Y + offset.Y, CopyPixels); }
        finally { graphics.ReleaseHdc(dest); }
    }

    public void Dispose() {
        if (Image != null) { Image.Dispose(); Image = null; }
        if (previous != IntPtr.Zero) SelectObject(dc, previous);
        if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        if (dc != IntPtr.Zero) DeleteDC(dc);
        previous = bitmap = dc = IntPtr.Zero;
    }
}
