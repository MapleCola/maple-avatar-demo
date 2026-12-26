using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Avatar;

// FramesPerSecond is retained for an older app reading this same file.
// The current player uses only the shared MotionFps.
[method: System.Text.Json.Serialization.JsonConstructor]
internal readonly record struct WalkOptions(bool HighJump, int FramesPerSecond = Stride.DefaultFps,
    Intensity Walking = Intensity.Auto, Intensity Jumping = Intensity.Auto, Intensity Lifestyle = Intensity.Auto,
    Intensity? Climbing = null)
{
    // Profiles written before the split used Jumping for both activities.
    [JsonIgnore] public Intensity RailLevel => Climbing ?? Jumping;
    public static WalkOptions Default => new(true);
    public WalkOptions Validated() => this with { Walking=Activity.Valid(Walking), Jumping=Activity.Valid(Jumping), Lifestyle=Activity.Valid(Lifestyle),
        Climbing=Climbing is {} c ? Activity.Valid(c) : null };
}

internal enum Temper { Lively, Calm, Steady }
internal enum Bond { Friend, Rival, Shy }

internal static class SocialText
{
    public static readonly string[] Traits = ["활발", "조용", "느긋"];
    public static readonly string[] Ranges = ["바로 옆", "가까이 · 기본", "조금 멀리"];
    public static readonly string[] Bonds = ["친함", "라이벌", "어색함"];
}

// Profiles use opaque lookup hashes. Tray alerts are a local, app-wide preference.
// Tests and non-interactive verification use in-memory preferences unless given a scratch path.
internal sealed class Preferences
{
    private sealed class Data
    {
        [System.Text.Json.Serialization.JsonConverter(typeof(TempoJson))]
        public int MotionFps { get; set; }=MotionTempo.Default;
        // These fields were added after the per-character tables. A bad
        // optional value must not invalidate an otherwise usable profile.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public JsonElement SpeedPercent { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public JsonElement SizePercent { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public JsonElement HomePercent { get; set; }
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public JsonElement UseFaceEmotes { get; set; }
        // Only an explicit JSON true opts in. An absent or malformed switch
        // must leave both a legacy profile and the manual updater usable.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public JsonElement AutoUpdate { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool SkipTrayNotice { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool RememberNewKey { get; set; }
        public string Salt { get; set; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        public Dictionary<string, Temper> Traits { get; set; } = new();
        public Dictionary<string, WalkOptions> Options { get; set; } = new();
        public Dictionary<string, int> Sizes { get; set; } = new();
        public Dictionary<string, int> Speeds { get; set; } = new();
        public Dictionary<string, Bond> Pairs { get; set; } = new();
        public Dictionary<string, NoticeRange> Ranges { get; set; } = new();
        [JsonIgnore] public Dictionary<string,FavoritePlace> Places { get; } = new();
        // A corrupt optional habit must not invalidate the user's other preferences.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
        public JsonElement Refuges
        {
            get
            {
                var learned=Places.Where(p=>p.Value.Learned).ToDictionary(p=>p.Key,p=>p.Value.Snapshot);
                return learned.Count==0 ? default : JsonSerializer.SerializeToElement(learned);
            }
            set
            {
                if(value.ValueKind!=JsonValueKind.Object) return;
                foreach(var item in value.EnumerateObject())
                {
                    try
                    {
                        string id=item.Name;
                        if(Valid(id) && item.Value.ValueKind==JsonValueKind.String &&
                            FavoritePlace.Restore(item.Value.GetString()) is {} place) Places[id]=place;
                    }
                    // An isolated UTF-16 surrogate can survive JSON parsing but fail on string access.
                    catch(InvalidOperationException) { }
                }
            }
        }
    }

    private readonly string? file;
    // Only a fresh profile opts in by default. Old profiles lack the property.
    private readonly Data data = new() { RememberNewKey = true };
    private bool dirty, readError;
    public bool Saved => !readError && !dirty;
    public static Preferences Local() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MapleAvatar", "social-v1.json"));

