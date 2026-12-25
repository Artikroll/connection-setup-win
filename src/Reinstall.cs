using System;
using System.IO;
using System.Net;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32;

internal sealed class SetupProblem : Exception
{
    internal SetupProblem(string message) : base(message) {}
}

internal sealed class Reinstall
{
    const string KeyName = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{3e689cea-b2c3-401f-b42e-0fb22a105679}_is1";
    internal bool Removed, Installed;
    internal string BackupPath;
    internal string Dutch;
    internal Action<string,string> Status;
    internal bool RetryInstall, RestartRequired;
    private string tempDir;

    internal void Cleanup()
    {
        if (tempDir == null) return;
        try { File.Delete(Path.Combine(tempDir,SetupCore.Installer)); Directory.Delete(tempDir); }
        catch (IOException) {} catch (UnauthorizedAccessException) {}
        tempDir = null;
    }

    private static string OldSetup(Client old)
    {
        if (old == null) return null;
        if (old.Version != null && old.Version > new Version(SetupCore.Release))
            throw new SetupProblem("Найдена более новая версия Happ. Чтобы не откатывать её, мастер оставил программу на месте.");
        foreach (RegistryView view in new[]{ RegistryView.Registry64, RegistryView.Registry32 })
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
            using (var key = machine.OpenSubKey(KeyName))
            {
                if (key == null) continue;
                string name = key.GetValue("DisplayName","") as string;
                string exe = SetupCore.RemovalExe(key.GetValue("UninstallString") as string);
                if (name == null || !name.StartsWith("Happ",StringComparison.OrdinalIgnoreCase) || exe == null ||
                    !File.Exists(exe) || !File.Exists(Path.ChangeExtension(exe,".dat"))) continue;
                if (String.Equals(Path.GetDirectoryName(Path.GetFullPath(exe)),
                                  Path.GetDirectoryName(Path.GetFullPath(old.Path)),StringComparison.OrdinalIgnoreCase))
                    return exe;
            }
        }
        throw new SetupProblem("Не нашёл штатный деинсталлятор этой копии Happ. Старая программа сохранена. Проверь её в разделе «Приложения и возможности» Windows.");
    }

    private static bool IsRunning(Client old)
    {
        foreach (var proc in Process.GetProcessesByName("Happ"))
        {
            using (proc)
            {
                try
                {
                    if (proc.SessionId == Process.GetCurrentProcess().SessionId &&
                        string.Equals(proc.MainModule.FileName,old.Path,StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (InvalidOperationException) {}
                catch (Win32Exception) { throw new SetupProblem("Выйди из Happ через значок рядом с часами и запусти мастер ещё раз."); }
            }
        }
        return false;
    }

    private static void Stop(Client old)
    {
        if (old == null || !IsRunning(old)) return;
        old.Send("happ://close");
        for (int attempt=0;attempt<48;attempt++)
        {
            Thread.Sleep(250);
            if (!IsRunning(old)) return;
        }
        throw new SetupProblem("Happ ещё работает. Выйди из него через значок рядом с часами, затем повтори установку.");
    }

    private static void Duplicate(DirectoryInfo source,string target)
    {
        if ((source.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException();
        Directory.CreateDirectory(target);
        foreach (var f in source.GetFiles())
        {
            if ((f.Attributes & FileAttributes.ReparsePoint)!=0) throw new IOException();
            var copy = f.CopyTo(Path.Combine(target,f.Name),false);
            if (copy.Length != f.Length) throw new IOException();
        }
        foreach (var folder in source.GetDirectories()) Duplicate(folder,Path.Combine(target,folder.Name));
    }

    private void Backup()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var settings = new DirectoryInfo(Path.Combine(local,"Happ"));
        string root = Path.Combine(local,"ConnectionSetup");
        string path = Path.Combine(root,"Backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,5));
        try
        {
            Directory.CreateDirectory(root);
            if ((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0) throw new IOException();
            Directory.CreateDirectory(path);
            if (settings.Exists) Duplicate(settings,Path.Combine(path,"Happ"));
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Happ"))
            {
                if (key != null)
                {
                    string regFile = Path.Combine(path,"Happ-settings.reg");
                    var command = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"reg.exe"),
                        "export HKCU\\Software\\Happ \"" + regFile + "\"")
                        { UseShellExecute=false, CreateNoWindow=true };
                    using (var p = Process.Start(command))
                    {
                        if (p==null) throw new IOException();
                        p.WaitForExit();
                        if (p.ExitCode!=0 || !File.Exists(regFile) || new FileInfo(regFile).Length==0)
                            throw new IOException();
                    }
                }
            }
            if (Directory.GetFileSystemEntries(path).Length>0) BackupPath = path;
            else Directory.Delete(path);
        }
        catch (Exception)
        {
            throw new SetupProblem("Не получилось скопировать настройки. Удаление не началось. Закрой Happ, проверь свободное место и повтори.");
        }
    }

    private static int Elevated(string path,string args)
    {
        var info = new ProcessStartInfo(path,args) { WorkingDirectory=Path.GetDirectoryName(path), UseShellExecute=true, Verb="runas" };
        using (var task = Process.Start(info))
        {
            if (task==null) throw new Win32Exception();
            task.WaitForExit();
            return task.ExitCode;
        }
    }

    internal Client Execute()
    {
        Client old = Client.Find();
        string removal = OldSetup(old);
        if (SetupCore.Subscription==null) throw new SetupProblem("Сначала скопируй ссылку на подписку.");
        if (tempDir == null)
            tempDir=Path.Combine(Path.GetTempPath(),"Connection-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(tempDir,SetupCore.Installer);
        Directory.CreateDirectory(tempDir);
        try
        {
            if (!File.Exists(file))
            {
                Status("Скачиваю Happ","Загружаю официальный установщик с GitHub. Это может занять несколько минут.");
                try
                {
                    Package.Prepare(file, pct => Status("Скачиваю Happ   " + pct + " %",
                        "Загружаю официальный установщик с GitHub. Объём загрузки — 121 МБ."));
                }
                catch (WebException) { throw new SetupProblem("Не удалось скачать Happ с GitHub. Проверь интернет и попробуй снова."); }
            }
            Status("Проверяю установщик","Сверяю размер и контрольную сумму с данными выпуска Happ 4.8.17.");
            using (var locked = File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if (!SetupCore.Check(locked)) { RetryInstall=false; throw new InvalidDataException(); }
                string system=Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
                if (new DriveInfo(system).AvailableFreeSpace < 700L*1024*1024)
                    throw new SetupProblem("На системном диске нужно хотя бы 700 МБ свободного места для установки.");
                if (!RetryInstall)
                {
                    Status("Закрываю Happ","Старое подключение отключится. Если Happ попросит подтвердить выход, согласись.");
                    Stop(old);
                    Status("Проверяю Нидерланды","Проверяю доступ к подписке и ищу в ней профиль «Нидерланды».");
                    try
                    {
                        if (Package.ProfileCount(out Dutch)<1 || string.IsNullOrEmpty(Dutch))
                            throw new SetupProblem("В подписке нет однозначного профиля «Нидерланды». Старая версия сохранена.");
                    }
                    catch (SetupProblem) { throw; }
                    catch (Exception) { throw new SetupProblem("Подписка не открылась. Удаление не началось. Проверь интернет и повтори попытку."); }
                    Status("Сохраняю настройки","Копирую локальные данные Happ и настройки текущего пользователя перед переустановкой.");
                    Backup();
                    if (new DriveInfo(system).AvailableFreeSpace < 700L*1024*1024)
                        throw new SetupProblem("После копирования настроек осталось меньше 700 МБ. Удаление не началось.");
                    if (removal != null)
                    {
                        Status("Удаляю старую версию","Подтверди удаление Happ в окне Windows. Следующим шагом начнётся установка новой копии.");
                        int rc=Elevated(removal,"/SILENT /NORESTART");
                        if (rc!=0) throw new SetupProblem("Удаление не завершилось. Код "+rc+". Заверши удаление в Windows и повтори установку.");
                        if (File.Exists(old.Path)) throw new SetupProblem("Windows ещё не удалила старую копию. Перезагрузи компьютер и открой мастер повторно.");
                        Removed = true;
                        RetryInstall = true;
                    }
                }
                Status("Устанавливаю Happ","Подтверди установку в Windows. Если появится запрос на сброс настроек Happ, подтверди его.");
                int result=Elevated(file,SetupCore.Arguments);
                if (result==3010)
                {
                    RetryInstall=false;
                    RestartRequired=true;
                    throw new SetupProblem("Перезагрузи компьютер. Снова скопируй подписку со страницы загрузки. В Happ добавь её через «+» из буфера обмена.");
                }
                if (result!=0) throw new SetupProblem("Установка не завершена. Код "+result+". Повтори установку, при необходимости после перезагрузки.");
                Installed=true;
                RetryInstall=false;
            }
        }
        finally
        {
            if (!RetryInstall) Cleanup();
        }
        var fresh=Client.Find();
        if (fresh==null) throw new SetupProblem("Программа установлена, но найти её не удалось. Открой Happ из меню «Пуск» и добавь ссылку через «+».");
        return fresh;
    }
}
