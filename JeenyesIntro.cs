using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

sealed class JeenyesIntro : IDisposable {
    public const int RevealAt = 790;
    public const int ArrivalAt = 960;
    public const int Duration = 2100;

    readonly Font subtitle = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel);

    readonly Bitmap haloImage = new Bitmap(460, 245, PixelFormat.Format32bppPArgb);

    public static GraphicsPath CreateMark() {
        var lettering = new GraphicsPath();
        lettering.StartFigure();
        lettering.AddLines(new[] { new Point(12, 2), new Point(58, 2), new Point(58, 16), new Point(12, 16) });
        lettering.CloseFigure();
        lettering.StartFigure();
        lettering.AddLines(new[] { new Point(42, 24), new Point(58, 24), new Point(58, 52) });
        lettering.AddBezier(58, 52, 58, 72, 48, 82, 30, 82);
        lettering.AddBezier(30, 82, 15, 82, 5, 74, 2, 60);
        lettering.AddLine(2, 60, 17, 55);
        lettering.AddBezier(17, 55, 19, 63, 23, 67, 30, 67);
        lettering.AddBezier(30, 67, 38, 67, 42, 62, 42, 52);
        lettering.CloseFigure();
        return lettering;
    }

    public JeenyesIntro() {
        using (var graphics = Graphics.FromImage(haloImage))
        using (var shape = new GraphicsPath()) {
            shape.AddEllipse(0, 0, haloImage.Width, haloImage.Height);
            using (var halo = new PathGradientBrush(shape)) {
                halo.CenterColor = Color.FromArgb(118, LibraryAppearance.Accent);
                halo.SurroundColors = new[] { Color.FromArgb(0, 21, 45, 68) };
                graphics.FillEllipse(halo, 0, 0, haloImage.Width, haloImage.Height);
            }
        }
    }

    public static float Progress(double elapsed, double start, double duration) {
        return (float)Math.Max(0, Math.Min(1, (elapsed - start) / duration));
    }

    public static float Ease(float t) {
        float x = 1 - t;
        return 1 - x * x * x;
    }

    public static int Drop(double elapsed, double delay, int distance) {
        float t = Progress(elapsed, delay, 460);
        // A small, damped settle at the end of the drop.
        float x = t - 1;
        float arrival = 1 + 1.22f * x * x * x + .22f * x * x;
        return (int)Math.Round(distance * (arrival - 1));
    }

    public void Paint(Graphics g, Rectangle viewport, double elapsed) {
        float open = Ease(Progress(elapsed, 35, 590));
        float zoom = Progress(elapsed, 620, 530);
        float reveal = Progress(elapsed, RevealAt, 400);
        float visibility = 1f - reveal;
        if (visibility <= 0) return;
        var ink = Color.FromArgb((int)(255 * visibility), LibraryAppearance.Background);
        using (var veil = new SolidBrush(ink)) g.FillRectangle(veil, viewport);

        float unit = Math.Max(.68f, Math.Min(2f, viewport.Width / 1440f));
        float motion = .72f + .28f * open + 1.6f * zoom * zoom * zoom;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(viewport.Width / 2f, viewport.Height * .47f);
        g.ScaleTransform(unit * motion, unit * motion);

        g.InterpolationMode = InterpolationMode.Bilinear;
        if (elapsed < RevealAt + 100) using (var tint = new ImageAttributes()) {
            tint.SetColorMatrix(new ColorMatrix { Matrix33 = visibility * (.2f + .8f * open) });
            g.DrawImage(haloImage, new Rectangle(-310, -165, 620, 330), 0, 0, haloImage.Width, haloImage.Height, GraphicsUnit.Pixel, tint);
        }
        float line = 125 * open;
        using (var trace = new LinearGradientBrush(new RectangleF(-126, -1, 252, 2),
            Color.FromArgb(0, LibraryAppearance.Accent), Color.FromArgb(0, LibraryAppearance.Accent), 0f)) {
            trace.InterpolationColors = new ColorBlend {
                Colors = new[] { Color.FromArgb(0, LibraryAppearance.Accent), Color.FromArgb((int)(175 * visibility), LibraryAppearance.Accent), Color.FromArgb(0, LibraryAppearance.Accent) },
                Positions = new[] { 0f, .5f, 1f }
            };
            g.FillRectangle(trace, -line, 57, line * 2, 1.45f);
        }

        float tag = Ease(Progress(elapsed, 290, 390)) * (1f - Progress(elapsed, 670, 245));
        using (var brush = new SolidBrush(Color.FromArgb((int)(224 * tag), LibraryAppearance.Tint)))
        using (var center = new StringFormat { Alignment = StringAlignment.Center })
            g.DrawString("J E E N Y E S", subtitle, brush, 0, 72, center);

        g.Restore(state);
    }

    public void Dispose() {
        haloImage.Dispose();

        subtitle.Dispose();

    }
}
