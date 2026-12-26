using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private sealed class PressWindows:IActivityWindows,IHomeSeatProbe
    {
        internal CoverWindow[] Stack=[];
        internal bool Complete=true;
        public bool CompleteInventory => Complete;
        internal int Scans;
        public ActivityKey CaptureForeground()=>new(Stack[0].Id,Stack[0].Owner);
        public ActivityWindow? Probe(ActivityKey key)
        {
            foreach(var window in Stack)
                if (window.Id==key.Id && window.Owner==key.Owner)
                    return new(window,new(new Rect(-100,0,100,100),1,window.Id,window.Bounds));
            return null;
        }
        public IReadOnlyList<CoverWindow> Inventory(double now) { Scans++; return Stack; }
        public bool HomeSeatClear(Rect pixel,double now)=>HomeLayout.SeatClear(pixel,Inventory(now),Complete);
    }

    private static void CheckPressProtection()
    {
        var desk=new PressWindows();
        var point=new Point(-15.5,15.75);
        var other=new CoverWindow(1,10,new(-20,5,16,16));
        var active=other with {Id=2,Active=true};
        var game=other with {Id=3,Game=true,Ordinary=false};
        bool Clear(bool indoors=false)=>WalkWindow.PressClear(desk,null,point,indoors,1+desk.Scans);

        bool visible=Clear();
        desk.Stack=[active];
        bool blocked=!Clear();
        desk.Stack=[active with {Bounds=new(-48,0,32,22)}];
        Check(visible && blocked && Clear() && desk.Scans==3,
            "each press resamples the foreground, including its exclusive right edge on a negative display");

        var spanning=new CoverWindow(18,50,new(-100,0,85,40),Maximized:true,Monitor:new(-100,0,84,80));
        var home=HomeLayout.Covers([spanning],[]);
        Check(GameMask.Covers(home,point) && !HomeLayout.SeatClear(new(-16,15,1,1),[spanning],true) &&
            HomeLayout.SeatClear(new(-16,65,1,1),[spanning],true) && !GameMask.Covers(home,new(-16,65)) &&
            ReferenceEquals(home,HomeLayout.Covers([spanning],home)),
            "room painting and seat checks agree on the overhang without inheriting the first screen's taskbar");

        desk.Stack=[other,game];
        bool ordinary=Clear();
        desk.Stack=[game,other];
        Check(ordinary && !Clear(),"only the exposed part of a newly arrived game blocks a press");
        foreach(var cover in new[]{active,active with {Active=false,Excluded=true},
            active with {Active=false,Maximized=true,Bounds=new(-10,8,5,6),Monitor=new(-80,0,80,80)}})
        {
            desk.Stack=[other,cover];
            Check(!Clear(),"priority cover blocks a new press under an ordinary window "+cover);
        }

        desk.Stack=[other];
        bool outside=Clear(),inside=Clear(true);
        desk.Stack=[];
        bool restored=Clear(true);
        desk.Complete=false;
        Check(outside && !inside && restored && !Clear(true),
            "a miniature requires a complete, clear indoor pixel at button-down");

        desk.Complete=true;
        desk.Stack=[other];
        var plan=new ActivityPlan();
        var activity=new DesktopActivities();
        activity.Remember(desk);
        Check(activity.Choose(plan,DayMode.Video,desk,1,out _) &&
            !WalkWindow.PressClear(desk,activity,point,false,2),
            "an inactive window selected for video still protects its pixels at button-down");
        desk.Stack=[other with {Owner=11}];
        activity.Follow(plan,desk,3);
        Check(WalkWindow.PressClear(desk,activity,point,false,3),
            "a recycled handle does not inherit the selected window's input protection");
    }
}
