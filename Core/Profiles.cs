using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Xml;
using System.Collections.Generic;
using System.Windows.Forms;

partial class KeyTap
{
    sealed class Profile
    {
        public string Name;
        public HashSet<int> Keys = new HashSet<int>(), Auto = new HashSet<int>();
        public Profile(string name)
        {
            Name = name;
        }

        public Profile Copy(string name)
        {
            return new Profile(name)
            {
                Keys = new HashSet<int>(Keys),
                Auto = new HashSet<int>(Auto)
            };
        }
    }

    static readonly string[] rows =
    {
        "~123456",
        "QWERTY",
        "ASDFGH",
        "ZXCVBN"
    };
    static int Code(char c)
    {
        return c == '~' ? 192 : c;
    }

    readonly List<Profile> profiles = new List<Profile>();
    Profile Current
    {
        get
        {
            return profiles[profile];
        }
    }

    string path;
    int profile;
    Keys powerKey = Keys.F8, nextKey = Keys.F9;
    volatile bool sound = true;
    int enterMiB=2560, leaveMiB=1900;
    bool pinned, gameOnly = true, loginDetection = true;
    volatile bool saveError;
    volatile string warning = "";
    static bool ValidShortcut(Keys combo)
    {
        int k = (int)(combo & Keys.KeyCode);
        return CanRepeat(k) && layout.Any(x => x.Key == k) && (combo & ~(Keys.KeyCode | Keys.Shift | Keys.Control | Keys.Alt)) == 0 && combo != (Keys.Alt | Keys.F4) && combo != (Keys.Alt | Keys.Tab) && combo != (Keys.Control | Keys.Tab);
    }

    bool Reserved(int k)
    {
        return !CanRepeat(k) || (int)powerKey == k || (int)nextKey == k;
    }

    void Configure(int k, bool auto)
    {
        if (Reserved(k))
            return;
        var keys = Current.Keys;
        var modes = Current.Auto;
        if (keys.Contains(k) && modes.Contains(k) == auto)
        {
            keys.Remove(k);
            modes.Remove(k);
        }
        else
        {
            keys.Add(k);
            if (auto)
                modes.Add(k);
            else
                modes.Remove(k);
        }

        bool wasActive = display.Active;
        SendBindings();
        Save();
        if (wasActive) RefreshDragon();
        else RefreshKey(k, (Cap)caps[k]);
    }

    void Change(bool announce = false)
    {
        SendBindings(!announce);
        Save();
        RefreshDragon();
    }

    void SelectSet(int i)
    {
        bool changed = profile != i || plans.Text != profiles[i].Name;
        profile = i;
        Change(changed);
        if (changed) QueueProfileNotice();
    }

    void Next()
    {
        SelectSet((profile + 1) % profiles.Count);
    }

    static string Codes(IEnumerable<int> keys)
    {
        return string.Join(",", keys.OrderBy(k => k));
    }

    static HashSet<int> ParseVisible(string text)
    {
        var ids = new HashSet<string>(text.Split(','));
        return new HashSet<int>(layout.Where(x => ids.Contains(x.Key.ToString())).Select(x => x.Key));
    }

    void LoadDefaults()
    {
        foreach(string row in new[]{"123456QERTFGZXCVB","123456RTFGZXCVB"})
        {
            var p=new Profile(profiles.Count==0 ? "方案一" : "方案二");
            p.Keys.UnionWith(row.Select(Code));
            profiles.Add(p);
        }
        profile=0;
        configuredInterval=10;
        powerKey=Keys.F8;
        nextKey=Keys.F9;
        gameOnly=true;
        loginDetection=true;
        enterMiB=2560; leaveMiB=1900;
    }

    bool preserveBackup;
    void LoadSettings(string dir)
    {
        path=Path.Combine(dir,"settings.xml");
        bool primary=File.Exists(path), backup=File.Exists(path+".bak");
        if (!primary && !backup)
        {
            // One set of safe defaults for both a portable copy and a new install.
            LoadDefaults();
            Save();
            return;
        }
        if (primary && TryReadSettings(path)) return;
        preserveBackup=true;
        if (backup && TryReadSettings(path+".bak"))
        {
            warning="已恢复上次配置";
            Save();
            return;
        }
        // No partially loaded scope, hotkeys or overlay state may survive.
        LoadDefaults();
        enabled=false;
        gameOnly=true;
        loginDetection=true;
        enterMiB=2560; leaveMiB=1900;
        warning="配置异常，已暂停";
    }

