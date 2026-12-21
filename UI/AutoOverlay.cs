using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class KeyTap
{
    AutoOverlay autoOverlay, overlayPreview;
    OverlayOptions overlayOptions = new OverlayOptions();
    void UpdateAutoOverlay(DisplayState state)
    {
        if (overlayPreview != null || !overlayOptions.Enabled || !state.Game || !state.HasAuto || state.Typing || state.GameWindow == IntPtr.Zero ||
            GetForegroundWindow() != state.GameWindow)
        {
            if (autoOverlay != null && autoOverlay.Visible) autoOverlay.Hide();
            return;
        }
        if (autoOverlay == null) autoOverlay = new AutoOverlay();
        autoOverlay.Present(state.Auto, Screen.FromHandle(state.GameWindow).Bounds, D(100)/100f, overlayOptions);
    }

    sealed class AutoOverlay : Form
    {
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Blend { public byte Operation, Flags, Opacity, Alpha; }
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point location,
            ref Size size, IntPtr dc, ref Point source, uint key, ref Blend blend, uint flags);

        int[] last;
        Rectangle monitor;
        float zoom;
        int background, lettering;
        readonly bool draggable;
        Point grab;
        internal Action<Point> Moved;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!draggable || e.Button != MouseButtons.Left) return;
            grab=e.Location;
            Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggable && Capture && e.Button == MouseButtons.Left && Moved != null)
                Moved(new Point(Left+e.X-grab.X,Top+e.Y-grab.Y));
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            Capture=false;
            base.OnMouseUp(e);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x21 && draggable) { m.Result=(IntPtr)3; return; }
            base.WndProc(ref m);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // NOACTIVATE, TOOLWINDOW, LAYERED, TRANSPARENT, TOPMOST
                cp.ExStyle |= 0x08000000 | 0x80 | 0x80000 | (draggable ? 0 : 0x20) | 8;
                return cp;
            }
        }

        internal AutoOverlay(bool drag=false)
        {
            animation.Tick+=delegate { if(Visible) DrawFrame(); };
            VisibleChanged+=delegate { animation.Enabled=Visible && animated; };
            draggable=drag;
            if (drag) Cursor=Cursors.SizeAll;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.Selectable,false);
        }

        internal static Bitmap Render(string[] names, float scale, int width, int bg=OverlayOptions.DefaultBackground, int fg=0)
        {
            int columns=Columns(names.Length,width,scale);
            int rows=(names.Length+columns-1)/columns;
            var image=new Bitmap((int)Math.Ceiling((columns*pitch-8)*scale),
                (int)Math.Ceiling((rows*rowHeight-6)*scale),PixelFormat.Format32bppPArgb);
            using (var g=Graphics.FromImage(image))
            using (var fill=new SolidBrush(Color.FromArgb((int)Math.Ceiling(255*(100-bg)/100.0),36,34,66)))
            using (var text=new SolidBrush(Color.FromArgb(255*(100-fg)/100,Hex(0xf4fdff))))
            using (var shadow=new SolidBrush(Color.FromArgb(255*(100-fg)/100,Hex(0x222039))))
            using (var font=new Font("Segoe UI Semibold",19,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var format=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center })
            {
                g.ScaleTransform(scale,scale);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int i=0;i<names.Length;i++)
                {
                    var center=Center(i,names.Length,columns);
                    int x=center.X,y=center.Y;
                    using(var cap=Round(new Rectangle(x-20,y-19,40,38),6))
                        g.FillPath(fill,cap);
                    var state=g.Save();
                    g.TranslateTransform(x,y);
                    float measured=g.MeasureString(names[i],font).Width;
                    if(measured>42) g.ScaleTransform(42/measured,42/measured);
                    g.DrawString(names[i],font,shadow,0,0,format);
                    g.DrawString(names[i],font,text,0,-1,format);
                    g.Restore(state);
                }
            }
            return image;
        }

        readonly Timer animation=new Timer { Interval=40 };
        Bitmap caps;
        const int pitch=54, rowHeight=46;
        int capCount;
        bool animated;
        internal bool Animating { get { return animation.Enabled; } }
        static int Columns(int count,int width,float scale)
        {
            return Math.Max(1,Math.Min(count,(int)(width/(pitch*scale))));
        }
        static Point Center(int i,int total,int columns)
        {
            int row=i/columns, count=Math.Min(columns,total-row*columns);
            return new Point((columns-count)*pitch/2+(i%columns)*pitch+23,row*rowHeight+20);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animation.Dispose();
                if (caps!=null) { caps.Dispose(); caps=null; }
            }
            base.Dispose(disposing);
        }

        internal static void DrawOrbit(Graphics g,int count,int width,float scale,float phase)
        {
            var saved=g.Save();
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            int columns=Columns(count,width,scale);
            // Keep both the soft tail and the bright tip inside the painted key.
            using(var path=Round(new Rectangle(-18,-17,36,34),4))
            {
                float length=2*(36+34-16)+8*(float)Math.PI;
                for(int layer=0;layer<4;layer++)
                {
                    float thickness=layer==0 ? 3 : layer==1 ? 2 : 1.4f;
                    float tail=length*(.32f-.095f*layer);
                    using(var pen=new Pen(Color.FromArgb(new[]{48,108,175,252}[layer],
                        layer==3 ? Hex(0xf0feff) : Hex(0x70d6ff)),thickness))
                    {
                        pen.DashCap=DashCap.Round;
                        pen.DashPattern=new[]{tail/thickness,(length-tail)/thickness};
                        pen.DashOffset=(tail-phase*length)/thickness;
                        for(int i=0;i<count;i++)
                        {
                            var center=Center(i,count,columns);
                            g.TranslateTransform(center.X,center.Y);
                            g.DrawPath(pen,path);
                            g.TranslateTransform(-center.X,-center.Y);
                        }
                    }
                }
            }
            g.Restore(saved);
        }

        void DrawFrame()
        {
            if(caps==null || !animated) return;
            using(var frame=new Bitmap(caps.Width,caps.Height,PixelFormat.Format32bppPArgb))
            {
                using(var g=Graphics.FromImage(frame))
                {
                    g.DrawImageUnscaled(caps,0,0);
                    DrawOrbit(g,capCount,monitor.Width,zoom,(Environment.TickCount & 0x7fffffff)%3600/3600f);
                }
                Upload(frame,Location);
            }
        }

        internal void Present(int[] keys, Rectangle area, float scale, OverlayOptions options=null, bool preview=false)
        {
            options=options ?? new OverlayOptions();
            float dpi=scale;
            scale*=options.SizePercent/100f;
            bool animate=preview || options.Orbit;
            if (Visible && animate==animated && area==monitor && scale==zoom && last!=null && last.SequenceEqual(keys) &&
                background==options.Background && lettering==options.Lettering)
            {
                var location=options.Position(area,caps.Size,dpi);
                if (Location!=location) Location=location;
                return;
            }
            var titles=layout.Where(s=>Array.IndexOf(keys,s.Key)>=0).Select(s=>s.Title).ToArray();
            if (titles.Length==0) { Hide(); return; }
            if(caps!=null) caps.Dispose();
            caps=Render(titles,scale,area.Width,draggable ? Math.Min(99,options.Background) : options.Background,options.Lettering);
            animated=animate;
            capCount=titles.Length;
            var pos=options.Position(area,caps.Size,dpi);
            last=keys;
            monitor=area;
            zoom=scale;
            background=options.Background;
            lettering=options.Lettering;
            Bounds=new Rectangle(pos,caps.Size);
            if(animated) DrawFrame();
            else Upload(caps,pos);
            animation.Enabled=Visible && animated;
        }

        void Upload(Bitmap bmp, Point pos)
        {
            var size=bmp.Size;
            var origin=Point.Empty;
            var blend=new Blend { Opacity=255, Alpha=1 };
            var handle=Handle;
            var dc=CreateCompatibleDC(IntPtr.Zero);
            if(dc==IntPtr.Zero) { Hide(); return; }
            IntPtr bitmap=IntPtr.Zero, prev=IntPtr.Zero;
            try
            {
                bitmap=bmp.GetHbitmap(Color.FromArgb(0));
                prev=SelectObject(dc,bitmap);
                if (!UpdateLayeredWindow(handle,IntPtr.Zero,ref pos,ref size,dc,ref origin,0,ref blend,2))
                { Hide(); return; }
            }
            finally
            {
                if(prev!=IntPtr.Zero) SelectObject(dc,prev);
                if(bitmap!=IntPtr.Zero) DeleteObject(bitmap);
                DeleteDC(dc);
            }
            if(!Visible) Show();
        }
    }
}
