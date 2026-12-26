using static Avatar.ManualKeys;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckManualTransitions()
    {
        CheckTeamManualAir();
        TeamManualAirEdge();
        TeamManualGrip();
        TeamManualCatch();
        CheckTeamManualInertia();
        TeamManualInput();
        TeamManualLedge();
        TeamManualLife();
        TeamManualCrossing();
    }

    private static void CheckTeamManualAir()
    {
        // Start at full speed and land between two ticks, well clear of walls.
        foreach(int sign in new[]{-1,1})
        foreach(int hz in new[]{5,20,60,120})
        {
            var t=Controlled();
            var held=sign>0 ? Right:Left;
            SendControl(t,held);
            t.Tick(.2);
            double origin=t.Actor.X;
            SendControl(t,held|Jump);
            t.Tick(0);
            SendControl(t,held);
            for(int i=0;i<hz*4/5;i++)t.Tick(1d/hz);
            if(!CloseTo(t.Actor.X-origin,sign*120) || !CloseTo(t.Actor.X,t.At.Foot.X) ||
                t.At.Foot is not {Mode:TravelMode.Walking,Ground.Id:0,Y:1032} ||
                t.At.Action.Pose.Right!=(sign>0) || t.At.Action.Pose.Index<3 || t.Actor.InTransit)
                throw new Exception($"manual landing lost travel at {hz} Hz: expected {sign*120}, actual {t.Actor.X-origin}");
        }
        Check(true,"manual flight and following stride cover the full interval at 5 to 120 Hz");

        // At t=.6 s reverse or let go. One slow tick and two ticks split
        // exactly at contact must agree, including the velocity carried on.
        foreach(var held in new[]{Left,None})
        {
            var a=Controlled();
            var b=Controlled();
            foreach(var t in new[]{a,b})
            {
                SendControl(t,Right);
                t.Tick(.2);
                SendControl(t,Jump|Right);
                t.Tick(0);
                t.Tick(.2); t.Tick(.2); t.Tick(.2);
                SendControl(t,held);
            }
            a.Tick(.2);
            b.Tick(.08265);
            b.Tick(.11735);
            if(!CloseTo(a.Actor.X,b.Actor.X) || !CloseTo(a.Actor.Drive!.Velocity,b.Actor.Drive!.Velocity) ||
                a.At.Action.Pose.Right!=(held==None) || a.At.Foot.Mode!=TravelMode.Walking)
                throw new Exception($"manual landing changed {held} acceleration when time was split");
            a.Tick(.04); b.Tick(.04);
            if(!CloseTo(a.Actor.X,b.Actor.X))throw new Exception("manual next stride drift after contact");
        }
        Check(true,"manual release and reversal preserve ground acceleration across touchdown");
    }

    private static void TeamManualAirEdge()
    {
        // Reverse at 150 units/s, 3 units before the lateral boundary. At a
        // collision the remaining time accelerates the actor back inwards.
        var floor=Controlled().At.Foot.Ground;
        double contact=.26*(1-Math.Sqrt(1-6/(.26*150)));
        double expected=150*(.4-contact-.13);
        foreach(int sign in new[]{-1,1})
        foreach(int hz in new[]{5,20,60,120})
        {
            var edge=sign<0?floor.Left:floor.Right;
            var t=Controlled(edge-sign*(19.5+15+3));
            var toward=sign<0?Left:Right;
            SendControl(t,toward);
            t.Tick(.2);
            SendControl(t,toward|Jump);
            t.Tick(0);
            t.Tick(.1);
            if(t.At.Foot.Mode!=TravelMode.Jump || !CloseTo((edge-t.Actor.X)*sign,3))
                throw new Exception($"airborne boundary setup failed {edge} {t.Actor.X} {t.At.Foot.Mode}");
            SendControl(t,sign<0?Right:Left);
            for(int i=0;i<2*hz/5;i++)t.Tick(1d/hz);
            double travelled=(edge-t.Actor.X)*sign;
            if(!CloseTo(travelled,expected) || !CloseTo(t.Actor.X,t.At.Foot.X) ||
                !CloseTo(t.Actor.Drive!.Velocity,-sign*150) || t.At.Action.Pose.Right!=(sign<0) ||
                t.At.Foot.Mode!=TravelMode.Jump)
                throw new Exception($"airborne reversal at {hz} Hz expected {expected} actual {travelled}");
        }
        Check(true,"manual reversal uses both sides of an airborne wall contact at 5 to 120 Hz");
    }

    private static void TeamManualCatch()
    {
        foreach(bool rope in new[]{false,true})
        {
            var w=new World();
            w.Windows=[w.Edge(70,590,410,740,320)];
            foreach(bool raised in new[]{false,true})
            foreach(string exit in new[]{"down","space","cancel"})
            {
                double start=rope?1355:565;
                var t=Controlled(start,world:w);
                double floorY=t.At.Foot.Y;
                SendControl(t,Up);
                t.Tick(.016);
                if(raised)t.Tick(.016);
                var foot=t.At.Foot;
                string label=$"manual {(rope?"rope":"ladder")} catch {exit} raised={raised}";
                if(t.At.Climbing is not {Pose.Phase:RailPhase.Catch} c || c.Route.Rope!=rope ||
                    (foot.Y<floorY)!=raised || (foot.X!=start)!=raised)
                    throw new Exception(label+" missed its catch fixture");
                if(exit=="cancel")t.Actor.EndManual();
                else SendControl(t,exit=="down"?Down:Up|Jump);
                t.Tick(.020);
                if(!CloseTo(t.At.Foot.X,foot.X) || !CloseTo(t.At.Foot.Y,exit=="down"?floorY:foot.Y) ||
                   t.Actor.ManualActive!=(exit!="cancel") || t.At.Climbing!=null || t.Actor.Rail!=null ||
                   t.Actor.Booking!=null || t.Actor.Rails.Active)
                    throw new Exception(label+" displaced the contact or retained its rail");
                if(exit!="cancel" && (!raised || exit=="down"))
                {
                    if(t.At.Foot is not {Mode:TravelMode.Walking,Ground.Id:0})
                        throw new Exception(label+" missed the floor");
                    if(exit=="space")
                    {
                        SendControl(t,Up|Attack);
                        t.Tick(.016);
                        if(t.At.Action.Extra?.Art is not (>=13 and <=32))
                            throw new Exception(label+" swallowed a grounded attack");
                    }
                }
                else if(raised && t.At.Foot.Mode!=TravelMode.Falling)
                    throw new Exception(label+" failed to fall from the catch");
                else if(!raised && t.At.Foot.Mode is TravelMode.Jump or TravelMode.Falling)
                    throw new Exception(label+" invented a flight on the floor");
            }
            Check(true,$"manual {(rope?"rope":"ladder")} near catch releases at its own contact on Down, Space and cancel");
        }
    }

    private static void TeamManualGrip()
    {
        foreach(bool rope in new[]{false,true})
        {
            var w=new World();
            var window=w.Edge(70,590,410,740,320);
            w.Windows=[window];
            var t=Controlled(rope?1327:593,world:w);
            void Step(ManualKeys keys,double dt=.016)
            {
                SendControl(t,keys);
                t.Tick(dt);
            }
            Step(Up);
            if(t.At.Climbing?.Route.Rope!=rope)throw new Exception("manual re-entry fixture");
            Step(Up,.05);
            Step(Down,.10);
            if(t.At.Foot is not {Mode:TravelMode.Walking,Ground.Id:0} || t.Actor.Rail!=null)
                throw new Exception("manual descent did not finish on the floor");
            Step(Up);
            Check(t.At.Climbing?.Route.Rope==rope && t.Actor.Booking?.Id==70,
                $"manual {(rope?"rope":"ladder")} catches on the first Up after descending to the floor");

            Step(Up,.2);
            double height=t.At.Foot.Y;
            Step(Up|Down|Jump);
            if(t.At.Foot.Mode!=TravelMode.Falling || !CloseTo(height,t.At.Foot.Y))
                throw new Exception("manual release lost the last grip contact");
            Step(Up);
            Check(t.At.Foot.Mode==TravelMode.Falling && t.At.Foot.Y>height && t.Actor.Rail==null &&
                t.Actor.Booking==null && !t.Actor.Rails.Active,
                "releasing Down while holding Up after Space does not silently catch again");
            Step(None);
            height=t.At.Foot.Y;
            Step(Up);
            Check(t.At.Climbing?.Route.Rope==rope && CloseTo(t.At.Foot.Y,height),
                "a fresh Up press catches the same rail at the actual falling contact");

            t.WaitFor(()=>t.At.Climbing?.Pose.Phase==RailPhase.Crest);
            w.Windows=[];
            UntilGround(t);
            Check(t.At.Foot.Ground.Id==0 && t.Actor.Rail==null && t.Actor.Booking==null &&
                !t.Actor.Rails.Active,"removing the destination during the crest cannot leave a phantom ledge");
        }
    }

    private static void CheckTeamManualInertia()
    {
        // With 140 ms to full speed, travelling at top speed starts after
        // the equivalent of 70 ms lost to acceleration. Reverse 3 px from
        // the wall. Solve contact independently, then release for 130 ms.
        foreach(int sign in new[]{-1,1})
        foreach(int speed in new[]{75,100,125})
        foreach(int hz in new[]{5,20,60,120})
        {
            var t=Controlled(sign>0?1450:470);
            t.Actor.SpeedPercent=speed;
            double rate=150d*speed/100;
            double wall=sign>0?t.At.Foot.Ground.Right:t.At.Foot.Ground.Left;
            double seconds=((wall-t.Actor.X)*sign-3)/rate+.07;
            SendControl(t,sign>0?Right:Left);
            while(seconds>.2){t.Tick(.2);seconds-=.2;}
            t.Tick(seconds);
            if(!CloseTo((wall-t.Actor.X)*sign,3))
                throw new Exception("manual inertia fixture did not reach the braking point");
            SendControl(t,sign>0?Left:Right);
            for(int i=0;i<hz*2/5;i++)t.Tick(1d/hz);
            double hit=.14-Math.Sqrt(.14*.14-6*.14/rate);
            double retreat=rate*(.4-hit-.07);
            if(!CloseTo((wall-t.Actor.X)*sign,retreat) || t.At.Action.Pose.Right!=(sign<0))
                throw new Exception($"manual wall reversal {sign} {speed}% {hz} Hz expected {retreat} actual {(wall-t.Actor.X)*sign}");
            SendControl(t,None);
            for(int i=0;i<hz*2/5;i++)t.Tick(1d/hz);
            if(!CloseTo((wall-t.Actor.X)*sign,retreat+rate*.065) || t.At.Action.Pose.Index>=3 ||
               !t.Actor.ManualActive || t.At.Foot is not {Mode:TravelMode.Walking,Ground.Id:0})
                throw new Exception($"manual wall release {sign} {speed}% {hz} Hz");
        }
        Check(true,"manual floor reversals preserve time after hitting either wall and release consistently at 5 to 120 Hz");
    }

    private static void TeamManualInput()
    {
        foreach(bool window in new[]{false,true})
        {
            var world=new World();
            if(window)world.Windows=[world.Edge(42,360,510,1050,85)];
            var t=Controlled(810,window?510:1032,world);
            if(t.At.Foot.Ground.Id!=(window?42:0))throw new Exception("manual input fixture support");
            SendControl(t,Up|Down|Jump);
            SendControl(t,None);
            t.Tick(0);
            Check(t.At.Foot.Mode==TravelMode.Jump && t.At.AirFrame,
                $"manual opposite vertical directions keep a tapped jump neutral on {(window?"a ledge":"the floor")}");
        }

        var swing=Controlled();
        SendControl(swing,Up|Down|Right|Attack);
        SendControl(swing,None);
        swing.Tick(0);
        Check(swing.At.Action.Extra==swing.Actor.ManualFrames(13)[0].Frame && swing.At.Action.Pose.Right,
            "manual opposite vertical directions select a standing attack even after all keys are released");
        SendControl(swing,Left);
        swing.Tick(.15);
        swing.Tick(.15);
        Check(swing.At.Action.Extra==swing.Actor.ManualFrames(13)[2].Frame && swing.At.Action.Pose.Right,
            "manual turning during a swing preserves the final image and facing");
        SendControl(swing,Left|Attack);
        SendControl(swing,None);
        swing.Tick(.15);
        Check(swing.At.Action.Extra==swing.Actor.ManualFrames(24)[0].Frame && !swing.At.Action.Pose.Right,
            "manual a new tapped attack at the swing boundary starts the next clip facing the new direction");

        foreach(bool rope in new[]{false,true})
        {
            var world=new World();
            world.Windows=[world.Edge(70,590,410,740,320),world.Edge(71,210,960,1410,60)];
            var t=Controlled(rope?1327:593,world:world,scene:new Scene(new FocusSource(world)));
            SendControl(t,Up);
            for(int k=0;k<20;k++)t.Tick(.025);
            if(t.At.Climbing?.Route.Rope!=rope)throw new Exception("manual input fixture grip");
            double x=t.At.Foot.X;
            SendControl(t,(rope?Right:Left)|Jump);
            SendControl(t,None);
            t.Tick(.01);
            t.Tick(.04);
            Check(t.At.Foot.Mode==TravelMode.Falling && t.At.Action.Pose.Right==rope &&
                (rope?t.At.Foot.X>x+1:t.At.Foot.X<x-1),
                $"manual {(rope?"rope":"ladder")} release retains the direction of a sub-frame tap");
        }
    }

    // Change only the geometry after a real jump has already landed.
    // The next press falls inside the normal 160 ms support refresh interval.
    private static void TeamManualLedge()
    {
        foreach (string change in new[] { "moved", "drop", "closed", "covered", "front", "active", "open" })
        {
            var world = new World();
            var original = world.Edge(38,360,940,1010,88);
            world.Windows = [original];
            var source = new FocusSource(world) { FixedFloor=true };
            var t = Controlled(world:world,scene:new Scene(source));
            SendControl(t,Jump);
            SendControl(t,None);
            t.Tick(0);
            UntilGround(t);
            if (t.At.Foot is not { Mode:TravelMode.Walking, Ground.Id:38, X:850, Y:940 })
                throw new Exception("manual ledge fixture failed to reach the first support");
            switch (change)
            {
                case "moved":
                case "drop":
                    world.Windows = [world.Edge(38,404,920,1010,88)];
                    break;
                case "closed":
                    world.Windows = [];
                    break;
                case "covered":
                    world.Windows = [world.Edge(82,730,710,200,250) with { Target=0 },original];
                    break;
                case "front":
                    world.Windows = [world.Edge(82,730,710,200,250),original];
                    source.Active = 82;
                    break;
                case "active":
                    source.Active = 38;
                    break;
            }
            bool drop = change=="drop";
            bool moved = change=="moved" || drop;
            bool valid = moved || change=="open";
            double x = moved?894:850, y = moved?920:940;
            SendControl(t,drop?Down|Jump:Jump);
            t.Tick(.016);
            var launch = t.At.Foot;
            Check(launch.X==x && launch.Y==y && t.Actor.ManualActive==valid &&
                launch.Mode==(valid && !drop?TravelMode.Jump:TravelMode.Falling),
                $"manual ledge {change} validates the launch at the current foot on the first tick");
            UntilGround(t);
            bool onLedge = valid && !drop;
            Check(t.At.Foot.X==x && t.At.Foot.Y==(onLedge?y:1032) &&
                t.At.Foot.Ground.Id==(onLedge?38:0) && t.Actor.ManualActive==valid,
                $"manual ledge {change} restores only the surviving and exposed support");
        }
        foreach (bool resized in new[] { false,true })
        {
            var world = new World();
            world.Windows = [world.Edge(38,360,940,1010,88)];
            var t = Controlled(1220,940,world,scene:new Scene(new FocusSource(world) { FixedFloor=true }));
            if (t.At.Foot is not { Ground.Id:38, Ground.Right:1221, X:1220, Y:940 })
                throw new Exception("manual ledge fixture needs one point before the right boundary");
            if (resized) world.Windows = [world.Edge(38,360,940,1110,88)];
            SendControl(t,Right);
            t.Tick(.08);
            if (resized) t.Tick(.08);
            Check(t.Actor.ManualActive && (resized
                ? t.At.Foot is { Mode:TravelMode.Walking, Ground.Id:38, X:>1221, Y:940 }
                : t.At.Foot is { Mode:TravelMode.Falling, X:1221, Y:940 }),
                $"manual ledge walks off only a real boundary after resize={resized}");
        }
    }

    // There can be two native commands in a single draw interval.
    private static void TeamManualLife()
    {
        var t=Controlled();
        var actor=t.Actor;
        var first=actor.Drive!;
        SendControl(t,Right|Attack);
        Check(actor.BeginManual() && ReferenceEquals(first,actor.Drive) && first.Direction==1,
            "manual re-entry while valid preserves the same controls and held direction");
        t.Space.Plan.Choose(DayMode.Work,null,t.Time);
        Check(!actor.BeginManual() && !actor.ManualActive && t.Space.Controlled==null &&
            !actor.SetManual((int)Left) && first.Direction==0 && first.Consume()==(None,None),
            "manual re-entry between mode choice and drawing rejects the stale session and clears its keys");
        Check(actor.BeginManual() && actor.Drive!=first && actor.Drive?.Direction==0 &&
            actor.Drive?.Consume()==(None,None),"manual fresh control never inherits the previous attack");

        t=Controlled();
        actor=t.Actor;
        actor.EndManual();
        var target=t.World.Edge(42,700,300,740,237);
        t.Space.Plan.Choose(DayMode.Hunt,target,t.Time);
        if(!actor.BeginManual())throw new Exception("manual hunt setup");
        t.Space.Plan.UpdateTarget(null);
        t.Space.Plan.UpdateTarget(target);
        Check(actor.BeginManual() && actor.SetManual((int)Right),
            "manual a missed scan and the same selection preserve control");
        t.Space.Plan.UpdateTarget(null);
        t.Space.Plan.EndTarget();
        Check(!actor.BeginManual() && !actor.ManualActive && t.Space.Controlled==null,
            "manual retiring an absent owner prevents re-entry before the next frame");

        t=Controlled();
        actor=t.Actor;
        actor.Occluded=true;
        Check(!actor.BeginManual() && !actor.ManualActive && t.Space.Controlled==null &&
            !actor.SetManual((int)Attack),"manual newly protected pixels retire control even on a repeated begin");
        actor.Occluded=false;
        Check(actor.BeginManual() && actor.Drive?.Direction==0,
            "manual uncover allows a separate explicit start");
        t.Space.Detach(actor);
        var replacement=new Tour(t.World,112,space:t.Space,lane:actor.Lane);
        replacement.Tick();
        if(!replacement.Actor.BeginManual())throw new Exception("manual replacement setup");
        actor.EndManual();
        Check(!actor.BeginManual() && !actor.SetManual(0) && replacement.Actor.SetManual((int)Right) &&
            t.Space.Controlled==replacement.Actor,"manual late input and release cannot steal the replacement's lane");
    }

    private static void TeamManualCrossing()
    {
        var t=Controlled(-335,866,scene:new Scene(new SideBySide(west,east)));
        SendControl(t,Right);
        t.WaitFor(()=>t.Motion.CrossingDisplay && t.Actor.X>=-40,300);
        SendControl(t,None);
        t.Tick(.2);
        double x=t.Actor.X;
        foreach(var action in new[]{Jump,Attack,Up,Down,Down|Attack})
        {
            SendControl(t,action);
            t.Tick(.016);
            SendControl(t,None);
            t.Tick(.016);
            if(!t.Motion.CrossingDisplay || !t.Actor.ManualStatus.Contains("좌우") ||
                t.Actor.X!=x || t.At.Foot.Flying || t.At.Climbing!=null || t.At.Action.Extra!=null)
                throw new Exception("a seam action must explain the horizontal-only crossing and stay at the same contact");
        }
        SendControl(t,Right);
        t.WaitFor(()=>t.Motion.DisplayArea==east && !t.Motion.CrossingDisplay && t.Actor.X>400,220);
        SendControl(t,None);
        t.Tick(.2);
        Check(t.Actor.ManualStatus==ManualDrive.Ready && t.At.Action.Extra==null &&
            t.At.Foot.Mode==TravelMode.Walking && !t.Actor.Drive!.Attacking,
            "manual crossing restores the normal guide with no delayed attack or jump");
        SendControl(t,Attack);
        t.Tick(.016);
        Check(t.At.Action.Extra?.Art==13 && t.Actor.Drive!.Attacking,
            "the next fresh attack after a display crossing works immediately");
    }
}
