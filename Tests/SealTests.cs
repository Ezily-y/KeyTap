using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Windows.Forms;

partial class KeyTap
{
    internal void CheckSeals()
    {
        string[] names={"等你回江湖","准备就绪","连按中","自动 · R T","安心打字","登录保护中","已暂停","已开启","稍候片刻","输入已暂停"};
        using(var bmp=new Bitmap(840,332))
        using(var g=Graphics.FromImage(bmp))
        using(var font=new Font(uiFamily,18,GraphicsUnit.Pixel))
        using(var fmt=new StringFormat { Alignment=StringAlignment.Center })
        {
            g.Clear(Hex(0xf4f3fa));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            for(int i=0;i<names.Length;i++)
            {
                var kind=SealFor(names[i]);
                ExpectBridge((int)kind==i);
                int x=84+168*(i%5),y=65+166*(i/5);
                var save=g.Save();
                g.TranslateTransform(x,y);
                g.ScaleTransform(2,2);
                PaintSeal(g,kind,0,false);
                g.Restore(save);
                g.DrawString(names[i],font,Brushes.MidnightBlue,x,y+56,fmt);
            }
            bmp.Save("Preview/Seals.png",System.Drawing.Imaging.ImageFormat.Png);
        }
        var original=StateText();
        ChangeSeal("自动 · R");
        ExpectBridge(sealTimer.Enabled);
        sealStart=clock.ElapsedMilliseconds-500;
        UpdateSealTimer();
        ExpectBridge(sealTimer.Enabled && sealTimer.Interval==50);
        Hide();
        ExpectBridge(!sealTimer.Enabled);
        Show();
        ExpectBridge(sealTimer.Enabled);
        using(var tile=new Bitmap(60,60))
        using(var g=Graphics.FromImage(tile))
        {
            g.TranslateTransform(30,30);
            var watch=Stopwatch.StartNew();
            for(int i=0;i<500;i++) PaintSeal(g,Seal.Auto,i,false);
            Console.WriteLine("Cached seal paint mean {0:F3} ms",watch.Elapsed.TotalMilliseconds/500);
        }
        ChangeSeal("安心打字");
        ExpectBridge(sealTimer.Enabled && sealTimer.Interval==32);
        sealStart=clock.ElapsedMilliseconds-400;
        UpdateSealTimer();
        ExpectBridge(!sealTimer.Enabled);
        ChangeSeal(original);
        sealStart=-1000;
        UpdateSealTimer();
        ExpectBridge(Text=="轻连按键" && !sealTimer.Enabled);
        Console.WriteLine("10 seal states, active rotation, transition, hidden and idle stop PASS");
    }
}
