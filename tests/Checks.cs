using System;
using System.IO;
using System.Text;
using System.Net;
using System.Reflection;
internal static class Checks
{
    static int n;
    static void Check(bool ok) { if (!ok) throw new Exception("Test "+(n+1)); n++; }
    [STAThread]
    public static void Main()
    {
        Check(SetupCore.Supported("AMD64",15063));
        Check(!SetupCore.Supported("x86",19045));
        Check(!SetupCore.Supported("ARM64",22000));
        Check(!SetupCore.Supported("AMD64",14393));
        Check(SetupCore.RegisteredExe(@"""C:\Program Files\FlyFrogLLC\Happ\Happ.exe"" ""%1""")==@"C:\Program Files\FlyFrogLLC\Happ\Happ.exe");
        Check(SetupCore.RemovalExe(@"""D:\Programs\Happ\unins000.exe""")==@"D:\Programs\Happ\unins000.exe");
        Check(SetupCore.RemovalExe(@"D:\Other\unins000.exe /s")==null);
        Check(SetupCore.RemovalExe(@"D:\Other\other.exe")==null);
        Check(SetupCore.VersionOf("4.8.17(657)")==new Version(4,8,17));
        Check(SetupCore.VersionOf("4.8.20.900")>new Version(SetupCore.Release));
        Check(!SetupCore.IsDutch("Auto"));
        Check(!SetupCore.IsDutch(null));
        Check(SetupCore.IsDutch("🇳🇱 Нидерланды"));
        string label;
        string profile = "{\"remarks\":\"Нидерланды\",\"outbounds\":[{\"protocol\":\"vless\"}]}";
        using(var f=new MemoryStream(Encoding.UTF8.GetBytes("["+profile+"]"))) Check(Package.Count(f,out label)==1 && label=="Нидерланды");
        using(var f=new MemoryStream(Encoding.UTF8.GetBytes("["+profile+","+profile+"]"))) Check(Package.Count(f,out label)==2 && label==null);
        using(var f=new MemoryStream(Encoding.UTF8.GetBytes("[null,{}]"))) Check(Package.Count(f,out label)==0 && label==null);
        using(var f=new MemoryStream(new byte[8])) Check(!SetupCore.Check(f));
        Check(SetupCore.Subscription==null);
        string example="https://gist.githubusercontent.com/example/"+new string('a',32)+"/raw/subscription.json";
        foreach(string value in new[]{null,"","text",example.Replace("https","http"),example.Replace(".com/",".com.example/"),example+"?other",example+"\nextra",example+"\" -x",new string('a',300)}) Check(!SetupCore.SetSubscription(value));
        Check(SetupCore.Subscription==null);
        Check(SetupCore.SetSubscription(" "+example+"\r\n"));
        Check(SetupCore.Import=="happ://add/"+example);
        Console.WriteLine(n+" tests passed.");
    }
}
