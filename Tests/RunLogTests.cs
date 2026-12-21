using System;
using System.IO;
using System.Threading;

static class RunLogTests
{
    internal static void Run()
    {
        string dir=Path.Combine(Path.GetTempPath(),"keytap-diag-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string marker=Path.Combine(dir,"hold-other.log");
        File.WriteAllText(marker,"keep");
        try{
            using(var writer=new RunLog(dir,128)){
                for(int i=0;i<160;i++) writer.Add("wait-focus",i);
                Thread.Sleep(600);
                writer.Add("hold-resume",42);
            }
            int count=0;
            bool found=false;
            foreach(string file in Directory.GetFiles(dir,"hold-*.log")){
                if(file==marker)continue;
                count++;
                found|=File.ReadAllText(file).Contains("hold-resume ms=42");
            }
            if(!found || count>4 || File.ReadAllText(marker)!="keep")throw new Exception("Diagnostic rotation failed");
            using(var broken=new RunLog(marker)) { for(int i=0;i<5000;i++)broken.Add("test"); }
            Console.WriteLine("Asynchronous logs, bounded retention, writer failure and flush PASS");
        }finally{
            foreach(string file in Directory.GetFiles(dir,"hold-*.log"))File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
