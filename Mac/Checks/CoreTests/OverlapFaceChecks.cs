using System.Windows;

namespace Avatar;

internal static class OverlapFaceChecks
{
    private static readonly DesktopArea Area=new(new Rect(0,0,3200,1100),1);
    private static readonly Rect Body=new(106,90,88,110);
    private static readonly WalkTrack Path=WalkTrack.Place(Area,Body,0,out _,true);
    private static readonly Corridor Floor=Corridor.For(Area,Path,false);

    private sealed class Desk:IEnvironmentSource, IDropSource
    {
        public Reading Read()=>new(Area,0);
        public DesktopArea? At(Point p)=>Area;
        public DesktopArea? Follow(nint id)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
    }

    private sealed class Choice(bool chat):Random(329)
    {
        private int calls;
        public override int Next(int bound)=>++calls==2 && !chat ? 2:0;
        public override double NextDouble()=>.96;
    }

    private sealed class Pair
    {
        internal readonly MeetingSpace Space;
        internal readonly Walker[] Pets=new Walker[2];
        internal readonly GreetingFrames[] Faces=new GreetingFrames[2];
        private readonly Frame[] bodies=new Frame[2];
        internal readonly int First,Second;
        internal readonly double Start;
        internal int Requests;
        internal Pair(bool chat=false,bool seated=false)
        {
            Space=new(new Choice(chat));
            Space.Plan.Automatic=true;
            Space.Plan.SetHome(1,false);
            for(int i=0;i<2;i++)
            {
                var f=Faces[i]=new(new RestFrames(new Library()));
                var stand=f.Cached(0)[0];
                stand.Frame=bodies[i]=Sample.Make(stand,i);
                f.Rest.Store(f.Rest.Seat,Sample.Make(f.Rest.Seat,i));
                foreach(var kind in Enum.GetValues<Greeting>())
                {
                    var slot=f.Slots[(int)kind];
                    slot.Frame=Sample.Make(slot,i);
                    if(f.SeatedSlot(kind) is {} seat)seat.Frame=Sample.Make(seat,i);
                }
                var actor=Pets[i]=new Walker(i,Space,f,()=>Requests++,new Random(91+i));
                Space.Attach(actor);
                actor.Occluded=true;
                actor.Advance(Floor,Path,default,false,0,0,false);
                actor.Place(Floor,840+i*220,false);
                actor.Life.Needs.Prime(.9,.03);
            }
            foreach(var pet in Pets)pet.Occluded=false;
            Start=seated ? 62:1;
            if(seated)
            {
                var scene=new Scene(new Desk());
                var trips=new[]{new Excursion(Body,0),new Excursion(Body,1)};
                for(int i=0;i<620;i++)
                {
                    double now=i*.1;
                    scene.Update(now);
                    foreach(var pet in Pets)
                    {
                        if(!pet.Corner.Update(trips[pet.Lane],scene,Area,pet,Ground.Of(Floor),false,true,false,.1,now))continue;
                        pet.X=pet.Corner.Target;
                        pet.Corner.Arrive(now,true);
                        pet.LastSitting=true;
                    }
                }
            }
            Space.Evaluate(Pets[0],Start);
            var active=Space.MeetingFor(Pets[0])??throw new Exception("missing conversation");
            First=seated ? 0:chat ? Space.RoundFor(Pets[0])!.Inviter:active.FirstLane;
            Second=1-First;
        }

        internal Frame Show(int lane,double age,bool mask=false,bool discard=false)
        {
            var pet=Pets[lane];
            var action=pet.Advance(Floor,Path,default,false,.025,Start+age,false);
            var result=new WalkResult(Path,action,new(Ground.Of(Floor),action.Center,
                Floor.Platform.Floor,TravelMode.Walking,0),false,action.Perched);
            return SpriteLayout.Plan(Area,result,bodies[lane],discard ? null:result.Picture(null),
                actor:pet,now:Start+age,foreground:mask ? Area.Work:null).Image.Body;
        }
    }

