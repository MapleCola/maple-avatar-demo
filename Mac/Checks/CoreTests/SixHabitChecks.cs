using System.Windows;

namespace Avatar;

internal static class SixHabitChecks
{
    private sealed class Roll(bool right=false) : Random
    {
        private int draws;
        public override double NextDouble()=>++draws<=2 || !right ? 0 : .999;
        public override int Next(int maxValue)=>0;
    }

    private sealed class Desk : IEnvironmentSource, IDropSource
    {
        public Reading Read()=>new(Area,0);
        public DesktopArea? At(Point cursor)=>Area;
        public DesktopArea? Follow(nint handle)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
    }

    private static readonly DesktopArea Area=new(new Rect(0,0,1920,1032),1);
    private static readonly Rect Body=new(116,108,68,92);
    private static readonly WalkTrack Path=WalkTrack.Place(Area,Body,0,out _,true);
    private static readonly Corridor Floor=Corridor.For(Area,Path,false);
    private static readonly Ground Grounded=Ground.Of(Floor);

    private static Walker Add(MeetingSpace space,int lane,double x,Random? rng=null)
    {
        var faces=new GreetingFrames(new RestFrames(new Library()));
        var actor=new Walker(lane,space,faces,()=>{},rng??new Random(1103+890*lane));
        space.Attach(actor);
        // Initialize on separate supports so placing the test group does
        // not spend their first greeting or change the chosen partner.
        actor.Advance(Floor with {Platform=Floor.Platform with {Window=80+lane}},Path,default,false,0,0);
        actor.Place(Floor,x,false);
        actor.NewPath();
        return actor;
    }

    private static void ExitTowardOpenFloor(int side,NoticeRange range)
    {
        var space=new MeetingSpace { Range=range };
        var outer=Add(space,0,960+side*877);
        var inner=Add(space,1,960+side*721);
        var scene=new Scene(new Desk());
        var trips=new[] {new Excursion(Body,0),new Excursion(Body,1)};
        Walker[] pair=[outer,inner];
        for(int i=0;i<650;i++)
        {
            double now=i*.1;
            scene.Update(now);
            foreach(var actor in pair)
            {
                if(!actor.Corner.Update(trips[actor.Lane],scene,Area,actor,Grounded,false,true,false,.1,now))
                    continue;
                actor.X=actor.Corner.Target;
                actor.Corner.Arrive(now,true);
            }
            if(outer.Corner.Waiting && inner.Corner.Waiting && outer.Corner.Side==inner.Corner.Side) break;
        }
        Checks.Check(inner.Corner.Waiting && outer.Corner.Waiting && inner.Corner.Side==side &&
            outer.Corner.Side==side && (outer.X-inner.X)*side>0,"shared starting corner with the outer walker still seated");
        // Bias the picker toward the narrow space behind the departing
        // walker, as when it was facing its seated partner a frame ago.
        var goals=new WalkGoals(new Roll(side>0));
        goals.Observe(inner,true,.025,0);
        inner.Corner.Clear();
        goals.Observe(inner,true,.025,0);
        double next=goals.Destination(Grounded,inner.X,side>0,inner.Trait,actor:inner);
        Checks.Check((next-inner.X)*side<0,"first goal leaves room for a seated partner on either side");
    }

    private static void SpaceAtDestination()
    {
        var space=new MeetingSpace();
        var pet=Add(space,0,900);
        double Pick()=>new WalkGoals(new Roll()).Destination(Grounded,pet.X,true,pet.Trait,actor:pet);
        double original=Pick();
        var occupant=Add(space,1,original);
        Checks.Check(Pick()==original,"a pair retains its existing choice of ordinary destinations");
        Add(space,5,1770);
        Checks.Check(Math.Abs(Pick()-original)>40,"a larger group prefers an open stop over an occupied one");
        occupant.Place(Floor with {Platform=Floor.Platform with {Window=76,Floor=500}},original,false);
        Checks.Check(Pick()==original,"a walker on a different support does not discourage the same horizontal stop");
    }

