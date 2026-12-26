namespace Avatar;

internal static partial class Checks
{
    // All pictures come from the existing offline robot fixture. Only the
    // encounter type is scripted. Both walkers and layout use their own clocks.
    private sealed class MoonSocialRoll(bool chat) : Random(329)
    {
        private int calls;
        public override int Next(int bound)=>++calls==2 && !chat ? 1:0;
        public override double NextDouble()=>.96;
    }

    private sealed class MoonSocialPair
    {
        private readonly DesktopArea area=new(new System.Windows.Rect(0,0,3200,1100),1);
        private readonly WalkTrack path;
        private readonly Corridor floor;
        private readonly Frame[] ordinary=new Frame[2];
        internal readonly Walker[] Pets=new Walker[2];
        internal readonly GreetingFrames[] Faces=new GreetingFrames[2];
        internal readonly MeetingSpace Space;
        internal readonly int First;
        internal int Second=>1-First;
        internal const double Start=1, Tick=.025;

        internal MoonSocialPair(bool chat=false)
        {
            Space=new(new MoonSocialRoll(chat));
            Space.Plan.Automatic=true;
            Space.Plan.SetHome(1,false);
            Space.Plan.SetAppearance(145,true);
            path=WalkTrack.Place(area,new System.Windows.Rect(106,90,88,110),0,out _,true,80);
            floor=Corridor.For(area,path,false);
            for(int i=0;i<2;i++)
            {
                var f=Faces[i]=new GreetingFrames(new RestFrames(new Library()));
                var stand=f.Cached(0)[0];
                stand.Frame=ordinary[i]=Sample.Make(stand,i);
                f.Rest.Store(f.Rest.Seat,Sample.Make(f.Rest.Seat,i));
                foreach(var eyes in f.Rest.Expressions.Take(3))f.Rest.Store(eyes,Sample.Make(eyes,i));
                var pet=Pets[i]=new Walker(i,Space,f,()=>{},new Random(91+i)){SizePercent=80};
                Space.Attach(pet);
                pet.Occluded=true;
                pet.Advance(floor,path,default,false,0,0,false);
                pet.Place(floor,840+i*1.2*.92*2*floor.Radius,false);
                pet.LastSitting=!chat;
                pet.Life.Needs.Prime(.9,.03);
            }
            foreach(var p in Pets)p.Occluded=false;
            Space.Evaluate(Pets[0],Start);
            var meeting=Space.MeetingFor(Pets[0])??throw new Exception("moon social fixture did not meet");
            var round=Space.RoundFor(Pets[0]);
            if(meeting.Turns!=0 || (round!=null)!=chat)throw new Exception("wrong moon social encounter");
            First=round?.Inviter??meeting.FirstLane;
        }

        internal void Load(int lane,bool eyelid=false)
        {
            var kit=Faces[lane];
            var round=Space.RoundFor(Pets[lane]);
            var slot=round==null ? kit.SeatedSlot(Pets[lane].Reaction!.Value)! :
                kit.Slots[(int)round.ChatFace(lane==First)];
            if(!slot.Pending)throw new Exception("expected a pending greeting face");
            // A frame already labelled A07.E06 must retain its identity even
            // when the fixture delivers it to a different A07 request.
            var image=eyelid ? kit.Rest.Expressions[1].Frame! : Sample.Make(slot,lane);
            if(eyelid && image is not {Art:7,Expression:6})
                throw new Exception("missing pre-labelled seated eyelid");
            kit.Rest.Store(slot,image);
        }

        internal SpriteLayout Show(int lane,int tick,bool covered=false)
        {
            var pet=Pets[lane];
            double now=Start+tick*Tick;
            var act=pet.Advance(floor,path,default,false,Tick,now,false);
            var motion=new WalkResult(path,act,new(Ground.Of(floor),act.Center,
                floor.Platform.Floor,TravelMode.Walking,0),false,act.Perched);
            return SpriteLayout.Plan(area,motion,ordinary[lane],motion.Picture(null),
                useBottomReserve:false,actor:pet,now:now,foreground:covered ? area.Work:null);
        }
    }