    private static void Watch(bool reverse,bool chat,bool seated)
    {
        var p=new Pair(chat,seated);
        int first=-1,second=-1,both=0;
        Frame? leader=null,reply=null;
        int start=chat ? 76:0;
        int end=start+(seated ? 100:77);
        for(int i=0;i<=end;i++)
        {
            int lane=reverse ? p.Second:p.First;
            var x=p.Show(lane,i*.025);
            var y=p.Show(1-lane,i*.025);
            if(i<start)continue;
            var a=reverse ? y:x;
            var b=reverse ? x:y;
            if(a.Expression!=0)
            {
                if(leader!=null && leader!=a)throw new Exception("leader redrew the face");
                leader=a;
                if(first<0)first=i;
            }
            if(b.Expression!=0)
            {
                if(reply!=null && reply!=b)throw new Exception("reply redrew the face");
                reply=b;
                if(second<0)second=i;
                if(a.Expression!=0)both++;
            }
        }
        Checks.Check(first>=0 && second-first is >=11 and <=23 && both>=10 &&
            p.Pets.All(w=>w.AnsweredRecently(p.Pets[1-w.Lane],p.Start+end*.025)),
            $"visible face then answer reverse={reverse} chat={chat} seated={seated}: "+
            $"first={first} second={second} both={both}");
    }

    private static void Missing()
    {
        foreach(bool mask in new[]{false,true})
        {
            var p=new Pair();
            for(int i=0;i<74;i++)
            {
                p.Show(p.First,i*.025,mask:mask,discard:!mask);
                if(p.Show(p.Second,i*.025).Expression!=0)throw new Exception("invisible face elicited a reply");
            }
            Checks.Check(!p.Pets[0].AnsweredRecently(p.Pets[1],p.Start+1.9),
                "no memory or response for a blocked or discarded face "+mask);
        }
    }

    private static void LateFrame()
    {
        var p=new Pair();
        for(int i=0;i<32;i++)
        {
            p.Show(p.First,i*.025,discard:true);
            if(p.Show(p.Second,i*.025).Expression!=0)throw new Exception("early reply to failed frame");
        }
        var face=p.Show(p.First,.8);
        var waiting=p.Show(p.Second,.98);
        var reply=p.Show(p.Second,1.36);
        Checks.Check(face.Expression>0 && waiting.Expression==0 && reply.Expression>0 &&
            p.Show(p.First,1.36)==face,"a late face starts its own response delay and overlaps the reply");
    }

    private static void Interrupted()
    {
        foreach(string reason in new[]{"short","long","distance","press","drag","menu","mode"})
        {
            var p=new Pair();
            var a=p.Pets[p.First];var b=p.Pets[p.Second];
            var initial=p.Show(p.First,.2);
            p.Show(p.Second,.2);
            var before=(a.X,b.X,p.Space.Count,p.Requests);
            b.PassingBehind=true;
            p.Show(p.Second,.25);
            if(!p.Space.Reacting || p.Show(p.First,.3).Expression!=0)
                throw new Exception("the covered pair did not wait");
            b.PassingBehind=false;
            switch(reason)
            {
                case "distance":b.X+=800;break;
                case "press":a.Press(p.Start+.4);a.ReleasePress();break;
                case "drag":if(!p.Space.BeginDrag(a,a.X,p.Start+.4))throw new Exception("missed drag");break;
                case "menu":b.BeginMenu();break;
                case "mode":p.Space.Plan.Choose(DayMode.Work,null,p.Start+.4);break;
            }
            p.Space.Evaluate(a,p.Start+(reason=="long" ? 1.46:.75));
            if(reason=="short")
            {
                var same=p.Show(p.First,.75);
                var delayed=p.Show(p.Second,.75);
                var second=p.Show(p.Second,1.26);
                Checks.Check(initial==same && same.Expression!=0 && delayed.Expression==0 && second.Expression!=0 &&
                    p.Show(p.First,1.26)==initial && before==(a.X,b.X,p.Space.Count,p.Requests),
                    "temporary cover preserves the same artwork, remaining delay and single meeting");
            }
            else Checks.Check(!p.Space.Reacting && a.Reaction==null && b.Reaction==null,
                "no delayed response after "+reason);
        }
    }

    internal static void Run()
    {
        foreach(bool reverse in new[]{false,true})
        {
            Watch(reverse,false,false);
            Watch(reverse,true,false);
            Watch(reverse,false,true);
        }
        Missing();
        LateFrame();
        Interrupted();
    }
}