    bool TryReadSettings(string file)
    {
        try
        {
            var limits=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,
                XmlResolver=null, MaxCharactersInDocument=1024*1024 };
            XElement root;
            using(var reader=XmlReader.Create(file,limits)) root=XElement.Load(reader);
            if(root.Name!="frostbell") return false;
            var plans=new List<Profile>();
            foreach(var item in root.Elements("profile"))
            {
                var p=new Profile((string)item.Attribute("name"));
                if(string.IsNullOrWhiteSpace(p.Name) || p.Name.Length>128 || plans.Count>=256) return false;
                p.Keys.UnionWith(ReadExtended((string)item.Attribute("keys") ?? ""));
                p.Auto.UnionWith(ReadExtended((string)item.Attribute("auto") ?? "").Where(p.Keys.Contains));
                plans.Add(p);
            }
            if(plans.Count==0) return false;
            var a=(Keys)(int)root.Attribute("power");
            var b=(Keys)(int)root.Attribute("next");
            bool shortcuts=ValidShortcut(a) && ValidShortcut(b) && a!=b;
            bool scope=(bool?)root.Attribute("gameOnly") ?? true;
            bool detect=(bool?)root.Attribute("loginDetection") ?? true;
            bool persisted=(bool?)root.Attribute("enabled") ?? false;
            bool arm=scope || persisted;
            bool audio=(bool?)root.Attribute("sound") ?? true;
            bool pin=(bool?)root.Attribute("pin") ?? false;
            int interval=Repeat.ClampInterval((int)root.Attribute("ms"));
            int selected=Math.Max(0,Math.Min(plans.Count-1,(int)root.Attribute("selected")));
            var visible=root.Element("visible");
            var keys=visible==null ? null : ParseVisible(visible.Value);
            var node=root.Element("overlay");
            var options=OverlayOptions.Read(node);

            profiles.AddRange(plans);
            if(shortcuts) { powerKey=a; nextKey=b; }
            sound=audio;
            gameOnly=scope;
            loginDetection=detect;
            int high,low;
            if(int.TryParse((string)root.Attribute("enterMiB"),out high) &&
               int.TryParse((string)root.Attribute("leaveMiB"),out low) && LoginLoad.Valid(high,low))
            { enterMiB=high; leaveMiB=low; }
            else { enterMiB=2560; leaveMiB=1900; }
            startupExpected=string.Equals((string)root.Attribute("startupExpected"), "true", StringComparison.OrdinalIgnoreCase);
            enabled=arm;
            pinned=pin;
            configuredInterval=interval;
            profile=selected;
            visibleKeys=keys;
            overlayOptions=options;
            if(node!=null && node.Attribute("styleVersion")==null) dirty=true;
            return true;
        }
        catch(Exception e)
        {
            if(e is IOException || e is UnauthorizedAccessException || e is XmlException ||
                e is FormatException || e is OverflowException || e is ArgumentException ||
                e is InvalidOperationException) return false;
            throw;
        }
    }

    void Save()
    {
        if (path == null)
            return;
        try
        {
            var root = new XElement("frostbell", new XAttribute("ms", configuredInterval), new XAttribute("selected", profile), new XAttribute("power", (int)powerKey), new XAttribute("next", (int)nextKey), new XAttribute("sound", sound), new XAttribute("gameOnly", gameOnly), new XAttribute("loginDetection", loginDetection), new XAttribute("enterMiB",enterMiB), new XAttribute("leaveMiB",leaveMiB), new XAttribute("enabled", enabled), new XAttribute("pin", pinned));
            if (startupExpected) root.Add(new XAttribute("startupExpected", true));
            root.Add(overlayOptions.Xml());
            if (visibleKeys != null)
                root.Add(new XElement("visible", Codes(visibleKeys)));
            foreach (var p in profiles)
                root.Add(new XElement("profile", new XAttribute("name", p.Name), new XAttribute("keys", Codes(p.Keys)), new XAttribute("auto", Codes(p.Auto))));
            lock (saveLock)
            {
                pendingSave = root;
                if (saving) return;
                saving = System.Threading.ThreadPool.QueueUserWorkItem(WritePending);
                if (!saving) saveError = true;
            }
        }
        catch { saveError = true; }
    }

    // Only immutable snapshots cross threads. A burst replaces the waiting snapshot.
    readonly object saveLock = new object();
    XElement pendingSave;
    bool saving, flushing;

    void WritePending(object unused)
    {
        while (true)
        {
            XElement root;
            lock (saveLock)
            {
                if (pendingSave != null && !flushing)
                    System.Threading.Monitor.Wait(saveLock, 80);
                root = pendingSave;
                pendingSave = null;
                if (root == null)
                {
                    saving = false;
                    System.Threading.Monitor.PulseAll(saveLock);
                    return;
                }
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        root.Save(stream);
                    if(File.Exists(path))
                    {
                        string previous=preserveBackup ? path+"."+DateTime.UtcNow.Ticks+".invalid" : path+".bak";
                        File.Replace(temp,path,previous);
                    }
                    else File.Move(temp,path);
                    preserveBackup=false;
                }
                finally { if(File.Exists(temp)) File.Delete(temp); }
                saveError = false;
            }
            catch { saveError = true; }
        }
    }

    internal void FlushSettings()
    {
        lock (saveLock)
        {
            flushing = true;
            System.Threading.Monitor.PulseAll(saveLock);
            while (saving) System.Threading.Monitor.Wait(saveLock);
            flushing = false;
        }
    }
}
