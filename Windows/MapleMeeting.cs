using System;

namespace Avatar;

// The pair owns this single draw only from BeginGreeting to EndGreeting.
// Ordinary meetings use the existing clock. Outdoor replies share one beat
// even when the two walkers have different tempos or draw in reverse order.
internal readonly record struct MapleMeeting(DayMode Mode,int Revision,Bond Bond,int Turns,int FirstLane)
{
    internal double Beat=>Turns==1 ? 1.7 : Mode==DayMode.Boss ? 1.25 : 1.45;
    internal double Duration=>Turns==0 ? 2.05 : Turns*Beat;
}

internal sealed partial class MeetingSpace
{
    internal MapleMeeting? MeetingFor(Walker actor) =>
        At(actor.Lane)==actor && partners[actor.Lane] is {} peer ? Pair(actor,peer).Meeting : null;

    private MapleMeeting DrawMeeting(Walker a,Walker b,bool inCorner)
    {
        var mode=Plan.Mode;
        var bond=(Bond)encounters.Next(3);
        if(inCorner || mode is not (DayMode.Boss or DayMode.Hunt))
            return new(mode,Plan.Revision,bond,0,-1);
        int turns=encounters.Next(5)<(mode==DayMode.Boss ? 1 : 3) ? 3+encounters.Next(4) : 1;
        int first=encounters.Next(2)==0 ? Math.Min(a.Lane,b.Lane) : Math.Max(a.Lane,b.Lane);
        return new(mode,Plan.Revision,bond,turns,first);
    }

    private bool AllowsMeeting(Walker a,Walker b,double now,MapleMeeting? current)
    {
        if(!Plan.Automatic) return current==null && !Plan.StayOnFloor;
        if(current is {} meeting && meeting.Revision!=Plan.Revision) return false;
        if(Plan.Gathering(now,a.Lane) || Plan.Gathering(now,b.Lane) || a.GroupSeated || b.GroupSeated ||
            a.PointerDown || b.PointerDown || a.FinishingDrop || b.FinishingDrop ||
            a.AwaitingLanding || b.AwaitingLanding || a.PartialCover!=0 || b.PartialCover!=0 ||
            Plan.Protects(a.Route.Platform.Window)) return false;
        bool outdoors=Plan.Mode is DayMode.Boss or DayMode.Hunt;
        if(Plan.Target is not {Target:not 0} target || target.Frame.Width<=0 || target.Frame.Height<=0)
            return !outdoors;
        var box=target.Frame;
        // Native clipping decides body visibility. Also reject a body span
        // inside the selected window on the very first frame after it moves.
        return Outside(a) && Outside(b);
        bool Outside(Walker w)=>!Beside(w,target) || w.X+w.Route.Radius<=box.Left || w.X-w.Route.Radius>=box.Right;
    }

    private static bool Beside(Walker w,DesktopArea target)=>
        w.Route.Platform.Floor>target.Frame.Top && w.Route.Platform.Floor-w.AboveFloor<target.Frame.Bottom;

    // A pair that can meet below the window without moving into it needs
    // no extra margin. Constrain only the walker whose actual head reaches it.
    private static void BoundCentre(Walker w,DesktopArea target,double offset,ref double lower,ref double upper)
    {
        if(!Beside(w,target)) return;
        if(w.X<=target.Frame.Left) upper=Math.Min(upper,target.Frame.Left-w.Route.Radius-offset);
        else lower=Math.Max(lower,target.Frame.Right+w.Route.Radius-offset);
    }
}

internal sealed partial class Walker
{
    internal double AboveFloor {get;private set;}
    private int preparedTurn;
    private bool listening;
    internal Greeting? VisibleReaction=>listening || Reaction!=null && FindingSpace ? null : Reaction;

    private void BeginOutside(MapleMeeting meeting)
    {
        preparedTurn=-1;
        listening=meeting.FirstLane!=Lane;
        PrepareTurn(meeting,listening ? 1 : 0);
    }

