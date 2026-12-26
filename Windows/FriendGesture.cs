using System;

namespace Avatar;

internal sealed partial class Walker
{
    private enum Sign { None, Smile, Duck, Repeat, Swing, Hop }
    // The short sweeps and low lunges have a clear direction without a
    // weapon. A12/24/25 need a surface, A30–32 need a visible ranged cue.
    private static ReadOnlySpan<int> SmallDisplays=>[13,14,15,18,21,22,27,28];
    private static ReadOnlySpan<int> BigDisplays=>[16,17,19,20,23,26,29];
    private double smallAt=double.NegativeInfinity, bigAt=double.NegativeInfinity;
    private double cueStart=double.NegativeInfinity;
    private int cueTurn=-1;
    private Sign sign, lastSign;
    private int signTurn=-1;
    private double signStart, signDuration, signHeight;
    private double ledAt=double.NegativeInfinity;
    private bool shownSign, thirdTap;
    private Frame? signPicture;
    private Slot[]? signClip;

#if PET_QA || PARTNER_TESTS
    private double signAt=double.NegativeInfinity;
    internal bool ShowingFriendGesture=>shownSign && signAt==lastNow;
#endif

    private void MarkCue(int turn)
    {
        if(space.Other(this) is not {VisibleOnPath:true} other || !VisibleOnPath)return;
        cueStart=since;
        cueTurn=turn;
        RememberExchange(other,Math.Max(since,lastNow));
    }

    private bool SawCue(Walker other,int turn)=>turn>0 && other.cueStart==since &&
        other.cueTurn==turn-1 && other.AnsweredRecently(this,Math.Max(since,lastNow));

    private void ShownSign(bool big=false)
    {
        if(!shownSign)
        {
            ledAt=signTurn is 0 or 2 ? lastNow:double.NegativeInfinity;
            MarkCue(signTurn);
            if(sign==Sign.Swing)
            {
                double now=Math.Max(since,lastNow);
                if(big)bigAt=now;else smallAt=now;
            }
        }
        shownSign=true;
        lastSign=sign;
#if PET_QA || PARTNER_TESTS
        // The fixed A13 greeting is already identified by its own beat.
        // Reserve the extra-gesture bit for the freely chosen reply.
        if(sign!=Sign.Swing || signClip!=null)signAt=lastNow;
#endif
    }

    // The opening demonstration sometimes comes from the outdoor greeting.
    // Only a frame that actually played can prompt the next speaker.
    private void ShownSwing(int turn)
    {
        if(signTurn==turn && signStart==since && shownSign)return;
        EndFriendGesture();
        signTurn=turn;
        signStart=since;
        sign=Sign.Swing;
        ShownSign();
    }

    private void EndFriendGesture(bool reset=false)
    {
        signPicture?.ReleaseImage();
        if(signClip!=null)foreach(var slot in signClip)slot.Frame?.ReleaseImage();
        signPicture=null;
        signClip=null;
        sign=Sign.None;
        signTurn=-1;
        shownSign=false;
        if(reset)
        {
            recentPeer=null;
            smallAt=bigAt=cueStart=double.NegativeInfinity;
        }
    }

    // Test every pose at its real, rounded pivot before playing a clip. An
    // ordinary greeting has no target. A jump also needs room at the apex.
    private bool FitsSign(WalkTrack path,Frame picture,bool right,double peak=0)
    {
        double center=MotionV4.Pixel(X-path.Width/2)+path.Width/2;
        double floor=MotionV4.Pixel(Route.Platform.Floor-path.AnchorY)+path.AnchorY;
        var ink=SpriteLayout.Pixels(picture.Bounds,center,floor,path.Scale,right);
        var work=Route.Platform.Work;
        if(ink.Left<work.Left || ink.Right>work.Right || ink.Top-peak<work.Top ||
           peak>0 && floor-path.AnchorY-peak<work.Top)return false;
        return space.Plan.Target==null || FitsReply(path,right,picture,peak);
    }

    private bool DisplayAllowed(bool big)
    {
        double now=Math.Max(since,lastNow);
        return now-(big ? bigAt:smallAt)>105 && now-(big ? smallAt:bigAt)>=20;
    }

