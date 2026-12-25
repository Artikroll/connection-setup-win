using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Shared by the Windows application and its offline tests.
internal static class SetupCore
{
    internal const string Release = "4.8.17";
    internal const string Installer = "setup-Happ.x64.exe";
    internal const string Download = "https://github.com/Happ-proxy/happ-desktop/releases/download/" + Release + "/" + Installer;
    internal const string Sha256 = "60d8a3139d58231d4450156df4b4fc8f89dc218da0befefab55fac62ffa7ec8d";
    internal const long Size = 126463744;
    internal const string Arguments = "/SILENT /NORESTART /RESTARTEXITCODE=3010 /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /TASKS=desktopicon,resetsettings";
    internal static string Subscription { get; private set; }
    internal static string Import
    {
        get
        {
            if (Subscription == null) throw new InvalidOperationException();
            return "happ://add/" + Subscription;
        }
    }

    // Only the explicit install button reads the clipboard. Reject other text, hosts and file names.
    internal static bool SetSubscription(string text)
    {
        if (text == null || text.Length > 240) return false;
        string link = text.Trim();
        if (!Regex.IsMatch(link, @"\Ahttps://gist[.]githubusercontent[.]com/[A-Za-z0-9][A-Za-z0-9-]{0,38}/[a-fA-F0-9]{32}/raw/subscription[.]json\z",
                            RegexOptions.CultureInvariant)) return false;
        Subscription = link;
        return true;
    }

    internal static bool Supported(string arch, int build)
    {
        return string.Equals(arch, "AMD64", StringComparison.OrdinalIgnoreCase) && build >= 15063;
    }

    internal static Version VersionOf(string value)
    {
        Match m = Regex.Match(value ?? "", @"\b(\d{1,5})\.(\d{1,5})\.(\d{1,5})\b");
        Version v;
        if (!m.Success || !Version.TryParse(m.Value, out v) || v.Major == 0) return null;
        return v;
    }

    internal static string RegisteredExe(string command)
    {
        // Never execute the full command from a registry key.
        Match m = Regex.Match(command ?? "", @"^\s*""?([A-Za-z]:\\[^""\r\n]*?\\Happ\.exe)""?(?=\s|$)",
                              RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return m.Success ? m.Groups[1].Value : null;
    }

    internal static string RemovalExe(string value)
    {
        var match = Regex.Match(value ?? "", @"^\s*""?([A-Za-z]:\\[^""\r\n]*?\\unins\d{3}\.exe)""?\s*$",
                                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? match.Groups[1].Value : null;
    }

    internal static bool IsDutch(string label)
    {
        return !string.IsNullOrEmpty(label) && Regex.IsMatch(label,
            @"(?<![\p{L}\p{N}])(Нидерланды|Netherlands)(?![\p{L}\p{N}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static bool Check(Stream f)
    {
        if (f.Length != Size) return false;
        f.Position = 0;
        using (var h = SHA256.Create())
            return string.Equals(BitConverter.ToString(h.ComputeHash(f)).Replace("-", ""),
                                 Sha256, StringComparison.OrdinalIgnoreCase);
    }

    internal static void CopyPackage(Stream input, Stream output, Action<int> progress)
    {
        byte[] buffer = new byte[131072];
        long total = 0;
        int n, last = -1;
        while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            total += n;
            if (total > Size) throw new InvalidDataException();
            output.Write(buffer, 0, n);
            int pct = (int)(100L * total / Size);
            if (pct != last) progress(last = pct);
        }
        if (total != Size) throw new InvalidDataException();
    }
}
