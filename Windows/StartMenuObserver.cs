using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Avatar;

// Inspect only the current foreground HWND. Ordinary popups are still
// occluders; an observation is never an ordinary boarding target.
internal sealed class StartMenuObserver(
    Func<nint,(uint Owner,DesktopArea? Area)> inspect,Func<uint,bool> isHost)
{
    private const double Burst=.4;
    private nint front;
    private uint owner;
    private bool rejected;
    private double until,next;
    private PopupObservation last;
    private DesktopArea floor;

    public PopupObservation Observe(double now,nint handle)
    {
        if (front!=handle)
        {
            front=handle;
            owner=0;
            rejected=false;
            until=now+Burst;
            next=now;
            last=default;
        }
        if (handle==0 || rejected) return default;
        if (now<next) return last;
        // At most one query per drawing tick while appearing. After that
        // only check that the same open menu still covers the same screen.
        next=now+(now+.02<until ? .02 : .12);
        try
        {
            var (pid,area)=inspect(handle);
            if (pid==0 || (owner!=0 ? owner!=pid : !isHost(pid))) return Reject();
            owner=pid;
            if (area is not { } menu || menu.Target!=handle || !AtBottom(menu))
            {
                // The shell may activate a window before DWM publishes its bounds.
                if (last.Id==0 && now<until) return default;
                return Reject();
            }
            if (last.Id!=0 && floor!=menu.Floor) return Reject();
            floor=menu.Floor;
            last=new(handle,menu.Frame,now);
            return last;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or UnauthorizedAccessException)
        {
            return Reject();
        }
    }

    private PopupObservation Reject()
    {
        rejected=true;
        return last=default;
    }

    // DWM can report a translated full rectangle below the taskbar or a
    // growing strip. Keep the reported top unchanged in either case.
    private static bool AtBottom(DesktopArea menu)
    {
        var f=menu.Frame;
        var work=menu.Work;
        double slack=24*menu.Dpi;
        return f.Width>=180*menu.Dpi && f.Height>0 &&
            f.Left>=work.Left-slack && f.Right<=work.Right+slack &&
            f.Top>work.Top && f.Top<=work.Bottom && f.Bottom>=work.Bottom-slack;
    }

    // Through Windows 10 1809 ShellExperienceHost also owns unrelated
    // panels. Leave them behind the existing mask; their identity is ambiguous.
    private const string Family="Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy";
    private const string Executable="StartMenuExperienceHost.exe";
    internal static bool IsFamily(ReadOnlySpan<char> family) =>
        family.TrimEnd('\0').Equals(Family,StringComparison.OrdinalIgnoreCase);
    internal static bool IsImage(ReadOnlySpan<char> path) =>
        path[(path.LastIndexOf('\\')+1)..].Equals(Executable,StringComparison.OrdinalIgnoreCase);

    internal static bool IsHost(uint pid)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,18362)) return false;
        const uint QueryLimitedInformation=0x1000;
        using var process=OpenProcess(QueryLimitedInformation,false,pid);
        if (process.IsInvalid) return false;
        var family=new char[128];
        uint length=(uint)family.Length;
        if (GetPackageFamilyName(process,ref length,family)!=0 || !IsFamily(family)) return false;
        var image=new char[512];
        length=(uint)image.Length;
        return QueryFullProcessImageNameW(process,0,image,ref length) &&
            IsImage(image.AsSpan(0,(int)length));
    }

    [DllImport("kernel32.dll")] private static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int GetPackageFamilyName(SafeProcessHandle process,ref uint length,[Out]char[] family);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process,uint flags,[Out]char[] image,ref uint length);
}
