using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Security.Principal;

[assembly: System.Reflection.AssemblyTitle("轻连按键")]
[assembly: System.Reflection.AssemblyProduct("轻连按键")]

static class Startup
{
    static string User
    {
        get
        {
            using (var id = WindowsIdentity.GetCurrent()) return id.Name;
        }
    }

    static string TaskName
    {
        get
        {
            using (var id = WindowsIdentity.GetCurrent()) return "FrostBell-" + id.User.Value;
        }
    }

    static dynamic Scheduler()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        service.Connect();
        return service;
    }

    internal enum State { Missing, Disabled, Enabled, Conflict, Unavailable }

    static bool CurrentUser(string value)
    {
        using (var id = WindowsIdentity.GetCurrent())
            return string.Equals(value, id.Name, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(value, id.User.Value, StringComparison.OrdinalIgnoreCase);
    }

    // Windows stores the principal as a SID and may keep the trigger as DOMAIN\user.
    internal static State Inspect(string xml, bool enabled, string exe)
    {
        var task = XElement.Parse(xml);
        XNamespace ns = task.Name.Namespace;
        var actions = task.Elements(ns+"Actions").Elements().ToArray();
        var triggers = task.Elements(ns+"Triggers").Elements().ToArray();
        var principals = task.Elements(ns+"Principals").Elements().ToArray();
        if (actions.Length != 1 || actions[0].Name != ns+"Exec" ||
            !string.Equals((string)actions[0].Element(ns+"Command"), exe, StringComparison.OrdinalIgnoreCase) ||
            (string)actions[0].Element(ns+"Arguments") != "--tray" ||
            principals.Length != 1 || !CurrentUser((string)principals[0].Element(ns+"UserId")) ||
            (string)principals[0].Element(ns+"LogonType") != "InteractiveToken" ||
            (string)principals[0].Element(ns+"RunLevel") != "HighestAvailable" ||
            triggers.Length != 1 || triggers[0].Name != ns+"LogonTrigger" ||
            !CurrentUser((string)triggers[0].Element(ns+"UserId")))
            return State.Conflict;
        return enabled && ((bool?)triggers[0].Element(ns+"Enabled") ?? true) ? State.Enabled : State.Disabled;
    }

    internal static State Query(object folder, out object job)
    {
        job = null;
        try { job = ((dynamic)folder).GetTask(TaskName); }
        catch (Exception ex)
        {
            // Only GetTask's ERROR_FILE_NOT_FOUND means there is no task to update.
            if (System.Runtime.InteropServices.Marshal.GetHRForException(ex) == unchecked((int)0x80070002))
                return State.Missing;
            throw;
        }
        return Inspect((string)((dynamic)job).Xml, (bool)((dynamic)job).Enabled, Application.ExecutablePath);
    }

    internal static State Read()
    {
        try
        {
            object job;
            return Query((object)Scheduler().GetFolder("\\"), out job);
        }
        catch { return State.Unavailable; }
    }

    internal static void Set(bool on)
    {
        if (on && !ReleaseGuard.ProtectedRuntime(Application.ExecutablePath))
            throw new UnauthorizedAccessException("程序目录可被普通用户修改，无法安全启用高权限自启动。");
        dynamic service = Scheduler();
        Apply((object)service.GetFolder("\\"), on, () => Definition((object)service));
    }

    internal static void Apply(object folder, bool on, Func<object> create)
    {
        object job;
        var before = Query(folder, out job);
        if (before == State.Conflict)
            throw new InvalidOperationException("同名任务不匹配，未修改。");
        var target = on ? State.Enabled : State.Disabled;
        if (before == target || (!on && before == State.Missing)) return;
        if (on)
        {
            // TASK_CREATE or TASK_UPDATE, never replace an unexpected new task.
            ((dynamic)folder).RegisterTaskDefinition(TaskName, create(), before == State.Missing ? 2 : 4, User, null, 3);
        }
        else
            ((dynamic)job).Enabled = false;
        if (Query(folder, out job) != target)
            throw new IOException("自启动变更未通过回读验证。");
    }

    internal static object Definition(object scheduler)
    {
        dynamic task = ((dynamic)scheduler).NewTask(0);
        task.RegistrationInfo.Description = "轻连按键 · 登录后在托盘运行，设置中可关闭。";
        task.Principal.UserId = User;
        task.Principal.LogonType = 3;
        task.Principal.RunLevel = 1;
        task.Settings.StartWhenAvailable = true;
        task.Settings.DisallowStartIfOnBatteries = false;
        task.Settings.StopIfGoingOnBatteries = false;
        task.Settings.ExecutionTimeLimit = "PT0S";
        task.Settings.MultipleInstances = 2;
        dynamic trigger = task.Triggers.Create(9);
        trigger.UserId = User;
        trigger.Delay = "PT8S";
        dynamic action = task.Actions.Create(0);
        action.Path = Application.ExecutablePath;
        action.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
        action.Arguments = "--tray";
        return task;
    }
}

