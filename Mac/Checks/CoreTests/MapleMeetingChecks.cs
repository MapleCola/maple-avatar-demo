using System.Windows;

namespace Avatar;

internal static class MapleMeetingChecks
{
    private static void Check(bool pass,string label)=>Checks.Check(pass,"activity meeting "+label);
    private static readonly DesktopArea Area=new(new Rect(0,0,3600,1000),1);
    private static readonly DesktopArea Target=Area with {Target=71,Frame=new Rect(2950,80,600,920)};
    private static readonly Rect Body=new(116,108,68,92);
    private static readonly WalkTrack Path=WalkTrack.Place(Area,Body,0,out _,true);
    private static readonly Corridor Floor=Corridor.For(Area,Path,false);

    private sealed class Draw(params int[] rolls) : Random(725)
    {
        internal readonly List<int> Bounds=[];
        public override int Next(int bound)
        {
            int j=Bounds.Count;
            Bounds.Add(bound);
            if(j>=rolls.Length || (uint)rolls[j]>=bound) throw new Exception($"unexpected meeting roll {j} of {bound}");
            return rolls[j];
        }
    }

    private static MeetingSpace Space(DayMode mode,Draw draw)
    {
        var space=new MeetingSpace(draw);
        space.Plan.Automatic=true;
        space.Plan.Choose(mode,Target,0);
        return space;
    }

    private static Walker Add(MeetingSpace s,int lane,bool pictures=false)
    {
        var rest=new RestFrames(new Library());
        var faces=new GreetingFrames(rest);
        if(pictures)
        {
            rest.Store(rest.Seat,Sample.Make(rest.Seat));
            foreach(var slot in faces.Slots) slot.Frame=Sample.Make(slot);
            foreach(var motion in new[]{13,30})
                foreach(var slot in faces.Cached(motion)) slot.Frame=Sample.Make(slot);
        }
        var actor=new Walker(lane,s,faces,()=>{},new Random(900+lane)) {Trait=Temper.Lively};
        s.Attach(actor);
        actor.Occluded=true;
        actor.Advance(Floor,Path,default,false,0,0);
        actor.Place(Floor,200+lane/2*880+lane%2*172,false);
        actor.Occluded=false;
        return actor;
    }

    private static Performance At(Walker w,double now)=>w.Advance(Floor,Path,default,false,.025,now);

    private static void TemporaryBond()
    {
        var roll=new Draw(1,0,2,0,1);
        var s=Space(DayMode.Free,roll);
        var a=Add(s,0);var b=Add(s,1);
        s.SetPair(0,1,Bond.Rival,NoticeRange.Close);
        Check(s.RangeFor(a,b)==NoticeRange.Normal && s.RelationFor(a,b)==Bond.Friend && roll.Bounds.Count==0,
            "hidden legacy settings never roll or select a live bond");
        s.Evaluate(a,1);s.Evaluate(b,1.1);
        Check(!s.Reacting && roll.Bounds.SequenceEqual(new[]{3}),"a failed ordinary greeting has no relationship draw");
        b.X+=600;s.Evaluate(a,2);b.X-=600;s.Evaluate(b,3);
        s.SetPair(0,1,Bond.Friend,NoticeRange.Wide);
        for(int i=1;i<40;i++) { s.Evaluate(a,3+i*.045);s.Evaluate(b,3+i*.045); }
        Check(s.IsReacting(a) && s.RelationFor(a,b)==Bond.Shy && s.RelationFor(b,a)==Bond.Shy &&
            a.Reaction==Greeting.Flustered && b.Reaction==Greeting.Flustered && roll.Bounds.Count==3,
            "one draw stays shared for a complete greeting in either callback order");
        s.Evaluate(a,5.2);s.Evaluate(b,40);
        Check(!s.Reacting && s.MeetingFor(a)==null && s.RelationFor(a,b)==Bond.Friend && roll.Bounds.Count==3,
            "a finished bond disappears without rerolling while still close");
        b.X+=600;s.Evaluate(a,41);b.X-=600;s.Evaluate(a,42);
        Check(s.RelationFor(a,b)==Bond.Rival && a.Reaction==Greeting.Glare && b.Reaction==Greeting.Glare &&
            roll.Bounds.Count==5,"an actual reunion draws a new relationship");
    }

