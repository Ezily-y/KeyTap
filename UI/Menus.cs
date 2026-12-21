using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class KeyTap
{
    sealed class PinMenu : ContextMenuStrip
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        bool pressingPin;
        public bool Pinned { get; private set; }

        bool OverPin(Point pt)
        {
            if (Items.Count == 0) return false;
            Rectangle row = Items[Items.Count - 1].Bounds;
            return row.Contains(pt) && pt.X >= row.Right - row.Height;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            pressingPin = e.Button == MouseButtons.Left && OverPin(e.Location);
            if (!pressingPin) base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!pressingPin) { base.OnMouseUp(e); return; }
            pressingPin = false;
            if (!OverPin(e.Location)) return;
            Pinned = !Pinned;
            AutoClose = !Pinned;
            // Keep the menu above other applications even when AutoClose is off.
            if (Pinned) SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0013);
            Invalidate();
        }

        protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
        {
            base.OnClosing(e);
            if (Pinned && (e.CloseReason == ToolStripDropDownCloseReason.AppClicked ||
                           e.CloseReason == ToolStripDropDownCloseReason.AppFocusChange))
                e.Cancel = true;
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            pressingPin = Pinned = false;
            AutoClose = true;
            base.OnClosed(e);
        }
    }

    ContextMenuStrip FrostMenu()
    {
        var menu = new PinMenu
        {
            Font = Font, BackColor = Color.White, ForeColor = indigo,
            ShowImageMargin = false, ShowCheckMargin = false,
            Renderer = new FrostRenderer(D(100) / 100f),
            Padding = new Padding(0, D(6), 0, D(6)),
            MinimumSize = new Size(D(196), 0)
        };
        menu.ItemAdded += (s,e) =>
        {
            if (e.Item is ToolStripMenuItem)
                e.Item.Padding = new Padding(0, D(8), 0, D(8));
        };
        menu.Opening += delegate
        {
            if (menu.Items.Count == 0) return;
            var first = menu.Items[0];
            int gap = menu.Width - first.Width;
            if (gap == 0) return;
            menu.SuspendLayout();
            foreach (ToolStripItem item in menu.Items)
                if (item is ToolStripMenuItem)
                    item.Padding = new Padding(0, D(8), Math.Max(0, item.Padding.Right + gap), D(8));
            menu.ResumeLayout(true);
        };
        menu.SizeChanged += delegate
        {
            if (menu.Width < D(28) || menu.Height < D(28)) return;
            using (var shape = Round(menu.ClientRectangle, D(13)))
                menu.Region = new Region(shape);
        };
        return menu;
    }

    sealed class FrostRenderer : ToolStripRenderer
    {
        readonly float scale;
        public FrostRenderer(float scale) { this.scale = scale; }
        int Px(int n) { return (int)Math.Round(scale * n); }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Color.White);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = e.ToolStrip.ClientRectangle;
            r.Width--; r.Height--;
            if (r.Height < Px(26)) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Round(r, Px(13)))
            using (var edge = new Pen(Hex(0xdfe1ee),scale))
                e.Graphics.DrawPath(edge,shape);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var item = (ToolStripMenuItem)e.Item;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var box = new Rectangle(Px(5),1,item.Width-Px(10),item.Height-2);
            if (item.Selected || item.Checked)
            {
                using (var shape = Round(box,Px(9)))
                using (var fill = new SolidBrush(item.Checked ? (item.Selected ? pearl : frostKey) : mist))
                    g.FillPath(fill,shape);
            }
            var menu = item.Owner as PinMenu;
            if (menu != null && item == menu.Items[menu.Items.Count - 1])
            {
                var state = g.Save();
                g.TranslateTransform(box.Right - Px(17), box.Top + box.Height/2);
                g.ScaleTransform(scale,scale);
                if (menu.Pinned)
                    using (var shape = Round(new Rectangle(-14,-14,28,28),9))
                    using (var fill = new SolidBrush(pearl))
                        g.FillPath(fill,shape);
                using (var pen = new Pen(menu.Pinned ? Hex(0x655989) : muted,1.6f))
                    DrawPin(g,pen,menu.Pinned);
                g.Restore(state);
            }
            if (item.Checked)
            {
                int x = box.Right-Px(17), y = box.Top+box.Height/2;
                using (var pen = new Pen(violet,1.7f*scale))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen,new[] { new Point(x-Px(5),y), new Point(x-Px(2),y+Px(3)), new Point(x+Px(5),y-Px(4)) });
                }
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var bounds = new Rectangle(Px(16),0,e.Item.Width-Px(50),e.Item.Height);
            TextRenderer.DrawText(e.Graphics,e.Text.Replace("&&","&"),e.TextFont,bounds,indigo,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height/2;
            using (var pen = new Pen(Hex(0xebeef5),scale))
                e.Graphics.DrawLine(pen,Px(16),y,e.Item.Width-Px(16),y);
        }
    }
}
