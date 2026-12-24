namespace Avatar;
internal static partial class Checks
{
    private static void CheckMotivation()
    {
        PoseHistory poses=default;
        bool cycles=true;
        for(int n=2;n<=6;n++){
            poses=default;
            for(int k=0;k<n*2-1;k++)poses.Record((BreakPose)(k%n));
            cycles &= poses.Penalty((BreakPose)(n-1))>1.5 && poses.Penalty(BreakPose.Bounce)==0;
        }
        Check(cycles,"two to six step loops have a soft cost without penalizing unrelated poses");
        poses=default;
        poses.Record(BreakPose.Sit);
        Check(poses.Penalty(BreakPose.Look)==0 && poses.Penalty(BreakPose.Sit)>2,"history has no phantom poses after reset");
        var a=new Motivation(new Random(211));
        var b=new Motivation(new Random(211));
        var initial=a.Fatigue;
        for(int i=1;i<=240;i++){
            a.Advance(.05,i*6,Temper.Steady,false,false,false);
            b.Advance(.05,0,Temper.Steady,true,false,false);
        }
        Check(a.Fatigue>initial && b.Fatigue<initial, "walking costs energy and idle time restores it");
        double tired=a.Fatigue;
        for(int i=0;i<160;i++)a.Advance(.05,1440,Temper.Steady,false,true,false);
        Check(a.Fatigue<tired, "seated rest restores energy");
        double prior=b.Curiosity;
        b.NoticeChange();
        Check(b.Curiosity>prior,"new geometry can arouse interest");
        var c=new Motivation(new Random(21));
        var e=new Motivation(new Random(21));
        c.Arrived(1,false);e.Arrived(4,true);
        Check(e.Curiosity<=c.Curiosity && e.Fatigue>c.Fatigue,"repeat visits satisfy curiosity and climbing costs more than jumping");
        var spent=e.Fatigue;
        e.Hop();
        Check(e.Fatigue>spent, "short bounce costs energy");
        var hold=(e.Fatigue,e.Curiosity);
        e.Advance(1,10000,Temper.Calm,false,false,false);
        e.Advance(.05,20000,Temper.Calm,false,false,true);
        e.Advance(0,0,Temper.Calm,false,false,false);
        Check(hold==(e.Fatigue,e.Curiosity),"no effort on suspension, drag or a frozen tick");
        for(int i=1;i<=72000;i++)e.Advance(.1,i*15,Temper.Lively,false,false,false);
        Check(e.Fatigue==1 && e.Curiosity==1 && e.SeatUrge==4,"upper bounds after two virtual hours");
        for(int i=0;i<100;i++)e.Arrived(4,true);
        for(int i=0;i<1800;i++)e.Advance(.1,1080000,Temper.Steady,true,false,false);
        Check(e.Fatigue==0 && Math.Abs(e.Curiosity-.38)<.001 && e.SeatUrge==0,"no accrued debt during extended absence");
        c.Reset();
        Check(c.SeatUrge==0 && c.Curiosity>0 && c.Fatigue<.52,"reset clears old drive state");
        var ground=new Ground(1,0,1500,600,1);
        double low=0,high=0;
        for(int i=0;i<300;i++){
            low+=new WalkGoals(new Random(i)).Destination(ground,50,true,Temper.Steady,0);
            high+=new WalkGoals(new Random(i)).Destination(ground,50,true,Temper.Steady,1);
        }
        Check(high>low+18000,"exploration shifts travel distance with matched seeds");
        var rest=new RestFrames(new Library());
        rest.Seat.Frame=Sample.Make(rest.Seat);
        foreach(var s in rest.Expressions)s.Frame=Sample.Make(s);
        var seatedSmile=rest.SeatedSlot(Greeting.Smile)!;
        rest.Store(seatedSmile,Sample.Make(seatedSmile));
        var first=new HashSet<int>();var patterns=new HashSet<string>();
        int all=0;
        for(int seed=0;seed<128;seed++){
            var cycle=new WalkCycle(0,new Random(seed));
            var times=new List<int>();var frames=new HashSet<Frame>();
            Frame? lastFace=null;
            for(int i=1;i<=690;i++){
                var w=cycle.Advance(.06,true,rest);
                if(w.Extra is {} frame)frames.Add(frame);
                if(lastFace!=null && !w.Seated)throw new Exception("stood up during a seated expression");
                if(lastFace!=w.Extra)times.Add(i);
                lastFace=w.Extra;
            }
            if(frames.Count==5 && frames.Contains(seatedSmile.Frame!))all++;
            first.Add(times[0]);patterns.Add(string.Join(",",times));
        }
        Check(all==128,"all expressions reached in 128 independent rest schedules");
        Check(first.Count>28 && patterns.Count>=125,"rest entry and seated expressions vary across matched trials");
        var l=new LocalLife(new Random(521));var f=new GreetingFrames(rest);
        foreach(var s in f.Slots)s.Frame=Sample.Make(s);
        var reactions=Enumerable.Range(0,50).Select(_=>l.Hello(Greeting.Smile,f,Bond.Friend)).ToArray();
        int switches=reactions.Zip(reactions.Skip(1)).Count(t=>t.First!=t.Second);
        Check(switches>4 && switches<47,"friendly faces can repeat without mechanically alternating");
        // The loop, including motivation updates, must remain allocation free.
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=1;i<=60000;i++)c.Advance(.025,i,Temper.Calm,false,false,false);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0,"no managed allocation for 60,000 motivation updates");
    }
}