    private static void Activities()
    {
        foreach(var mode in new[]{DayMode.Work,DayMode.Video})
        {
            var s=Space(mode,new Draw());
            var a=Add(s,0);Add(s,1);
            s.Evaluate(a,1);
            Check(!s.Reacting && s.Rolls==0,$"{mode} does not start a new conversation");
            s.Plan.Automatic=false;
            s.Evaluate(a,1.1);
            Check(s.Encounters==0,$"{mode} also leaves a legacy quiet gathering alone");
        }
        var rest=Space(DayMode.Rest,new Draw(0,0));
        var first=Add(rest,0);Add(rest,1);
        rest.Evaluate(first,3.4);
        bool started=rest.Reacting;
        rest.Evaluate(first,4.1);
        Check(started && !rest.Reacting,"heading home takes precedence once either walker is due");
        var game=Space(DayMode.Game,new Draw(0,0));
        var one=Add(game,0);Add(game,1);
        game.Evaluate(one,1);
        Check(game.Reacting && one.Reaction!=Greeting.Cheer && At(one,1.6).Rise==0,
            "game-time ordinary greetings stay grounded");
    }

    private sealed class Desk : IEnvironmentSource, IDropSource
    {
        public Reading Read()=>new(Area,0);
        public DesktopArea? At(Point cursor)=>Area;
        public DesktopArea? Follow(nint handle)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
    }

    private static void WaitingTogether()
    {
        var roll=new Draw(2,1);
        var s=Space(DayMode.Free,roll);
        var a=Add(s,0,true);var b=Add(s,1,true);
        Walker[] pair=[a,b];
        var scene=new Scene(new Desk());
        var trips=new[]{new Excursion(Body,0),new Excursion(Body,1)};
        for(int i=0;i<620;i++)
        {
            double now=i*.1;
            scene.Update(now);
            foreach(var w in pair)
            {
                if(!w.Corner.Update(trips[w.Lane],scene,Area,w,Ground.Of(Floor),false,true,false,.1,now)) continue;
                w.X=w.Corner.Target;
                w.Corner.Arrive(now,true);
            }
        }
        s.Evaluate(a,62);s.Evaluate(b,62.1);
        var face=At(a,62.6);
        var seat=At(b,62.6);
        Check(s.CornerGreeting && s.RelationFor(a,b)==Bond.Shy && roll.Bounds.Count==1 &&
            face.Perched && seat.Perched && a.VisibleReaction==Greeting.Flustered && b.VisibleReaction==null,
            "seated partners share one bond and only the speaker shows a reaction");
        s.Evaluate(a,71.1);
        Check(!s.Reacting && s.MeetingFor(b)==null && roll.Bounds.Count==1,"a seated exchange releases its bond");
        s.Evaluate(b,93);
        Check(s.CornerGreetings==2 && s.RelationFor(b,a)==Bond.Rival && roll.Bounds.Count==2,
            "the next seated exchange gets its own draw");
    }

    private static void MissingResources()
    {
        var s=Space(DayMode.Hunt,new Draw(0,0,0,2,0));
        s.Plan.UpdateTarget(null);
        var a=Add(s,0);var b=Add(s,1);
        s.Evaluate(a,1);
        Check(s.Rolls==0 && !s.Reacting,"an unavailable game window never starts an outdoor exchange");
        var board=Space(DayMode.Boss,new Draw(0,0,0,1,0));
        var x=Add(board,0);var y=Add(board,1);
        x.Options=x.Options with {Jumping=Intensity.Off};
        board.Evaluate(x,1);
        var first=At(x,1.625);
        var second=At(y,2.875);
        Check(board.MeetingFor(y)?.Turns==4 && first.Rise==0 && first.Extra==null && second.Extra==null &&
            x.VisibleReaction!=Greeting.Cheer && y.VisibleReaction==Greeting.Wink,
            "unavailable gesture frames and disabled jumps keep an ordinary grounded response");
    }

