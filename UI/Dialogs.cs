using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Modal owners receive HTERROR on a blocked click. Handling that cursor
// message locally avoids the default warning sound without changing system audio.
class DialogOwner : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    internal bool NativeCorners { get; private set; }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int rounded = 2, border = 0xF0E7E4;
        NativeCorners = false;
        try
        {
            NativeCorners = DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int)) == 0;
            if (NativeCorners)
            {
                Region = null;
                DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        if (!NativeCorners) ApplyFallbackCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (IsHandleCreated && !NativeCorners) ApplyFallbackCorners();
    }

    void ApplyFallbackCorners()
    {
        if (ClientSize.Width < 36 || ClientSize.Height < 36) return;
        using (var outline = KeyTap.Round(ClientRectangle, 17))
            Region = new Region(outline);
    }

    const int WM_SETCURSOR = 0x20, HTERROR = -2;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_SETCURSOR && unchecked((short)m.LParam.ToInt64()) == HTERROR)
        {
            int trigger = (int)((m.LParam.ToInt64() >> 16) & 0xffff);
            if (trigger == 0x201 || trigger == 0x204 || trigger == 0x207 || trigger == 0x20b)
            {
                Cursor.Current = Cursors.Default;
                m.Result = (IntPtr)1;
                return;
            }
        }
        base.WndProc(ref m);
    }
}

partial class KeyTap
{
    int D(int value)
    {
        return (int)Math.Round(value * hero.Height / 129.0);
    }

    Rectangle Box(int x, int y, int w, int h)
    {
        return new Rectangle(D(x), D(y), D(w), D(h));
    }

    volatile Form topSheet;
    bool SheetPinned { get { return topSheet != null && topSheet.TopMost; } }

    // Place the window before showing it, including on monitors with negative coordinates.
    internal static Point Beside(Rectangle area, Rectangle main, Rectangle anchor, Size size, int gap)
    {
        var candidates = new[] {
            new Point(anchor.Right + gap, anchor.Top),
            new Point(anchor.Left - size.Width - gap, anchor.Top),
            new Point(anchor.Left, anchor.Bottom + gap),
            new Point(anchor.Left, anchor.Top - size.Height - gap),
            new Point(main.Right + gap, main.Top),
            new Point(main.Left - size.Width - gap, main.Top),
            new Point(main.Left, main.Bottom + gap),
            new Point(main.Left, main.Top - size.Height - gap)
        };
        Point best = area.Location;
        long bestCost = long.MaxValue;
        foreach (var point in candidates)
        {
            var pos = new Point(Math.Max(area.Left, Math.Min(point.X, area.Right - size.Width)),
                Math.Max(area.Top, Math.Min(point.Y, area.Bottom - size.Height)));
            var box = new Rectangle(pos, size);
            box.Inflate(gap, gap);
            var cover = Rectangle.Intersect(box, main);
            var parent = Rectangle.Intersect(box, anchor);
            long cost = (long)cover.Width * cover.Height * 1000000L + parent.Width * parent.Height;
            if (cost < bestCost) { bestCost = cost; best = pos; }
            if (cost == 0) break;
        }
        return best;
    }

    Point PopupLocation(Rectangle anchor, Size size)
    {
        return Beside(Screen.FromRectangle(anchor).WorkingArea, Bounds, anchor, size, D(10));
    }

    DialogResult ShowSheet(Form sheet)
    {
        var parent = topSheet;
        var owner = (parent ?? this).Bounds;
        if (sheet.Name == "ConfirmEdits")
        {
            var area = Screen.FromRectangle(owner).WorkingArea;
            sheet.Location = new Point(
                Math.Max(area.Left, Math.Min(owner.Left + (owner.Width - sheet.Width) / 2, area.Right - sheet.Width)),
                Math.Max(area.Top, Math.Min(owner.Top + (owner.Height - sheet.Height) / 2, area.Bottom - sheet.Height)));
        }
        else sheet.Location = PopupLocation(owner, sheet.Size);
        topSheet = sheet;
        try { return sheet.ShowDialog(parent ?? this); }
        finally { topSheet = parent; }
    }

