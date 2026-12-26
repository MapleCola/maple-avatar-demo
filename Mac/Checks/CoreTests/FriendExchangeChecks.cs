using System.Windows;

namespace Avatar;

internal static class FriendExchangeChecks
{
    private static readonly DesktopArea Area=new(new Rect(0,0,3200,1100),1);
    private static readonly DesktopArea Target=Area with {Target=77,Frame=new Rect(2380,0,800,1100)};
    private static readonly WalkTrack Path=WalkTrack.Place(Area,new Rect(106,90,88,110),0,out _,true);
    private static readonly Corridor Floor=Corridor.For(Area,Path,false);

    // Skip invitations. Let the walkers choose the opener, the optional
    // movement and a reply after the first face actually reaches layout.
    private sealed class Draw(int seed):Random(seed)
    {
        private int rolls;
        public override int Next(int bound)=>rolls++%2==0 ? 0:2;
    }

    private sealed class Pair
    {
        internal readonly MeetingSpace Space;
        internal readonly Walker[] Pets;
        internal int Requested;
        internal readonly Frame[] Ordinary=new Frame[2];
        internal readonly GreetingFrames[] Kits=new GreetingFrames[2];
        internal Pair(DayMode mode,int seed,int onlySignal=-1)
        {
            Space=new(new Draw(seed));
            Space.Plan.Automatic=true;
            Space.Plan.Choose(mode,Target,0);
            Pets=Enumerable.Range(0,2).Select(i=>
            {
                var frames=Kits[i]=new GreetingFrames(new RestFrames(new Library()));
                foreach(var slot in frames.Slots)
                    if(onlySignal<0 || slot==frames.Slots[(int)Greeting.Smile])
                        slot.Frame=Sample.Make(slot,i);
                foreach(var id in onlySignal<0 ? new[]{0,4,6,13} : i==onlySignal ? new[]{0,13} : new[]{0})
                    foreach(var slot in frames.Cached(id))slot.Frame=Sample.Make(slot,i);
                Ordinary[i]=frames.Cached(0)[0].Frame!;
                var walker=new Walker(i,Space,frames,()=>Requested++,new Random(seed+i+1))
                    {Trait=Temper.Steady};
                Space.Attach(walker);
                walker.Occluded=true;
                walker.Advance(Floor,Path,default,false,0,0);
                walker.Life.Needs.Prime(.88,.03);
                return walker;
            }).ToArray();
        }
        internal MapleMeeting Meet(double now,int first)
        {
            if(Space.Reacting)throw new Exception("old meeting");
            var a=Pets[0];var b=Pets[1];
            a.Occluded=b.Occluded=false;
            a.Place(Floor,840,false);
            b.Place(Floor,1800,false);
            Space.Evaluate(a,now-.25);
            b.Place(Floor,1060,false);
            Space.Evaluate(Pets[first],now);
            return Space.MeetingFor(a)??throw new Exception("missing greeting");
        }

        internal Performance Tick(int i,double now,bool covered=false,bool skipLayout=false)
        {
            var action=Pets[i].Advance(Floor,Path,default,false,.025,now,false);
            if(skipLayout)return action;
            var result=new WalkResult(Path,action,new(Ground.Of(Floor),action.Center,
                Floor.Platform.Floor,TravelMode.Walking,0),false,false);
            SpriteLayout.Plan(Area,result,Ordinary[i],result.Picture(null),actor:Pets[i],now:now,
                foreground:covered ? Area.Work:null);
            return action;
        }
    }

    private static void AtRest()
    {
        var p=new Pair(DayMode.Free,403);
        p.Meet(1,0);
        var a=p.Tick(0,1);var b=p.Tick(1,1);
        Checks.Check(a.Extra==null && b.Extra==null && p.Pets.All(w=>w.VisibleReaction==null),
            "the first quiet instant has no premature social emote");
    }

