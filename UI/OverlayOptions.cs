using System;
using System.Drawing;
using System.Windows.Forms;
using System.Xml.Linq;

partial class KeyTap
{
    sealed class OverlayOptions
    {
        internal bool Enabled=true, Orbit=true;
        internal const int DefaultBackground=92;
        internal int SizePercent=100, Background=DefaultBackground, Lettering, Anchor, X, Y=12;

        internal XElement Xml()
        {
            return new XElement("overlay",new XAttribute("styleVersion",2),new XAttribute("enabled",Enabled),new XAttribute("orbit",Orbit),
                new XAttribute("size",SizePercent),new XAttribute("background",Background),
                new XAttribute("font",Lettering),new XAttribute("anchor",Anchor),
                new XAttribute("x",X),new XAttribute("y",Y));
        }

        internal static OverlayOptions Read(XElement node)
        {
            var o=new OverlayOptions();
            if (node==null) return o;
            Func<string,int,int,int,int> read=(name,min,max,fallback)=>{
                int value;
                return int.TryParse((string)node.Attribute(name),out value) ?
                    Math.Max(min,Math.Min(max,value)) : fallback;
            };
            bool enabled;
            if (bool.TryParse((string)node.Attribute("enabled"),out enabled)) o.Enabled=enabled;
            bool orbit;
            if (bool.TryParse((string)node.Attribute("orbit"),out orbit)) o.Orbit=orbit;
            o.SizePercent=read("size",50,200,100);
            o.Background=read("background",0,100,DefaultBackground);
            // Migrate only the old factory value. Explicit later choices survive reload.
            if (node.Attribute("styleVersion")==null && o.Background==76)
                o.Background=DefaultBackground;
            o.Lettering=read("font",0,100,0);
            o.Anchor=read("anchor",-1,1,0);
            o.X=read("x",-65535,65535,0);
            o.Y=read("y",0,65535,12);
            return o;
        }

        int BaseX(int span) { return Anchor<0 ? 0 : Anchor>0 ? span : span/2; }

        internal Point Position(Rectangle area, Size size, float dpi)
        {
            int span=Math.Max(0,area.Width-size.Width);
            return new Point(area.Left+Math.Max(0,Math.Min(span,BaseX(span)+(int)Math.Round(X*dpi))),
                area.Top+Math.Max(0,Math.Min(area.Height-size.Height,(int)Math.Round(Y*dpi))));
        }

        internal void MoveTo(Point point, Rectangle area, Size size, float dpi)
        {
            int span=Math.Max(0,area.Width-size.Width);
            X=(int)Math.Round((Math.Max(0,Math.Min(span,point.X-area.Left))-BaseX(span))/dpi);
            Y=(int)Math.Round(Math.Max(0,Math.Min(area.Height-size.Height,point.Y-area.Top))/dpi);
        }
    }

