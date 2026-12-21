using System.Drawing.Drawing2D;
using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using KeyInput;

partial class KeyTap
{
    void SetupDragon()
    {
        SuspendLayout();
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(448, 425);
        BackColor = Color.White;
#if PREVIEW
        Text = "轻连按键 · 测试版";
#else
        Text = "轻连按键";
#endif
        DoubleBuffered = true;
        keyFont = new Font(uiFamily, 12);
        actionFont = new Font(uiFamily, 10.5f);
        heroFont = new Font(uiFamily, 19, FontStyle.Regular, GraphicsUnit.Pixel);
        detailFont = new Font(uiFamily, 10);
        using (var stream = typeof(KeyTap).Assembly.GetManifestResourceStream("portrait"))
        using (var img = Image.FromStream(stream))
            mascot = new Bitmap(img, 648, 432);
        using (var stream = typeof(KeyTap).Assembly.GetManifestResourceStream("icon"))
            Icon = new Icon(stream, 32, 32);
        MouseDown += DragBar;
        plans = Make("", 19, 14, 118, 34, ShowProfileMenu);
        plans.Name = "Profiles";
        plans.AccessibleName = "切换方案";
        interval = new TextBox
        {
            Name = "Interval",
            AccessibleName = "连按间隔（毫秒）",
            Text = configuredInterval.ToString(),
            Font = actionFont,
            ForeColor = indigo,
            BackColor = Color.White,
            BorderStyle = BorderStyle.None,
            Bounds = new Rectangle(235, 21, 31, 22),
            ImeMode = ImeMode.Disable,
            MaxLength = 3,
            TextAlign = HorizontalAlignment.Center,
            TabStop = false
        };
        Controls.Add(interval);
        int beforeEdit = configuredInterval;
        interval.TextChanged += delegate
        {
            int ms;
            // Leave partial input intact while typing a multi-digit value.
            if (int.TryParse(interval.Text, out ms) && ms == Repeat.ClampInterval(ms))
                ApplyInterval(ms);
        };
        interval.KeyPress += (s, e) =>
        {
            if (!char.IsControl(e.KeyChar) && (e.KeyChar < '0' || e.KeyChar > '9'))
                e.Handled = true;
        };
        interval.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.SuppressKeyPress = true;
                StepInterval(e.KeyCode == Keys.Up ? 1 : -1);
                return;
            }
            if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape)
                return;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
                interval.Text = beforeEdit.ToString();
            CommitInterval();
            ActiveControl = null;
        };
        interval.Leave += delegate
        {
            CommitInterval();
        };
        Deactivate += delegate
        {
            CommitInterval();
        };
        tips.SetToolTip(interval, "连按间隔 2–500 ms，越小越快。↑ ↓ 微调，Esc 撤销");
        interval.Enter += delegate
        {
            beforeEdit = configuredInterval;
            BeginInvoke((Action)(() =>
            {
                if (interval.Focused)
                    interval.SelectAll();
            }));
            Invalidate();
        };
        interval.Leave += delegate
        {
            Invalidate();
        };
        var minus = Make("−", 214, 18, 21, 26, () => StepInterval(-1));
        var plus = Make("+", 286, 18, 21, 26, () => StepInterval(1));
        minus.Name = "IntervalMinus";
        plus.Name = "IntervalPlus";
        tips.SetToolTip(minus, minus.AccessibleName = "加快，间隔减少 1 ms");
        tips.SetToolTip(plus, plus.AccessibleName = "减慢，间隔增加 1 ms");
        var unit = Caption("", 266, 20, 20, 9);
        unit.Paint += (s,e) => TextRenderer.DrawText(e.Graphics, "ms", unit.Font,
            unit.ClientRectangle, unit.ForeColor, TextFormatFlags.NoPadding |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        unit.Height = 22;
        unit.ForeColor = muted;
        unit.Click += delegate
        {
            interval.Focus();
            interval.SelectAll();
        };
        pin = Make("", 311, 15, 32, 32, delegate
        {
            TopMost = !TopMost;
            pin.Pinned = TopMost;
            pin.BackColor = TopMost ? pearl : Color.White;
            pin.ForeColor = TopMost ? Hex(0x655989) : indigo;
            tips.SetToolTip(pin, TopMost ? "取消置顶" : "窗口置顶");
            pin.Invalidate();
            pinned = TopMost;
            Save();
        });
        pin.Name = "Pin";
        if (pinned)
        {
            TopMost = true;
            pin.Pinned = true;
            pin.BackColor = pearl;
            pin.ForeColor = Hex(0x655989);
        }

        var settings = Make("", 140, 15, 32, 32, ShowOptions);
        settings.Symbol = 5;
        settings.Name = "Settings";
        tips.SetToolTip(settings, "偏好与帮助 · " + (IsAdmin() ? "管理员权限" : "普通权限"));
        expand = Make("", 180, 15, 32, 32, SwitchLayout);
        expand.Name = "Expand";
        expand.Symbol = 4;
        tips.SetToolTip(expand, "自定义键盘");
        var min = Make("", 352, 15, 32, 32, () => WindowState = FormWindowState.Minimized);
        var close = Make("", 393, 15, 32, 32, Close);
        headerTools = new Control[]
        {
            settings,
            expand,
            minus,
            plus,
            interval,
            unit,
            pin,
            min,
            close
        };
        pin.Symbol = 1;
        min.Symbol = 2;
        close.Symbol = 3;
        tips.SetToolTip(pin, pinned ? "取消置顶" : "窗口置顶");
        tips.SetToolTip(min, "最小化到托盘");
        tips.SetToolTip(close, "退出");
        hero = new Banner
        {
            Bounds = new Rectangle(23, 49, 402, 129)
        };
        hero.Paint += DrawBanner;
        SetupSeal();
        hero.Cursor = Cursors.Hand;
        hero.MouseMove += (sender, e) => HoverSeal(OnSeal(e.Location));
        hero.MouseLeave += delegate { HoverSeal(false); };
        hero.MouseDown += (sender, e) => sealDown = OnSeal(e.Location);
        hero.MouseClick += (sender, e) =>
        {
            if (e.Button != MouseButtons.Left || sealDown != OnSeal(e.Location)) return;
            if (sealDown) Toggle();
            else ShowDetails();
        };
        tips.SetToolTip(hero, "查看状态");
        Controls.Add(hero);
        empty = Make("＋   选择键位", 23, 194, 402, 44, SwitchLayout);
        empty.BackColor = Hex(0xf7f8fc);
        empty.Visible = false;
        smallKey = new Font(uiFamily, 9f);
        for (int r = 0; r < rows.Length; r++)
            for (int j = 0; j < rows[r].Length; j++)
                compact.Add(Code(rows[r][j]), new Rectangle(23 + j * 58 + new[] { 0, 15, 29, 49 }[r], 194 + 54 * r, 54, 47));
        foreach (var slot in layout)
        {
            int k = slot.Key;
            Rectangle rect;
            bool shown = compact.TryGetValue(k, out rect);
            var b = Make(slot.Title, rect.X, rect.Y, rect.Width, rect.Height, () => Configure(k, false));
            b.Name = "VK" + k;
            b.Visible = shown;
            b.Raised = true;
            b.Font = keyFont;
            b.Enabled = !Reserved(k);
            caps.Add(k, b);
            b.MouseUp += (sender, e) =>
            {
                if (e.Button == MouseButtons.Right && b.Enabled && b.ClientRectangle.Contains(e.Location))
                    Configure(k, true);
            };
        }

        Paint += (sender, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var border = Round(new Rectangle(0, 0, Width - 1, Height - 1), 17))
            using (var pen = new Pen(Hex(0xe4e7f0)))
            {
                if (!NativeCorners) e.Graphics.DrawPath(pen, border);
                float scale = hero.Height / 129f;
                using (var field = Round(Rectangle.Round(new RectangleF(minus.Left - scale, 15 * scale, plus.Right - minus.Left + 2 * scale, 32 * scale)), 10))
                    e.Graphics.DrawPath(pen, field);
            }
        };
        Load += delegate
        {
            ArrangeBoard();
        };
        noticeTimer.Tick += delegate
        {
            noticeTimer.Stop();
            plans.BackColor = Color.White;
            if (bubble != null) bubble.Hide();
        };
        Disposed += delegate
        {
            noticeTimer.Dispose();
            if (autoOverlay != null) autoOverlay.Dispose();
            if (bubble != null) bubble.Dispose();
            if (profileMenu != null) profileMenu.Dispose();
            mascot.Dispose();
            smallKey.Dispose();
            keyFont.Dispose();
            actionFont.Dispose();
            heroFont.Dispose();
            detailFont.Dispose();
            tips.Dispose();
        };
        ResumeLayout();
    }

    sealed class Banner : Panel
    {
        public Banner()
        {
            DoubleBuffered = true;
        }
    }

    Cap empty;
    string StateText() { return input == null ? EngineStateText() : display.Text; }

    internal static string AutoNames(Repeat running)
    {
        var names = layout.Where(slot => running.Running(slot.Key)).Select(slot => slot.Title).ToArray();
        int shown = Math.Min(3, names.Length);
        while (shown > 1 && string.Join(" ", names.Take(shown)).Length > 6) shown--;
        return string.Join(" ", names.Take(shown)) + (names.Length > shown ? " +" + (names.Length - shown) : "");
    }

    string EngineStateText()
    {
        if (saveError)
            return "设置未保存";
        if (failed)
            return "输入已暂停";
        if (!enabled)
            return "已暂停";
        if (reconnecting && RepeatTarget()) return "通道重连中";
        if (LoginUnknown) return "等待显存读数";
        if (watchingGame && loginLocked)
            return "登录保护中";
        if (clock.ElapsedMilliseconds < enabledNoticeUntil && !repeat.Active && (!RepeatTarget() || (!Typing && !menu && imeError != 1)))
            return "已开启";
        if (!RepeatTarget())
            return InputGameOnly ? "等你回江湖" : "等待切窗";
        if (menu || imeError == 1 || (Typing && !ShowTyping))
            return "稍候片刻";
        if (ShowTyping)
            return "安心打字";
        if (repeat.HasAuto)
            return "自动 · " + AutoNames(repeat);
        return repeat.Active ? "连按中" : "准备就绪";
    }

    void DrawBanner(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float sx = hero.Height / 129f, sy = hero.Height / 129f;
        g.ScaleTransform(sx, sy);
        int span = (int)Math.Round(hero.Width / sx);
        int face = span - 216;
        if (bannerCache==null || bannerCache.Size!=hero.Size)
        {
            if (bannerCache!=null) bannerCache.Dispose();
            bannerCache=new Bitmap(hero.Width,hero.Height);
            using(var backdrop=Graphics.FromImage(bannerCache))
            {
                backdrop.Clear(Color.White);
                backdrop.ScaleTransform(sx,sy);
                backdrop.SmoothingMode=SmoothingMode.AntiAlias;
                DrawBackdrop(backdrop,span,face);
            }
        }
        g.ResetTransform();
        g.DrawImageUnscaled(bannerCache,0,0);
        g.ScaleTransform(sx,sy);
        DrawSeal(g);
        if(e.ClipRectangle.Right>D(70))
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using(var ink=new SolidBrush(indigo))
            using(var format=new StringFormat(StringFormat.GenericTypographic))
            {
                format.LineAlignment=StringAlignment.Center;
                format.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(StateText(),heroFont,ink,new RectangleF(72,48,164,42),format);
            }
        }
        g.ResetTransform();
    }

    Bitmap bannerCache;
    void DrawBackdrop(Graphics g,int span,int face)
    {
        var box = new Rectangle(0, 10, span - 1, 118);
        using (var path = Round(box, 19))
        using (var bg = new LinearGradientBrush(box, Hex(0xf7f9fc), Hex(0xeeedf9), 15f))
        {
            g.FillPath(bg, path);
            g.SetClip(path);
            using (var blush = new SolidBrush(Color.FromArgb(74, 255, 231, 242)))
                g.FillEllipse(blush, -35, 66, 247, 96);
            using (var thread = new Pen(Color.FromArgb(195, Color.White), 1.6f))
            {
                g.DrawBezier(thread, -10, 94, 98, 180, 163, 38, 286, 83);
                g.DrawBezier(thread, -10, 107, 95, 166, 190, 66, 225, 77);
                g.DrawEllipse(thread, face + 31, 23, 152, 148);
            }

            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(mascot, face, 11, 211, 141);
            KeyGlyph.Star(g, 178, 46, 7, Brushes.White);
            KeyGlyph.Star(g, 151, 97, 5, Brushes.White);
            KeyGlyph.Star(g, 47, 27, 4, Brushes.White);
            KeyGlyph.Star(g, face + 180, 31, 5, Brushes.White);
            g.ResetClip();
        }

    }

    ContextMenuStrip profileMenu;
    void ShowProfileMenu()
    {
        if (profileMenu == null)
        {
            var menu = profileMenu = FrostMenu();
            menu.SuspendLayout();
            for (int i = 0; i < profiles.Count; i++)
            {
                int index = i;
                var entry = new ToolStripMenuItem(profiles[i].Name.Replace("&", "&&"));
                entry.Click += delegate { if (profile != index) SelectSet(index); };
                menu.Items.Add(entry);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("管理方案…", null, delegate { BeginInvoke((Action)ManageProfiles); });
            menu.ResumeLayout(true);
        }
        for (int i = 0; i < profiles.Count; i++)
            ((ToolStripMenuItem)profileMenu.Items[i]).Checked = i == profile;
        profileMenu.Show(plans, new Point(0, plans.Height + D(3)), ToolStripDropDownDirection.BelowRight);
    }

    bool sealHot, sealDown;
    bool OnSeal(Point p)
    {
        int x = p.X - D(40), y = p.Y - D(69);
        return x*x + y*y <= D(26)*D(26);
    }

    string PowerHint() { return (enabled ? "暂停连按  " : "开启连按  ") + Shortcut(powerKey); }

    void HoverSeal(bool hot)
    {
        if (sealHot == hot) return;
        sealHot = hot;
        tips.SetToolTip(hero, hot ? PowerHint() : "查看状态");
        hero.Invalidate();
    }

    string lastState;
    bool wasAuto;
    void RefreshDragon(bool force = true)
    {
        if (hero == null)
            return;
        string state = StateText();
        if (state != lastState)
        {
            ChangeSeal(state);
            lastState = state;
            hero.Invalidate();
            RefreshTray();
        }

        if (!force && !wasAuto && !display.HasAuto)
            return;
        wasAuto = display.HasAuto;
        if (force)
        {
            plans.Text = Current.Name;
            tips.SetToolTip(plans, Current.Name + " · 下一方案  " + Shortcut(nextKey));
            if (sealHot) tips.SetToolTip(hero, PowerHint());
            RefreshTray();
        }

        foreach (var item in caps)
        {
            var b = (Cap)item.Value;
            int k = item.Key;
            if (!force && !Current.Auto.Contains(k) && !b.Running)
                continue;
            RefreshKey(k, b);
        }
    }

    void RefreshKey(int k, Cap b)
    {
        bool auto = Current.Auto.Contains(k), hold = Current.Keys.Contains(k) && !auto;
        b.Enabled = !Reserved(k);
        b.Running = display.Running(k);
        b.BackColor = !b.Enabled ? Hex(0xf6f7fa) : b.Running ? Hex(0xb55882) : auto ? gold : hold ? frostKey : Color.White;
        b.ForeColor = !b.Enabled ? Hex(0x999eae) : b.Running ? Color.White : auto ? Hex(0x91436b) : indigo;
    }
}
