using System;
using System.Windows;

namespace Avatar;

// The pair owns this single draw only from BeginGreeting to EndGreeting.
// Ordinary meetings use the existing clock. Outdoor replies share one beat
// even when the two walkers have different tempos or draw in reverse order.
internal readonly record struct MapleMeeting(DayMode Mode,int Revision,Bond Bond,int Turns,int FirstLane)
{
    internal bool ShowSwing {get;init;}
    internal bool OfferGame {get;init;}=true;
    internal bool Familiar {get;init;}
    internal double Beat=>Turns==1 ? 1.7 : Mode==DayMode.Boss ? 1.25 : 1.45;
    internal double Duration=>Turns==0 ? 2.05 : Turns*Beat;
}

internal sealed partial class MeetingSpace
{
    internal MapleMeeting? MeetingFor(Walker actor) =>
        At(actor.Lane)==actor && partners[actor.Lane] is {} peer ? Pair(actor,peer).Meeting : null;

    // A temporarily missing game window need not interrupt a safe greeting.
    // Maple-specific replies, by contrast, require their live target.
    internal int MeetingRevision=>Plan.Mode==DayMode.Game ? Plan.IntentRevision:Plan.Revision;
    internal bool OwnsMeeting(MapleMeeting meeting)=>meeting.Mode==Plan.Mode && meeting.Revision==MeetingRevision;

    private MapleMeeting DrawMeeting(Walker a,Walker b,bool inCorner)
    {
        var mode=Plan.Mode;
        double now=Pair(a,b).Began;
        bool familiar=a.AnsweredRecently(b,now) && b.AnsweredRecently(a,now);
        // Play is optional. Neither a declined invitation nor a new roll
        // turns a familiar face into a rival. Only react shyly to a recent
        // surprise, and never infer a personality from a single meeting.
        bool startled=a.Thought.Recent(now).Feeling==ThoughtFeeling.Surprise ||
            b.Thought.Recent(now).Feeling==ThoughtFeeling.Surprise;
        var bond=!familiar && startled && mode==DayMode.Free && !inCorner ? Bond.Shy:Bond.Friend;
        bool playful=encounters.Next(3)==0;
        if(inCorner || mode is not (DayMode.Boss or DayMode.Hunt))
            return new(mode,MeetingRevision,bond,0,-1){OfferGame=playful,Familiar=familiar};
        int turns=encounters.Next(5)<(mode==DayMode.Boss ? 1 : 3) ? 3+encounters.Next(4) : 1;
        int first=encounters.Next(2)==0 ? Math.Min(a.Lane,b.Lane) : Math.Max(a.Lane,b.Lane);
        return new(mode,MeetingRevision,bond,turns,first)
        {
            // Choose a demonstration once for the exchange, never per frame.
            Familiar=familiar,
            OfferGame=false,
            ShowSwing=mode==DayMode.Hunt && turns>1 && !startled &&
                encounters.NextDouble()<(familiar ? .40:playful ? .29:.18)
        };
    }

    private bool AllowsMeeting(Walker a,Walker b,double now,MapleMeeting? current)
    {
        if(!Plan.Automatic) return current==null && !Plan.StayOnFloor;
        if(current is {} meeting && !OwnsMeeting(meeting)) return false;
        if(Plan.Gathering(now,a.Lane) || Plan.Gathering(now,b.Lane) || a.GroupSeated || b.GroupSeated ||
            a.PointerDown || b.PointerDown || a.FinishingDrop || b.FinishingDrop ||
            a.AwaitingLanding || b.AwaitingLanding ||
            Plan.Protects(a.Route.Platform.Window)) return false;
        bool outdoors=Plan.Mode is DayMode.Boss or DayMode.Hunt;
        if((outdoors || Plan.Mode==DayMode.Game) && (!a.ClearOfFront || !b.ClearOfFront))return false;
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
        var face=turn%2==1 ? Greeting.Wink:Greeting.Smile;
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
        var ink=frame==null ? new Rect(center-path.Width/2,top,path.Width,path.Height)
            : SpriteLayout.Pixels(frame.Body.Bounds,center,top+path.AnchorY,path.Scale,right);
        bool Clear(Rect wall)=>ink.Right<wall.Left || ink.Left>wall.Right ||
            ink.Top>wall.Bottom || ink.Bottom+(bottom-top)<wall.Top;
        return Clear(box) && (gameFront is not {} front || front==box || Clear(front));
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
        var peer=space.Other(this);
        if(peer is not {VisibleOnPath:true} || !VisibleOnPath)
        {
            listening=true;
            return new(X,0,pose,seat,seatedGreeting);
        }
        // Start a quiet answer while the first face is still visible. Once
        // begun, keep that same wink through the pause between the beats.
        // A missed cue or a planned demonstration never starts it early.
        bool continuing=shownTurn==1;
        if(listening && !brief && !first && next==1 && meeting.Mode==DayMode.Hunt &&
           !meeting.ShowSwing && time>=.76 && (turn==0 || phase<.06) &&
           (continuing || (.92-time)*meeting.Beat>=.10 && peer.VisibleReaction==Greeting.Smile &&
                peer.shownTurn==0 && now-since-peer.shownAt>=.06) &&
           SawCue(peer,next) && frames.CurrentGreeting is {Expression:1 or 2} early &&
           FitsReply(path,facing,early))
        {
            listening=false;
            showingTurn=next;
            return new(X,0,pose,early,seatedGreeting);
        }
        if(listening) return new(X,0,pose,seat,seatedGreeting);
        if(seatedGreeting) return new(X,0,pose,frames.CurrentGreeting ?? seat,true);

        if(meeting.Mode==DayMode.Boss)
        {
            var face=frames.CurrentGreeting;
            return new(X,0,pose,FitsReply(path,facing,face) ? face:null);
        }
        if(!brief && turn is 2 or 3 && FriendGesture(meeting,turn,phase,path) is {} signReply)
        {
            MarkReply(signReply);
            return signReply;
        }

        // Face away from the partner for a demonstration. These slots are
        // optional and already cached; no action is requested for a reply.
        if(meeting.ShowSwing && turn==1 && phase is >=.25 and <.75 && CanWalk &&
           SawCue(peer,turn) && Life.Needs.Fatigue<.7 &&
           (DisplayAllowed(false) || signTurn==turn && signStart==since && shownSign))
        {
            var clip=frames.Cached(13);
            if(FitsSwing(path,clip))
            {
                int index=Math.Min(clip.Length-1,(int)((phase-.25)*2*clip.Length));
                ShownSwing(turn);
                listening=true;
                return new(X,0,pose with {Right=!facing},clip[index].Frame,Gesture:true);
            }
        }
        var image=frames.CurrentGreeting;
        if(!FitsReply(path,pose.Right,image))image=null;
        listening=image is not {Walkable:true,Expression:1 or 2};
        if(!listening && !brief && !shownSign)
        {
            // Confirm the two quiet faces after layout. An occluded or
            // discarded opener cannot prompt the other character to wink.
            if(!meeting.ShowSwing && turn<2)showingTurn=turn;
            else MarkCue(turn);
        }
        return new(X,0,pose,image);
    }
}
