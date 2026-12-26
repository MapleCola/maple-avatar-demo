using System.Windows;

namespace Avatar;

internal static partial class FriendlyRoundChecks
{
    private static WalkResult WatchPose(Walker watcher,bool right=true) =>
        new(Path,new(watcher.X,0,new Pose(0,right,0),null),
            new(Ground.Of(Floor),watcher.X,Floor.Platform.Floor,TravelMode.Walking,0),false,false);

    private static void WatchMemory()
    {
        foreach(string scenario in new[]{"clear","one-hand","hidden","answer-first","answer-during"})
        foreach(bool observerFirst in new[]{true,false})
        {
            // One queued answer may also arrive between layout and the second
            // native confirmation, even though both hands share one tick.
            if(scenario=="answer-during" && !observerFirst)continue;
            var p=new Pair(count:3);
            p.Ready();
            var watcher=p.Pets[2];
            double warm=p.Clock+2.8;
            const double reveal=3.15;
            double now=p.Clock+reveal;
            void Cheer(double at)
            {
                var cue=new ThoughtCue(ThoughtFeeling.Cheer,0);
                if(!watcher.Thought.OfferReply(null,cue,at))
                    throw new Exception("missing cached cheer in observer fixture");
                watcher.RememberInput(PartnerAsk.Cheer,cue);
            }
            // Use the walker's clock hook for a fixed standing layout.
            watcher.ManualTime(warm);
            if(scenario=="answer-first")Cheer(warm);
            var first=watcher.FriendlyGlance(WatchPose(watcher),warm);
            if((scenario=="answer-first")!=(first.Action.Pose.Right && p.Round.Spectator==null))
                throw new Exception("an answer and a new spectator reservation competed for the same pose");
            watcher.ManualTime(now);
            var a=p.Render(0,reveal,confirm:false).Image;
            var b=p.Render(1,reveal,confirm:false).Image;
            var turn=watcher.FriendlyGlance(WatchPose(watcher),now);
            p.Pets[0].ConfirmFriendly(a,now);
            if(!observerFirst && scenario!="one-hand")p.Pets[1].ConfirmFriendly(b,now);
            var draw=SpriteLayout.Plan(Area,turn,p.Ordinary[2],null,actor:watcher,now:now,
                foreground:scenario=="hidden" ? Area.Work:null);
            if(scenario=="answer-during")Cheer(now);
            if(observerFirst && scenario!="one-hand")p.Pets[1].ConfirmFriendly(b,now);
            var cue=watcher.DirectRecent(now,out string status,out var topic);
            bool answered=scenario is "answer-first" or "answer-during";
            if(status.Contains("지켜봤")!=(scenario=="clear") || status.Contains("응원")!=answered ||
               answered && cue.Feeling!=ThoughtFeeling.Cheer ||
               scenario=="answer-first" && !draw.Image.Speech || topic!=null || p.Space.IsReacting(watcher))
                throw new Exception($"wrong observer memory for {scenario}, observer first={observerFirst}");
            foreach(var player in p.Pets[..2])
            {
                player.DirectRecent(now,out string theirs,out _);
                if(theirs.Contains("가위바위보를 했어요")!=(scenario!="one-hand") || theirs.Contains("지켜봤"))
                    throw new Exception($"a player inherited the wrong role for {scenario}");
            }
        }
        Check(true,"a confirmed spectator and two players keep their own roles while a direct cheer takes priority");
    }

