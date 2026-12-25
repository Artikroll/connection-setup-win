using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;
using Microsoft.Win32;

internal static class Netherlands
{
    // Do not touch the private subscription database. Only react to an exact, visible server label.
    private static bool Matches(string name,string expected)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(name)) return false;
        return name.Trim()==expected.Trim() || name.Trim()=="Нидерланды" || name.Trim()=="Netherlands";
    }

    private static bool Selected(string name)
    {
        try
        {
            foreach (string key in new[]{@"Software\Happ\Happ\Preferences",@"Software\Happ\Preferences"})
                using (var prefs = Registry.CurrentUser.OpenSubKey(key))
                    if (prefs != null && Matches(prefs.GetValue("lastServerName") as string,name)) return true;
        }
        catch (Exception) {}
        return false;
    }

    private static bool SelectItem(AutomationElement match,int pid,ref bool invoked)
    {
        object state;
        var view = TreeWalker.ControlViewWalker;
        var el = match;
        for (int level=0;level<4 && el!=null;level++,el=view.GetParent(el))
        {
            if (el.Current.ProcessId!=pid || el.Current.ControlType==ControlType.Window) break;
            if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern,out state))
            {
                var item=(SelectionItemPattern)state;
                if (item.Current.IsSelected) return true;
                if (!invoked && el.Current.IsEnabled)
                {
                    invoked=true;
                    item.Select();
                    return item.Current.IsSelected;
                }
            }
        }
        if (!invoked && match.Current.IsEnabled && match.TryGetCurrentPattern(InvokePattern.Pattern,out state))
        {
            invoked=true;
            ((InvokePattern)state).Invoke();
        }
        return false;
    }

    internal static bool TrySelect(Client client,string name)
    {
        bool invoked=false;
        if (!SetupCore.IsDutch(name)) return false;
        var labels = new OrCondition(new PropertyCondition(AutomationElement.NameProperty,name),
            new PropertyCondition(AutomationElement.NameProperty,"Нидерланды"),
            new PropertyCondition(AutomationElement.NameProperty,"Netherlands"));
        var timer=Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds<24)
        {
            Thread.Sleep(850);
            if (Selected(name)) return true;
            foreach (Process proc in Process.GetProcessesByName("Happ"))
            using (proc)
            {
                try
                {
                    if (proc.MainWindowHandle==IntPtr.Zero ||
                        !string.Equals(proc.MainModule.FileName,client.Path,StringComparison.OrdinalIgnoreCase)) continue;
                    var root=AutomationElement.FromHandle(proc.MainWindowHandle);
                    var items=root.FindAll(TreeScope.Descendants, labels);
                    if (items.Count==1 && Matches(items[0].Current.Name,name) && SelectItem(items[0],proc.Id,ref invoked))
                        return true;
                }
                catch (Exception) {}
            }
        }
        return Selected(name);
    }
}