    public Preferences(string? path = null)
    {
        file = path;
        if (path == null || !File.Exists(path)) return;
        try
        {
            if (new FileInfo(path).Length > 2_000_000) throw new InvalidDataException();
            var loaded = JsonSerializer.Deserialize<Data>(File.ReadAllBytes(path));
            if (loaded?.Salt is not { Length: 32 } || !loaded.Salt.All(char.IsAsciiHexDigit) ||
                loaded.Traits == null || loaded.Pairs == null || loaded.Speeds == null ||
                loaded.Options == null || !loaded.Options.All(p => Valid(p.Key) && Stride.ValidFps(p.Value.FramesPerSecond)) ||
                loaded.Sizes == null || !loaded.Sizes.All(p => Valid(p.Key) && WalkTrack.ValidSize(p.Value)) ||
                !loaded.Speeds.All(p => Valid(p.Key) && MotionV4.ValidSpeed(p.Value)) ||
                !loaded.Traits.All(p => Valid(p.Key) && Enum.IsDefined(p.Value)) ||
                loaded.Ranges == null || !loaded.Ranges.All(p => Valid(p.Key) && Enum.IsDefined(p.Value)) ||
                !loaded.Pairs.All(p => Valid(p.Key) && Enum.IsDefined(p.Value))) throw new InvalidDataException();
            data = loaded;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            // A damaged file cannot identify the previous pairs. Preserve it for recovery.
            readError = true;
        }
    }

