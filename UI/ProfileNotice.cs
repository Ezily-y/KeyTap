using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class KeyTap
{
    ProfileBubble bubble;
    bool noticeQueued;
    readonly Timer noticeTimer = new Timer { Interval = 1200 };

    void QueueProfileNotice()
    {
        if (noticeQueued || closing) return;
        noticeQueued = true;
        BeginInvoke((Action)delegate
        {
            noticeQueued = false;
            if (closing || IsDisposed) return;
            RefreshDragon();
            PlayCue(switchBell);
            noticeTimer.Stop();
            plans.BackColor = pearl;
            if (!test && (!Visible || !ContainsFocus || display.Game))
            {
                if (bubble == null) bubble = new ProfileBubble(actionFont);
                var area = Screen.FromHandle(GetForegroundWindow()).WorkingArea;
                bubble.Present(Current.Name, area, D(100) / 100f);
            }
            else if (bubble != null) bubble.Hide();
            noticeTimer.Start();
        });
    }

    sealed class ProfileBubble : Form
    {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // No activation, task switcher entry or mouse hit testing.
                cp.ExStyle |= 0x08000000 | 0x80 | 0x80000 | 0x20 | 0x8;
                return cp;
            }
        }

        public ProfileBubble(Font font)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            SetStyle(ControlStyles.Selectable, false);
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.White;
            DoubleBuffered = true;
            Font = font;
            Opacity = .97;
        }

        public void Present(string name, Rectangle area, float scale)
        {
            Text = "已切换  ·  " + name;
            int h = (int)(42 * scale);
            int w = Math.Max((int)(152 * scale), TextRenderer.MeasureText(Text,Font).Width + h);
            Bounds = new Rectangle(area.Left + (area.Width-w)/2, area.Top + (int)(48*scale), w, h);
            using (var shape = Round(ClientRectangle,h/2)) Region = new Region(shape);
            if (!Visible)
            {
                CreateHandleIfNeeded();
                Show();
            }
            Invalidate();
        }

        void CreateHandleIfNeeded()
        {
            if (!IsHandleCreated) CreateHandle();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Round(new Rectangle(0,0,Width-1,Height-1),(Height-1)/2))
            using (var edge = new Pen(Hex(0xd3cfe6))) g.DrawPath(edge,shape);
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,indigo,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