    private static void MoonSocialDelayed(bool chat,bool reverse,bool expired)
    {
        var p=new MoonSocialPair(chat);
        int start=chat ? 76:0;
        int load=start+(expired ? 72:28);
        int first=-1,reply=-1,both=0;
        Frame? opener=null,answer=null;
        for(int tick=0;tick<(chat ? 166:82);tick++)
        {
            if(tick==start)
            {
                if(chat && p.Space.RoundFor(p.Pets[0])?.Answer!=FriendlyAnswer.Chat)
                    throw new Exception("expected ordinary chat");
                p.Load(p.Second);
            }
            if(tick==load)p.Load(p.First);
            int lane=reverse ? p.Second:p.First;
            var x=p.Show(lane,tick).Image.Body;
            var y=p.Show(1-lane,tick).Image.Body;
            if(tick<start)continue;
            var a=reverse ? y:x;
            var b=reverse ? x:y;
            if(a.Expression!=0)
            {
                if(first<0){first=tick;opener=a;}
                if(a!=opener || a.Expression is 6 or 13)throw new Exception("opener changed mid-turn");
            }
            if(b.Expression!=0)
            {
                if(reply<0){reply=tick;answer=b;}
                if(b!=answer || b.Expression is 6 or 13)throw new Exception("reply changed mid-turn");
                if(a.Expression!=0)both++;
            }
        }
        bool remembered=p.Pets[p.Second].AnsweredRecently(p.Pets[p.First],6);
        bool valid=expired ? reply<0 && !remembered :
            first>=load && reply-first is >=11 and <=23 && both>=10 && remembered;
        Check(valid,$"moon social late load chat={chat} reverse={reverse} expired={expired} "+
            $"at={load} opening={first} answer={reply} overlap={both} remembered={remembered}");
    }

    private static void MoonSocialWrongEyelid()
    {
        var p=new MoonSocialPair();
        p.Load(p.First,eyelid:true);
        p.Load(p.Second);
        bool eyelid=false,reply=false;
        for(int tick=0;tick<82;tick++)
        {
            var a=p.Show(p.First,tick);
            var b=p.Show(p.Second,tick);
            eyelid|=a.Image.Body.Expression==6;
            reply|=b.Image.Body.Expression!=0;
            if(a.Image.DreamArt>=0 || b.Image.DreamArt>=0)throw new Exception("dream in awake greeting");
        }
        bool remembered=p.Pets.Any(w=>w.AnsweredRecently(p.Pets[1-w.Lane],4));
        Check(!eyelid && !reply && !remembered,
            $"moon social mismatched A07.E06 in greeting shown={eyelid} answer={reply} remembered={remembered}");
    }

    private static void MoonSocialRest(bool reverse)
    {
        var p=new MoonSocialPair();
        p.Load(p.First);
        p.Load(p.Second);
        var old=p.Show(p.First,8).Image.Body;
        if(old.Expression==0 || p.Show(p.Second,8).Image.Body.Expression!=0)
            throw new Exception("expected a visible prompt and a pending reply");
        p.Pets[p.Second].PassingBehind=true;
        p.Show(p.Second,9);
        if(!p.Space.Reacting || p.Show(p.First,9).Image.Body.Expression!=0)
            throw new Exception("brief cover did not suspend both speakers");
        p.Pets[p.Second].PassingBehind=false;
        p.Space.Plan.Choose(DayMode.Rest,null,MoonSocialPair.Start+10*MoonSocialPair.Tick);
        bool[] slept=new bool[2];
        for(int tick=10;tick<=410;tick++)
        {
            if(tick==410)p.Space.Plan.Choose(DayMode.Free,null,MoonSocialPair.Start+tick*MoonSocialPair.Tick);
            for(int j=0;j<2;j++)
            {
                int lane=reverse ? 1-j:j;
                var w=p.Pets[lane];
                var draw=p.Show(lane,tick);
                if(tick==10)w.ConfirmGreetingFace(old,MoonSocialPair.Start+8*MoonSocialPair.Tick);
                if(p.Space.Reacting || w.Reaction!=null || w.VisibleReaction!=null ||
                    w.FriendlyMark!=ThoughtFeeling.None || w.Thought.HandFrame!=null ||
                    draw.Image.Body.Expression is 1 or 2 or 4 or 5 or 9 ||
                    !w.RestSleeping && draw.Image.DreamArt>=0)
                    throw new Exception($"stale exchange or dream lane={lane} tick={tick}");
                slept[lane]|=w.RestSleeping;
            }
        }
        Check(slept.All(x=>x) && p.Pets.All(w=>!w.RestSleeping) &&
            !p.Pets[p.Second].AnsweredRecently(p.Pets[p.First],12),
            "moon social rest cancels a suspended reply through sleep and waking reverse="+reverse);
    }

    private static void CheckMoonSocial()
    {
        var failures=new List<string>();
        void RunOne(Action scenario)
        {
            try {scenario();}
            catch(Exception error){failures.Add(error.Message);}
        }
        RunOne(MoonSocialWrongEyelid);
        foreach(bool reverse in new[]{false,true})
        {
            RunOne(()=>MoonSocialRest(reverse));
            foreach(bool chat in new[]{false,true})
                foreach(bool expired in new[]{true,false})RunOne(()=>MoonSocialDelayed(chat,reverse,expired));
        }
        if(failures.Count>0)throw new Exception(string.Join(Environment.NewLine,failures));
    }
}
