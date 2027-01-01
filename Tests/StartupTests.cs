using System;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;
using System.Xml.Linq;

// Never register, stop or disable a Windows task in this suite.
static class StartupTests
{
    internal sealed class Job
    {
        public string Xml;
        public bool Enabled;
    }

    internal sealed class Folder
    {
        internal Job job;
        internal bool denied, ignoreWrite;
        internal int registrations;
        public object GetTask(string name)
        {
            if (denied) throw new UnauthorizedAccessException();
            if (job == null) throw new FileNotFoundException();
            return job;
        }
        public void RegisterTaskDefinition(string name, object definition, int mode, string user, object password, int logon)
        {
            Check(mode == (job == null ? 2 : 4) && logon == 3 && password == null);
            registrations++;
            if (!ignoreWrite) job = new Job { Enabled = true, Xml = (string)definition };
        }
    }

    static void Check(bool value, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!value) throw new Exception("Startup test failed at " + line);
    }

    internal static void Run()
    {
        var folder = new Folder();
        string xml;
        using (var id = WindowsIdentity.GetCurrent())
            xml = "<Task xmlns='urn:test'><Principals><Principal><UserId>" + id.User.Value +
                "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Triggers><LogonTrigger>" + new XElement("UserId",id.Name) + "</LogonTrigger></Triggers>" +
                "<Actions><Exec>" + new XElement("Command", Application.ExecutablePath) +
                "<Arguments>--tray</Arguments></Exec></Actions></Task>";
        Func<object> create = () => xml;
        object found;
        Check(Startup.Query(folder, out found) == Startup.State.Missing);
        Startup.Apply(folder, false, null);
        Startup.Apply(folder, true, create);
        var first = folder.job;
        Check(first.Enabled && folder.registrations == 1);
        Startup.Apply(folder, true, null);
        Startup.Apply(folder, false, null);
        Startup.Apply(folder, false, null);
        Check(folder.job == first && !first.Enabled && folder.registrations == 1);
        Startup.Apply(folder, true, create);
        Check(folder.job.Enabled && folder.registrations == 2);
        folder.job.Xml = xml.Replace("<LogonTrigger>", "<LogonTrigger><Enabled>false</Enabled>");
        Check(Startup.Query(folder, out found) == Startup.State.Disabled);
        foreach (var other in new[] {xml.Replace("--tray","--other"), xml.Replace("<Command>","<Command>other"),
            xml.Replace("</Actions>","<Exec/></Actions>"), xml.Replace("LogonTrigger","TimeTrigger"),
            xml.Replace("<UserId>", "<UserId>other")})
        {
            folder.job.Xml = other;
            Check(Startup.Query(folder, out found) == Startup.State.Conflict);
            foreach (bool on in new[] {false,true})
            {
                try { Startup.Apply(folder, on, create); Check(false); }
                catch (InvalidOperationException) { }
            }
            Check(folder.job.Enabled && folder.job.Xml == other && folder.registrations == 2);
        }
        folder.denied = true;
        try { Startup.Apply(folder, true, create); Check(false); }
        catch (UnauthorizedAccessException) { }
        Check(folder.registrations == 2);
        folder.denied = false;
        folder.job = null;
        folder.ignoreWrite = true;
        try { Startup.Apply(folder, true, create); Check(false); }
        catch (IOException) { }
        Check(folder.registrations == 3 && folder.job == null);
        Console.WriteLine("Startup task: create, disable without deletion, re-enable, conflict, access denial and readback PASS");
    }
}
