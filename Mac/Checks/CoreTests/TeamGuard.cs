namespace Avatar;

internal static partial class Checks
{
    // These are synthetic geometry packets. An exclusion removes only the
    // ledge handle. The same rectangle still covers anything behind it.
    private static void CheckTeamGuard()
    {
        var previous=WindowsSource.Live;
        try
        {
            CheckGuardedGrip();
            foreach(string cause in new[]{"unrelated","front","selected","excluded"})
            {
                var source=new WindowsSource();
                void Load(int revision,bool hidden=false,bool focus=false)
                {
                    if(!source.Sync([0,0,1,2,0,0,0,0, 0,0,1920,1032,0,0,1920,1080,
                        11,0,10,350,290,135, hidden ? 0:22,0,360,510,1050,85,
                        0,17,revision,focus ? 22:11,-0x46524F4E,focus ? 2:1]))
                        throw new Exception("guard fixture packet rejected");
                }
                Load(1);
                var t=Controlled(810,510,scene:new Scene(source));
                if(t.At.Foot is not {Ground.Id:22,Mode:TravelMode.Walking} ||
                   t.Scene.Follow(22) is not {} ledge)
                    throw new Exception("guard fixture missing initial ledge");
                // The key edge was accepted before the new protection was seen.
                // It must not launch from a ledge whose permission was revoked.
                SendControl(t,ManualKeys.Jump);
                if(cause=="selected")t.Space.Plan.Choose(DayMode.Game,ledge,t.Time);
                else if(cause=="front")Load(1,focus:true);
                else Load(2,hidden:cause=="excluded");
                var first=t.Tick(.025);
                if(cause=="unrelated")
                {
                    Check(t.Actor.ManualActive && first.Foot.Mode==TravelMode.Jump,
                        "guard · changing another rule keeps a valid jump");
                    continue;
                }
                Check(first.Foot is {Mode:TravelMode.Falling,Ground.Id:0} &&
                    CloseTo(first.Foot.X,810) && CloseTo(first.Foot.Y,510) &&
                    !t.Actor.ManualActive && t.Space.Controlled==null && !t.Actor.SetManual(0),
                    "guard · "+cause+" revokes a queued jump on the first protected frame");
                UntilGround(t);
                Check(t.At.Foot is {Ground.Id:0,Y:1032} && !t.Actor.InTransit &&
                    t.Space.Avoids(22)==(cause=="selected"),
                    "guard · "+cause+" leaves no extra pull-down cooldown");
                t.Space.Plan.Choose(DayMode.Free,null,t.Time);
                Load(3);
                t.Tick(.025);
                t.Drop(810,510,ManualArt.Value.Groups[0][0].Frame!);
                UntilGround(t);
                Check(t.At.Foot is {Ground.Id:22,Y:510} && !t.Actor.ManualActive && t.Actor.BeginManual(),
                    "guard · "+cause+" permits a fresh drop and a fresh input owner after release");
                t.Actor.EndManual();
            }
        }
        finally { WindowsSource.Live=previous; }
    }

    private static void CheckGuardedGrip()
    {
        foreach(string kind in new[]{"ladder","rope","automatic","standing","reserved rail","reserved jump"})
        {
            var source=new WindowsSource();
            void Load(int revision,bool hidden=false)
            {
                if(!source.Sync([0,0,1,2,0,0,0,0, 0,0,1920,1032,0,0,1920,1080,
                    11,0,10,350,290,135, hidden ? 0:70,0,590,410,740,320,
                    0,17,revision,11,-0x46524F4E,1]))
                    throw new Exception("guard rail packet rejected");
            }
            Load(1);
            bool standing=kind=="standing",automatic=kind=="automatic";
            var t=Controlled(standing ? 820:kind=="rope" ? 1327:593,standing ? 410:1032,scene:new Scene(source));
            if(kind is "reserved rail" or "reserved jump")
            {
                t.Actor.EndManual();
                bool rail=kind=="reserved rail";
                t.Actor.Options=new(true,8,Intensity.High,rail ? Intensity.Off:Intensity.High,Intensity.Off,
                    rail ? Intensity.High:Intensity.Off);
                t.WaitFor(()=>t.Actor.Booking?.Id==70 && !t.Actor.InTransit,2400);
                Load(2,hidden:true);
                t.Tick(.025);
                Check(t.Actor.Booking==null && t.Actor.Rail==null && !t.Actor.Rails.Active &&
                    t.Actor.Approach==null && !t.Actor.InTransit && t.At.Foot.Ground.Id==0,
                    "guard · "+kind+" cancels the approach when its destination is excluded");
                continue;
            }
            if(automatic || standing)t.Actor.EndManual();
            if(standing)
            {
                t.Tick(.025);
                if(t.At.Foot.Ground.Id!=70)throw new Exception("guard support unavailable");
            }
            else
            {
                if(automatic)
                {
                    t.Actor.Options=new(true,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
                    t.WaitFor(()=>t.At.Climbing.HasValue,2400);
                }
                else
                {
                    SendControl(t,ManualKeys.Up);
                    t.Tick(.025);
                    if(t.At.Climbing?.Route.Rope!=(kind=="rope"))
                        throw new Exception("guard grip unavailable "+kind);
                }
                t.Tick(.05);
                if(t.At.Climbing==null || t.At.Foot.Y>=1032)throw new Exception("guard failed to rise");
            }
            double x=t.At.Foot.X,y=t.At.Foot.Y;
            if(automatic)
            {
                x+=.25;
                y-=.5;
                t.Motion.RecordDrawing(x,y);
            }
            Load(2,hidden:true);
            var result=t.Tick(.025);
            Check(result.Foot is {Ground.Id:0,Mode:TravelMode.Falling} && result.Climbing==null &&
                CloseTo(result.Foot.X,x) && CloseTo(result.Foot.Y,y) && !t.Actor.ManualActive &&
                t.Actor.Rail==null && t.Actor.Booking==null && !t.Actor.Rails.Active,
                "guard · "+kind+" releases newly excluded support at the visible contact");
        }
    }
}
