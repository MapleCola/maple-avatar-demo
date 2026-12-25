using System.Windows;

namespace Avatar;

internal static class SixMeetingChecks
{
    private static void Check(bool ok,string message)=>Checks.Check(ok,"group: "+message);
    // Fix only the one-in-three ordinary encounter roll. All movement,
    // mutual selection, interruptions and cooldowns use the real engine.
    private sealed class Roll(int outcome) : Random(503)
    {
        public int Outcome=outcome;
        public override int Next(int maxValue)=>maxValue==3 ? Outcome:base.Next(maxValue);
    }

    private static readonly Rect Body=new(120,108,68,92);
    private static readonly DesktopArea Floor=new(new Rect(0,0,4200,1000),1,Monitor:new Rect(0,0,4200,1060));

    private static Walker Make(MeetingSpace space,int lane,bool seats=false)
    {
        var rest=new RestFrames(new Library());
        var faces=new GreetingFrames(rest);
        if (seats)
        {
            rest.Store(rest.Seat,Sample.Make(rest.Seat));
            foreach(var kind in Enum.GetValues<Greeting>())
                if (faces.SeatedSlot(kind) is {} slot) faces.Store(slot,Sample.Make(slot));
        }
        var actor=new Walker(lane,space,faces,()=>{},new Random(921+lane)){Trait=Temper.Steady};
        space.Attach(actor);
        return actor;
    }

    // Start far apart. Place supplies observations from the same contact
    // API as WalkMotion, so changing callbacks cannot force a partner.
    private static Walker Place(MeetingSpace space,int lane,double x)
    {
        var a=Make(space,lane);
        var path=WalkTrack.Place(Floor,Body,lane,out _);
        var route=Corridor.For(Floor,path,false);
        a.Occluded=true;
        a.Advance(route,path,default,false,0,0);
        a.Place(route,x,false);
        a.Occluded=false;
        return a;
    }

    private static Walker[] Start(MeetingSpace space,int count) =>
        Enumerable.Range(0,count).Select(i=>Place(space,i,260+640*i)).ToArray();

    private static bool Linked(MeetingSpace space,Walker a,Walker b) =>
        space.IsReacting(a) && space.IsReacting(b) && space.Other(a)==b && space.Other(b)==a &&
        a.Reaction!=null && b.Reaction!=null;

    private static bool Free(MeetingSpace space,Walker a)=>!space.IsReacting(a) && a.Reaction==null;

    private static void Pairs()
    {
        var s=new MeetingSpace(new Roll(0));
        var a=Start(s,6);
        var pairs=(from i in Enumerable.Range(0,6) from j in Enumerable.Range(i+1,5-i) select (i,j)).ToArray();
        Check(MeetingSpace.MaxPets==6 && s.Registered==6 && a.All(p=>s.At(p.Lane)==p),"six separate registrations");
        foreach (var (i,j) in pairs) s.SetPair(i,j,Bond.Friend,NoticeRange.Normal);
        // There are only nine combinations but fifteen pairs. Mutate one
        // pair at a time, in both directions, to expose any aliased slot.
        foreach (var changed in pairs)
        {
            foreach(var setting in new[]{(Bond.Rival,NoticeRange.Close),(Bond.Shy,NoticeRange.Wide)})
            {
                s.SetPair(changed.j,changed.i,setting.Item1,setting.Item2);
                foreach(var pair in pairs)
                {
                    var x=a[pair.i];var y=a[pair.j];
                    var (bond,range)=pair==changed ? setting:(Bond.Friend,NoticeRange.Normal);
                    double factor=range switch {NoticeRange.Close=>1,NoticeRange.Normal=>1.5,_=>2};
                    if(s.RelationFor(x,y)!=bond || s.RelationFor(y,x)!=bond || s.RangeFor(x,y)!=range ||
                       s.RangeFor(y,x)!=range || Math.Abs(s.NoticeDistance(x,y)-MeetingSpace.Threshold(x,y)*factor)>.001)
                        throw new Exception($"editing {changed} corrupted relationship or distance for {pair}");
                }
            }
            s.SetPair(changed.i,changed.j,Bond.Friend,NoticeRange.Normal);
        }
        Check(pairs.Length==15,"all fifteen pair settings are symmetric, independent and used for notice distance");
    }

