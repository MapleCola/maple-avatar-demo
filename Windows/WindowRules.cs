using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Avatar;

// A window handle is only useful in this session. Persist only the switches
// and the keys and names of apps explicitly chosen by the user.
internal sealed class WindowRules
{
    private sealed class Saved
    {
        public bool BlockMaple { get; set; } = true;
        public bool BehindWithoutExit { get; set; } = true;
        public Dictionary<string,string> Apps { get; set; } = new();
    }
    private readonly string? file;
    private readonly bool unreadable;
    private readonly Saved saved = new();
    private readonly Dictionary<long,WindowChoice> windows = new();
    public static WindowRules Current { get; private set; } = new(null);
    public bool BlockMaple => saved.BlockMaple;
    public bool BehindWithoutExit => saved.BehindWithoutExit;
    public IReadOnlyDictionary<string,string> Apps => saved.Apps;
    public IReadOnlyDictionary<long,WindowChoice> Windows => windows;
    public string Warning { get; private set; } = "";
    public bool Persists => file != null && Warning.Length==0;

    public static void Start(bool isolated)
    {
        Current = Load(isolated ? null : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MapleAvatar","window-exclusions-v1.json"));
    }

    internal static WindowRules Load(string? path)
    {
        var rules = new WindowRules(path);
        rules.Apply();
        return rules;
    }

    internal WindowRules(string? path)
    {
        file = path;
        if (file == null || !File.Exists(file)) return;
        try
        {
            if (new FileInfo(file).Length > 2_000_000) throw new InvalidDataException();
            var loaded = JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(file));
            if (loaded?.Apps == null || loaded.Apps.Any(a => string.IsNullOrEmpty(a.Key) || string.IsNullOrEmpty(a.Value)))
                throw new InvalidDataException();
            saved = loaded;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            unreadable = true;
            Warning = "제외 설정을 읽지 못했어요. 변경한 내용은 이번 실행에만 적용해요.";
        }
    }

    private void Apply(bool persist=false)
    {
        foreach (long id in windows.Keys.ToArray())
            if (!WindowExclusions.IsOpen(id)) windows.Remove(id);
        WindowExclusions.Apply(BlockMaple,saved.Apps.Keys,windows.Keys);
        if (!persist || unreadable || file == null) return;
        string temp = file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(saved));
            File.Move(temp,file,true);
            Warning="";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Warning="제외 설정을 저장하지 못했어요. 이번 실행에만 적용해요.";
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }

    public IReadOnlyList<WindowChoice> Refresh()
    {
        var choices = WindowExclusions.Candidates();
        foreach (var live in choices)
        {
            if (!windows.TryGetValue(live.Id,out var old)) continue;
            if (old.AppKey.Length>0 && live.AppKey.Length>0 && old.AppKey!=live.AppKey)
                windows.Remove(live.Id);
            else windows[live.Id]=live;
        }
        Apply();
        return choices;
    }

    public void SetMaple(bool on) { saved.BlockMaple=on; Apply(true); }
    public void SetBehindWithoutExit(bool on) { saved.BehindWithoutExit=on; Apply(true); }
    public void AddWindow(WindowChoice choice)
    {
        var live=WindowExclusions.Candidates().FirstOrDefault(w=>w.Id==choice.Id && w.AppKey==choice.AppKey);
        if (live.Id==0) return;
        windows[live.Id]=live;
        Apply();
    }
    public void RemoveWindow(long id) { windows.Remove(id); Apply(); }
    public void AddApp(WindowChoice choice)
    {
        if (choice.AppKey.Length==0) return;
        saved.Apps[choice.AppKey]=Label(choice);
        Apply(true);
    }
    public void RemoveApp(string key) { saved.Apps.Remove(key); Apply(true); }

    public static string Label(WindowChoice w) => w.Name.Length>0 ? w.Name :
        w.AppKey.Length>0 ? w.AppKey : "이름을 알 수 없는 앱";
}