    private bool FitsSwing(WalkTrack path,Slot[] clip)
    {
        if(!LocalLife.ThoughtReady(clip) || !VisibleOnPath || !CanWalk ||
           options.Lifestyle==Intensity.Off || space.Other(this) is not {VisibleOnPath:true} other ||
           other.seatedGreeting || !Route.Aligned(other.Route) || (other.X>X)!=facing ||
           Math.Abs(X-other.X)<MeetingSpace.Threshold(this,other)-.001)return false;
        double pad=(BigDisplays.Contains(clip[0].Motion.Id) ? 16:4)*Route.Dpi;
        double center=MotionV4.Pixel(X-path.Width/2)+path.Width/2;
        double floor=MotionV4.Pixel(Route.Platform.Floor-path.AnchorY)+path.AnchorY;
        var work=Route.Platform.Work;
        foreach(var slot in clip)
        {
            if(slot.Fallback || slot.Frame is not {Expression:0} picture || !FitsSign(path,picture,!facing))return false;
            var ink=SpriteLayout.Pixels(picture.Bounds,center,floor,path.Scale,!facing);
            double left=ink.Left-pad,right=ink.Right+pad,top=ink.Top-pad;
            if(left<work.Left || right>work.Right || top<work.Top)return false;
            bool Touches(System.Windows.Rect box)=>left<box.Right && right>box.Left &&
                top<box.Bottom && ink.Bottom>box.Top;
            if(space.Plan.Target is {} target && Touches(target.Frame) ||
               gameFront is {} front && Touches(front))return false;
            foreach(var peer in new Passage.Neighbours(this))
                if(peer.VisibleOnPath && Route.Aligned(peer.Route) &&
                   left<peer.X+peer.Route.Radius && right>peer.X-peer.Route.Radius)return false;
        }
        return true;
    }

    private Slot[]? DisplayClip(WalkTrack path,Random rng,bool big)
    {
        Slot[]? selected=null;
        int count=0;
        if(!DisplayAllowed(big))return null;
        foreach(int id in big ? BigDisplays:SmallDisplays)
        {
            var clip=frames.Cached(id);
            if(FitsSwing(path,clip) && rng.Next(++count)==0)selected=clip;
        }
        return selected;
    }

    // At the start of an exchange only, check the last opening that
    // another pair actually showed nearby. Never schedule a group turn.
    private Sign RecentOpening(Walker partner,double now)
    {
        double latest=now-18;
        var seen=Sign.None;
        foreach(var peer in new Passage.Neighbours(this))
        {
            if(peer==partner || peer.ledAt<=latest || peer.ledAt>now ||
               !peer.VisibleOnPath || !Route.Aligned(peer.Route))continue;
            latest=peer.ledAt;
            seen=peer.lastSign;
        }
        return seen;
    }