    private static void Encounters(int count,bool reverse)
    {
        var s=new MeetingSpace(new Roll(0));
        var a=Start(s,count);
        int pairs=count/2;
        for(int i=0;i<pairs;i++)
        {
            // Match the outer lane numbers first, not [0,1], [2,3], ...
            var left=a[i];var right=a[count-1-i];
            s.SetPair(left.Lane,right.Lane,(Bond)i,NoticeRange.Normal);
            left.X=250+1200*i;
            right.X=left.X+MeetingSpace.Threshold(left,right)*1.15;
        }
        if(count%2!=0) a[pairs].X=3850;
        void Observe(double now)
        {
            for(int k=0;k<count;k++) s.Evaluate(a[reverse ? count-1-k:k],now);
        }
        Observe(1);
        for(int i=0;i<pairs;i++)
            if(!Linked(s,a[i],a[count-1-i])) throw new Exception($"missing mutual partner {i} among {count}");
        Check(s.Count==pairs && (count%2==0 || Free(s,a[pairs])),
            $"{count} walkers form {pairs} independent greetings, reversed callbacks={reverse}");
        Observe(1.1);
        if(count!=6)
        {
            Observe(3.2);
            Observe(35);
            Check(a.All(p=>Free(s,p)) && s.Count==pairs,"staying close does not repeat an ordinary greeting");
            return;
        }
        Check(a[0].Reaction==Greeting.Smile && a[5].Reaction==Greeting.Smile &&
            a[1].Reaction==Greeting.Glare && a[4].Reaction==Greeting.Glare &&
            a[2].Reaction==Greeting.Flustered && a[3].Reaction==Greeting.Flustered,
            "each pair uses its own relationship for both replies");
        a[5].Press(1.2);
        a[5].ReleasePress();
        a[5].Tap(a[5].X,1.2);
        Observe(1.25);
        Check(a[5].Touching && Free(s,a[0]) && Free(s,a[5]) && Linked(s,a[1],a[4]) && Linked(s,a[2],a[3]),
            "a tap ends only the touched pair");
        Check(s.BeginDrag(a[4],a[4].X,1.3),"a different pair accepts a direct drag");
        s.Move(a[4],3200);
        Observe(1.35);
        Check(s.IsHeld(a[4]) && !s.IsHeld(a[3]) && Free(s,a[1]) && Free(s,a[4]) && Linked(s,a[2],a[3]),
            "a direct drag leaves the other exchange running");
        s.Drop(a[4],3200,1.4);
        Check(!s.Moving && Linked(s,a[2],a[3]),"release leaves the untouched partners together");
        s.SetMove(true,1.5);
        Check(s.Moving && a.All(p=>Free(s,p)),"global move mode ends every exchange");
        s.SetMove(false,1.6);
    }

    private static void Reentry()
    {
        var s=new MeetingSpace(new Roll(0));
        var a=Start(s,6);
        var x=a[5];var y=a[1];var z=a[4];
        x.X=3600;y.X=3780;
        s.Evaluate(x,1);s.Evaluate(y,3.2);
        Check(Free(s,x) && s.QuietEncounter(x,y,3.3) && !s.QuietEncounter(x,z,3.3),
            "an ordinary cooldown belongs to two walkers");
        y.X=900;s.Evaluate(y,3.4);
        z.X=3780;s.Evaluate(z,4);
        Check(Linked(s,x,z),"the same walker can immediately greet another neighbour");
        s.Evaluate(z,6.2);
        z.X=2860;s.Evaluate(z,7);
        y.X=3780;s.Evaluate(y,8);
        s.Evaluate(x,34);
        Check(Free(s,x) && s.QuietEncounter(x,y,34),"a cooldown expiring during contact cannot trigger a late greeting");
        y.X=900;s.Evaluate(y,34.1);
        y.X=3780;s.Evaluate(y,34.2);
        Check(Linked(s,x,y) && s.QuietEncounter(z,x,34.2),"only a fresh encounter uses its own elapsed timer");
    }