    private static void WatchInterruptions()
    {
        foreach(string reason in new[]{"booking","passive-menu","manual","removed","guest-press","host-sleep","mode"})
        {
            var p=new Pair(count:4);
            p.Ready();
            var observer=p.Pets[2];
            double now=p.Clock+2.4;
            switch(reason)
            {
                case "booking":observer.Booking=Ground.Of(Floor);break;
                case "passive-menu":observer.PassiveMenu=true;break;
                case "manual":
                    observer.ManualGrounded=true;
                    if(!observer.BeginManual())throw new Exception("manual spectator fixture unavailable");
                    break;
                case "removed":p.Space.Detach(observer);break;
                case "guest-press":p.Pets[p.Round.Guest].PointerDown=true;break;
                case "host-sleep":p.Pets[p.Round.Inviter].Dozing=true;break;
                case "mode":p.Space.Plan.Choose(DayMode.Work,null,now);break;
            }
            var pose=WatchPose(observer);
            if(observer.FriendlyGlance(pose,now)!=pose || p.Round.Spectator!=null)
                throw new Exception($"a late callback acquired an observer after {reason}");
        }
        Check(true,"a busy observer or an interrupted pair cannot draw a glance before the pair's next tick");
    }

    private static void WatchRange()
    {
        foreach(bool reverse in new[]{false,true})
        foreach(double nearRadius in new[]{55d,125d})
        foreach(double margin in new[]{-.02,.02})
        {
            var p=new Pair(count:3);
            p.Dice.Invite=reverse ? .999:0;
            p.Ready();
            var far=p.Pets[0];var close=p.Pets[1];var observer=p.Pets[2];
            far.Place(Floor with {Radius=180-nearRadius},far.X,false);
            close.Place(Floor with {Radius=nearRadius},close.X,false);
            // The distant player is another 220 pixels away. Even the difference
            // between the large and small radii adds less than 174 pixels.
            double limit=(observer.Route.Radius+nearRadius)*.92*1.5*1.8;
            observer.X=close.X+limit+margin;
            var result=observer.FriendlyGlance(WatchPose(observer),p.Clock+2.4);
            if(!result.Action.Pose.Right!=(margin<0) || (p.Round.Spectator==observer)!=(margin<0))
                throw new Exception($"invitation-dependent sightline for radius={nearRadius}, reverse={reverse}, margin={margin}");
        }
        Check(true,"near and far players use their own sight ranges independent of who invited whom");
    }

    private static void WatchOnePair()
    {
        var p=new Pair(count:6);
        p.Pets[2].X=1600;p.Pets[3].X=1820;
        p.Pets[4].X=2500;p.Pets[5].X=2900;
        FriendlyRound Accept(int side)
        {
            p.Dice.NewMeeting();
            p.Start(side);
            p.Render(side,.3);p.Render(side^1,.3);
            p.Render(side,1.1);
            return p.Space.RoundFor(p.Pets[side]) is {Answer:FriendlyAnswer.Play} round ?
                round:throw new Exception("two-game spectator fixture unavailable");
        }
        var right=Accept(3);
        p.Clock+=1.2;
        var left=Accept(0);
        var observer=p.Pets[4];var other=p.Pets[5];
        observer.X=1330;other.X=1340;
        if(!observer.FriendlyGlance(WatchPose(observer,false),p.Clock+1.12).Action.Pose.Right ||
            right.Spectator!=observer)throw new Exception("earlier game failed to attract a spectator");
        double until=right.LookUntil;
        p.Render(2,1.95);p.Render(3,1.95);
        p.Render(0,1.95);p.Render(1,1.95);
        double now=p.Clock+1.95;
        Check(observer.FriendlyGlance(WatchPose(observer,false),now).Action.Pose.Right &&
            right.LookUntil==until && left.Spectator==null &&
            !other.FriendlyGlance(WatchPose(other),now).Action.Pose.Right &&
            left.Spectator==other && right.Spectator==observer &&
            !p.Space.IsReacting(observer) && !p.Space.IsReacting(other),
            "a new lower lane game cannot steal an active glance or reserve the same observer twice");
    }

    internal static void RunSpectators()
    {
        DeviceEmoji.Clear();
        try
        {
            Register();
            WatchMemory();
            WatchInterruptions();
            WatchRange();
            WatchOnePair();
        }
        finally {DeviceEmoji.Clear();}
    }
}