    private static bool LearnsDuringPause(bool occupied)
    {
        var space=new MeetingSpace(new Roll());
        var pet=Add(space,0,900,new Roll());
        var closest=Add(space,1,1250);
        var farther=Add(space,5,1600);
        space.SetPair(0,1,Bond.Friend,NoticeRange.Close);
        space.SetPair(0,5,Bond.Shy,NoticeRange.Wide);
        var shelf=Floor with {Platform=Floor.Platform with {Window=78,Floor=500}};
        closest.Place(shelf,1250,false);
        farther.Place(shelf,1600,false);
        int tick=0;
        void Step()=>pet.Advance(Floor,Path,default,false,.025,++tick*.025);
        do Step(); while(tick<500 && (pet.Walked<24 || pet.Remaining>0));
        if(tick==500 || !Grounded.Supports(pet.X+160) || !Grounded.Supports(pet.X-240))
            throw new Exception("expected a freely reached resting place with room on both sides");
        Step();
        closest.Place(Floor,pet.X+160,false);
        if(occupied) farther.Place(Floor,pet.X-240,false);
        for(int i=0;i<30;i++) Step();
        return pet.Refuge.Learned;
    }

    public static void Run()
    {
        ExitTowardOpenFloor(1,NoticeRange.Normal);
        ExitTowardOpenFloor(-1,NoticeRange.Close);
        SpaceAtDestination();
        Checks.Check(LearnsDuringPause(false) && !LearnsDuringPause(true),
            "a farther walker entering notice range during a pause prevents learning from that stop");
        var space=new MeetingSpace(new Roll());
        var a=Add(space,0,900);
        var closest=Add(space,1,1060);
        var left=Add(space,2,1300);
        var right=Add(space,3,1450);
        var spare=Add(space,4,1810);
        var sixth=Add(space,5,192);
        space.SetPair(0,1,Bond.Friend,NoticeRange.Close);
        space.SetPair(0,5,Bond.Shy,NoticeRange.Wide);
        for(int i=0;i<3;i++) a.Refuge.Rested(Floor,192);
        double? Visit()=>a.Refuge.Visit(a,Grounded,new Roll());
        Checks.Check(space.Other(a)==closest && Visit()==null,"a distant sixth walker can occupy the chosen refuge");
        sixth.Place(Floor with {Platform=Floor.Platform with {Window=75,Floor=500}},192,false);
        Checks.Check(Visit()==192,"a peer above the same place on another ledge does not reserve the floor");
        space.Evaluate(left,10);
        Checks.Check(space.IsReacting(left) && space.IsReacting(right) && !space.IsReacting(a),
            "two peers can greet independently of a free walker");
        var goals=new WalkGoals(new Roll());
        goals.Observe(a,true,.025,0);
        Checks.Check(goals.Destination(Grounded,a.X,false,a.Trait,actor:a)==192 && goals.Visiting,
            "an unrelated greeting does not cancel a voluntary return");
        sixth.Place(Floor,680,false);
        goals.Observe(a,true,.025,0);
        Checks.Check(space.Other(a)==closest && !goals.Visiting,
            "a farther peer with a wide notice range interrupts the return");
        var faces=new GreetingFrames(new RestFrames(new Library()));
        bool LooksRight(Bond bond)
        {
            space.SetPair(0,5,bond,NoticeRange.Wide);
            var life=new LocalLife(new Random(37));
            life.Pause(a,faces,1.6,11);
            return life.Still(a.X,true,.33,.88).Pose.Right;
        }
        Checks.Check(LooksRight(Bond.Shy) && !LooksRight(Bond.Rival),
            "a life gesture follows the pair in range and their own relationship");
        space.Detach(spare);
        space.Detach(closest);
        sixth.X=192;
        Checks.Check(Visit()==null,"empty lanes never hide the occupant of a later lane");
    }
}
