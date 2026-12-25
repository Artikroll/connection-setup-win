using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

internal sealed class Client
{
    internal string Path;
    internal Version Version;

    private static Client Inspect(string f)
    {
        if (string.IsNullOrEmpty(f) || !File.Exists(f)) return null;
        var client = new Client { Path = f };
        try
        {
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(f);
            client.Version = SetupCore.VersionOf(info.ProductVersion) ?? SetupCore.VersionOf(info.FileVersion);
        }
        catch (Exception) {}
        return client;
    }

    internal static Client Find()
    {
        foreach (var root in new[]{Registry.LocalMachine, Registry.CurrentUser})
        {
            try
            {
                using (var key = root.OpenSubKey(@"SOFTWARE\Classes\happ\shell\open\command"))
                {
                    if (key == null) continue;
                    Client c = Inspect(SetupCore.RegisteredExe(key.GetValue(null) as string));
                    if (c != null) return c;
                }
            }
            catch (Exception) {}
        }
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return Inspect(System.IO.Path.Combine(pf, @"FlyFrogLLC\Happ\Happ.exe")) ??
               Inspect(System.IO.Path.Combine(pf, @"Happ\Happ.exe")) ??
               Inspect(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Happ\Happ.exe"));
    }

    internal void Send(string action)
    {
        if (action != "happ://close" && action != "happ://connect" && action != SetupCore.Import)
            throw new InvalidOperationException();
        using (Process p = Process.Start(new ProcessStartInfo(Path, "\"" + action + "\"")
            { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(Path) }))
        {
            if (p == null) throw new InvalidOperationException();
        }
    }
}

internal static class Package
{
    private static HttpWebResponse Fetch(string uri, int timeout)
    {
        var request = (HttpWebRequest)WebRequest.Create(uri);
        request.UserAgent = "ConnectionSetup/1.0";
        request.Timeout = request.ReadWriteTimeout = timeout;
        request.AllowAutoRedirect = false;
        for (int i = 0; i < 6; i++)
        {
            var response = (HttpWebResponse)request.GetResponse();
            if (response.StatusCode == HttpStatusCode.OK) return response;
            string target = response.Headers["Location"];
            response.Dispose();
            Uri next;
            if (string.IsNullOrEmpty(target) || !Uri.TryCreate(request.RequestUri, target, out next) ||
                next.Scheme != Uri.UriSchemeHttps) throw new WebException();
            request = (HttpWebRequest)WebRequest.Create(next);
            request.UserAgent = "ConnectionSetup/1.0";
            request.Timeout = request.ReadWriteTimeout = timeout;
            request.AllowAutoRedirect = false;
        }
        throw new WebException();
    }

    internal static void Prepare(string file, Action<int> progress)
    {
        using (var response = Fetch(SetupCore.Download, 60000))
        using (var input = response.GetResponseStream())
        using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            SetupCore.CopyPackage(input, output, progress);
    }

    [DataContract]
    private class Profile
    {
        [DataMember(Name = "remarks")] public string Label = null;
        [DataMember(Name = "outbounds")] public Endpoint[] Outbounds = null;
    }
    [DataContract]
    private class Endpoint
    {
        [DataMember(Name = "protocol")] public string Protocol = null;
    }

    // Read only the names and protocols. No profile contents are saved to disk.
    internal static int ProfileCount(out string dutch)
    {
        using (var response = Fetch(SetupCore.Subscription, 12000))
        using (var stream = response.GetResponseStream())
        using (var data = new MemoryStream())
        {
            byte[] buf = new byte[32768];
            int read;
            while ((read = stream.Read(buf, 0, buf.Length)) > 0)
            {
                if (data.Length + read > 4194304) throw new InvalidDataException();
                data.Write(buf, 0, read);
            }
            data.Position = 0;
            return Count(data, out dutch);
        }
    }
    internal static int Count(Stream data, out string dutch)
    {
        Profile[] items = (Profile[])new DataContractJsonSerializer(typeof(Profile[])).ReadObject(data);
        dutch = null;
        if (items == null) return 0;
        Profile[] valid = Array.FindAll(items, p => p != null && p.Outbounds != null &&
            Array.Exists(p.Outbounds, x => x != null && x.Protocol == "vless"));
        Profile[] nl = Array.FindAll(valid, p => SetupCore.IsDutch(p.Label));
        if (nl.Length == 1) dutch = nl[0].Label;
        return valid.Length;
    }
}