    private static void Replace()
    {
        var s=new MeetingSpace(new Roll(0));
        var a=Start(s,6);
        a[0].X=250;a[2].X=430;
        a[1].X=1550;a[5].X=1730;
        a[3].X=2760;a[4].X=2940;
        foreach(var w in a) s.Evaluate(w,1);
        Check(Linked(s,a[0],a[2]) && Linked(s,a[1],a[5]) && Linked(s,a[3],a[4]),"three exchanges before removal");
        s.Detach(a[2]);
        Check(s.Registered==5 && s.At(2)==null && !a[2].Ready && Free(s,a[0]) &&
            Linked(s,a[1],a[5]) && Linked(s,a[3],a[4]),"removing one walker releases its partner only");
        s.Detach(a[4]);
        var newcomer=Place(s,4,430);
        s.Detach(a[4]); // late teardown of the old occupant of lane 4
        s.Evaluate(newcomer,1.3);
        Check(s.Registered==5 && s.At(4)==newcomer && Linked(s,a[0],newcomer) && Linked(s,a[1],a[5]),
            "a partner in a different lane can greet without reviving a stale registration");
    }

    private static void Adjacent()
    {
        var s=new MeetingSpace(new Roll(0));
        var a=Start(s,3);
        a[0].X=300;a[2].X=430;a[1].X=560;
        s.SetPair(0,1,Bond.Friend,NoticeRange.Wide);
        s.Evaluate(a[0],1);s.Evaluate(a[1],1);s.Evaluate(a[2],1);
        Check(Linked(s,a[0],a[2]) && Free(s,a[1]) && s.Count==1,"the nearest neighbour cannot greet two walkers");
        var other=a[0].Route with { Platform=a[0].Route.Platform with {Window=27} };
        a[0].Place(other,a[0].X,false);
        s.Evaluate(a[0],1.2);
        Check(Free(s,a[0]) && Free(s,a[2]),"leaving the ledge ends a greeting at nearby screen coordinates");
        s.Evaluate(a[1],1.4);
        Check(Linked(s,a[1],a[2]),"the released neighbour can greet the other adjacent walker");
    }

    private sealed class Desk(DesktopArea floor) : IEnvironmentSource,IDropSource,ILedgeProbe
    {
        public DesktopArea[] Windows=[];
        public Reading Read()=>new(floor,0);
        public DesktopArea? At(Point p)=>floor;
        public DesktopArea? Follow(nint id)=>Windows.FirstOrDefault(w=>w.Target==id) is {Target:not 0} w ? w:null;
        public bool Available(nint id)=>Follow(id)!=null;
        public IEnumerable<DesktopArea> Supports(DesktopArea area)=>Windows;
        public uint? WindowOwner(nint window)=>Available(window) ? 100u:0u;
    }

    // These cases go through WalkMotion. Each display has its own floor
    // observations, while all six walkers share one meeting space and clock.
    private sealed class Walk
    {
        public readonly Roll Rolls=new(1);
        public readonly MeetingSpace Space;
        public readonly Walker[] Pets=new Walker[6];
        public readonly WalkMotion[] Motions=new WalkMotion[6];
        public readonly WalkResult[] Drawn=new WalkResult[6];
        public readonly Scene[] Scenes;
        public double Time;