    private void PrepareTurn(MapleMeeting meeting,int turn)
    {
        if(preparedTurn==turn) return;
        preparedTurn=turn;
        bool leap=CanJump && !seatedGreeting;
        var face=meeting.Bond switch
        {
            _ when leap && turn==0 && meeting.Mode==DayMode.Boss=>Greeting.Cheer,
            Bond.Rival=>turn%3==1 ? Greeting.Flustered : Greeting.Glare,
            Bond.Shy=>turn%3==0 ? Greeting.Flustered : Greeting.Smile,
            _ when leap && turn%3==2=>Greeting.Cheer,
            _=>turn%3==1 ? Greeting.Wink : Greeting.Smile
        };
        Reaction=face;
        frames.Request(face,seatedGreeting);
        if(frames.Next!=null || frames.RetryPending) schedule();
    }

    // Use the same rounded pivot and mirrored bounds as the painter. Test
    // the entire movement before swapping a quiet face for a wider action.
    private bool FitsReply(WalkTrack path,bool right,Frame? frame,double peak=0)
    {
        if(space.Plan.Target is not {} target) return false;
        var box=target.Frame;
        double center=MotionV4.Pixel(X-path.Width/2)+path.Width/2;
        double floor=Route.Platform.Floor;
        double top=MotionV4.Pixel(Math.Max(Route.Platform.Work.Top,floor-path.AnchorY-peak));
        double bottom=MotionV4.Pixel(floor-path.AnchorY);
        if(frame==null) return center+path.Width/2<=box.Left || center-path.Width/2>=box.Right ||
            top>=box.Bottom || bottom+path.Height<=box.Top;
        var ink=SpriteLayout.Pixels(frame.Body.Bounds,center,top+path.AnchorY,path.Scale,right);
        return ink.Right<box.Left || ink.Left>box.Right || ink.Top>box.Bottom || ink.Bottom+(bottom-top)<box.Top;
    }

    private bool FitsGesture(WalkTrack path,Slot[] clip)
    {
        if(!LocalLife.ThoughtReady(clip)) return false;
        foreach(var slot in clip) if(!FitsReply(path,!facing,slot.Frame)) return false;
        return true;
    }

    private Performance OutsideReply(MapleMeeting meeting,double now,WalkTrack path)
    {
        double time=Math.Clamp((now-since)/meeting.Beat,0,meeting.Turns);
        int turn=Math.Min((int)time,meeting.Turns-1);
        bool first=Lane==meeting.FirstLane;
        bool brief=meeting.Turns==1;
        bool answer=brief || first==(turn%2==0);
        double phase=time-turn;
        // In a brief encounter the partner answers a moment later. During a
        // longer exchange it can prepare its next face while listening.
        if(brief && !first) phase=(phase-.22)/.78;
        int next=brief ? (first ? 0 : 1) : answer ? turn : turn+1;
        if(brief || next<meeting.Turns) PrepareTurn(meeting,next);
        listening=!answer || phase is <.06 or >=.92;
        var pose=new Pose(MotionV4.Stand(Math.Max(0,now-since)*1000),facing,0);
        Frame? seat=seatedGreeting ? frames.Seat : null;
        if(listening) return new(X,0,pose,seat,seatedGreeting);
        if(seatedGreeting) return new(X,0,pose,frames.Current ?? seat,true);

        // Face away from the partner for a demonstration. These slots are
        // optional and already cached; no action is requested for a reply.
        if(!brief && turn%2==1 && phase is >=.25 and <.75 && CanWalk)
        {
            var clip=frames.Cached(meeting.Mode==DayMode.Boss ? 30 : 13);
            if(FitsGesture(path,clip))
            {
                int index=Math.Min(clip.Length-1,(int)((phase-.25)*2*clip.Length));
                return new(X,0,pose with {Right=!facing},clip[index].Frame,Gesture:true);
            }
        }
        bool cheer=Reaction==Greeting.Cheer;
        double progress=Math.Clamp((phase-.16)/.60,0,1);
        if(Reaction==Greeting.Flustered && phase>.45) pose=pose with {Right=!facing};
        double peak=CanJump ? (cheer ? 19 : 5)*Route.Dpi : 0;
        var image=frames.Current;
        if(!FitsReply(path,pose.Right,image,peak))
        {
            peak=0;
            if(cheer) image=frames.Slots[(int)Greeting.Smile].Frame;
            if(!FitsReply(path,pose.Right,image)) image=null;
            cheer=false;
        }
        if(cheer && (!CanJump || progress is <=0 or >=1)) image=null;
        return new(X,4*progress*(1-progress)*peak,pose,image,Gesture:cheer);
    }
}
