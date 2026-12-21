using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class KeyTap
{
    enum Seal { Waiting, Ready, Hold, Auto, Writing, Locked, Paused, Started, Checking, Error }
    static Seal SealFor(string state)
    {
        if (state.StartsWith("自动 · ",StringComparison.Ordinal)) return Seal.Auto;
        switch(state)
        {
            case "准备就绪": return Seal.Ready;
            case "连按中": return Seal.Hold;
            case "安心打字": return Seal.Writing;
            case "登录保护中": return Seal.Locked;
            case "已暂停": return Seal.Paused;
            case "已开启": return Seal.Started;
            case "稍候片刻": case "准备中": return Seal.Checking;
            case "输入已暂停": case "设置未保存": return Seal.Error;
            default: return Seal.Waiting;
        }
    }

    static Color SealColor(Seal s)
    {
        switch(s)
        {
            case Seal.Auto: return Hex(0xbe548e);
            case Seal.Hold: return Hex(0x487fc0);
            case Seal.Started: case Seal.Ready: return Hex(0x358683);
            case Seal.Paused: return Hex(0x89869e);
            case Seal.Writing: return Hex(0xa36c98);
            case Seal.Locked: return Hex(0xb07d48);
            case Seal.Error: return Hex(0xc95368);
            default: return Hex(0x8176ac);
        }
    }

    readonly Timer sealTimer=new Timer();
    readonly Bitmap[] rings=new Bitmap[Enum.GetValues(typeof(Seal)).Length];
    Seal currentSeal, previousSeal;
    long sealStart=-1000, previousStart;
    const int transitionMs=320;
    bool Spinning { get { return currentSeal==Seal.Auto || currentSeal==Seal.Hold; } }

    void SetupSeal()
    {
        sealTimer.Tick+=delegate {
            UpdateSealTimer();
            if(hero.Visible) hero.Invalidate(Box(11,40,58,58));
        };
        VisibleChanged+=delegate { UpdateSealTimer(); };
        hero.VisibleChanged+=delegate { UpdateSealTimer(); };
        Resize+=delegate { UpdateSealTimer(); };
        Disposed+=delegate {
            sealTimer.Dispose();
            foreach(var ring in rings) if(ring!=null) ring.Dispose();
            if(bannerCache!=null) bannerCache.Dispose();
        };
    }

    void UpdateSealTimer()
    {
        if (closing || IsDisposed || !Visible || !hero.Visible || WindowState==FormWindowState.Minimized)
        {
            sealTimer.Stop();
            return;
        }
        bool switching=clock.ElapsedMilliseconds-sealStart<transitionMs;
        sealTimer.Interval=switching ? 32 : 50;
        sealTimer.Enabled=switching || Spinning;
    }

    void ChangeSeal(string state)
    {
        Seal next=SealFor(state);
        if(next==currentSeal) return;
        previousStart=sealStart;
        previousSeal=currentSeal;
        currentSeal=next;
        sealStart=lastState==null || !hero.Visible ? -1000 : clock.ElapsedMilliseconds;
        UpdateSealTimer();
    }

    // The compass rose and runes are rasterized just once per state, at 3x.
    static Bitmap MakeRing(Seal s)
    {
        Color c=SealColor(s);
        bool dim=s==Seal.Paused || s==Seal.Checking;
        int n=s==Seal.Auto ? 8 : s==Seal.Hold ? 5 : s==Seal.Locked ? 4 :
            s==Seal.Writing ? 3 : s==Seal.Ready ? 8 : s==Seal.Error ? 3 : 6;
        var image=new Bitmap(168,168,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(image))
        using(var orbit=new Pen(Color.FromArgb(dim ? 110 : 195,c),1.05f))
        using(var fine=new Pen(Color.FromArgb(dim ? 55 : 132,c),.85f))
        using(var ink=new SolidBrush(c))
        using(var accent=new SolidBrush(s==Seal.Error ? c : Hex(0xe891b4)))
        using(var tint=new SolidBrush(Color.FromArgb(dim ? 9 : 21,c)))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(84,84);
            g.ScaleTransform(3,3);
            g.FillEllipse(Brushes.White,-22,-22,44,44);
            g.FillEllipse(tint,-20,-20,40,40);
            g.DrawEllipse(fine,-13,-13,26,26);
            if(!dim)
            {
                PointF[] points=new PointF[n];
                for(int j=0;j<n;j++)
                {
                    double a=j*2*Math.PI/n;
                    points[j]=new PointF(18*(float)Math.Sin(a),-18*(float)Math.Cos(a));
                }
                g.DrawPolygon(fine,points);
                if(s==Seal.Auto || s==Seal.Ready || s==Seal.Waiting)
                    for(int j=0;j<n;j++) g.DrawLine(fine,points[j],points[(j+2)%n]);
            }
            for(int j=0;j<n;j++)
            {
                float step=360f/n;
                g.DrawArc(orbit,-20,-20,40,40,-82,step-16);
                if(!dim)
                {
                    g.DrawLine(orbit,0,-19,0,-16);
                    g.FillEllipse(ink,-1.2f,-19.2f,2.4f,2.4f);
                }
                if(j==0 || (j==n/2 && n%2==0))
                    KeyGlyph.Star(g,0,-21,4,j==0 && !dim ? accent : ink);
                else g.FillEllipse(ink,-1.25f,-22,2.5f,2.5f);
                g.RotateTransform(step);
            }
        }
        return image;
    }

    void DrawSeal(Graphics g)
    {
        long now=clock.ElapsedMilliseconds;
        float t=Math.Min(1f,Math.Max(0f,(now-sealStart)/(float)transitionMs));
        var state=g.Save();
        g.TranslateTransform(40,69);
        if(t<1)
        {
            // Fold away the previous seal, then spring the new one into place.
            float pulse=(float)Math.Sin(Math.PI*t);
            using(var wave=new Pen(Color.FromArgb((int)(155*pulse),SealColor(currentSeal)),1.5f))
            {
                float r=14+13*t;
                g.DrawEllipse(wave,-r,-r,r*2,r*2);
            }
            float scale=1-.42f*pulse;
            g.ScaleTransform(scale,scale);
        }
        Seal s=t<.4f ? previousSeal : currentSeal;
        float spin=s==Seal.Auto ? -360f/5200 : s==Seal.Hold ? 360f/8400 : 0;
        float angle=(now-(t<.4f ? previousStart : sealStart))*spin%360+
            (t<.4f ? 48*t : -60*(1-t)*(1-t));
        PaintSeal(g,s,angle,sealHot);
        g.Restore(state);
    }

    void PaintSeal(Graphics g, Seal s,float degrees,bool hot)
    {
        var layer=g.Save();
        g.RotateTransform(degrees);
        int index=(int)s;
        if(rings[index]==null) rings[index]=MakeRing(s);
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        g.DrawImage(rings[index],-28,-28,56,56);
        g.Restore(layer);
        var color=SealColor(s);
        using(var pen=new Pen(color,2.1f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var ink=new SolidBrush(color))
        {
            if(hot && s!=Seal.Paused && s!=Seal.Error)
            {
                pen.Width=3.3f;
                g.DrawLine(pen,-3,-5,-3,5);
                g.DrawLine(pen,3,-5,3,5);
                return;
            }
            switch(s)
            {
                case Seal.Paused:
                    g.FillPolygon(ink,new[]{new Point(-4,-7),new Point(7,0),new Point(-4,7)}); break;
                case Seal.Auto:
                    g.DrawBezier(pen,-8,0,-8,-10,1,-1,3,2);
                    g.DrawBezier(pen,3,2,6,6,8,4,8,0);
                    g.DrawBezier(pen,8,0,8,-10,-1,-1,-3,2);
                    g.DrawBezier(pen,-3,2,-6,6,-8,4,-8,0); break;
                case Seal.Hold:
                    g.FillPolygon(ink,new[]{new Point(4,-9),new Point(-7,1),new Point(-1,1),new Point(-4,9),new Point(7,-2),new Point(1,-2)}); break;
                case Seal.Started:
                    g.DrawLines(pen,new[]{new Point(-6,0),new Point(-2,4),new Point(6,-5)});break;
                case Seal.Writing:
                    g.DrawLine(pen,-6,-6,6,-6);
                    g.DrawLine(pen,0,-6,0,6);
                    g.DrawLine(pen,-3,6,3,6);break;
                case Seal.Locked:
                    g.DrawArc(pen,-4,-8,8,10,180,180);
                    g.FillRectangle(ink,-6,-3,12,10);
                    g.FillEllipse(Brushes.White,-1.5f,0,3,3);break;
                case Seal.Error:
                    g.DrawLine(pen,0,-7,0,1);
                    g.FillEllipse(ink,-1.6f,4,3.2f,3.2f);break;
                case Seal.Checking:
                    for(int i=-1;i<=1;i++) g.FillEllipse(ink,5*i-1.5f,-1.5f,3,3);break;
                case Seal.Waiting:
                    g.FillEllipse(ink,-7,-7,14,14);
                    using(var pale=new SolidBrush(Hex(0xf5f4fa))) g.FillEllipse(pale,-2,-9,12,12);
                    KeyGlyph.Star(g,5,-4,4,ink);break;
                default: KeyGlyph.Star(g,0,0,10,ink);break;
            }
        }
    }
}