        public Walk(int displays,DesktopArea? window=null)
        {
            Space=new MeetingSpace(Rolls);
            Scenes=new Scene[displays];
            for(int i=0;i<displays;i++)
            {
                var work=new Rect(i*2000,0,displays==1 ? Floor.Work.Width:1950,1000);
                var desk=new Desk(new DesktopArea(work,1,Monitor:work));
                if(window is {} w) desk.Windows=[w];
                Scenes[i]=new Scene(desk);
            }
            for(int i=0;i<Pets.Length;i++)
            {
                var a=Pets[i]=Make(Space,i,seats:window==null);
                a.Options=window==null
                    ? new(true,8,Intensity.High,Intensity.Low,Intensity.Normal,Intensity.Off)
                    : new(true,8,Intensity.High,i==5 ? Intensity.High:Intensity.Off,Intensity.Off,Intensity.Off);
                Motions[i]=new(Body,i,new Random(44+i));
            }
        }

        public void Tick()
        {
            Time+=.05;
            foreach(var scene in Scenes)scene.Update(Time);
            for(int n=0;n<6;n++)
            {
                int i=Scenes.Length==1 ? n : 5-n;
                var scene=Scenes[i%Scenes.Length];
                var r=Drawn[i]=Motions[i].Advance(scene,scene.Area!.Value,Pets[i],default,false,false,.05,Time);
                Motions[i].RecordDrawing(r.Foot.X,r.Foot.Y);
            }
        }
        public void Until(Func<bool> ready,double seconds,string goal)
        {
            double end=Time+seconds;
            while(!ready() && Time<end)Tick();
            if(!ready())throw new Exception($"{goal} at {Time:F2}s: "+string.Join(" ",Pets.Select(p=>
                $"lane {p.Lane}: {p.X:F1}, side {p.Corner.Side}, partner {p.Corner.PartnerLane}, reacting {Space.IsReacting(p)}")));
        }
    }

    private static void Corners(int displays)
    {
        var t=new Walk(displays);
        var s=t.Space;
        var a=t.Pets;
        // Independent clocks, so one pair can pause while another is speaking.
        if(displays==3)
            for(int lane=0;lane<3;lane++) s.SetPair(lane,lane+3,(Bond)lane,NoticeRange.Normal);
        t.Until(()=>a.All(s.IsReacting),240,"three simultaneous seated exchanges");
        Check(s.CornerGreeting && s.CornerGreetings>=3 && t.Time>=CornerRest.Grace+CornerRest.TogetherAfter &&
            t.Drawn.All(r=>r.Sitting && r.Action.Perched),"three seated pairs on "+displays+" display(s)");
        foreach(var p in a)
        {
            if(s.Other(p) is not {} q || !Linked(s,p,q) || !p.Route.Aligned(q.Route) ||
               !p.Corner.LongWait || p.Corner.Side!=q.Corner.Side ||
               displays==1 && p.Corner.PartnerLane!=q.Lane ||
               displays>1 && p.Lane%displays!=q.Lane%displays ||
               a.Any(r=>p.Route.Aligned(r.Route) && r.X>Math.Min(p.X,q.X) && r.X<Math.Max(p.X,q.X)))
                throw new Exception($"non-adjacent or unpaired corner companion for lane {p.Lane}");
        }
        var touched=a[5];
        var partner=s.Other(touched)!;
        var others=a.Where(p=>p!=touched && p!=partner).ToArray();
        var x=touched.X;
        touched.Press(t.Time);
        touched.ReleasePress();
        touched.Tap(x,t.Time);
        Check(Free(s,touched) && Free(s,partner) && others.All(s.IsReacting) && s.CornerGreeting,
            "a seated tap leaves two independent exchanges on "+displays+" display(s)");
        t.Tick();
        Check(touched.Touching && t.Drawn[5].Sitting && touched.X==x,
            "a seated response keeps its contact and pose");
        t.Until(()=>Linked(s,touched,partner),40,"a new seated exchange after a tap");
    }