    // A modal owner is disabled, so clicking it need not raise Deactivate.
    // Queue cancellation outside the mouse callback and target only this sheet.
    void DismissOutside(Point screenPoint)
    {
        var sheet = topSheet;
        if (sheet == null || SheetPinned || !sheet.Visible || sheet.IsDisposed || !sheet.IsHandleCreated)
            return;
        if (overlayPreview != null && overlayPreview.Visible && overlayPreview.Bounds.Contains(screenPoint)) return;
        var local = sheet.PointToClient(screenPoint);
        if (sheet.ClientRectangle.Contains(local) && (sheet.Region == null || sheet.Region.IsVisible(local)))
            return;
        sheet.BeginInvoke((Action)delegate
        {
            if (sheet == topSheet && !SheetPinned && !sheet.IsDisposed && sheet.Visible && sheet.DialogResult == DialogResult.None)
                sheet.DialogResult = DialogResult.Cancel;
        });
    }

    void ConfirmEdits(Form editor, Func<bool> modified)
    {
        editor.FormClosing += (sender, e) =>
        {
            if (editor.DialogResult == DialogResult.OK || closing || e.Cancel ||
                e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.ApplicationExitCall ||
                !modified()) return;
            using (var prompt = Sheet("保存更改？", D(364), D(162)))
            {
                prompt.Name = "ConfirmEdits";
                Line(prompt, "「" + editor.Text + "」有未保存的更改。", 60, 32).ForeColor = indigo;
                var discard = ActionButton(prompt, "放弃更改", 20, 104, 102,
                    () => prompt.DialogResult = DialogResult.No);
                discard.ForeColor = Hex(0xa74363);
                ActionButton(prompt, "继续编辑", 130, 104, 108, () => prompt.DialogResult = DialogResult.Cancel);
                ActionButton(prompt, "保存", 246, 104, 98, () => prompt.DialogResult = DialogResult.Yes, true);
                var choice = ShowSheet(prompt);
                if (choice == DialogResult.Yes) editor.DialogResult = DialogResult.OK;
                else if (choice != DialogResult.No) e.Cancel = true;
            }
        };
    }