    // One draw per speaking turn. Read only this pet's existing slots,
    // including jump expressions that a previous drag may have prepared.
    private void ChooseSign(MapleMeeting meeting,int turn,WalkTrack path,Walker other)
    {
        EndFriendGesture();
        signStart=since;
        signTurn=turn;
        // A greeting is a small hop measured in source units, just like
        // the travel arc. Keep its clearance, duration and apex together.
        signHeight=24*path.TravelScale;
        var rng=random ?? Random.Shared;
        bool saw=SawCue(other,turn);
        var previous=saw && other.signTurn==turn-1 && other.signStart==since && other.shownSign ? other.sign:Sign.None;
        var smile=frames.Slots[(int)Greeting.Smile];
        var prone=frames.Cached(4)[0];
        var jump=frames.Cached(6)[0];
        var happy=Faces.Slots[1];
        var cheer=frames.Slots[(int)Greeting.Cheer];

        bool Ready(Slot slot,int art,int face)
        {
            if(slot is not {Fallback:false,Frame:{Walkable:true} f} || f.Art!=art || f.Expression!=face)
                return false;
            // A drag face may have been decoded independently of the gallery.
            // Even a correctly labelled slot can contain a neutral fallback.
            if(face!=0)
            {
                if(f.Fingerprint==jump.Frame?.Fingerprint || f.Fingerprint==frames.Seat?.Fingerprint)return false;
                foreach(var stand in frames.Cached(0))
                    if(f.Fingerprint==stand.Frame?.Fingerprint)return false;
            }
            return FitsSign(path,f,facing,art==6 ? signHeight:0);
        }

        var nearby=turn is 0 or 2 ? RecentOpening(other,lastNow):Sign.None;
        double total=0;
        void Offer(Sign kind,Frame? image,double weight)
        {
            if(lastSign==kind)weight*=.09;
            else if(nearby==kind)weight*=.28;
            total+=weight;
            if(rng.NextDouble()*total<weight){sign=kind;signPicture=image;}
        }

        if(Ready(smile,0,2))Offer(Sign.Smile,smile.Frame,previous is Sign.Repeat or Sign.Hop ? 4:1);
        if(Ready(prone,4,0))
        {
            Offer(Sign.Duck,prone.Frame,previous==Sign.Swing ? 3:1);
            Offer(Sign.Repeat,prone.Frame,previous==Sign.Duck ? 2.6:.95);
        }
        if(CanJump)
        {
            // The same expression stays on screen from launch to landing.
            var air=Ready(happy,6,2) ? happy : Ready(cheer,6,9) ? cheer : Ready(jump,6,0) ? jump:null;
            if(air!=null)Offer(Sign.Hop,air.Frame,previous==Sign.Hop ? 2.2:1.3);
        }
        // A demonstration is a reply to a visible invitation, never to a
        // duck, a missed turn or another swing. A loss in the hand game has
        // its own reaction. A harmless trick is not a reason to cry.
        if(saw && (previous is Sign.Smile or Sign.Hop) && Life.Needs.Fatigue<.7)
        {
            bool big=meeting.Familiar && previous==Sign.Hop && rng.NextDouble()<.28;
            var attack=(big ? DisplayClip(path,rng,true):null) ?? DisplayClip(path,rng,false);
            if(attack!=null)
            {
                Offer(Sign.Swing,null,meeting.Familiar ? 1.45:1);
                if(sign==Sign.Swing)signClip=attack;
            }
        }
        if(sign==Sign.Hop && signPicture!=jump.Frame && Ready(jump,6,0) && rng.NextDouble()<.38)
            signPicture=jump.Frame;
        thirdTap=sign==Sign.Repeat && rng.Next(2)==0;
        double scale=Math.Clamp(Tempo.Scale,.78,1.4);
        signDuration=Math.Min(.78,(sign switch {
            Sign.Swing=>.17*signClip!.Length/scale,
            Sign.Duck=>.70/scale,
            Sign.Repeat=>(thirdTap ? 1.04:.86)/scale,
            Sign.Hop=>MotionV4.FlightSeconds(signHeight,path.TravelScale),
            Sign.Smile=>Math.Clamp((.92+.38*rng.NextDouble())/scale,.81,1.45),
            _=>1.12/scale
        })/meeting.Beat);
    }

    private Performance? FriendGesture(MapleMeeting meeting,int turn,double phase,WalkTrack path)
    {
        if(!space.Plan.Automatic || meeting.Mode is not (DayMode.Free or DayMode.Game or DayMode.Hunt) ||
           seatedGreeting || !CanWalk || !VisibleOnPath || options.Lifestyle==Intensity.Off ||
           !space.IsReacting(this) || space.Other(this) is not {VisibleOnPath:true} peer)return null;
        if(signTurn!=turn || signStart!=since)ChooseSign(meeting,turn,path,peer);
        if(sign==Sign.None)return null;
        var pose=new Pose(MotionV4.Stand(phase*meeting.Beat*1000),facing,0);
        var stand=new Performance(X,0,pose,null);
        double u=(phase-.5)/signDuration+.5;
        if(u is <0 or >=1)return stand;
        if(sign==Sign.Repeat && (thirdTap ? u is >=.24 and <.39 or >=.63 and <.77 :
            u is >=.31 and <.46))return stand;
        if(sign==Sign.Swing)
        {
            if(!FitsSwing(path,signClip!))return stand;
            var clip=signClip!;
            ShownSign(BigDisplays.Contains(clip[0].Motion.Id));
            return new(X,0,pose with {Right=!facing},clip[(int)(u*clip.Length)].Frame,Gesture:true);
        }
        bool jump=signPicture?.Art==6;
        if(jump && !CanJump || signPicture is not {Walkable:true} frame ||
           !FitsSign(path,frame,facing,jump ? signHeight:0))return stand;
        ShownSign();
        return new(X,jump ? -MotionV4.Arc(0,0,signHeight,u):0,pose,frame,Gesture:true);
    }
}