    void ShowOverlayOptions()
    {
        using(var f=Sheet("悬浮按键",D(458),D(536)))
        using(var saveTimer=new Timer { Interval=250 })
        {
            var o=overlayOptions;
            var area=Screen.FromControl(topSheet ?? this).Bounds;
            float dpi=D(100)/100f;
            bool loading=true, drag=false;
            if (autoOverlay!=null) autoOverlay.Hide();
            Line(f,"显示自动连按键位",63,38,true).Width=D(300);
            var on=new Switch(o.Enabled) { Name="OverlayEnabled",Bounds=Box(388,69,46,27),AccessibleName="显示悬浮按键" };
            f.Controls.Add(on);
            string[] labels={"按键大小","背景透明度","字体透明度"};
            var bars=new TrackBar[3];
            var values=new Label[3];
            for(int i=0;i<3;i++)
            {
                int y=111+i*46;
                Line(f,labels[i],y,34,true).Width=D(111);
                var bar=bars[i]=new TrackBar { Name="OverlayBar"+i,AccessibleName=labels[i],AutoSize=false,
                    Bounds=Box(135,y+5,229,30),Minimum=i==0?50:0,Maximum=i==0?200:100,
                    TickStyle=TickStyle.None,BackColor=Color.White,LargeChange=5 };
                f.Controls.Add(bar);
                values[i]=Line(f,"",y,34,true);
                values[i].Bounds=Box(365,y,69,34);
                values[i].TextAlign=ContentAlignment.MiddleRight;
            }
            Line(f,"水平对齐",251,38,true).Width=D(106);
            var align=new Cap[3];
            var xInput=new NumericUpDown { Name="OverlayX",Minimum=-65535,Maximum=65535,
                Bounds=Box(116,308,99,30),AccessibleName="水平偏移",TextAlign=HorizontalAlignment.Center };
            var yInput=new NumericUpDown { Name="OverlayY",Minimum=0,Maximum=65535,
                Bounds=Box(335,308,99,30),AccessibleName="距顶部",TextAlign=HorizontalAlignment.Center };
            Line(f,"水平偏移",304,32).Width=D(91);
            Line(f,"距顶部",304,32).Bounds=Box(253,304,80,32);
            f.Controls.AddRange(new Control[]{xInput,yInput});
            Line(f,"\u6e38\u620f\u5185\u73af\u7ed5\u52a8\u6548",348,38,true).Width=D(300);
            var orbit=new Switch(o.Orbit) { Name="OverlayOrbit",Bounds=Box(388,354,46,27),AccessibleName="\u6e38\u620f\u5185\u73af\u7ed5\u52a8\u6548" };
            f.Controls.Add(orbit);
            var hint=Line(f,"",388,58);
            hint.Font=detailFont;
            var move=ActionButton(f,"拖动定位",24,466,130,delegate{},true);
            move.Name="OverlayDrag";
            var reset=ActionButton(f,"恢复默认",164,466,130,delegate{});
            ActionButton(f,"完成",304,466,130,()=>f.DialogResult=DialogResult.OK,true);
            saveTimer.Tick+=delegate { saveTimer.Stop(); Save(); };
            reset.Name="OverlayReset";
            Action refresh=null;
            Action<Point> moved=point=>{
                if (!drag || overlayPreview==null) return;
                o.MoveTo(point,area,overlayPreview.Size,dpi);
                refresh();
                saveTimer.Stop();
                saveTimer.Start();
            };
            bool interactive=false;
            refresh=delegate {
                loading=true;
                on.Checked=o.Enabled;
                orbit.Checked=o.Orbit;
                bars[0].Value=o.SizePercent;
                bars[1].Value=o.Background;
                bars[2].Value=o.Lettering;
                for(int i=0;i<3;i++)
                {
                    values[i].Text=bars[i].Value+"%";
                    align[i].BackColor=i==o.Anchor+1 ? pearl : mist;
                }
                xInput.Value=o.X;
                yInput.Value=o.Y;
                loading=false;
                if (!o.Enabled) drag=false;
                move.Enabled=o.Enabled;
                move.Text=drag ? "结束定位" : "拖动定位";
                hint.Text=!o.Enabled ? "悬浮显示已关闭，连按功能不受影响。" :
                    drag ? "按住屏幕上的 R 或 T 拖动，松开后点「结束定位」。" :
                    "屏幕上实时预览 R、T，位置按像素微调。更改自动保存。";
                if (overlayPreview==null || interactive!=drag)
                {
                    if (overlayPreview!=null) overlayPreview.Dispose();
                    overlayPreview=new AutoOverlay(drag) { Moved=moved };
                    interactive=drag;
                }
                if (o.Enabled) overlayPreview.Present(new[]{82,84},area,dpi,o,drag);
                else overlayPreview.Hide();
            };
            Action changed=delegate {
                if (loading) return;
                refresh();
                saveTimer.Stop();
                saveTimer.Start();
            };
            for(int i=0;i<3;i++)
            {
                int anchor=i-1;
                align[i]=ActionButton(f,new[]{"左","居中","右"}[i],136+i*102,251,94,
                    delegate { o.Anchor=anchor; o.X=0; changed(); });
                bars[i].ValueChanged+=delegate {
                    if (loading) return;
                    o.SizePercent=bars[0].Value;
                    o.Background=bars[1].Value;
                    o.Lettering=bars[2].Value;
                    changed();
                };
            }
            orbit.CheckedChanged+=delegate { if(!loading) { o.Orbit=orbit.Checked; changed(); } };
            on.CheckedChanged+=delegate { if(!loading) { o.Enabled=on.Checked; changed(); } };
            xInput.ValueChanged+=delegate { if(!loading) { o.X=(int)xInput.Value; changed(); } };
            yInput.ValueChanged+=delegate { if(!loading) { o.Y=(int)yInput.Value; changed(); } };
            move.Click+=delegate { drag=!drag; changed(); };
            reset.Click+=delegate { drag=false; o=overlayOptions=new OverlayOptions(); changed(); };
            f.VisibleChanged+=delegate { if (f.Visible && loading) refresh(); };
            try { ShowSheet(f); }
            finally
            {
                saveTimer.Stop();
                if (overlayPreview!=null) overlayPreview.Dispose();
                overlayPreview=null;
                Save();
            }
        }
    }
}
