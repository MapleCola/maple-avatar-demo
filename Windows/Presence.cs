using System;
using System.Linq;
using System.Windows.Threading;

namespace Avatar;

// The user chooses a character from the connected list for this session.
// The walking selection remains intact until explicitly reconfigured.
internal sealed class PlayPresence : IDisposable
{
    private readonly PetGroup group;
    private readonly DispatcherTimer afterDrop = new(DispatcherPriority.Background) {
        Interval = TimeSpan.FromMilliseconds(80)
    };
    private Roster? roster;
    private int substituted = -1;
    private (int Slot, Character? Other, string Status)? pending;
    public PetSpec[] Originals { get; private set; } = [];
    public string[] Names { get; private set; } = [];
    public bool Available => roster != null;
    public int ManualIndex { get; private set; } = -1;
    public string Status { get; private set; } = "";
    public event Action? Replacing;
    public event Action? Replaced;
    public event Action? Changed;

    public PlayPresence(PetGroup group)
    {
        this.group = group;
        afterDrop.Tick += OnAfterDrop;
    }

    // Never carry a manual selection over to a new account or walking group.
    internal void Bind(Roster? source, PetSpec[] specs)
    {
        Clear();
        if (source != null && specs.All(spec => source.Members.Any(c =>
            c.Id == spec.Character?.Id && spec.Matches(new PetSpec(source.Choose(c))))))
        {
            roster = source;
            Originals = specs.ToArray();
            Names = source.Members.Select(c => $"{c.Name} · {c.World} · {c.LevelLabel}").ToArray();
        }
        Changed?.Invoke();
    }

    public bool SetManual(int index)
    {
        if (roster == null || index < -1 || index >= Names.Length) return false;
        ManualIndex = index;
        var person = index >= 0 ? roster.Members[index] : null;
        int slot = person == null ? -1 : Array.FindIndex(Originals,s => s.Character!.Id == person.Id);
        var other = slot < 0 ? null : roster.Members
            .Where(c => !Originals.Any(s => s.Character!.Id == c.Id))
            .OrderByDescending(c => c.Level).FirstOrDefault();
        string status = person == null ? "원래 선택으로 돌아왔어요." :
            slot < 0 ? $"{person.Name} 플레이 중 · 원래 선택 유지" :
            other == null ? $"{person.Name} 플레이 중 · 대신 산책할 캐릭터가 없어요." :
            $"{person.Name} 플레이 중 · 대신 {other.Name} 산책";
        pending = (slot,other,status);
        Flush();
        Changed?.Invoke();
        return true;
    }

    // Keep every walker attached throughout a drag and landing. A new manual
    // choice or cancellation supersedes the previous one before it is applied.
    private void Flush()
    {
        if (pending is not { } change) return;
        if (change.Slot != substituted &&
            (group.Space.Dragging || group.Pets.Any(p=>p.Actor.PointerDown || p.Actor.FinishingDrop)))
        {
            Status = "캐릭터를 내려놓으면 산책 목록을 바꿔요.";
            if (!afterDrop.IsEnabled) afterDrop.Start();
            return;
        }
        afterDrop.Stop();
        pending = null;
        Status = change.Status;
        if (change.Slot == substituted) return;
        Replacing?.Invoke();
        group.Substitute(change.Slot,change.Other == null ? null : new PetSpec(roster!.Choose(change.Other)));
        substituted = change.Slot;
        Replaced?.Invoke();
    }

    private void OnAfterDrop(object? sender,EventArgs args)
    {
        afterDrop.Stop();
        if (pending == null) return;
        Flush();
        if (pending == null) Changed?.Invoke();
    }

    // Account removal restores the original selection, including paused slots.
    public void Reset()
    {
        int prior = substituted;
        Clear();
        substituted = prior;
        if (prior >= 0)
        {
            pending = (-1,null,"");
            Flush();
        }
        Changed?.Invoke();
    }

    private void Clear()
    {
        afterDrop.Stop();
        pending = null;
        roster = null;
        Originals = [];
        Names = [];
        Status = "";
        ManualIndex = substituted = -1;
    }

    public void Dispose()
    {
        Clear();
        afterDrop.Tick -= OnAfterDrop;
        Changed = Replacing = Replaced = null;
    }
}