    private static void Outdoor(DayMode mode,int turns)
    {
        var roll=new Draw(0,1,0,turns-3,1);
        var s=Space(mode,roll);
        var a=Add(s,0,true);var b=Add(s,1,true);
        s.Evaluate(b,1);
        var line=s.MeetingFor(a)??throw new Exception("missing outdoor exchange");
        Check(line.Turns==turns && roll.Bounds[0]==(mode==DayMode.Hunt?2:3) &&
            line==s.MeetingFor(b),$"{mode} starts one shared {turns}-turn exchange");
        for(int i=0;i<turns;i++)
        {
            double now=1+(i+.5)*line.Beat;
            var active=i%2==0?b:a;
            var other=active==a?b:a;
            var listen=At(other,now);
            var reply=At(active,now);
            if(!s.IsReacting(a) || !s.IsReacting(b) || active.VisibleReaction==null || other.VisibleReaction!=null ||
                reply.Extra==null || listen.Extra!=null || listen.Rise!=0 || active.X!=reply.Center || other.X!=listen.Center)
                throw new Exception($"wrong active speaker or unstable contact on {mode} turn {i}");
            if(i==1 && reply.Extra.Art!=(mode==DayMode.Boss?30:13)) throw new Exception("prepared gesture not shown");
        }
        s.Evaluate(a,1+line.Duration+.05);
        Check(!s.Reacting && a.Reaction==null && b.Reaction==null && roll.Bounds.Count==5,
            "both walkers leave together without extra randomness");
    }

    private static void StopAndResume()
    {
        var s=Space(DayMode.Boss,new Draw(0,0,4,0));
        var a=Add(s,0,true);var b=Add(s,1,true);
        s.Evaluate(a,1);
        Check(s.MeetingFor(a)?.Turns==1 && At(a,1.8).Rise>10 && At(b,1.8).Extra!=null,
            "a short cheer includes the partner's reply");
        s.Plan.UpdateTarget(Target with {Frame=new Rect(80,0,610,1000)});
        s.Evaluate(b,1.9);
        Check(!s.Reacting,"a moved target covering the pair cancels the cheer");

        foreach(string reason in new[]{"target","covered","partial","behind","focus","support","jump","drag"})
        {
            var board=Space(DayMode.Hunt,new Draw(0,1,1,3,0));
            var x=Add(board,0);var y=Add(board,1);
            board.Evaluate(x,1);
            if(!board.Reacting)throw new Exception("exchange did not start");
            switch(reason)
            {
                case "target":board.Plan.UpdateTarget(null);break;
                case "covered":y.Occluded=true;break;
                case "partial":x.PartialCover=77;break;
                case "behind":x.PassingBehind=true;break;
                case "focus":board.Plan.Choose(DayMode.Work,null,1.1);break;
                case "support":y.Place(Floor with {Right=3000},y.X,false);break;
                case "jump":y.Place(Floor,y.X,true);break;
                case "drag":board.BeginDrag(x,x.X,1.1);break;
            }
            board.Evaluate(y,1.2);
            Check(!board.Reacting && board.MeetingFor(x)==null && x.Reaction==null && y.Reaction==null,
                "interruption releases both partners: "+reason);
        }
    }