    Form Sheet(string name, int width, int height)
    {
        var f = new DialogOwner
        {
            Text = name,
            Name = name,
            Font = Font,
            Icon = Icon,
            ClientSize = new Size(width, height),
            BackColor = Color.White,
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ShowInTaskbar = false,
            KeyPreview = true
        };
        f.Paint += (s, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Hex(0xeff1f6)))
                g.DrawLine(pen, D(20), D(52), width - D(20), D(52));
            if (!f.NativeCorners)
            using (var outline = Round(new Rectangle(0, 0, width - 1, height - 1), 17))
            using (var line = new Pen(Hex(0xe2e5ee)))
                g.DrawPath(line, outline);
            g.DrawIcon(Icon, Box(20, 14, 24, 24));
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var ink = new SolidBrush(indigo))
            using (var title = new Font(uiFamily, D(16), FontStyle.Regular, GraphicsUnit.Pixel))
                g.DrawString(name, title, ink, D(51), D(14));
        };
        f.MouseDown += (s, e) =>
        {
            if (e.Y < D(52) && e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
            }
        };
        var hold = new Cap
        {
            Name = "SheetPin", Symbol = 1,
            Bounds = new Rectangle(width - D(86), D(10), D(32), D(32)),
            BackColor = Color.White, ForeColor = indigo, AccessibleName = "窗口置顶"
        };
        var hint = new ToolTip { InitialDelay = 280 };
        hint.SetToolTip(hold, "窗口置顶");
        f.Disposed += delegate { hint.Dispose(); };
        hold.Click += delegate
        {
            f.TopMost = !f.TopMost;
            hold.Pinned = f.TopMost;
            hold.BackColor = hold.Pinned ? pearl : Color.White;
            hold.ForeColor = hold.Pinned ? Hex(0x655989) : indigo;
            hold.AccessibleName = hold.Pinned ? "取消置顶" : "窗口置顶";
            hint.SetToolTip(hold, hold.AccessibleName);
            hold.Invalidate();
        };
        f.Controls.Add(hold);
        var x = new Cap
        {
            Symbol = 3,
            Bounds = new Rectangle(width - D(48), D(10), D(32), D(32)),
            BackColor = Color.White,
            ForeColor = muted,
            DialogResult = DialogResult.Cancel,
            AccessibleName = "关闭"
        };
        f.Controls.Add(x);
        f.CancelButton = x;
        return f;
    }

    Label Line(Form f, string text, int y, int height = 30, bool bold = false)
    {
        var c = new Label
        {
            Text = text,
            Bounds = new Rectangle(D(24), D(y), f.ClientSize.Width - D(48), D(height)),
            ForeColor = bold ? indigo : muted,
            Font = bold ? actionFont : Font,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };
        f.Controls.Add(c);
        return c;
    }

    Cap ActionButton(Form f, string text, int x, int y, int width, Action act, bool solid = false)
    {
        var c = new Cap
        {
            Text = text,
            Bounds = Box(x, y, width, 38),
            Font = actionFont,
            TabStop = true,
            BackColor = solid ? pearl : mist,
            ForeColor = indigo
        };
        c.Click += delegate
        {
            act();
        };
        f.Controls.Add(c);
        return c;
    }

    volatile string lastGame = "尚未检测到剑三";
    internal static string MemoryStatus(uint pid)
    {
        try {
            var games=System.Diagnostics.Process.GetProcessesByName("JX3ClientX64");
            try {
                if(games.Length==0) return "未运行";
                if(games.Length==1) pid=(uint)games[0].Id;
                else if(!Array.Exists(games,p=>(uint)p.Id==pid)) return "请先切入游戏";
                long bytes=LoginLoad.Read(pid);
                return bytes<0 ? "读数不可用" : (bytes>>20)+" MiB";
            } finally { foreach(var game in games) game.Dispose(); }
        } catch(Exception) { return "读数不可用"; }
    }

    void ShowDetails()
    {
        using (var f = Sheet("运行状态", D(368), D(358)))
        {
            Line(f, gameOnly ? "上次游戏状态" : "上次前台状态", 66, 30).ForeColor = indigo;
            Line(f, lastGame, 99, 54);
            Line(f, "方案", 157).Width = D(86);
            Line(f, "连按间隔", 190).Width = D(86);
            Line(f, "按键通道", 223).Width = D(86);
            var data = new[]
            {
                Current.Name,
                configuredInterval + " ms",
                warning != "" ? warning : display.Channel == null ? (gameOnly ? "进入游戏后连接" : "切换窗口后连接") : display.Channel == "reconnecting" ? "虚拟键盘重连中" : display.Channel == "none" ? "通道不可用" : display.Channel == "win32u" ? "备用键盘（虚拟未就绪）" : "虚拟键盘可用"
            };
            for (int i = 0; i < 3; i++)
            {
                var l = Line(f, data[i], 157 + i * 33, 30, true);
                l.Bounds = Box(117, 157 + i * 33, 227, 30);
                l.TextAlign = ContentAlignment.MiddleRight;
            }

            Line(f, "剑三专用显存", 256).Width=D(119);
            var memory=Line(f,"读取中…",256,30,true);
            memory.Bounds=Box(142,256,202,30);
            memory.TextAlign=ContentAlignment.MiddleRight;
            ActionButton(f, "使用帮助", 24, 299, 121, ShowHelp);
            ActionButton(f, "完成", 220, 299, 124, f.Close, true);
            using(var refresh=new Timer { Interval=1000 })
            {
                bool busy=false;
                EventHandler update=async delegate {
                    if(busy || f.IsDisposed) return;
                    busy=true;
                    uint pid=lastGamePid;
                    string value=await System.Threading.Tasks.Task.Run(()=>MemoryStatus(pid));
                    if(!f.IsDisposed && pid==lastGamePid) memory.Text=value;
                    busy=false;
                };
                f.Shown+=update;
                refresh.Tick+=update;
                refresh.Start();
                ShowSheet(f);
            }
        }
    }

    sealed class Switch : CheckBox
    {
        readonly Timer motion = new Timer
        {
            Interval = 15
        };
        float value;
        long began;
        float origin;
        public Switch(bool on)
        {
            AutoSize = false;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            Checked = on;
            value = on ? 1 : 0;
            motion.Tick += delegate
            {
                float t = Math.Min(1, (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000f / System.Diagnostics.Stopwatch.Frequency / 130f);
                value = origin + ((Checked ? 1 : 0) - origin) * (1 - (1 - t) * (1 - t) * (1 - t));
                Invalidate();
                if (t >= 1)
                    motion.Stop();
            };
            CheckedChanged += delegate
            {
                origin = value;
                began = System.Diagnostics.Stopwatch.GetTimestamp();
                motion.Start();
            };
            Disposed += delegate
            {
                motion.Dispose();
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            int h = Height - 2;
            using (var track = Round(new Rectangle(1, 1, Width - 2, h), h / 2))
            using (var fill = new SolidBrush(Checked ? Hex(0x9991bd) : Hex(0xe0e4ec)))
                g.FillPath(fill, track);
            g.FillEllipse(Brushes.White, 3 + value * (Width - Height), 3, h - 4, h - 4);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, ClientRectangle);
        }
    }

    static string Shortcut(Keys k)
    {
        return new KeysConverter().ConvertToString(k);
    }

    static string ShortKey(Keys k)
    {
        return Shortcut(k).Replace("NumPad", "N");
    }

    volatile bool capturingShortcut;

    void ShowOptions()
    {
        using (var f = Sheet("偏好设置", D(402), D(530)))
        {
            Keys a = powerKey, b = nextKey;
            var startupState = test ? Startup.State.Missing : Startup.Read();
            bool wasStart = startupState == Startup.State.Enabled;
            bool canEditStart = startupState != Startup.State.Unavailable && startupState != Startup.State.Conflict;
            Line(f, "开启与暂停", 71, 38, true).Width = D(160);
            Line(f, "切换方案", 119, 38, true).Width = D(160);
            var msg = Line(f, "点击快捷键，再按下新组合。", 411, 44);
            msg.Font = detailFont;
            var pa = ActionButton(f, Shortcut(a), 198, 71, 180, () =>
            {
            });
            var pb = ActionButton(f, Shortcut(b), 198, 119, 180, () =>
            {
            });
            Cap capture = null;
            Action<Cap> wait = button =>
            {
                pa.Text = Shortcut(a);
                pb.Text = Shortcut(b);
                pa.BackColor = pb.BackColor = mist;
                button.BackColor = pearl;
                capturingShortcut = true;
                capture = button;
                button.Text = "请按键…";
                msg.Text = "支持单键或组合键，Esc 取消录入。";
            };
            pa.Click += delegate
            {
                wait(pa);
            };
            pb.Click += delegate
            {
                wait(pb);
            };
            f.KeyDown += (s, e) =>
            {
                if (capture == null)
                    return;
                e.SuppressKeyPress = true;
                if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey)
                    return;
                if (e.KeyCode != Keys.Escape)
                {
                    if (!ValidShortcut(e.KeyData) || e.KeyData == (capture == pa ? b : a))
                    {
                        msg.Text = "这个键已保留或与另一个快捷键相同。";
                        return;
                    }

                    if (capture == pa)
                        a = e.KeyData;
                    else
                        b = e.KeyData;
                    msg.Text = "保存后生效。";
                }

                pa.Text = Shortcut(a);
                pb.Text = Shortcut(b);
                capture.BackColor = mist;
                capturingShortcut = false;
                capture = null;
            };
            Line(f, "仅限剑三前台", 167, 38, true).Width = D(266);
            var scope = new Switch(gameOnly)
            {
                Name = "GameOnly", AccessibleName = "仅限剑三前台",
                Bounds = Box(332, 174, 46, 27)
            };
            f.Controls.Add(scope);
            Action describeScope = () => msg.Text = scope.Checked ?
                "快捷键和连按仅在剑三前台生效。" : "快捷键和连按全局生效，切窗后停止连按。";
            describeScope();
            scope.CheckedChanged += delegate { describeScope(); };
            Line(f, "操作提示音", 215, 38, true).Width = D(160);
            string bootLabel = startupState == Startup.State.Unavailable ? "开机自启动 · 读取失败" :
                startupState == Startup.State.Conflict ? "开机自启动 · 任务冲突" :
                startupState == Startup.State.Missing && startupExpected ? "开机自启动 · 任务缺失" : "开机自启动";
            Line(f, bootLabel, 263, 38, true).Width = D(270);
            Line(f, "登录检测 · 专用显存 (MiB)", 311, 38, true).Width = D(250);
            var login = new Switch(loginDetection)
            {
                Name="LoginDetection", AccessibleName="登录检测",
                Bounds=Box(332,318,46,27)
            };
            f.Controls.Add(login);
            Line(f,"达到放行",355,38).Width=D(72);
            Line(f,"低于暂停",355,38).Bounds=Box(205,355,74,38);
            Func<string,int,int,NumericUpDown> threshold=(name,x,value)=>{
                var box=new NumericUpDown {Name=name, AccessibleName=name=="EnterMiB"?"放行显存 MiB":"暂停显存 MiB",
                    Minimum=1, Maximum=LoginLoad.MaxMiB, Value=value, Font=detailFont,
                    Bounds=Box(x,362,78,28), Enabled=login.Checked };
                f.Controls.Add(box);
                return box;
            };
            var high=threshold("EnterMiB",103,enterMiB);
            var low=threshold("LeaveMiB",282,leaveMiB);
            high.Enter+=delegate { msg.Text="单位 MiB。切回游戏后，显存达到放行值即可连按。"; };
            low.Enter+=delegate { msg.Text="单位 MiB。显存低于暂停值时停止连按。"; };
            tips.SetToolTip(login,"仅按剑三专用显存估算，可能误判。输入密码前请手动暂停。");
            login.CheckedChanged += delegate {
                high.Enabled=low.Enabled=login.Checked;
                msg.Text=login.Checked ? "切回剑三重新读取显存，读数不可用时暂停。" :
                    "关闭后，登录页也能连按。输入密码前请手动暂停。";
            };
            var audio = new Switch(sound)
            {
                Bounds = Box(332, 222, 46, 27),
                AccessibleName = "连按提示音"
            };
            var boot = new Switch(wasStart)
            {
                Bounds = Box(332, 270, 46, 27),
                Enabled = canEditStart,
                AccessibleName = "登录后启动并收至托盘"
            };
#if PREVIEW
            boot.Enabled = false;
#endif
            f.Controls.AddRange(new Control[] { audio, boot });
            tips.SetToolTip(boot, "登录约 8 秒后收至托盘。关闭只禁用任务。");
            boot.CheckedChanged += delegate {
                msg.Text = boot.Checked ? "保存后，下次登录将自动启动并收至托盘。" : "保存后将禁用登录任务，保留任务定义。";
            };
            var preview = new Timer
            {
                Interval = 850
            };
            preview.Tick += delegate
            {
                preview.Stop();
                try
                {
                    if (stopBell != null)
                        stopBell.Play();
                }
                catch
                {
                    msg.Text = "无法播放提示音";
                }
            };
            f.Disposed += delegate
            {
                capturingShortcut = false;
                preview.Dispose();
            };
            var listen = ActionButton(f, "试听", 241, 215, 72, delegate
            {
                try
                {
                    preview.Stop();
                    if (startBell != null)
                        startBell.Play();
                    preview.Start();
                }
                catch
                {
                    msg.Text = "未找到音频设备。";
                }
            });
            listen.Font = detailFont;
            listen.BackColor = Color.White;
            listen.ForeColor = muted;
            ActionButton(f, "使用帮助", 23, 468, 122, ShowHelp);
            ActionButton(f, "保存", 252, 468, 126, () => f.DialogResult = DialogResult.OK, true);
            ActionButton(f, "\u60ac\u6d6e\u6309\u952e", 150, 468, 97, delegate {
                if (capture == null) ShowOverlayOptions();
            });
            ConfirmEdits(f, () => a != powerKey || b != nextKey || audio.Checked != sound || boot.Checked != wasStart || scope.Checked != gameOnly || login.Checked != loginDetection || high.Value!=enterMiB || low.Value!=leaveMiB);
            f.FormClosing += (sender, e) =>
            {
                if (e.Cancel || f.DialogResult != DialogResult.OK) return;
                if (!LoginLoad.Valid((int)high.Value,(int)low.Value))
                {
                    e.Cancel=true;
                    msg.Text="暂停值必须小于放行值，请调整显存阈值。";
                    return;
                }
                bool start = boot.Checked;
                if (start != wasStart && canEditStart && !test)
                {
                    try
                    {
                        TraceEvent(start ? "startup-task-request-enable" : "startup-task-request-disable");
                        Startup.Set(start);
                        System.Threading.Interlocked.Increment(ref startupRevision);
                        startupExpected = start;
                        lastStartupState = null;
                        TraceEvent(start ? "startup-task-verified-enabled" : "startup-task-verified-disabled");
                    }
                    catch(UnauthorizedAccessException)
                    {
                        TraceEvent("startup-task-denied");
                        e.Cancel=true;
                        msg.Text="目录权限不安全或被拒绝，未更改自启动。";
                        return;
                    }
                    catch (Exception error)
                    {
                        TraceEvent("startup-task-failed " + error.GetType().Name);
                        e.Cancel = true;
                        msg.Text = "自启动变更未确认，请重新打开设置核对。";
                        return;
                    }
                }

                powerKey = a;
                nextKey = b;
                if (gameOnly != scope.Checked)
                {
                    gameOnly = scope.Checked;
                    lastGame = gameOnly ? "尚未检测到剑三" : "等待切换窗口";
                }
                loginDetection = login.Checked;
                enterMiB=(int)high.Value;
                leaveMiB=(int)low.Value;
                sound = audio.Checked;
                Change();
            };
            ShowSheet(f);
        }
    }

    void ShowHelp()
    {
        using (var f = Sheet("使用帮助", D(424), D(462)))
        {
            string[] headings =
            {
                "自定义键盘",
                "按住与自动",
                "聊天与切窗",
                "快捷键"
            };
            string[] body =
            {
                "左键框选，右键移除。隐藏键保留设置，暂不生效。",
                "左键设为雾紫，按住连按。右键设为樱粉，按一下启动，再按停止。重复点击同色键可清除设置。",
                "切窗或检测到输入时停止连按。回车、Esc 或点击游戏画面后可重新触发。聊天靠按键推测，打字前可手动暂停。",
                Shortcut(powerKey) + " 开关连按，" + Shortcut(nextKey) + " 切换方案。上行开启，下行停止，单音切方案。点魔法阵开关连按，点状态文字查看详情。"
            };
            for (int i = 0; i < 4; i++)
            {
                int y = 66 + i * 95;
                var mark = Line(f, "✦", y, 27, true);
                mark.Width = D(23);
                mark.ForeColor = i % 2 == 0 ? violet : Hex(0xd580a8);
                var name = Line(f, headings[i], y, 27, true);
                name.Bounds = Box(48, y, 338, 27);
                var text = Line(f, body[i], y + 30, 60);
                text.Font = detailFont;
                text.TextAlign = ContentAlignment.TopLeft;
            }

            ShowSheet(f);
        }
    }

    void ManageProfiles()
    {
        using (var f = Sheet("我的方案", D(406), D(383)))
        {
            var list = new ListBox
            {
                Bounds = Box(24, 69, 358, 111),
                Font = Font,
                ForeColor = indigo,
                BackColor = Color.White,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = D(36),
                IntegralHeight = false
            };
            f.Controls.Add(list);
            var input = new TextBox
            {
                MaxLength = 9,
                Font = Font,
                Bounds = Box(36, 197, 332, 24),
                BorderStyle = BorderStyle.None,
                BackColor = Hex(0xf8f9fc),
                ForeColor = indigo
            };
            f.Paint += (s, e) =>
            {
                using (var path = Round(Box(24, 188, 358, 38), D(10)))
                using (var fill = new SolidBrush(Hex(0xf8f9fc)))
                    e.Graphics.FillPath(fill, path);
            };
            f.Controls.Add(input);
            var message = Line(f, "新方案会复制所选方案的键位。", 230, 31);
            message.Font = detailFont;
            var items = profiles.Select(p => p.Copy(p.Name)).ToList();
            list.DrawItem += (s, e) =>
            {
                if (e.Index < 0 || e.Index >= items.Count)
                    return;
                bool selected = (e.State & DrawItemState.Selected) != 0;
                e.Graphics.FillRectangle(Brushes.White, e.Bounds);
                using (var path = Round(new Rectangle(0, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height - 2), D(10)))
                using (var bg = new SolidBrush(selected ? Hex(0xf0f1f9) : Color.White))
                    e.Graphics.FillPath(bg, path);
                if (selected)
                    TextRenderer.DrawText(e.Graphics, "✓", actionFont, new Point(e.Bounds.Right - D(31), e.Bounds.Top + D(7)), violet);
                TextRenderer.DrawText(e.Graphics, "  " + items[e.Index].Name, selected ? actionFont : Font, e.Bounds, indigo, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            int current = -1;
            bool updating = false;
            list.SelectedIndexChanged += delegate
            {
                int next = list.SelectedIndex;
                if (updating || next < 0 || next == current)
                    return;
                if (current >= 0)
                {
                    var name = input.Text.Trim();
                    if (name == "" || items.Where((p, j) => j != current).Any(p => p.Name == name))
                    {
                        updating = true;
                        list.SelectedIndex = current;
                        updating = false;
                        message.Text = "请输入不重复的名称。";
                        input.Focus();
                        input.SelectAll();
                        return;
                    }

                    items[current].Name = name;
                }

                current = next;
                input.Text = items[current].Name;
                list.Invalidate();
            };
            Action<int> reload = i =>
            {
                updating = true;
                list.BeginUpdate();
                list.Items.Clear();
                list.Items.AddRange(items.Select(p => p.Name).ToArray());
                list.SelectedIndex = current = i;
                input.Text = items[i].Name;
                list.EndUpdate();
                updating = false;
            };
            reload(profile);
            Action<bool> rename = add =>
            {
                var name = input.Text.Trim();
                int i = list.SelectedIndex;
                if (add && name == items[i].Name)
                {
                    int n = items.Count + 1;
                    do
                    {
                        name = "方案 " + n++;
                    }
                    while (items.Any(p => p.Name == name));
                }

                if (name == "" || items.Where((p, j) => add || j != i).Any(p => p.Name == name))
                {
                    message.Text = "请输入不重复的名称。";
                    return;
                }

                if (add)
                {
                    items.Add(items[i].Copy(name));
                    i = items.Count - 1;
                }
                else
                    items[i].Name = name;
                reload(i);
                message.Text = "点完成后生效。";
            };
            ActionButton(f, "＋ 新增", 24, 265, 110, () => rename(true));
            ActionButton(f, "重命名", 148, 265, 110, () => rename(false));
            var remove = ActionButton(f, "移除", 272, 265, 110, delegate
            {
                if (items.Count <= 1)
                {
                    message.Text = "至少保留一个方案。";
                    return;
                }

                int i = list.SelectedIndex;
                items.RemoveAt(i);
                reload(Math.Min(i, items.Count - 1));
                message.Text = "关闭窗口可撤销本次修改。";
            });
            remove.ForeColor = Hex(0xb74769);
            remove.BackColor = Hex(0xfff0f4);
            input.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    rename(false);
                }
            };
            ConfirmEdits(f, () => list.SelectedIndex != profile || items.Count != profiles.Count ||
                items.Where((p, i) => (i == list.SelectedIndex ? input.Text.Trim() : p.Name) != profiles[i].Name ||
                    !p.Keys.SetEquals(profiles[i].Keys) || !p.Auto.SetEquals(profiles[i].Auto)).Any());
            f.FormClosing += (sender, e) =>
            {
                if (e.Cancel || f.DialogResult != DialogResult.OK) return;
                if (input.Text.Trim() != items[list.SelectedIndex].Name)
                {
                    rename(false);
                    if (input.Text.Trim() != items[list.SelectedIndex].Name)
                    {
                        e.Cancel = true;
                        input.Focus();
                        return;
                    }
                }

                if (profileMenu != null) { profileMenu.Dispose(); profileMenu = null; }
                profiles.Clear();
                profiles.AddRange(items);
                SelectSet(list.SelectedIndex);
            };
            Action apply = () => f.DialogResult = DialogResult.OK;
            list.DoubleClick += delegate { apply(); };
            ActionButton(f, "完成", 24, 324, 358, apply, true);
            ShowSheet(f);
        }
    }
}