partial class KeyTap
{
    NotifyIcon tray;
    ToolStripMenuItem trayPower;
    EventWaitHandle wake;
    void ShowMain()
    {
        if (closing)
            return;
        if (OwnedForms.Length > 0)
        {
            OwnedForms[0].Activate();
            return;
        }

        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    ContextMenuStrip TrayMenu()
    {
        var menu = FrostMenu();
        menu.Items.Add("打开轻连按键", null, (s, e) => ShowMain());
        trayPower = new ToolStripMenuItem("暂停连按", null, (s, e) => Toggle());
        menu.Items.Add(trayPower);
        menu.Items.Add("切换方案", null, (s, e) => Next());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (s, e) => Close());
        return menu;
    }

    // Advisory only. The config flag never authorizes a task write.
    bool startupExpected;
    int startupRevision, checkingStartup;
    Startup.State? lastStartupState;
    System.Threading.Timer startupCheck;

    void CheckStartup(object unused)
    {
        if (closing || Interlocked.Exchange(ref checkingStartup, 1) != 0) return;
        try
        {
            int revision = Thread.VolatileRead(ref startupRevision);
            var state = Startup.Read();
            PostUI(delegate
            {
                if (revision != startupRevision || lastStartupState == state) return;
                lastStartupState = state;
                TraceEvent("startup-task-observed " + state);
                if (state == Startup.State.Enabled)
                {
                    if (!startupExpected && !preserveBackup) dirty = true;
                    startupExpected = true;
                }
                else if (startupExpected && (state == Startup.State.Missing || state == Startup.State.Conflict))
                {
                    string reason = state == Startup.State.Missing ? "找不到登录任务" : "登录任务与当前版本不匹配";
                    tray.ShowBalloonTip(6000, "轻连按键 · 开机自启动", reason + "，请检查偏好设置。", ToolTipIcon.Warning);
                }
            });
        }
        finally { Interlocked.Exchange(ref checkingStartup, 0); }
    }

    void SetupTray()
    {
        var menu = TrayMenu();
        Icon brandIcon;
        using (var stream = typeof(KeyTap).Assembly.GetManifestResourceStream("icon"))
            brandIcon = new Icon(stream, SystemInformation.SmallIconSize);
        menu.Disposed += delegate { brandIcon.Dispose(); };
        tray = new NotifyIcon
        {
            Icon = brandIcon,
            Text = "轻连按键",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (s, e) => ShowMain();
#if !PREVIEW
        startupCheck = new System.Threading.Timer(CheckStartup, null, 0, 15 * 60 * 1000);
#endif
        Resize += delegate
        {
            if (WindowState == FormWindowState.Minimized)
                Hide();
        };
        RefreshTray();
    }

    void RefreshTray()
    {
        if (tray == null)
            return;
        string name = "轻连按键 · " + Current.Name + " · " + StateText();
        if (name.Length > 60)
            name = name.Substring(0, 60);
        if (tray.Text != name)
            tray.Text = name;
        trayPower.Text = enabled ? "暂停连按" : "开启连按";
    }

    internal const string ProductExe = "轻连按键.exe";

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#if PREVIEW
        args = new string[0];
#endif
        if(args.Contains("--upgrade") || args.Contains("--install") || args.Contains("--enable-startup"))
        {
            MessageBox.Show("已停用旧版安装和更新参数。请使用经过验证的发行目录，在偏好设置中管理开机启动。","轻连按键");
            return;
        }

        bool owner;
        using (var mutex = new Mutex(true, "KeyTapJX3Local_51", out owner))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "FrostBell.ShowWindow"))
        {
            if (!owner)
            {
#if PREVIEW
                MessageBox.Show("请先从托盘退出正在运行的轻连按键，再打开测试版。","轻连按键 · 测试版");
#else
                if(!args.Contains("--tray")) signal.Set();
#endif
                return;
            }

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrostBell");
#if PREVIEW
            var sourceSettings = Path.Combine(dir, "settings.xml");
            dir = Path.Combine(dir, "ThreadedPreview");
            Directory.CreateDirectory(dir);
            if (File.Exists(sourceSettings) && !File.Exists(Path.Combine(dir,"settings.xml")))
                File.Copy(sourceSettings, Path.Combine(dir,"settings.xml"));
#endif
            FileStream lease=null;
            try
            {
                lease=ReleaseGuard.OpenHelper(AppDomain.CurrentDomain.BaseDirectory);
                if(args.Contains("--tray") && !ReleaseGuard.ProtectedRuntime(Application.ExecutablePath))
                    throw new UnauthorizedAccessException("当前目录可被非管理员修改，已阻止高权限托盘自启动。");
                if(!ReleaseGuard.Consent(dir)) { lease.Dispose(); return; }
            }
            catch(Exception err)
            {
                if(lease!=null) lease.Dispose();
                MessageBox.Show(err.Message,"轻连按键 · 安全检查",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            using(lease)
            using(var f=new KeyTap(dir))
            {
                f.wake=signal;
                if (args.Contains("--tray"))
                {
                    f.Opacity = 0;
                    f.ShowInTaskbar = false;
                    f.Shown += delegate
                    {
                        f.Hide();
                        f.ShowInTaskbar = true;
                        f.Opacity = 1;
                    };
                }

                Application.Run(f);
            }

            mutex.ReleaseMutex();
        }
    }
}