    private static void AtWindowEdge()
    {
        foreach(bool left in new[]{false,true})
        {
            var s=Space(DayMode.Hunt,new Draw(0,0,0,1,left?1:0));
            var a=Add(s,0,true);var b=Add(s,1,true);
            var second=left?a:b;
            double edge=left ? a.X-a.Route.Radius-10 : b.X+b.Route.Radius+10;
            s.Plan.UpdateTarget(Target with {Frame=new Rect(left?edge-120:edge,0,120,1000)});
            s.Evaluate(a,1);
            double reply=1+1.5*s.MeetingFor(a)!.Value.Beat;
            var small=At(second,reply);
            s.Plan.UpdateTarget(Target);
            var wide=At(second,reply+.025);
            Check(s.Reacting && small.Extra is {Art:0} && wide.Extra is {Art:13} && small.Center==wide.Center,
                "only show a complete swing when the target leaves room on the "+(left?"left":"right"));
        }
        var board=Space(DayMode.Game,new Draw(0,0));
        var x=Add(board,0);var y=Add(board,1);
        y.X=x.X+54;
        double boundary=y.X+y.Route.Radius+1;
        board.Plan.UpdateTarget(Target with {Frame=new Rect(boundary,0,500,1000)});
        board.Evaluate(x,1);
        for(int i=1;i<=35;i++)
        {
            At(x,1+i*.025);
            At(y,1+i*.025);
            if(y.X+y.Route.Radius>boundary) throw new Exception("making room crossed a protected edge");
        }
        Check(board.Reacting && y.X-x.X>=MeetingSpace.Threshold(x,y)-.001,
            "making room beside a target preserves the whole greeting");

        var below=Space(DayMode.Boss,new Draw(0,0,4,0));
        var pet=Add(below,0,true);Add(below,1,true);
        below.Plan.UpdateTarget(Target with {Frame=new Rect(40,0,520,Path.Top+20)});
        below.Evaluate(pet,1);
        Check(below.Rolls==0,"a target that reaches the head blocks greetings before the next cover sample");
        below.Plan.UpdateTarget(Target with {Frame=new Rect(40,0,520,Path.Top-1)});
        below.Evaluate(pet,2);
        var smile=At(pet,2.8);
        Check(below.Reacting && smile.Rise==0 && smile.Extra is {Art:0},
            "room to stand below the target keeps a smile without jumping into it");
    }

    private static void ThreePairs()
    {
        var draw=new Draw(0,0,1,2,0, 0,1,0,2,0, 0,2,0,1,0);
        var s=Space(DayMode.Hunt,draw);
        var actors=Enumerable.Range(0,6).Select(i=>Add(s,i)).ToArray();
        for(int i=0;i<6;i+=2)s.Evaluate(actors[i],1);
        var x=actors[0];var y=actors[1];var visitor=actors[2];
        Check(s.Count==3 && actors.All(s.IsReacting) && s.RelationFor(x,y)==Bond.Friend &&
            s.RelationFor(actors[2],actors[3])==Bond.Rival && s.RelationFor(actors[4],actors[5])==Bond.Shy,
            "three pairs keep independent temporary relationships");
        s.BeginDrag(visitor,visitor.X,1.1);
        visitor.X=x.X+40;
        s.Evaluate(y,1.3);
        Check(s.Other(y)==x && s.IsReacting(x) && s.IsReacting(actors[5]) &&
            !s.IsReacting(visitor) && !s.IsReacting(actors[3]),"dragging one partner only releases its own pair");
        s.SetMove(false,1.4);
        s.Evaluate(visitor,1.5);s.Evaluate(x,1.5);
        Check(s.Other(x)==y && !s.IsReacting(visitor) && draw.Bounds.Count==15,
            "a passerby cannot replace a partner in a long scene");
    }

    private static void SwitchDuringPair()
    {
        foreach(bool reverse in new[]{true,false})
        {
            var room=Space(DayMode.Free,new Draw(0,1,0,2,1));
            var a=Add(room,0);
            var b=Add(room,1);
            room.Plan.Choose(DayMode.Hunt,Target,1);
            At(reverse ? b:a,1.05);
            var started=room.MeetingFor(a);
            At(reverse ? a:b,1.05);
            Check(started is {Mode:DayMode.Hunt,Turns:5} && room.MeetingFor(b)==started &&
                room.IsReacting(a) && room.IsReacting(b),
                $"the second callback preserves a meeting that just started in the new mode, reverse={reverse}");
            room.Plan.Choose(DayMode.Work,null,1.1);
            At(a,1.12);At(b,1.12);
            Check(!room.Reacting && a.Reaction==null && b.Reaction==null,
                $"switching to work stops a meeting from the previous mode, reverse={reverse}");
        }
    }

    public static void Run()
    {
        TemporaryBond();
        SwitchDuringPair();
        Activities();
        WaitingTogether();
        MissingResources();
        Outdoor(DayMode.Boss,3);
        Outdoor(DayMode.Hunt,6);
        StopAndResume();
        AtWindowEdge();
        ThreePairs();
    }
}
