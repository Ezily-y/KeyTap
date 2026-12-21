using System.Drawing;
using System.Drawing.Drawing2D;

static class KeyGlyph
{
    public static readonly Color Lavender = Color.FromArgb(129,121,166);

    public static void Star(Graphics g, int x, int y, int size, Brush brush)
    {
        int d = size / 4;
        g.FillPolygon(brush, new[] { new Point(x, y - size), new Point(x + d, y - d), new Point(x + size, y), new Point(x + d, y + d), new Point(x, y + size), new Point(x - d, y + d), new Point(x - size, y), new Point(x - d, y - d) });
    }

    static void Tile(Graphics g, Brush color, int x,int y,int w,int h,int r)
    {
        using(var path=new GraphicsPath())
        {
            int d=r*2;
            path.AddArc(x,y,d,d,180,90);
            path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);
            path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            g.FillPath(color,path);
        }
    }

    public static void Icon(Graphics g,bool compact)
    {
        using(var depth=new SolidBrush(Color.FromArgb(98,91,136)))
        using(var baseKey=new LinearGradientBrush(new Rectangle(0,20,68,72),
            Color.FromArgb(207,204,235),Lavender,80))
        using(var rim=new SolidBrush(Color.FromArgb(145,138,186)))
        using(var top=new LinearGradientBrush(new Rectangle(24,12,60,58),
            Color.FromArgb(247,249,252),Color.FromArgb(231,231,246),65))
        using(var light=new SolidBrush(Color.FromArgb(232,127,170)))
        {
            Tile(g,depth,4,28,66,67,18);
            Tile(g,baseKey,4,23,66,65,18);
            Tile(g,depth,24,13,67,65,18);
            Tile(g,rim,24,7,67,64,18);
            Tile(g,top,29,12,57,54,13);
            Star(g,57,39,compact ? 25 : 21,depth);
            Star(g,86,13,compact ? 14 : 12,light);
        }
    }
}
