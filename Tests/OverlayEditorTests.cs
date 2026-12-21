using System;
using System.Drawing;
using System.Windows.Forms;

partial class KeyTap
{
    internal void TestOverlayEditor(Form f)
    {
        ExpectBridge(overlayPreview!=null && overlayPreview.Visible);
        int w=overlayPreview.Width;
        var on=(CheckBox)f.Controls["OverlayEnabled"];
        on.Checked=false;
        ExpectBridge(!overlayPreview.Visible);
        on.Checked=true;
        ((TrackBar)f.Controls["OverlayBar0"]).Value=150;
        ((TrackBar)f.Controls["OverlayBar1"]).Value=80;
        ((TrackBar)f.Controls["OverlayBar2"]).Value=25;
        ExpectBridge(overlayPreview.Width>w);
        var orbit=(CheckBox)f.Controls["OverlayOrbit"];
        ExpectBridge(orbit.Checked);
        var bounds=overlayPreview.Bounds;
        orbit.Checked=false;
        ExpectBridge(overlayPreview.Bounds==bounds && !overlayPreview.Animating);
        orbit.Checked=true;
        ExpectBridge(overlayPreview.Bounds==bounds && overlayPreview.Animating);
        var button=(Button)f.Controls["OverlayDrag"];
        button.PerformClick();
        var pt=new Point(overlayPreview.Left+18,overlayPreview.Top+20);
        ExpectBridge(WindowFromPoint(pt)==overlayPreview.Handle);
        int x=overlayPreview.Left, y=overlayPreview.Top;
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        Action<string,int,int> mouse=(name,a,b)=>typeof(AutoOverlay).GetMethod(name,flags).Invoke(overlayPreview,
            new object[]{new MouseEventArgs(MouseButtons.Left,1,a,b,0)});
        mouse("OnMouseDown",18,20);
        mouse("OnMouseMove",118,65);
        mouse("OnMouseUp",18,20);
        ExpectBridge(Math.Abs(overlayPreview.Left-x-100)<=1 && Math.Abs(overlayPreview.Top-y-45)<=1);
        button.PerformClick();
        ExpectBridge(WindowFromPoint(new Point(overlayPreview.Left+18,overlayPreview.Top+20))!=overlayPreview.Handle);
        ((NumericUpDown)f.Controls["OverlayX"]).Value=-47;
        ((NumericUpDown)f.Controls["OverlayY"]).Value=72;
        f.Close();
    }

    internal void TestOverlayReload()
    {
        using(var blank=AutoOverlay.Render(new[]{"R"},1,1920,100,100))
        using(var solid=AutoOverlay.Render(new[]{"R"},1,1920,0,0))
        {
            for(int x=9;x<36;x++)
            for(int y=8;y<31;y++)
                ExpectBridge(blank.GetPixel(x,y).A==0 && solid.GetPixel(x,y).A==255);
        }
        using(var frames=new Bitmap(360,60))
        using(var g=Graphics.FromImage(frames))
        using(var keys=AutoOverlay.Render(new[]{"R","T"},1,1920))
        {
            g.Clear(Color.FromArgb(39,40,60));
            for(int i=0;i<3;i++)
            {
                g.DrawImageUnscaled(keys,10,10);
                g.TranslateTransform(10,10);
                AutoOverlay.DrawOrbit(g,2,1920,1,i*.19f);
                g.TranslateTransform(-10,-10);
                g.TranslateTransform(120,0);
            }
            int changed=0;
            for(int x=0;x<120;x++)
            for(int y=0;y<60;y++)
            {
                var pixel=frames.GetPixel(x,y);
                if(x<10 || x>=110 || (x>=56 && x<64) || y<10 || y>=50)
                    ExpectBridge(pixel.ToArgb()==Color.FromArgb(39,40,60).ToArgb());
                if(pixel!=frames.GetPixel(x+120,y)) changed++;
            }
            ExpectBridge(changed>50);
            frames.Save("Preview/Orbit.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        var o=overlayOptions;
        ExpectBridge(o.Orbit && o.SizePercent==150 && o.Background==80 && o.Lettering==25 && o.X==-47 && o.Y==72);
        var area=new Rectangle(-1920,0,1920,1080);
        o.Anchor=1; o.X=0;
        ExpectBridge(o.Position(area,new Size(100,40),1)==new Point(-100,72));
        o.Anchor=-1; o.X=-500; o.Y=2000;
        ExpectBridge(o.Position(area,new Size(100,40),1)==new Point(-1920,1040));
    }
}
