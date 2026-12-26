using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Exercise the actual Windows binder with a synthetic inventory, including
    // in the cross-platform test runner. No access to live windows is needed.
    private static class TargetBindingChecks
    {
        private sealed class Source:IActivityWindows
        {
            public CoverWindow[] Rows=[];
            public ActivityKey Front;
            public int Scans,Probes;
            public bool CompleteInventory {get; set;}=true;
            public long LastObservation {get;set;}
            public ActivityKey CaptureForeground()=>Front;
            public IReadOnlyList<CoverWindow> Inventory(double now) {Scans++;return Rows;}
            public ActivityWindow? Probe(ActivityKey key)
            {
                Probes++;
                foreach(var row in Rows)
                    if(row.Id==key.Id)
                        return new(row,new(new Rect(-900,0,1800,900),1,row.Id,row.Bounds));
                return null;
            }
        }

        internal static void Run()
        {
            var a=new CoverWindow(4,40,new(-380,40,700,620),Game:true);
            var b=a with {Id=8,Bounds=new(120,60,600,520)};
            var desk=new Source {Rows=[a,b],Front=new(a.Id,a.Owner)};
            var plan=new ActivityPlan();
            var group=new DesktopActivities();
            group.Remember(desk);
            desk.Rows=[b,a];
            Check(group.Choose(plan,DayMode.Boss,desk,1,out _) && plan.Target?.Target==a.Id,
                "the Maple window chosen before opening the menu wins over a newly raised sibling");
            desk.Front=new(b.Id,b.Owner);
            group.Remember(desk);
            Check(group.Choose(plan,DayMode.Hunt,desk,2,out _) && plan.Target?.Target==a.Id,
                "switching from boss to hunt never follows the newly focused game");
            desk.Rows=[b];
            group.Follow(plan,desk,3);
            int intent=plan.IntentRevision;
            Check(!group.Choose(plan,DayMode.Boss,desk,4,out var msg) && msg.Length>0 &&
                plan.Mode==DayMode.Hunt && plan.Target==null && plan.IntentRevision==intent,
                "a switch waits for the missing game without adopting a single sibling");
            desk.Rows=[b,a];
            group.Follow(plan,desk,5);
            Check(plan.Target?.Target==a.Id && plan.IntentRevision==intent,
                "restoring the same owner resumes the original mode");

            group.Choose(plan,DayMode.Free,desk,6,out _);
            desk.Front=new(a.Id,a.Owner);
            group.Remember(desk);
            desk.Rows=[b];
            Check(!group.Choose(plan,DayMode.Boss,desk,7,out _) && plan.Mode==DayMode.Free,
                "if the selected Maple window disappears while choosing, do not silently pick another");
            desk.Front=default;
            group.Remember(desk);
            desk.CompleteInventory=false;
            Check(!group.Choose(plan,DayMode.Hunt,desk,8,out _),
                "one visible game in a truncated inventory is not proof of a unique game");
            desk.CompleteInventory=true;
            desk.Rows=[a,b];
            Check(!group.Choose(plan,DayMode.Hunt,desk,9,out _),
                "two games without an explicit focus require a selection");
            desk.Rows=[a];
            Check(group.Choose(plan,DayMode.Hunt,desk,10,out _) && plan.Target?.Target==a.Id,
                "a single unambiguous game remains usable from a different foreground app");

            foreach(var mode in new[]{DayMode.Game,DayMode.Video,DayMode.Boss,DayMode.Hunt})
            {
                group.Choose(plan,DayMode.Free,desk,11,out _);
                desk.Front=new(a.Id,a.Owner);
                desk.Rows=[a];
                group.Remember(desk);
                Check(group.Choose(plan,mode,desk,12,out _) && plan.Target?.Target==a.Id,mode+" selected");
                intent=plan.IntentRevision;
                int revision=plan.Revision,probes=desk.Probes,scans=desk.Scans;
                desk.Rows=[b];
                for(int i=0;i<6;i++)group.Follow(plan,desk,13);
                desk.Rows=[a with {Owner=0}];
                group.Follow(plan,desk,14);
                desk.Rows=[a];
                group.Follow(plan,desk,15);
                Check(plan.IntentRevision==intent && plan.Revision==revision+2 && plan.Target?.Target==a.Id &&
                    desk.Probes==probes+3 && desk.Scans==scans,mode+" gap and unknown owner share one probe per tick");
                desk.Rows=[];
                group.Follow(plan,desk,16);
                var replacement=a with {Owner=400,Active=true};
                desk.Rows=[replacement];
                group.Follow(plan,desk,17);
                Check(plan.IntentRevision==intent+1 && plan.Target==null && plan.Mode==mode &&
                    group.WithTarget(desk.Rows,17)[0]==replacement,mode+" owner reuse while absent ends only the pin");
                desk.Rows=[a];
                group.Follow(plan,desk,18);
                Check(plan.Target==null && plan.IntentRevision==intent+1 &&
                    ReferenceEquals(group.WithTarget(desk.Rows,18),desk.Rows),
                    mode+" a recycled ID cannot reattach even if the first owner returns");
            }
            desk.Rows=[a with {Observed=100}];
            desk.LastObservation=100;
            group.Remember(new(a.Id,a.Owner),desk.Rows);
            int chosen=0;
            void Changed(ActivityPlan p) {if(ReferenceEquals(p,plan))chosen++;}
            DesktopActivities.Chosen+=Changed;
            try
            {
                group.Choose(plan,DayMode.Game,desk,19,out _);
                var moved=a with {Bounds=b.Bounds,Observed=101,Active=true};
                Check(group.WithTarget([moved],20)[0]==(moved with {Excluded=true}) &&
                    group.WithTarget([moved with {Observed=99}],20)[0].Bounds==a.Bounds,
                    "two snapshots on one tick choose the newest bounds without losing foreground protection");
                var other=moved with {Owner=300};
                Check(group.WithTarget([other],21)[0]==other && plan.Target==null,
                    "newer inventory can retire a probe without changing the replacement's own protection");
                group.Remember(default,[]);
                Check(!group.Choose(plan,DayMode.Video,desk,22,out _) && chosen==1,
                    "only successful selections dismiss sibling menus");
                group.Choose(plan,DayMode.Free,desk,23,out _);
                group.Remember(new(a.Id,a.Owner),desk.Rows);
                group.WithTarget([other],24);
                Check(!group.Choose(plan,DayMode.Video,desk,25,out _) &&
                    !group.Choose(plan,DayMode.Hunt,desk,26,out _) && plan.Mode==DayMode.Free,
                    "a different owner seen before selection disqualifies the menu candidate without a pin");
                group.Remember(new(a.Id,a.Owner),desk.Rows);
                group.WithTarget([other with {Observed=99}],27);
                Check(group.Choose(plan,DayMode.Boss,desk,28,out _) && plan.Target?.Target==a.Id,
                    "older cached inventories do not poison a freshly captured menu candidate");
            }
            finally {DesktopActivities.Chosen-=Changed;}
#if PET_MAC
            Packet();
#endif
        }

#if PET_MAC
        private static void Packet()
        {
            var plan=new ActivityPlan();
            int Send(int id,double command,DayMode mode=DayMode.Game)
            {
                double[] d=[(int)mode,1,1,5,id,30,30,400,250,0,0,1200,800,1,command];
                return Mac.SetDay(plan,command==-1 ? d.AsSpan(0,14) : d);
            }
            Check(Send(7,1)==1 && plan.Target?.Target==7,"Mac 44 accepts explicit selection");
            int ticket=plan.IntentRevision;
            Check(Send(0,0)==1 && plan.Target==null && Send(7,0)==1 &&
                plan.Target?.Target==7 && ticket==plan.IntentRevision,
                "Mac 44 keeps intent across missing geometry and same-window recovery");
            Check(Send(0,0)==1 && Send(0,2)==1 && plan.Mode==DayMode.Game &&
                plan.Target==null && ticket+1==plan.IntentRevision,
                "Mac 44 retires an absent window once on confirmed owner change");
            Check(Send(0,2)==1 && ticket+1==plan.IntentRevision && Send(7,1)==1 &&
                ticket+2==plan.IntentRevision,"Mac 44 supports explicit reselection after retirement");
            Check(Send(8,2)==-1 && Send(0,2,DayMode.Video)==-1 && Send(8,3)==-1 &&
                Send(0,1)==-1 && Send(8,1.5)==-1 && plan.Target?.Target==7 && ticket+2==plan.IntentRevision,
                "Mac 44 rejects incompatible retirement, empty selection and invalid event codes without changes");
            Check(Send(0,-1)==1 && Send(7,-1)==1 && ticket+2==plan.IntentRevision &&
                Send(0,-1)==1 && Send(8,-1)==1 && ticket+3==plan.IntentRevision,
                "legacy Mac packets resume only the same window across a gap");
        }
#endif
    }
}
