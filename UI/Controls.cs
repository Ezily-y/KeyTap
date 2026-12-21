using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Collections.Generic;

partial class KeyTap
{
    static readonly string uiFamily = ResolveTypeface();

    static string ResolveTypeface()
    {
        try
        {
            using (var family = new FontFamily("阿里巴巴普惠体 3.0 45 Light"))
                if (family.IsStyleAvailable(FontStyle.Regular))
                    return family.Name;
        }
        catch (ArgumentException) { }
        return "Microsoft YaHei UI";
    }

    static Color Hex(int rgb)
    {
        return Color.FromArgb(255, Color.FromArgb(rgb));
    }

    static readonly Color mist = Hex(0xf6f7fb), frostKey = Hex(0xeeeef9), pearl = Hex(0xe7e7f6);
    static readonly Color violet = Hex(0x827ca1), indigo = Hex(0x303247), gold = Hex(0xfff0f6), muted = Hex(0x52566c);
    internal static GraphicsPath Round(Rectangle r, int radius)
    {
        int d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void DrawPin(Graphics g, Pen pen, bool isPinned)
    {
        if (!isPinned)
            g.RotateTransform(40);
        var head = new[]
        {
            new Point(-4, -7),
            new Point(-3, -1),
            new Point(-6, 2),
            new Point(6, 2),
            new Point(3, -1),
            new Point(4, -7)
        };
        if (isPinned)
            using (var fill = new SolidBrush(pen.Color))
                g.FillPolygon(fill, head);
        g.DrawPolygon(pen, head);
        g.DrawLine(pen, -6, -7, 6, -7);
        g.DrawLine(pen, 0, 2, 0, 9);
    }

    sealed class Cap : Button
    {
        public bool Raised, Running, Pinned;
        public int Symbol;
        bool hot, pressed;
        float hover;
        Timer animation;
        void Animate()
        {
            if (animation == null)
            {
                animation = new Timer
                {
                    Interval = 15
                };
                animation.Tick += delegate
                {
                    hover = Math.Min(1, Math.Max(0, hover + (hot ? .22f : -.18f)));
                    if (hover == 1 || hover == 0)
                        animation.Stop();
                    Invalidate();
                };
                Disposed += delegate
                {
                    animation.Dispose();
                };
            }

            animation.Start();
        }

        public Cap()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            TabStop = false;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hot = true;
            Animate();
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = pressed = false;
            Animate();
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            pressed = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            if (Symbol == 3 && Parent is Form && !(Parent is KeyTap))
            {
                using (var fill = new SolidBrush(hot ? Hex(0xffedf4) : Hex(0xf6f7fa)))
                    g.FillEllipse(fill, 1, 1, Width - 3, Height - 3);
            }

            int lift = Raised ? Math.Max(2, Height / 19) : 0;
            var r = new Rectangle(1, pressed ? lift + 1 : 1, Width - 3, Height - 3 - lift);
            float blend = pressed ? .16f : .08f * hover;
            var bg = Color.FromArgb((int)(BackColor.R * (1 - blend) + 130 * blend), (int)(BackColor.G * (1 - blend) + 109 * blend), (int)(BackColor.B * (1 - blend) + 178 * blend));
            Color edge = BackColor == Color.White || !Enabled ? Hex(0xd9deea) : BackColor == gold ? Hex(0xebc9d8) : Running ? Hex(0xad5277) : Hex(0xcccce2);
            if (Raised && !pressed)
                using (var shape = Round(new Rectangle(1, lift + 1, r.Width, r.Height), 10))
                using (var brush = new SolidBrush(edge))
                    g.FillPath(brush, shape);
            using (var shape = Round(r, 10))
            using (var brush = new SolidBrush(bg))
            using (var pen = new Pen(edge))
            {
                if (Symbol != 3 || Parent is KeyTap)
                    g.FillPath(brush, shape);
                if (Raised)
                {
                    using (var sheen = new LinearGradientBrush(r, Color.FromArgb(80, Color.White), Color.Transparent, 90f))
                        g.FillPath(sheen, shape);
                    g.DrawPath(pen, shape);
                    if (BackColor == gold || Running)
                        KeyGlyph.Star(g, r.Right - 9, r.Top + 9, 5, Running ? Brushes.White : Brushes.PaleVioletRed);
                }
            }

            if (Name == "Profiles")
            {
                int unit = Math.Max(3, Height / 9);
                int x = Width - 4 * unit, y = Height / 2;
                var state = g.Save();
                float scale = Height / 34f;
                g.ScaleTransform(scale, scale);
                using (var outline = new Pen(indigo, 1.55f))
                using (var back = Round(new Rectangle(8, 8, 15, 13), 3))
                using (var front = Round(new Rectangle(4, 13, 15, 13), 3))
                using (var surface = new SolidBrush(bg))
                {
                    g.DrawPath(outline, back);
                    g.FillPath(surface, front);
                    g.DrawPath(outline, front);
                    outline.StartCap = outline.EndCap = LineCap.Round;
                    g.DrawLine(outline, 8, 18, 14, 18);
                }
                g.Restore(state);
                int left = (int)Math.Round(32 * scale);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, x - left - 2 * unit, Height),
                    ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                using (var pen = new Pen(ForeColor, unit * .45f))
                    g.DrawLines(pen, new[] { new Point(x-unit,y-1), new Point(x,y+unit-1), new Point(x+unit,y-1) });
                return;
            }

            if (Symbol > 0)
            {
                g.TranslateTransform(Width / 2, Height / 2);
                g.ScaleTransform(Width / 32f, Height / 32f);
                using (var pen = new Pen(ForeColor, 1.7f))
                {
                    if (Symbol == 1)
                    {
                        DrawPin(g, pen, Pinned);
                    }
                    else if (Symbol == 5)
                    {
                        g.DrawEllipse(pen, -7, -7, 14, 14);
                        g.DrawEllipse(pen, -2.6f, -2.6f, 5.2f, 5.2f);
                        for (int i = 0; i < 8; i++)
                        {
                            g.DrawLine(pen, 0, -7, 0, -10);
                            g.RotateTransform(45);
                        }
                    }
                    else if (Symbol == 4)
                    {
                        g.DrawRectangle(pen, -10, -7, 20, 14);
                        using (var brush = new SolidBrush(ForeColor))
                        {
                            for (int j = -4; j <= 0; j += 4)
                                for (int i = -7; i <= 7; i += 4)
                                    g.FillRectangle(brush, i, j, 2, 2);
                            g.FillRectangle(brush, -5, 3, 10, 1.6f);
                        }
                    }
                    else if (Symbol == 2)
                        g.DrawLine(pen, -6, 1, 6, 1);
                    else
                    {
                        g.DrawLine(pen, -5, -5, 5, 5);
                        g.DrawLine(pen, 5, -5, -5, 5);
                    }
                }

                return;
            }

            TextRenderer.DrawText(g, Text, Font, r, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    [DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    readonly ToolTip tips = new ToolTip
    {
        InitialDelay = 280
    };
    readonly Dictionary<int, Button> caps = new Dictionary<int, Button>();
    Cap plans;
    Label Caption(string text, int x, int y, int w, int pt)
    {
        var c = new Label
        {
            Bounds = new Rectangle(x, y, w, 32),
            Text = text,
            Font = new Font(uiFamily, pt),
            ForeColor = indigo,
            TextAlign = ContentAlignment.MiddleLeft
        };
        Controls.Add(c);
        return c;
    }

    Panel hero;
    Cap pin;
    Font keyFont, actionFont, heroFont, detailFont;
    Bitmap mascot;
    TextBox interval;
    void CommitInterval()
    {
        int ms;
        if (!int.TryParse(interval.Text, out ms))
            ms = configuredInterval;
        ms = Repeat.ClampInterval(ms);
        if (interval.Text != ms.ToString()) interval.Text = ms.ToString();
        ApplyInterval(ms);
    }

    void ApplyInterval(int ms)
    {
        if (ms != configuredInterval)
        {
            configuredInterval = ms;
            Change();
        }
    }

    void StepInterval(int delta)
    {
        CommitInterval();
        interval.Text = Repeat.ClampInterval(configuredInterval + delta).ToString();
        interval.SelectAll();
    }

    Cap Make(string text, int x, int y, int w, int h, Action click)
    {
        var b = new Cap
        {
            Bounds = new Rectangle(x, y, w, h),
            Text = text,
            BackColor = Color.White,
            ForeColor = indigo,
            Font = actionFont
        };
        b.Click += delegate
        {
            click();
        };
        Controls.Add(b);
        return b;
    }

    void DragBar(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
    }
}
