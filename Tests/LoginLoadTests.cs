using System;
partial class KeyTap
{
    internal static void TestLoginLoad()
    {
        var g=new LoginLoad();
        long high=2560L<<20, low=1900L<<20;
        g.Sample(0,high-1,true);
        VerifyRelease(g.HasSample && !g.Playing,"below entry");
        g.Sample(1,high,true);
        VerifyRelease(g.Playing,"first qualifying sample");
        g.Sample(1001,low,true);
        VerifyRelease(g.Playing,"1900 inclusive hold");
        g.Sample(2001,low-1,true);
        VerifyRelease(!g.Playing && g.HasSample,"below 1900");
        g.Sample(3001,high-1,true);
        VerifyRelease(!g.Playing,"hysteresis");
        g.Sample(4001,high,true);
        VerifyRelease(g.Playing && g.Expired(6501),"expiry");
        g.Sample(6501,low,true);
        VerifyRelease(!g.Playing,"expired hysteresis");
        g.Sample(7000,high,true);
        g.Sample(8000,-1,true);
        VerifyRelease(!g.Playing && !g.HasSample,"unavailable");
        g.Sample(9000,high,false);
        VerifyRelease(!g.Playing && !g.HasSample,"stale high");
        g.Sample(10000,high,true);
        g.Reset();
        g.Sample(10001,low,true);
        VerifyRelease(!g.Playing,"refocus");
        VerifyRelease(!LoginLoad.Valid(0,0) && !LoginLoad.Valid(2500,2500) && !LoginLoad.Valid(5,6) && LoginLoad.Valid(3100,2100),"threshold validation");
        g.enter=3100L<<20;g.leave=2100L<<20;
        g.Sample(11000,high,true);
        VerifyRelease(!g.Playing,"custom entry");
        g.Sample(12000,g.enter,true);
        VerifyRelease(g.Playing,"custom unlock");
        g.Sample(13000,g.leave-1,true);
        VerifyRelease(!g.Playing,"custom lock");
        Console.WriteLine("Login GPU gate, thresholds, refocus, gaps, stale samples PASS");
    }
}
