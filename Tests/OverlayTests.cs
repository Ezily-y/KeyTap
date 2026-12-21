using System;
using System.Drawing;
using System.Windows.Forms;

partial class KeyTap
{
    internal static void CheckAutoOverlay()
    {
        using(var bmp=AutoOverlay.Render(new[]{"R","T"},1,1920))
        {
            ExpectBridge(bmp.GetPixel(50,20).A==0 && bmp.GetPixel(12,20).A==21);
            ExpectBridge(bmp.GetPixel(2,6).A==0 && bmp.GetPixel(44,34).A==0);
            bmp.Save("bin/AutoOverlay.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        var old=new OverlayOptions { Background=76,X=36,Y=48 }.Xml();
        ExpectBridge(OverlayOptions.Read(old).Background==76);
        old.Attribute("styleVersion").Remove();
        var migrated=OverlayOptions.Read(old);
        ExpectBridge(migrated.Background==92 && migrated.X==36 && migrated.Y==48);
        old.SetAttributeValue("background",85);
        ExpectBridge(OverlayOptions.Read(old).Background==85);
        var before=GetForegroundWindow();
        var area=Screen.PrimaryScreen.Bounds;
        using(var view=new AutoOverlay())
        {
            ExpectBridge(OverlayOptions.Read(null).Orbit);
            view.Present(new[]{82,84},area,1);
            Application.DoEvents();
            ExpectBridge(view.Visible && view.Width==100 && view.Top==area.Top+12 &&
                view.Animating && before==GetForegroundWindow());
            ExpectBridge(WindowFromPoint(new Point(view.Left+32,view.Top+30))!=view.Handle);
            var still=new OverlayOptions { Orbit=false };
            view.Present(new[]{82,84},area,1,still);
            Application.DoEvents();
            Console.WriteLine("Overlay "+view.Bounds+" on "+area);
            Console.WriteLine("focus "+(before==GetForegroundWindow())+" hit "+(WindowFromPoint(new Point(view.Left+23,view.Top+20))==view.Handle));
            ExpectBridge(view.Visible && before==GetForegroundWindow() && view.Top==area.Top+12 &&
                view.Width==100 && view.Left==area.Left+(area.Width-100)/2);
            ExpectBridge(WindowFromPoint(new Point(view.Left+23,view.Top+20))!=view.Handle);
            view.Present(new[]{84},area,1,still);
            Application.DoEvents(); Console.WriteLine("one "+view.Bounds+" visible "+view.Visible);
            ExpectBridge(view.Visible && view.Width==46 && view.Left==area.Left+(area.Width-46)/2);
            view.Hide();
            ExpectBridge(!view.Visible);
        }
        Console.WriteLine("Auto key overlay alpha, centering, click-through, no activation PASS");
    }
}
