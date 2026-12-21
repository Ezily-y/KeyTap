using System;
using System.Drawing;
using System.IO;
using System.Linq;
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
            return WindowsIdentity.GetCurrent().Name;
        }
    }

    static string TaskName
    {
        get
        {
            return "FrostBell-" + WindowsIdentity.GetCurrent().User.Value;
        }
    }

    static dynamic Scheduler()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        service.Connect();
        return service;
    }

    internal static bool Enabled()
    {
        try
        {
            dynamic job = Scheduler().GetFolder("\\").GetTask(TaskName);
            return job.Enabled && ((string)job.Xml).IndexOf("<Command>" + System.Security.SecurityElement.Escape(Application.ExecutablePath) + "</Command>", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch
        {
            return false;
        }
    }

    internal static void Set(bool on)
    {
        dynamic service = Scheduler(), root = service.GetFolder("\\");
        if (!on)
        {
            if (Enabled())
                root.DeleteTask(TaskName, 0);
            return;
        }

        if(!ReleaseGuard.ProtectedRuntime(Application.ExecutablePath))
            throw new UnauthorizedAccessException("程序目录可被普通用户修改，无法安全启用高权限自启动。");
        dynamic task = service.NewTask(0);
        task.RegistrationInfo.Description = "轻连按键 · 登录后在托盘运行，设置中可关闭。";
        task.Principal.UserId = User;
        task.Principal.LogonType = 3;
        task.Principal.RunLevel = 1;
        task.Settings.DisallowStartIfOnBatteries = false;
        task.Settings.StopIfGoingOnBatteries = false;
        task.Settings.ExecutionTimeLimit = "PT0S";
        task.Settings.MultipleInstances = 2;
        dynamic trigger = task.Triggers.Create(9);
        trigger.UserId = User;
        dynamic action = task.Actions.Create(0);
        action.Path = Application.ExecutablePath;
        action.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
        action.Arguments = "--tray";
        root.RegisterTaskDefinition(TaskName, task, 6, User, null, 3);
        if (!Enabled())
            throw new IOException("自启动未生效");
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