    private static bool Valid(string key) => key.Length == 64 && key.All(char.IsAsciiHexDigit);
    private string Hash(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data.Salt + "/" + input)));
    internal string Identity(PetSpec spec) => Hash(spec.Character is { } c ? "live/" + c.Id : Sample.Identity(spec.SampleIndex));
    internal FavoritePlace Refuge(string id)
    {
        if(!Valid(id)) throw new ArgumentException(nameof(id));
        if(!data.Places.TryGetValue(id,out var place)) data.Places[id]=place=new();
        return place;
    }
    internal void SaveRefuge(FavoritePlace place)
    {
        if(!place.Changed) return;
        dirty=true;
        Save();
    }
    private string Pair(string a, string b) => Hash("pair/" + (string.CompareOrdinal(a, b) < 0 ? a + b : b + a));

    public Temper Personality(string id)
    {
        if (data.Traits.TryGetValue(id, out var trait)) return trait;
        dirty = true;
        return data.Traits[id] = (Temper)Random.Shared.Next(3);
    }

    public Bond StoredRelation(string a,string b) =>
        data.Pairs.GetValueOrDefault(Pair(a,b),Bond.Friend);

    public Bond Relation(string a, string b)
    {
        string key = Pair(a, b);
        if (data.Pairs.TryGetValue(key, out var bond)) return bond;
        dirty = true;
        return data.Pairs[key] = (Bond)Random.Shared.Next(3);
    }

    public NoticeRange Distance(string a, string b) =>
        data.Ranges.GetValueOrDefault(Pair(a,b), NoticeRange.Normal);
    public void Distance(string a, string b, NoticeRange range)
    {
        if (!Enum.IsDefined(range)) throw new ArgumentOutOfRangeException(nameof(range));
        data.Ranges[Pair(a,b)] = range;
        dirty = true;
    }

    public void Assign(string id, Temper trait)
    {
        if (!Enum.IsDefined(trait)) throw new ArgumentException();
        data.Traits[id] = trait;
        dirty = true;
    }

    public void Assign(string a, string b, Bond bond)
    {
        if (!Enum.IsDefined(bond)) throw new ArgumentException();
        data.Pairs[Pair(a,b)] = bond;
        dirty = true;
    }

    public bool RememberNewKey => !readError && data.RememberNewKey;

    public void SetRememberNewKey(bool enabled)
    {
        if (readError || enabled == RememberNewKey && Saved) return;
        data.RememberNewKey = enabled;
        dirty = true;
        Save();
    }

    public bool ShowTrayNotice => !data.SkipTrayNotice;

    public bool AutoUpdate => data.AutoUpdate.ValueKind == JsonValueKind.True;

    public void SetAutoUpdate(bool enabled)
    {
        if (readError || enabled == AutoUpdate && Saved) return;
        data.AutoUpdate = enabled ? JsonSerializer.SerializeToElement(true) : default;
        dirty = true;
        Save();
    }

    public void SetTrayNotice(bool enabled)
    {
        if (enabled == ShowTrayNotice && Saved) return;
        data.SkipTrayNotice = !enabled;
        dirty = true;
        Save();
    }

    public int MotionFps
    {
        get=>data.MotionFps;
        set {
            if(!MotionTempo.Valid(value))throw new ArgumentOutOfRangeException(nameof(value));
            if(value==data.MotionFps)return;
            data.MotionFps=value;
            dirty=true;
        }
    }

    // Migrate each dimension independently. Only recorded values participate,
    // never the current selection, roster order, or a newly created sample.
    internal const int DefaultSizePercent=80;
    private static int Percent(JsonElement saved,Func<int,bool> valid,Dictionary<string,int>? legacy=null,int fallback=100)
    {
        if (saved.ValueKind==JsonValueKind.Number && saved.TryGetInt32(out int value) && valid(value)) return value;
        if (saved.ValueKind!=JsonValueKind.Undefined || legacy is not {Count:>0}) return fallback;
        int common=legacy.Values.First();
        return legacy.Values.All(v=>v==common) ? common : fallback;
    }
    public int SpeedPercent => Percent(data.SpeedPercent,MotionV4.ValidSpeed,data.Speeds);
    public int SizePercent => Percent(data.SizePercent,WalkTrack.ValidSize,data.Sizes,DefaultSizePercent);
    public int HomePercent => Percent(data.HomePercent,HomeRoom.ValidPercent);
    // Keep an explicit device-emoji choice. Before a choice has been made,
    // try the user's own cached face first. Hand signs remain device glyphs.
    public bool UseFaceEmotes => data.UseFaceEmotes.ValueKind is JsonValueKind.True or JsonValueKind.Undefined;
    internal bool HasGlobalAppearance => data.SpeedPercent.ValueKind!=JsonValueKind.Undefined;

    internal void SetGlobalAppearance(int speed,int size,int homePercent,bool useFaceEmotes)
    {
        if (!MotionV4.ValidSpeed(speed)) throw new ArgumentOutOfRangeException(nameof(speed));
        if (!WalkTrack.ValidSize(size)) throw new ArgumentOutOfRangeException(nameof(size));
        if (!HomeRoom.ValidPercent(homePercent)) throw new ArgumentOutOfRangeException(nameof(homePercent));
        if (HasGlobalAppearance && speed==SpeedPercent && size==SizePercent &&
            homePercent==HomePercent && useFaceEmotes==UseFaceEmotes) return;
        data.SpeedPercent=JsonSerializer.SerializeToElement(speed);
        data.SizePercent=JsonSerializer.SerializeToElement(size);
        data.HomePercent=JsonSerializer.SerializeToElement(homePercent);
        data.UseFaceEmotes=JsonSerializer.SerializeToElement(useFaceEmotes);
        dirty=true;
    }

    public WalkOptions Options(string id) => data.Options.GetValueOrDefault(id, WalkOptions.Default);
    public void Options(string id, WalkOptions options)
    {
        if (!Valid(id) || !Stride.ValidFps(options.FramesPerSecond)) throw new ArgumentException();
        data.Options[id] = options.Validated();
        dirty = true;
    }

    public int Size(string id) => data.Sizes.GetValueOrDefault(id, 100);
    public void Size(string id, int percent)
    {
        if (!Valid(id) || !WalkTrack.ValidSize(percent)) throw new ArgumentOutOfRangeException(nameof(percent));
        data.Sizes[id] = percent;
        dirty = true;
    }

    public int Speed(string id) => data.Speeds.GetValueOrDefault(id, 100);

    public void Speed(string id, int percent)
    {
        if (!Valid(id) || !MotionV4.ValidSpeed(percent)) throw new ArgumentOutOfRangeException(nameof(percent));
        data.Speeds[id] = percent;
        dirty = true;
    }

    public void Save()
    {
        if (!dirty || readError) return;
        if (file == null)
        {
            foreach(var place in data.Places.Values) place.Changed=false;
            dirty = false;
            return;
        }
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(data));
            File.Move(temp, file, true);
            foreach(var place in data.Places.Values) place.Changed=false;
            dirty = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
        }
    }
}
