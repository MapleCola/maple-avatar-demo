using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace Avatar;

internal readonly record struct WindowChoice(long Id,string AppKey,string Name,
    int X,int Y,int Width,int Height,bool IsMaple);

// The walker and settings share the UI thread. Persist only the app keys
// explicitly chosen in settings, never handles, process IDs or window titles.
internal static class WindowExclusions
{
    private const string Game="MapleStory.exe";
    private static bool blockGame=true;
    private static readonly HashSet<string> apps=new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<nint,uint> windows=new();
    // Cache only the decision, not process names, and bound it independently
    // of the number of windows ever seen during a long running session.
    private static readonly Dictionary<uint,(long Until,CoverPolicy Policy,bool Named)> cache=new();
    public static int Revision { get; private set; }

    public static void Apply(bool blockMaple,IEnumerable<string> appKeys,IEnumerable<long> windowIds)
    {
        blockGame=blockMaple;
        apps.Clear();
        foreach(var key in appKeys)
            if(!string.IsNullOrWhiteSpace(key))apps.Add(key);
        var selected=new Dictionary<nint,uint>();
        foreach(long id in windowIds)
        {
            nint h=(nint)id;
            uint pid=WindowsSource.Owner(h);
            // A closed window can still be in the settings model until the
            // picker refreshes. Never re-bind that selection on another edit.
            selected[h]=windows.TryGetValue(h,out var previous) && previous!=pid ? 0 : pid;
        }
        windows=selected;
        cache.Clear();
        Revision++;
    }

    public static bool IsOpen(long id)
    {
        uint pid=WindowsSource.Owner((nint)id);
        return pid!=0 && (!windows.TryGetValue((nint)id,out var previous) || pid==previous);
    }

    private static string FileName(uint pid)
    {
        if(pid==0 || pid>int.MaxValue) return "";
        try
        {
            using var process=Process.GetProcessById((int)pid);
            var name=process.ProcessName;
            return string.IsNullOrEmpty(name) ? "" : name+".exe";
        }
        catch(Exception ex) when(ex is Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            // A window can disappear or deny access between enumeration and lookup.
            return "";
        }
    }

    internal static bool GameName(string name)=>string.Equals(name,Game,StringComparison.OrdinalIgnoreCase);
    private static CoverPolicy AppPolicy(string fileName) => new(GameName(fileName),apps.Contains(fileName));
    internal static bool BlocksApp(string fileName)=>AppPolicy(fileName).Blocks(blockGame);

    private static uint SelectedOwner(nint h,uint pid)
    {
        if (!windows.TryGetValue(h,out var owner)) return 0;
        if (owner==pid) return owner;
        // Invalidate once. Even if the first process later receives this
        // same handle, its old selection referred to a different window.
        windows[h]=0;
        return 0;
    }

    // Only on a truncated scan. Take a copy because observing a recycled
    // handle invalidates its saved owner, including during enumeration.
    internal static IEnumerable<(nint Id,uint Owner)> MissingSelections(IReadOnlyList<CoverWindow> listed)
    {
        if(windows.Count==0)yield break;
        foreach(var (id,owner) in new List<KeyValuePair<nint,uint>>(windows))
        {
            if(owner==0)continue;
            int i=0;
            while(i<listed.Count && listed[i].Id!=id)i++;
            if(i<listed.Count)continue;
            uint live=WindowsSource.Owner(id);
            if(live!=0 && SelectedOwner(id,live)==live)yield return (id,live);
        }
    }

    internal static CoverPolicy Classify(nint h,uint pid,Action<WorkKind>? foreground=null) =>
        pid==0 ? default : Lookup(pid,foreground).ForOwner(pid,SelectedOwner(h,pid));

    internal static bool Blocks(nint h,uint pid,Action<WorkKind>? foreground=null)
    {
        if (pid==0) return false;
        if (SelectedOwner(h,pid)==pid) return true;
        return (blockGame || apps.Count!=0) && Lookup(pid,foreground).Blocks(blockGame);
    }

    // Window coverage is unconditional. The checkbox controls climbing only.
    internal static bool IsMapleOwner(uint pid) => pid!=0 && Lookup(pid).Game;

    // A successful protection lookup for a background process has no work
    // category. Read only the owner now verified in front, leaving the
    // existing protection policy and its failed-lookup backoff untouched.
    internal static WorkKind FocusedWork(uint pid) =>
        cache.TryGetValue(pid,out var result) && result.Named
            ? WorkContext.Windows(FileName(pid)) : WorkKind.Unknown;

    private static CoverPolicy Lookup(uint pid,Action<WorkKind>? foreground=null)
    {
        long now=Environment.TickCount64;
        if (cache.TryGetValue(pid,out var result) && now<result.Until) return result.Policy;
        var name=FileName(pid);
        // Reuse the protection lookup on a cache miss. Do not classify
        // background apps or retain their names or work kinds.
        if (foreground!=null) foreground(WorkContext.Windows(name));
        if (cache.Count>=WindowBand.MaxHandles) cache.Clear();
        var policy=AppPolicy(name);
        cache[pid]=(now+(name.Length==0?500:2000),policy,name.Length!=0);
        return policy;
    }

    public static IReadOnlyList<WindowChoice> Candidates()
    {
        var choices=new List<WindowChoice>();
        var names=new Dictionary<uint,string>();
        foreach(var (handle,pid,r) in WindowsSource.CandidateWindows())
        {
            if(!names.TryGetValue(pid,out var name)) names[pid]=name=FileName(pid);
            choices.Add(new((long)handle,name.ToLowerInvariant(),name.Length==0 ? "앱 이름 없음" : name,
                (int)r.X,(int)r.Y,(int)r.Width,(int)r.Height,GameName(name)));
        }
        return choices;
    }
}