    private static void Mixed()
    {
        var t=new Walk(3);
        var s=t.Space;
        for(int i=0;i<3;i++) s.SetPair(i,i+3,(Bond)i,NoticeRange.Normal);
        t.Until(()=>t.Pets.All(s.IsReacting),240,"three exchanges before replacing a display");
        var remaining=t.Pets.Where(p=>p.Lane%3!=2).ToArray();
        s.Detach(t.Pets[2]);
        s.Detach(t.Pets[5]);
        var first=Place(s,5,640);
        var second=Place(s,2,820);
        t.Rolls.Outcome=0;
        s.SetPair(2,5,Bond.Rival,NoticeRange.Normal);
        s.Evaluate(first,t.Time);
        Check(Linked(s,first,second) && first.Reaction==Greeting.Glare && !first.Corner.Active &&
            s.CornerGreeting && remaining.All(s.IsReacting),
            "a new walking pair can exchange greetings during two seated conversations");
        var seated=remaining[0];
        var mate=s.Other(seated)!;
        Check(s.BeginDrag(seated,seated.X,t.Time),"a seated speaker can be lifted");
        foreach(var p in remaining) s.Evaluate(p,t.Time);
        s.Evaluate(first,t.Time);
        Check(Free(s,seated) && Free(s,mate) && remaining.Where(p=>p!=seated && p!=mate).All(s.IsReacting) &&
            Linked(s,first,second) && s.CornerGreeting,
            "lifting a speaker preserves the other walking and seated partners");
        s.SetMove(false,t.Time);
        s.SetMove(true,t.Time);
        Check(!s.Reacting && !s.CornerGreeting,"global move mode clears both kinds of greetings");
    }

    private static void PullDown()
    {
        var work=Floor.Work;
        var w=new DesktopArea(work,1,77,new Rect(250,835,3700,120),work);
        var t=new Walk(1,w);
        var a=t.Pets[5];
        t.Until(()=>t.Drawn[5].Foot.Mode==TravelMode.Jump && a.DragWindow==w.Target,50,"lane five rising");
        var scene=t.Scenes[0];var driver=t.Motions[5];var r=t.Drawn[5];
        var draw=SpriteLayout.Plan(driver.DisplayArea,r,Sample.Make(new Library().Groups[0][0]),r.Picture(a.Rails.Jump));
        var grip=new DirectDrag(scene);
        var point=new Point(draw.Center,draw.ContactY-32*r.Path.Scale);
        var lower=new Point(point.X,work.Bottom-24*r.Path.Scale);
        Check(grip.Press(a,point,draw,r.Path.Scale,r.Action.Pose,1,t.Time,new int[1]) &&
            grip.Track(a,driver,lower,t.Time) && t.Space.IsHeld(a),"the sixth walker can be pulled out of a real ascent");
        t.Tick();
        Check(t.Drawn[5].Foot.Mode==TravelMode.Held && !a.Booking.HasValue,"grabbing releases the reservation");
        grip.Finish(a,driver,scene,lower,t.Time);
        double released=t.Time;
        Check(!t.Space.Moving && t.Space.Avoids(w.Target) && !t.Space.Avoids(0) && !t.Space.Avoids(78),
            "only the selected window pauses on release");
        foreach(var p in t.Pets)p.Options=p.Options with {Jumping=Intensity.High};
        while(t.Time+.05<released+60)
        {
            t.Tick();
            for(int i=0;i<6;i++)
                if(t.Pets[i].Booking?.Id==w.Target || t.Drawn[i].Foot.Ground.Id==w.Target ||
                   t.Pets[i].Rail?.Area.Target==w.Target)
                    throw new Exception($"lane {i} reused a paused window after {t.Time-released:F2}s");
        }
        Check(t.Space.Avoids(w.Target),"all six respect the full first minute");
        t.Until(()=>t.Pets.Any(p=>p.Booking?.Id==w.Target),55,"the paused ledge becomes available");
        Check(!t.Space.Avoids(w.Target) && t.Time>=released+60,"normal reservations resume after the first minute");
    }

    public static void Run()
    {
        Pairs();
        for(int n=3;n<=6;n++) { Encounters(n,false); Encounters(n,true); }
        Reentry();
        Replace();
        Adjacent();
        PullDown();
        Mixed();
        Corners(3);
        Corners(1);
    }
}