    private static void Exchanges(DayMode mode)
    {
        var p=new Pair(mode,912);
        var q=new Pair(mode,912);
        int shortMeetings=0,changed=0,repeats=0,last=-1,gestures=0;
        int[] starts=[0,0];
        HashSet<int> art=[];
        for(int i=0;i<72;i++)
        {
            double now=1+i*48;
            int requests=p.Requested;
            var line=p.Meet(now,0);
            if(q.Meet(now,1)!=line)throw new Exception("callback order changed the meeting");
            if(line.Turns==0)shortMeetings++;
            else
            {
                starts[line.FirstLane]++;
                if(last==line.FirstLane)repeats++;
                else if(last>=0)changed++;
                last=line.FirstLane;
            }
            bool leaderShown=false;
            for(int tick=0;tick*.025<line.Duration-.001;tick++)
            {
                double stamp=now+tick*.025;
                var a=p.Tick(0,stamp);
                var b=p.Tick(1,stamp);
                var r=q.Tick(1,stamp);
                var l=q.Tick(0,stamp);
                if(a.Extra?.Art!=l.Extra?.Art || b.Extra?.Art!=r.Extra?.Art || a.Rise!=l.Rise || b.Rise!=r.Rise)
                    throw new Exception("reversed callbacks changed a gesture");
                if(line.Turns==0)
                {
                    if(!leaderShown && p.Pets[1-line.FirstLane].VisibleReaction!=null)
                        throw new Exception("answer started before the leader or at the same time");
                    leaderShown|=p.Pets[line.FirstLane].VisibleReaction!=null;
                    continue;
                }
                bool bothSmiling=Smiling(a) && Smiling(b) &&
                    p.Pets.All(w=>w.VisibleReaction==Greeting.Smile);
                if(a.Center!=840 || b.Center!=1060 || !bothSmiling &&
                    (a.Extra!=null && b.Extra!=null || p.Pets.All(w=>w.VisibleReaction!=null)))
                    throw new Exception("a listener interrupted the speaker");
                var action=a.Extra!=null?a:b;
                if(action is {Gesture:true,Extra:{} shown})
                {
                    var result=new WalkResult(Path,action,new(Ground.Of(Floor),action.Center,
                        Floor.Platform.Floor,TravelMode.Walking,0),false,false);
                    var ordinary=p.Ordinary[a.Extra==null ? 1:0];
                    var draw=SpriteLayout.Plan(Area,result,ordinary,result.Picture(null));
                    if(draw.Image.Body!=shown || p.Requested!=requests)
                        throw new Exception("the motion was lost at layout or caused an extra request");
                    art.Add(draw.Image.Body.Art);
                    gestures++;
                    if(shown.Expression==0 && p.Pets.Any(w=>w.VisibleReaction!=null))
                        throw new Exception("a neutral motion displayed an unrelated emote");
                }
            }
            p.Space.Evaluate(p.Pets[0],now+line.Duration+.01);
            q.Space.Evaluate(q.Pets[1],now+line.Duration+.01);
        }
        Checks.Check(gestures>0 && art.Contains(4) && art.Contains(6) && art.Contains(13) &&
            starts.Min()>=6 && changed>repeats && repeats>0 && shortMeetings>=4,
            $"{mode} exchanges vary leader and visible action, leads {starts[0]}/{starts[1]}, "+
            $"changed/repeated {changed}/{repeats}, brief {shortMeetings}, art {string.Join(',',art)}");
    }

    private static bool Smiling(Performance action)=>
        action is {Rise:0,Gesture:true,Extra:{Art:0,Expression:2}};

    private static void SmileExchange(DayMode mode,int leader)
    {
        // Only the opener has a display clip. It makes an exchange eligible,
        // but a demonstration cannot be the opening gesture. Each walker has
        // exactly one visible greeting, so any other response is an error.
        int seed=0;
        for(;seed<64;seed++)
        {
            var probe=new Pair(mode,seed,leader);
            var line=probe.Meet(1,leader);
            if(line.Turns==2 && line.FirstLane==leader)break;
        }
        if(seed==64)throw new Exception("no standing smile exchange");
        foreach(bool reverse in new[]{false,true})
        foreach(string scenario in new[]{"normal","late","covered","skipped","missing"})
        {
            var pair=new Pair(mode,seed,leader);
            var line=pair.Meet(1,reverse ? 1:0);
            int listener=1-leader;
            if(scenario=="missing")pair.Kits[leader].Slots[(int)Greeting.Smile].Frame=null;
            int start=-1,answer=-1,last=-1,overlap=0;
            for(int t=0;t*.025<line.Duration-.001;t++)
            {
                bool hidden=scenario=="covered" || scenario=="late" && t<15;
                bool omitted=scenario=="skipped";
                double stamp=1+t*.025;
                Performance Step(int i)=>pair.Tick(i,stamp,hidden && i==leader,omitted && i==leader);
                var first=Step(reverse ? 1:0);
                var second=Step(reverse ? 0:1);
                var a=(reverse ? 1:0)==leader ? first:second;
                var b=(reverse ? 1:0)==leader ? second:first;
                if(a.Extra!=null && !Smiling(a) || b.Extra!=null && !Smiling(b))
                    throw new Exception("unexpected display inside a smiles-only exchange");
                bool visible=Smiling(a) && !hidden && !omitted;
                if(visible && start<0)start=t;
                if(!Smiling(b))continue;
                if(start<0 || start==t || last>=0 && last!=t-1)
                    throw new Exception($"premature or interrupted smile in {scenario} at {t}");
                if(answer<0)answer=t;
                if(visible)overlap++;
                last=t;
            }
            bool expected=scenario is "normal" or "late";
            if(expected ? start<0 || answer-start is <14 or >23 || overlap<4 || last-answer<30 :
               answer>=0 || pair.Pets[listener].AnsweredRecently(pair.Pets[leader],1+line.Duration))
                throw new Exception($"{mode} {scenario} opener={leader} reverse={reverse} start={start} reply={answer} end={last} overlap={overlap}");
        }
        Checks.Check(true,$"{mode} leader {leader}: one uninterrupted smile follows a visible opener in either drawing order");
    }

    internal static void Run()
    {
        AtRest();
        Exchanges(DayMode.Free);
        Exchanges(DayMode.Game);
        foreach(var mode in new[]{DayMode.Free,DayMode.Game})
            foreach(int lane in new[]{0,1})SmileExchange(mode,lane);
    }
}
