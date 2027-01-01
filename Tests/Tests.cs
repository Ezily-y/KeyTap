using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class Tests
{
    static void FontSamples(KeyTap form, System.Reflection.BindingFlags flags)
    {
        var names = new[] { "Microsoft YaHei UI", "Microsoft YaHei UI Light", "等线", "阿里巴巴普惠体 3.0 45 Light", "楷体" };
        var labels = new[] { "微软雅黑", "微软雅黑 Light", "等线", "阿里巴巴普惠体 Light", "楷体" };
        using (var chart = new Bitmap(780, 340))
        using (var g = Graphics.FromImage(chart))
        using (var caption = new Font("Microsoft YaHei UI", 15, GraphicsUnit.Pixel))
        using (var ink = new SolidBrush(Color.FromArgb(67,68,88)))
        using (var band = new SolidBrush(Color.FromArgb(246,247,252)))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for (int i = 0; i < names.Length; i++)
            using (var title = new Font(names[i], 24, GraphicsUnit.Pixel))
            using (var body = new Font(names[i], 19, GraphicsUnit.Pixel))
            {
                int y = i * 68;
                if (i % 2 == 0) g.FillRectangle(band,0,y,780,68);
                g.DrawString((char)('A'+i) + "   " + labels[i], caption, Brushes.SlateGray, 14,y+23);
                g.DrawString("轻连按键",title,ink,202,y+16);
                g.DrawString("等你回江湖",body,ink,292,y+20);
                g.DrawString("自动 · 3 键",body,ink,442,y+20);
                g.DrawString("暂停  F8",body,ink,579,y+20);
                g.DrawString("10 ms",body,ink,693,y+20);
            }
            chart.Save("Preview/type.png", System.Drawing.Imaging.ImageFormat.Png);
        }
        var field = typeof(KeyTap).GetField("heroFont", flags);
        var banner = (Panel)typeof(KeyTap).GetField("hero", flags).GetValue(form);
        var original = field.GetValue(form);
        using (var sheet = new Bitmap(banner.Width + 284, names.Length * (banner.Height + 6) + 16))
        using (var g = Graphics.FromImage(sheet))
        using (var label = new Font("Microsoft YaHei UI", 14, GraphicsUnit.Pixel))
        using (var ink = new SolidBrush(Color.FromArgb(67,68,88)))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for (int i = 0; i < names.Length; i++)
            using (var face = new Font(names[i],19,GraphicsUnit.Pixel))
            using (var row = new Bitmap(banner.Width, banner.Height))
            {
                int y = 6 + i * (banner.Height + 6);
                field.SetValue(form, face);
                try { banner.DrawToBitmap(row, banner.ClientRectangle); }
                finally { field.SetValue(form, original); }
                g.DrawImageUnscaled(row, 14, y);
                int x = banner.Width + 36;
                g.DrawString((char)('A'+i) + "   " + labels[i], label, Brushes.SlateGray, x,y+25);
                g.DrawString("准备就绪   安心打字", face, ink, x, y+54);
                g.DrawString("自动 · 3 键    10 ms", face, ink, x, y+84);
            }
            sheet.Save("Preview/fonts.png", System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok)
        {
            Console.WriteLine("FAILED " + line);
            Environment.Exit(1);
        }
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        KeyTap.TestLoginLoad();
        RunLogTests.Run();
        StartupTests.Run();
        Application.SetCompatibleTextRenderingDefault(false);
        KeyTap.CheckSourceEdges();
        Check(!DesktopGuard.Ordinary(null) && !DesktopGuard.Ordinary("Winlogon") && DesktopGuard.Ordinary("Default"));
        foreach (var host in new[] { "LogonUI", "LockApp", "CredentialUIBroker", "Consent", "winlogon", "" })
            Check(DesktopGuard.Credentials(host));
        Check(!DesktopGuard.Credentials("JX3ClientX64"));
        Check(KeyTap.IsWritingApp("Codex") && KeyTap.IsWritingApp("codex"));
        Check(TextFocus.IsText(System.Windows.Automation.ControlType.Pane,true,false,false));
        Check(TextFocus.IsText(System.Windows.Automation.ControlType.Edit,false,false,false));
        Check(TextFocus.IsText(System.Windows.Automation.ControlType.Document,false,false,false));
        Check(TextFocus.IsText(System.Windows.Automation.ControlType.Custom,false,true,false));
        Check(!TextFocus.IsText(System.Windows.Automation.ControlType.Button,false,false,false));
        Check(new TextFocus().Blocked(0));
        Console.WriteLine("Desktop guard, credentials, Codex and text controls PASS. Ordinary desktop: " + DesktopGuard.Ready());
        if (Environment.GetEnvironmentVariable("FROST_FOCUS_TEST") == "1")
        {
            using (var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-3000,-3000) })
            using (var password = new TextBox { UseSystemPasswordChar = true })
            using (var normal = new TextBox { Top = 45 })
            using (var button = new Button { Top = 90 })
            {
                form.Controls.AddRange(new Control[]{password,normal,button});
                form.Show();

                foreach (var field in new Control[] {button,normal,password,button})
                {
                    Application.DoEvents();
                    IntPtr target = field.Handle;
                    var task = System.Threading.Tasks.Task.Factory.StartNew(() => TextFocus.Read(target));
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    while (!task.IsCompleted && clock.ElapsedMilliseconds < 2500)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(5);
                    }
                    Check(task.IsCompleted);
                    Console.WriteLine("UIA probe {0}, protected {1}",field == password ? "Password" : field.GetType().Name,task.Result);
                    Check(task.Result == (field != button));
                }
            }
        }
        var estimate = new ChatEstimate();
        var imeGate = new ImePause();
        Check(estimate.Open == null && estimate.Describe(true).Contains("类型未知"));
        estimate.Key(13, true, imeGate);
        Check(estimate.Open == null);
        estimate.Key(13, false, imeGate);
        Check(estimate.Open == true);
        estimate.Key(13, false, imeGate);
        Check(estimate.Open == false);
        estimate.Key(191, false, imeGate);
        Check(estimate.Open == true);
        estimate.Key(27, false, imeGate);
        Check(estimate.Open == false);
        estimate.Reset();
        Check(estimate.Open == null);
        // Enter opens chat, IME activates, Enter sends while IME still reports open.
        estimate.Key(13, false, imeGate);
        imeGate.Sample(true);
        Check(imeGate.Blocked);
        estimate.Key(13, true, imeGate);
        Check(imeGate.Blocked);
        estimate.Key(13, false, imeGate);
        imeGate.Sample(true);
        Check(!imeGate.Blocked && estimate.Open == false);
        estimate.Key(13, false, imeGate);
        Check(imeGate.Blocked && estimate.Open == true);
        estimate.Key(27, false, imeGate);
        imeGate.Sample(true);
        Check(!imeGate.Blocked);
        estimate.Key(191, false, imeGate);
        Check(imeGate.Blocked);
        estimate.Exit("鼠标", imeGate);
        imeGate.Sample(true);
        Check(!imeGate.Blocked);
        imeGate.Sample(false);
        imeGate.Sample(true);
        estimate.Reset();
        estimate.Key(13, false, imeGate);
        Check(!imeGate.Blocked && estimate.Open == false);
        Console.WriteLine("Chat exit: Enter, Esc, mouse, IME rearm PASS");
        var r = new Repeat();
        r.Keys.UnionWith(new[] { 81, 69, 87, 164, 49 });
        var log = new List<string>();
        r.SendEdge = (scan, down) =>
        {
            log.Add(scan + (down ? "+" : "-"));
            return true;
        };
        Check(r.Interval == 10);
        r.Press(81, 16, 0);
        r.Press(69, 18, 2);
        r.Press(81, 16, 5);
        r.Press(87, 17, 0);
        r.Press(164, 56, 0);
        r.Tick(4);
        Check(log.Count == 0);
        r.Tick(5);
        r.Tick(7);
        r.Tick(10);
        r.Tick(12);
        r.Release(81);
        r.Tick(999);
        r.Tick(1000);
        r.Reset();
        r.Tick(2000);
        Check(string.Join(",", log) == "16-,18-,16+,18+,16-,18-");
        r.Press(81, 16, 300);
        r.Release(81);
        r.Tick(500);
        Check(log.Count == 6);
        r.Press(81, 16, 600);
        r.SendEdge = (s, d) => false;
        Check(!r.Tick(660) && !r.Active && r.Tick(780));
        Check(!KeyTap.PauseForIme(false, 5, false));
        Check(KeyTap.PauseForIme(false, 1460, false) && KeyTap.PauseForIme(false, 0, false));
        Check(KeyTap.PauseForIme(true, 0, true) && !KeyTap.PauseForIme(true, 0, false));
        var auto = new Repeat();
        auto.Keys.UnionWith(new[] { 81, 69, 87 });
        var edges = new List<string>();
        auto.SendEdge = (scan, down) =>
        {
            edges.Add(scan + (down ? "+" : "-"));
            return true;
        };
        Check(!auto.ToggleAuto(87, 17, 0) && !auto.ToggleAuto(82, 19, 0));
        Check(auto.ToggleAuto(81, 16, 0));
        auto.Release(81);
        Check(auto.Running(81));
        auto.Tick(0);
        auto.Tick(5);
        auto.Tick(10);
        Check(string.Join(",", edges) == "16+,16-,16+");
        auto.ToggleAuto(69, 18, 10);
        auto.Tick(10);
        auto.ToggleAuto(81, 16, 12);
        Check(edges.Last() == "16-" && auto.Running(69) && !auto.Running(81));
        auto.Reset();
        Check(edges.Last() == "18-" && !auto.Active);
        auto.ToggleAuto(81, 16, 20);
        auto.Press(69, 18, 20);
        auto.Tick(20);
        auto.Release(69);
        Check(auto.Running(81) && !auto.Holding(69));
        auto.Reset();
        Check(!auto.Active);
        Console.WriteLine("Auto repeat PASS");
        InputTests.Run();
        MultiKeyTests.Run();
        TransitionTests.Run();
        KeyTap.CheckAutoOverlay();
        KeyTap.CheckDistribution();
        var bannerKeys = new Repeat();
        bannerKeys.Keys.UnionWith(new[]{49,82,84});
        Check(bannerKeys.ToggleAuto(82,82,0) && KeyTap.AutoNames(bannerKeys)=="R");
        Check(bannerKeys.ToggleAuto(84,84,0) && KeyTap.AutoNames(bannerKeys)=="R T");
        Check(bannerKeys.ToggleAuto(49,49,0) && KeyTap.AutoNames(bannerKeys)=="1 R T");
        Console.WriteLine("Automatic key labels and both mouse buttons PASS");
        KeyTap.CheckBridge();
        int samples = 0;
        r.SendEdge = (scan, first) =>
        {
            Check(scan == 2 || scan == 16 || scan == 18);
            samples++;
            return true;
        };
        for (int loop = 0; loop < 10000; loop++)
        {
            r.Press(87, 17, 0);
            r.Press(164, 56, 0);
            r.Press(49, 2, 0);
            r.Press(81, 16, 0);
            r.Press(69, 18, 0);
            r.Tick(5);
            r.Tick(10);
            r.Release(49);
            r.Tick(15);
            r.Tick(20);
            r.Reset();
            r.Tick(5000);
        }

        Check(samples == 130000);
        Console.WriteLine("130000 edges including final releases PASS");
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FrostBell-" + Guid.NewGuid());
        System.IO.Directory.CreateDirectory("Preview");
        using (var f = new KeyTap(dir, true))
        {
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-4000, -4000);
            f.Show();
            var field = (TextBox)f.Controls["Interval"];
            var faster = (Button)f.Controls["IntervalMinus"];
            var slower = (Button)f.Controls["IntervalPlus"];
            field.Text = "1";
            Check(field.Text == "1");
            field.Text = "37";
            f.FlushSettings();
            using (var restored = new KeyTap(dir, true))
                Check(restored.Controls["Interval"].Text == "37");
            faster.PerformClick();
            Check(field.Text == "36");
            field.Text = "2";
            faster.PerformClick();
            Check(field.Text == "2");
            slower.PerformClick();
            Check(field.Text == "3");
            f.FlushSettings();
            using (var restored = new KeyTap(dir, true))
                Check(restored.Controls["Interval"].Text == "3");
            field.Text = "500";
            slower.PerformClick();
            Check(field.Text == "500");
            field.Text = "10";
            Console.WriteLine("Interval edit, buttons, range and reload PASS");
            Action<Control, string> snap = (form, file) =>
            {
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save("Preview/" + file + ".png");
                }
            };
            var area = new Rectangle(-1920,0,1920,1080);
            foreach (var pos in new[] { new Point(-1920,0),new Point(-450,600),new Point(-1180,330) })
            foreach (var size in new[] { new Size(402,386),new Size(966,406),new Size(196,162) })
            {
                var main = new Rectangle(pos, new Size(448,425));
                var popup = new Rectangle(KeyTap.Beside(area,main,main,size,10),size);
                Check(area.Contains(popup));
                if (size.Width < 900 || pos.Y != 330) Check(!main.IntersectsWith(popup));
            }
            var screen = new Rectangle(0, 0, 2560, 1392);
            var center = new Rectangle(1056, 483, 448, 425);
            var options = new Rectangle(KeyTap.Beside(screen, center, center, new Size(402,386), 10), new Size(402,386));
            Check(options.X == center.Right + 10 && options.Top == center.Top);
            var nested = new Rectangle(KeyTap.Beside(screen, center, options, new Size(424,462), 10), new Size(424,462));
            Check(!nested.IntersectsWith(options) && !nested.IntersectsWith(center));
            var large = new Rectangle(797,455,966,482);
            var pickerSize = new Size(966,406);
            var nextToFull = new Rectangle(KeyTap.Beside(screen,large,large,pickerSize,10),pickerSize);
            Check(!nextToFull.IntersectsWith(large) && screen.Contains(nextToFull));
            Console.WriteLine("Popup placement and nested sheets PASS");
            Console.WriteLine("Native DWM corners: " + f.NativeCorners);
            Check(!f.NativeCorners || f.Region == null);
            f.CheckSeals();
            snap(f, "main");
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            using (var guard = new KeyTap(dir,true))
            {
                Action<string,bool> set = (name,value) => typeof(KeyTap).GetField(name,flags).SetValue(guard,value);
                Func<bool> blocked = () => (bool)typeof(KeyTap).GetProperty("Typing",flags).GetValue(guard,null);
                var focus = typeof(KeyTap).GetField("textFocus",flags).GetValue(guard);
                typeof(TextFocus).GetField("blocked",flags).SetValue(focus,false);
                typeof(TextFocus).GetField("validUntil",flags).SetValue(focus,long.MaxValue);
                set("watchingGame",true);
                Check(!blocked());
                set("enabled",true);
                var comboTest=(Repeat)typeof(KeyTap).GetField("repeat",flags).GetValue(guard);
                comboTest.Keys=new HashSet<int>{49,82};
                int pulses=0;
                comboTest.SendEdge=(code,down)=>{if(down) pulses++; return true;};
                foreach(int button in new[]{1,2})
                {
                    guard.BeginGameClick(false,0,button);
                    Check(guard.RecheckGameFocus() && !blocked() && !guard.ShowTyping);
                }
                comboTest.Interval=8;
                comboTest.Press(49,49,0);
                Check(comboTest.ToggleAuto(82,82,0));
                Check(guard.TargetTab(Keys.None) && guard.TargetTab(Keys.Shift) && !blocked());
                Check(!guard.TargetTab(Keys.Alt) && !guard.TargetTab(Keys.Control));
                Check(comboTest.Holding(49) && comboTest.Running(82));
                for(int ms=0;ms<800;ms++)
                {
                    if(ms%20==0)
                    {
                        guard.BeginGameClick(false,ms,ms%40==0 ? 1 : 2);
                        Check(guard.RecheckGameFocus() && !blocked() && !guard.ShowTyping);
                    }
                    Check(comboTest.Tick(ms));
                }
                Check(pulses==199 && comboTest.Holding(49) && comboTest.Running(82));
                set("edit",true);
                Check(guard.ShowTyping && !guard.RecheckGameFocus() && !guard.TargetTab(Keys.None));
                set("edit",false);
                comboTest.Reset();
                Console.WriteLine("Target Tab, held + automatic keys, mouse probe banner and editor guard PASS");
                guard.ObserveLogin(true);
                Check(blocked());
                set("enabled",true);
                typeof(KeyTap).GetMethod("Toggle",flags).Invoke(guard,null);
                Check(blocked());
                Func<bool> locked = () => (bool)typeof(KeyTap).GetField("loginLocked",flags).GetValue(guard);
                Check(locked());
                guard.ObserveLogin(false);
                Check(!locked() && blocked() && !(bool)typeof(KeyTap).GetField("enabled",flags).GetValue(guard));
                typeof(TextFocus).GetField("blocked",flags).SetValue(focus,false);
                Check(blocked() && !guard.ShowTyping);
                typeof(TextFocus).GetField("validUntil",flags).SetValue(focus,long.MaxValue);
                set("pointerEdit",true);
                Check(blocked());
                set("pointerEdit",false);
                Check(!blocked());
                var currentIme = (ImePause)typeof(KeyTap).GetField("imePause",flags).GetValue(guard);
                var currentChat = (ChatEstimate)typeof(KeyTap).GetField("estimate",flags).GetValue(guard);
                currentChat.Key(13,false,currentIme);
                currentIme.Sample(true);
                guard.BeginGameClick(false,100);
                Check(blocked());
                guard.FinishGameClick(190,false);
                currentIme.Sample(true);
                Check(!blocked() && currentChat.Open == false);
                Check(!(bool)typeof(KeyTap).GetField("enabled",flags).GetValue(guard));
                guard.BeginGameClick(false,200);
                currentIme.Sample(true);
                Check(!blocked());
                guard.BeginGameClick(true,300);
                Check(blocked());
                guard.BeginGameClick(false,400);
                set("edit",true);
                guard.FinishGameClick(490,false);
                Check(blocked() && currentIme.Blocked);
                set("edit",false);
                guard.BeginGameClick(false,500);
                guard.FinishGameClick(590,true);
                Check(blocked());
                guard.BeginGameClick(false,600);
                currentIme.Sample(false);
                currentIme.Sample(true);
                guard.FinishGameClick(700,false);
                Check(blocked());
                guard.BeginGameClick(false,800);
                guard.FinishGameClick(900,false);
                Check(!blocked());
                currentIme.Sample(false);
                currentIme.Sample(true);
                Check(blocked());
                foreach (int msg in new[]{0x201,0x204})
                {
                    int button=KeyTap.ClickButton(msg);
                    Check(button==(msg==0x201 ? 1 : 2) && KeyTap.ClickButton(msg+1)==button);
                    guard.BeginGameClick(false,920,button);
                    set("edit",true);
                    guard.FinishGameClick(940,false);
                    Check(blocked());
                    set("edit",false);
                    guard.FinishGameClick(980,false);
                    Check(!blocked());
                    currentIme.Sample(false);
                    currentIme.Sample(true);
                }
                guard.BeginGameClick(false,1000);
                guard.ObserveLogin(true);
                guard.FinishGameClick(1100,false);
                Check(blocked() && currentIme.Blocked);
                set("loginLocked",false);
                guard.BeginGameClick(false,1200);
                ((TextFocus)focus).Reset(0);
                guard.FinishGameClick(1300,false);
                Check(blocked() && currentIme.Blocked);
                Console.WriteLine("Mouse blur without Enter, retained IME, re-entry, F8, login and unresolved focus PASS");
                guard.FlushSettings();
            }
            foreach (bool onlyGame in new[]{false,true})
            {
                var startupDir = System.IO.Path.Combine(dir,"startup-" + onlyGame);
                using (var paused = new KeyTap(startupDir,true))
                {
                    typeof(KeyTap).GetField("startupExpected",flags).SetValue(paused,true);
                    typeof(KeyTap).GetField("gameOnly",flags).SetValue(paused,onlyGame);
                    typeof(KeyTap).GetField("enabled",flags).SetValue(paused,false);
                    typeof(KeyTap).GetMethod("Save",flags).Invoke(paused,null);
                    paused.FlushSettings();
                }
                using (var loaded = new KeyTap(startupDir,true))
                {
                    Check((bool)typeof(KeyTap).GetField("enabled",flags).GetValue(loaded) == onlyGame);
                    Check((bool)typeof(KeyTap).GetField("startupExpected",flags).GetValue(loaded));
                }
            }
            Console.WriteLine("Auto-arm, global pause, login lock/resume, manual pause, pointer edit and pending focus PASS");
            FontSamples(f, flags);
            Action<string, Action<Form>> dialog = (method, action) =>
            {
                f.BeginInvoke((Action)delegate
                {
                    var child = f.OwnedForms.Single(x => x.Visible);
                    Check(child.Modal);
                    snap(child, method);
                    action(child);
                });
                typeof(KeyTap).GetMethod(method, flags).Invoke(f, null);
            };
            Action<Form, string> click = (dlg, title) => dlg.Controls.OfType<Button>().Single(x => x.Text == title).PerformClick();
            dialog("ShowOptions", settings=>{
                settings.BeginInvoke((Action)delegate {
                    var editor=settings.OwnedForms.Single(form=>form.Visible && form.Modal);
                    f.TestOverlayEditor(editor);
                });
                click(settings,"\u60ac\u6d6e\u6309\u952e");
                Check(settings.Visible && typeof(KeyTap).GetField("overlayPreview",flags).GetValue(f)==null);
                settings.Close();
            });
            f.FlushSettings();
            using(var reloadOverlay=new KeyTap(dir,true)) reloadOverlay.TestOverlayReload();
            dialog("ShowOverlayOptions", dlg => {
                dlg.Controls.OfType<Button>().Single(c=>c.Name=="OverlayReset").PerformClick();
                Check(((TrackBar)dlg.Controls["OverlayBar0"]).Value==100 && ((NumericUpDown)dlg.Controls["OverlayY"]).Value==12);
                dlg.Close();
            });
            Console.WriteLine("Overlay settings preview, drag, click-through, reload and reset PASS");
            var scopeField = typeof(KeyTap).GetField("gameOnly",flags);
            var physicalKeys = (PhysicalKeys)typeof(KeyTap).GetField("physical",flags).GetValue(f);
            Func<Keys,bool,bool> command = (key,editing) =>
                (bool)typeof(KeyTap).GetMethod("HandleOutsideShortcut", flags).Invoke(f,
                    new object[]{(int)(key & Keys.KeyCode),key & Keys.Modifiers,editing});
            Action<Keys> release = key => { physicalKeys.Remove((int)key); };
            Check((bool)scopeField.GetValue(f) && !command(Keys.F8,false) && !command(Keys.F9,false));
            dialog("ShowOptions", dlg =>
            {
                Check(((CheckBox)dlg.Controls["LoginDetection"]).Checked);
                ((NumericUpDown)dlg.Controls["EnterMiB"]).Value=3100;
                ((NumericUpDown)dlg.Controls["LeaveMiB"]).Value=2100;
                ((CheckBox)dlg.Controls["LoginDetection"]).Checked=false;
                ((CheckBox)dlg.Controls["GameOnly"]).Checked = false;
                click(dlg,"保存");
            });
            Check(!(bool)scopeField.GetValue(f));
            f.FlushSettings();
            using (var readback = new KeyTap(dir,true)) Check((int)typeof(KeyTap).GetField("enterMiB",flags).GetValue(readback)==3100 && (int)typeof(KeyTap).GetField("leaveMiB",flags).GetValue(readback)==2100 && !(bool)scopeField.GetValue(readback) && !(bool)typeof(KeyTap).GetField("loginDetection",flags).GetValue(readback));
            foreach (bool onlyGame in new[] { true, false })
            {
                dialog("ShowOptions", dlg =>
                {
                    ((CheckBox)dlg.Controls["LoginDetection"]).Checked=true;
                    ((CheckBox)dlg.Controls["GameOnly"]).Checked = onlyGame;
                    click(dlg,"保存");
                });
                f.FlushSettings();
                using (var loaded = new KeyTap(dir,true))
                    Check((bool)scopeField.GetValue(loaded) == onlyGame);
                Check(KeyTap.TargetAllowed(onlyGame,true,123,456));
                Check(KeyTap.TargetAllowed(onlyGame,false,123,456) == !onlyGame);
                Check(!KeyTap.TargetAllowed(onlyGame,false,456,456));
                Check(!KeyTap.TargetAllowed(onlyGame,false,0,456));
            }
            Console.WriteLine("Unified foreground switch and self exclusion PASS");
            var powerState = typeof(KeyTap).GetField("enabled",flags);
            bool initialPower = (bool)powerState.GetValue(f);
            Check(!command(Keys.F8,true));
            Check(command(Keys.F8,false) && !command(Keys.F8,false));
            Check((bool)powerState.GetValue(f) != initialPower);
            release(Keys.F8);
            Check(command(Keys.F8,false) && (bool)powerState.GetValue(f) == initialPower);
            release(Keys.F8);
            string initialPlan = f.Controls["Profiles"].Text;
            for(int step = 0; step < 2; step++)
            {
                Check(command(Keys.F9,false) && !command(Keys.F9,false));
                release(Keys.F9);
                Application.DoEvents();
                Check((f.Controls["Profiles"].Text == initialPlan) == (step == 1));
            }
            typeof(KeyTap).GetField("enabledNoticeUntil", flags).SetValue(f,0L);
            Console.WriteLine("Global scope, F8/F9, capture, held keys and persistence PASS");
            Action<Point> press = point => typeof(KeyTap).GetMethod("DismissOutside", flags).Invoke(f, new object[] { point });
            Action<Form> checkBlockedClick = owner =>
            {
                foreach (int button in new[] { 0x201, 0x204, 0x207 })
                {
                    var result = typeof(KeyTap).GetMethod("SendMessage", System.Reflection.BindingFlags.Static |
                        System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] {
                        owner.Handle, 0x20, owner.Handle, (IntPtr)((button << 16) | 0xfffe) });
                    Check((IntPtr)result == (IntPtr)1);
                }
            };
            Action<Form> testPin = sheet =>
            {
                var button = (Button)sheet.Controls["SheetPin"];
                bool parentPinned = sheet.Owner.TopMost;
                button.PerformClick();
                Check(sheet.TopMost);
                press(new Point(sheet.Left - 5, sheet.Top + 18));
                Application.DoEvents();
                Check(sheet.Visible && sheet.DialogResult == DialogResult.None && sheet.Owner.TopMost == parentPinned);
                if (sheet.Text == "偏好设置") snap(sheet,"PinnedOptions");
                button.PerformClick();
                Check(!sheet.TopMost);
            };
            Action<Form> outside = sheet =>
            {
                testPin(sheet);
                checkBlockedClick(sheet.Owner);
                press(sheet.PointToScreen(new Point(30, 24)));
                Application.DoEvents();
                Check(sheet.Visible && sheet.DialogResult == DialogResult.None);
                press(new Point(sheet.Left - 5, sheet.Top + 18));
                Application.DoEvents();
                Check(sheet.DialogResult == DialogResult.Cancel);
            };
            dialog("ShowDetails", outside);
            dialog("ShowHelp", outside);
            dialog("ShowOptions", settings =>
            {
                var hold = (Button)settings.Controls["SheetPin"];
                hold.PerformClick();
                settings.BeginInvoke((Action)delegate { outside(settings.OwnedForms.Single(x => x.Visible)); });
                click(settings, "使用帮助");
                Check(settings.Visible && settings.TopMost && settings.DialogResult == DialogResult.None);
                hold.PerformClick();
                outside(settings);
            });
            Action<Form,string> answer = (editor, choice) =>
            {
                var poll = new Timer { Interval = 25 };
                int attempts = 0;
                poll.Tick += delegate
                {
                    Check(++attempts < 80);
                    var prompt = editor.OwnedForms.FirstOrDefault(x => x.Visible && x.Name == "ConfirmEdits");
                    if (prompt == null) return;
                    poll.Stop();
                    poll.Dispose();
                    Check(Math.Abs(prompt.Left + prompt.Width/2 - editor.Left - editor.Width/2) <= 1);
                    Check(Math.Abs(prompt.Top + prompt.Height/2 - editor.Top - editor.Height/2) <= 1);
                    snap(prompt, "ConfirmEdits");
                    if (choice == "outside") outside(prompt);
                    else click(prompt, choice);
                };
                poll.Start();
            };
            foreach (var response in new[] { "继续编辑", "outside" })
            dialog("ShowOptions", sheet =>
            {
                var audio = sheet.Controls.OfType<CheckBox>().First();
                audio.Checked = !audio.Checked;
                answer(sheet, response);
                sheet.BeginInvoke((Action)delegate
                {
                    var resume = new Timer { Interval = 120 };
                    resume.Tick += delegate
                    {
                        if (sheet.OwnedForms.Any(x => x.Visible)) return;
                        resume.Dispose();
                        Check(sheet.Visible);
                        audio.Checked = !audio.Checked;
                        outside(sheet);
                    };
                    resume.Start();
                });
                outside(sheet);
            });
            var soundField = typeof(KeyTap).GetField("sound", flags);
            bool originalSound = (bool)soundField.GetValue(f);
            dialog("ShowOptions", sheet =>
            {
                var audio = sheet.Controls.OfType<CheckBox>().Single(c => c.AccessibleName == "连按提示音");
                audio.Checked = !originalSound;
                answer(sheet, "保存");
                outside(sheet);
            });
            Check((bool)soundField.GetValue(f) != originalSound);
            dialog("ShowOptions", sheet =>
            {
                sheet.Controls.OfType<CheckBox>().Single(c => c.AccessibleName == "连按提示音").Checked = originalSound;
                click(sheet, "保存");
            });
            Check((bool)soundField.GetValue(f) == originalSound);
            string savedName = f.Controls["Profiles"].Text;
            dialog("ManageProfiles", sheet => { click(sheet, "＋ 新增"); answer(sheet, "放弃更改"); outside(sheet); });
            Check(f.Controls["Profiles"].Text == savedName);
            int beforeKeys = f.Controls.OfType<Button>().Count(b => b.Visible && b.Name.StartsWith("VK"));
            dialog("SwitchLayout", sheet => { click(sheet, "清空"); answer(sheet, "放弃更改"); outside(sheet); });
            Check(f.Controls.OfType<Button>().Count(b => b.Visible && b.Name.StartsWith("VK")) == beforeKeys);
            Console.WriteLine("Outside dismissal, nested help, confirmation save/discard/resume PASS");
            dialog("ShowDetails", dlg => dlg.Close());
            dialog("ShowHelp", dlg => dlg.Close());
            dialog("ShowOptions", dlg => click(dlg, "保存"));
            dialog("ManageProfiles", dlg =>
            {
                var input = dlg.Controls.OfType<TextBox>().Single();
                var list = dlg.Controls.OfType<ListBox>().Single();
                input.Text = "自定义";
                list.SelectedIndex = 1;
                list.SelectedIndex = 0;
                Check(input.Text == "自定义");
                input.Text = list.Items[1].ToString();
                list.SelectedIndex = 1;
                Check(list.SelectedIndex == 0);
                answer(dlg, "放弃更改");
                dlg.Close();
            });
            dialog("ManageProfiles", dlg =>
            {
                click(dlg, "＋ 新增");
                click(dlg, "完成");
            });
            Check(f.Controls["Profiles"].Text.Contains("3"));
            dialog("SwitchLayout", dlg =>
            {
                click(dlg, "全选");
                click(dlg, "完成");
            });
            Check(f.Controls.OfType<Button>().Count(b => b.Visible && b.Name.StartsWith("VK")) == 104);
            Check(f.Controls.Find("Profiles", true).Single().Visible);
            var banner = (Panel)typeof(KeyTap).GetField("hero", flags).GetValue(f);
            Action<string> sealEvent = ev => typeof(Control).GetMethod("OnMouse" + ev, flags).Invoke(banner,
                new object[] { new MouseEventArgs(MouseButtons.Left, 1, banner.Height * 40 / 129, banner.Height * 69 / 129, 0) });
            var enabledField = typeof(KeyTap).GetField("enabled", flags);
            bool before = (bool)enabledField.GetValue(f);
            sealEvent("Move");
            sealEvent("Down");
            sealEvent("Click");
            Check(before != (bool)enabledField.GetValue(f));
            var stateText = typeof(KeyTap).GetMethod("StateText", flags);
            Check((string)stateText.Invoke(f,null) == (before ? "已暂停" : "已开启"));
            snap(f, before ? "Paused" : "Enabled");
            sealEvent("Down");
            sealEvent("Click");
            Check(before == (bool)enabledField.GetValue(f));
            Check((string)stateText.Invoke(f,null) == (before ? "已开启" : "已暂停"));
            snap(f, before ? "Enabled" : "Paused");
            typeof(KeyTap).GetField("enabledNoticeUntil", flags).SetValue(f,0L);
            typeof(KeyTap).GetMethod("RefreshDragon",flags).Invoke(f,new object[]{false});
            typeof(KeyTap).GetMethod("HoverSeal", flags).Invoke(f, new object[] { false });
            Action<ContextMenuStrip> testMenuPin = menu =>
            {
                var row = menu.Items[menu.Items.Count - 1].Bounds;
                var mouse = new MouseEventArgs(MouseButtons.Left,1,row.Right - 19,row.Top+row.Height/2,0);
                Action change = () =>
                {
                    foreach (var name in new[] {"OnMouseDown","OnMouseUp"})
                        menu.GetType().GetMethod(name,flags).Invoke(menu,new object[]{mouse});
                };
                change();
                Check(menu.Visible && !menu.AutoClose);
                menu.Close(ToolStripDropDownCloseReason.AppClicked);
                Check(menu.Visible);
                snap(menu,"MenuPin");
                change();
                Check(menu.AutoClose && menu.Visible);
            };
            var profileButton = (Button)f.Controls["Profiles"];
            for (int i = 0; i < 2; i++)
            {
                profileButton.PerformClick();
                Application.DoEvents();
                var menu = (ContextMenuStrip)typeof(KeyTap).GetField("profileMenu", flags).GetValue(f);
                if (i == 0) {
                    Check(menu.Items.OfType<ToolStripMenuItem>().All(x => Math.Abs(x.Width - menu.Width) < 4));
                    snap(menu, "ProfileMenu");
                    testMenuPin(menu);
                }
                var item = menu.Items[i == 0 ? 0 : 2];
                item.PerformClick();
                Check(profileButton.Text == item.Text);
                menu.Close();
                Application.DoEvents();
            }
            using (var sample = (ContextMenuStrip)typeof(KeyTap).GetMethod("FrostMenu", flags).Invoke(f, null))
            {
                sample.Items.Add(new ToolStripMenuItem("一二三四五六七八九") { Checked = true });
                sample.Items.Add("管理方案…");
                sample.Show(profileButton, new Point(0, profileButton.Height));
                Application.DoEvents();
                Check(Math.Abs(sample.Items[0].Width - sample.Width) < 4);
                snap(sample, "LongName");
                sample.Close();
            }
            using (var sample = (ContextMenuStrip)typeof(KeyTap).GetMethod("TrayMenu", flags).Invoke(f, null))
            {
                for (int i = 0; i < 2; i++)
                {
                    sample.Show(profileButton, new Point(0, profileButton.Height));
                    Application.DoEvents();
                    Check(sample.Items.OfType<ToolStripMenuItem>().All(x => Math.Abs(x.Width - sample.Width) < 4));
                    snap(sample, "TrayMenu");
                    testMenuPin(sample);
                    sample.Close();
                }
            }
            Console.WriteLine("Seal toggle, sheet and menu pins, nested help and profile dropdown PASS");
            snap(f, "full");
            dialog("SwitchLayout", dlg =>
            {
                click(dlg, "清空");
                click(dlg, "完成");
            });
            snap(f, "empty");
            dialog("SwitchLayout", dlg =>
            {
                var p = dlg.Controls["Picker"];
                Action<string, int, int> send = (ev, x, y) => typeof(Control).GetMethod("OnMouse" + ev, flags).Invoke(p, new object[] { new MouseEventArgs(MouseButtons.Left, 1, x, y, 0) });
                send("Down", 65, 115);
                send("Up", 65, 115);
                click(dlg, "完成");
            });
            Check(f.Controls.OfType<Button>().Count(b => b.Visible && b.Name.StartsWith("VK")) == 1);
            snap(f, "one");
            dialog("SwitchLayout", dlg =>
            {
                click(dlg, "默认");
                click(dlg, "完成");
            });
            var changeKey = typeof(KeyTap).GetMethod("Configure", flags);
            var keyWatch = System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<40;i++) { changeKey.Invoke(f,new object[]{81,false}); f.Update(); }
            Console.WriteLine("Key change mean {0:F3} ms", keyWatch.Elapsed.TotalMilliseconds/40);
            dialog("SwitchLayout", dlg =>
            {
                var board = dlg.Controls["Picker"];
                var mouse = typeof(Control).GetMethod("OnMouseMove",flags);
                typeof(Control).GetMethod("OnMouseDown",flags).Invoke(board,new object[]{new MouseEventArgs(MouseButtons.Left,1,10,10,0)});
                var dragWatch = System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<60;i++)
                {
                    mouse.Invoke(board,new object[]{new MouseEventArgs(MouseButtons.Left,1,50+i*14,40+i*3,0)});
                    board.Update();
                }
                Console.WriteLine("Drag frame mean {0:F3} ms", dragWatch.Elapsed.TotalMilliseconds/60);
                board.Capture=false;
                dlg.Close();
            });
            var q = (Button)f.Controls["VK81"];
            typeof(Control).GetMethod("OnMouseUp", flags).Invoke(q, new object[] { new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0) });
            ((Button)f.Controls["Pin"]).PerformClick();
            Check(f.TopMost);
            snap(f, "mixed");
            var nextProfile = typeof(KeyTap).GetMethod("Next",flags);
            var costs = new double[60];
            var watch = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < costs.Length; i++)
            {
                watch.Restart();
                nextProfile.Invoke(f,null);
                f.Update();
                costs[i] = watch.Elapsed.TotalMilliseconds;
            }
            Array.Sort(costs);
            Console.WriteLine("Profile switch median {0:F3} ms / p95 {1:F3} ms", costs[30], costs[56]);
            Application.DoEvents();
            Check(profileButton.Text.Contains("3"));
            var bubbleType = typeof(KeyTap).GetNestedType("ProfileBubble",System.Reflection.BindingFlags.NonPublic);
            using (var bubble = (Form)Activator.CreateInstance(bubbleType,new object[]{profileButton.Font}))
            {
                bool tookFocus = false;
                bubble.Activated += delegate { tookFocus = true; };
                foreach (var title in new[] { "方案一", "方案 3" })
                    bubbleType.GetMethod("Present").Invoke(bubble,new object[]{title,new Rectangle(-4000,-4000,1024,768),1f});
                Application.DoEvents();
                Console.WriteLine("Notice Activated={0} ActiveForm={1} Visible={2} Text={3}",tookFocus,Form.ActiveForm == bubble,bubble.Visible,bubble.Text);
                Check(!tookFocus && Form.ActiveForm != bubble && bubble.Visible && bubble.Text.Contains("方案 3"));
                snap(bubble,"ProfileNotice");
            }
            Console.WriteLine("Profile notice replacement and focus PASS");
            f.FlushSettings();
            using (var copy = new KeyTap(dir, true))
            {
                Check(copy.Controls["Profiles"].Text.Contains("3") && copy.TopMost);
                Check(copy.Controls["VK81"].BackColor == q.BackColor);
            }

            f.Close();
        }

        Console.WriteLine("Layout, profiles, settings and dialogs PASS");
    }
}
