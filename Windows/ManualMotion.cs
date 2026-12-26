using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal sealed partial class ManualDrive
{
    internal double Velocity, WalkPhase, Standing;
    internal bool Airborne, Jumping;
    internal AirPath Flight;
    internal double Age;
    internal nint Ignore;
    internal readonly List<DesktopArea> Landings=new(8);
    internal FrameRoute? Rail;
    internal bool WaitForUpRelease;
    internal void ReleaseGrip()
    {
        Rail=null;
        // Opposite directions cancel motion, but Up may still be held.
        WaitForUpRelease=(held&ManualKeys.Up)!=0;
    }
    internal double HandDistance, Crest=-1, CheckRail, CheckFloor, LastSurveyX=double.NaN;
    internal double Y,CatchX,CatchTime;

    private static double Ramp(bool air)=>air ? .26:.14;

    // A reversal can reach the wall and move back inside the same tick.
    // Keep the time after contact and count both parts of the stride.
    internal static double MoveWithin(ref double velocity,double start,double left,double right,
        double top,int direction,double dt,bool air,out double stride)
    {
        if(left>=right){stride=0;velocity=0;return (left+right)*.5;}
        double origin=start,via=start;
        if(direction*velocity<0 && dt>0 && top>0 && start>=left && start<=right)
        {
            double speed=Math.Abs(velocity), turn=speed*Ramp(air)/top;
            double peak=speed*turn*.5, edge=velocity>0?right:left, gap=Math.Abs(edge-start);
            if(gap<peak)
            {
                double hit=2*gap/(speed*(1+Math.Sqrt(1-gap/peak)));
                if(hit<=dt){origin=via=edge;dt-=hit;velocity=0;}
            }
            else if(turn<dt)via=start-direction*peak;
        }
        double raw=origin+Move(ref velocity,top,direction,dt,air);
        double x=Math.Clamp(raw,left,right);
        if(raw!=x || x==left && velocity<0 || x==right && velocity>0)velocity=0;
        stride=Math.Abs(via-start)+Math.Abs(x-via);
        return x;
    }

    // Exact distance under constant acceleration, then coasting for the
    // unused part of the tick. Reversing changes the gaze before the speed.
    internal static double Move(ref double velocity,double top,int direction,double dt,bool air)
    {
        if(dt<=0 || top<=0)return 0;
        double goal=direction*top;
        double delay=direction==0 ? (air ? 2.4:.13):Ramp(air);
        double duration=Math.Abs(goal-velocity)*delay/top;
        double change=Math.Min(dt,duration);
        double next=change>=duration?goal:velocity+(goal-velocity)*change/duration;
        double distance=(velocity+next)*.5*change+goal*(dt-change);
        velocity=next;
        return distance;
    }

    internal int WalkPose(Walker actor,double stride,double rate,double dt)
    {
        if(stride>.00001)
        {
            WalkPhase=(WalkPhase+actor.Tempo.Fps*stride/rate)%4;
            Standing=0;
            return 3+(int)WalkPhase;
        }
        return MotionV4.Stand((Standing+=dt)*1000);
    }
}

internal sealed partial class WalkMotion
{
    private ManualDrive? steering;
    private bool manualDrop;

    private static WalkResult CachedFlight(Walker actor,WalkResult result)
    {
        var air=ManualDrive.Picture(actor,6);
        return result with {CachedAirOnly=true,AirFrame=air!=null,Action=result.Action with {Extra=air}};
    }

    private bool TryManualFrame(Scene scene,Walker actor,ref double dt,double now,bool idle,out WalkResult result)
    {
        result=default;
        var drive=actor.Drive;
        if(drive!=null && (!drive.Valid(actor) || idle || !started || onPopup || grip!=null ||
            ascentRun!=null || takeoff!=null || size!=actor.SizePercent ||
            scene.Block.BlocksTravel(DisplayArea.Work)))
        {
            actor.EndManual();
            drive=null;
        }
        if(steering!=drive)
        {
            // A drag has its own visible release point. An interrupted jump
            // or climb drops vertically from the actual foot, never a queued
            // landing or a nearby window slightly above the foot.
            if(steering is {} prior && (prior.Airborne || prior.Rail!=null) && grip==null)
            {
                RecoverManual(scene,actor,prior,now);
                dt=0;
            }
            steering=drive;
            if(drive!=null)
            {
                excursion.Cancel(actor,true);
                pinned=DisplayArea;
                followAt=inspectAt=0;
                walkedSeconds=lastStrideRate=0;
                landingPointerHop=false;
                firstBlock=default;
                avoid=false;
            }
        }
        if(drive==null)return false;

        actor.ManualTime(now);
        dt=MotionV4.Delta(dt);
        placement=scene.Placement;
        var (jump,attack)=drive.Consume();
        int direction=drive.Direction;
        if(CrossingDisplay && TryDisplayWalk(scene,actor,direction,dt,now,out result))
        {
            drive.Hint=CrossingDisplay ? "두 화면에 걸쳐 있을 때는 좌우로만 움직여요." : drive.Guide;
            return true;
        }

        if(drive.Airborne || drive.Rail!=null)
        {
            if(now>=drive.CheckFloor)
            {
                drive.CheckFloor=now+.24;
                if(scene.SupportFloor(new(actor.X,drive.Y),DisplayArea)!=DisplayArea.Floor)
                {
                    actor.EndManual();
                    RecoverManual(scene,actor,drive,now);
                    steering=null;
                    dt=0;
                    return false;
                }
            }
            if(drive.Rail is {} rail)
            {
                if(!CheckGrip(scene,actor,drive,rail,now,dt))
                {
                    actor.EndManual();
                    RecoverManual(scene,actor,drive,now);
                    steering=null;
                    dt=0;
                    return false;
                }
                result=StepGrip(scene,actor,drive,rail,jump,dt,now);
            }
            else if(TryGrip(scene,actor,drive,now,out result))return true;
            else result=StepAir(scene,actor,drive,dt,now);
            return true;
        }

        // Reuse ordinary pin validation, including the original relative
        // position of the foot on a translated or resized window.
        // Recheck the departure once when a jump, drop or step would leave
        // a cached window edge. A resize can put ground under that step.
        if(DisplayArea.Target!=0)
        {
            double sample=drive.Velocity;
            if(jump!=0 || !drive.Down && !drive.Attacking && !transit.Point.Ground.Supports(
                actor.X+ManualDrive.Move(ref sample,MotionV4.Rate(actor.SpeedPercent)*preferred.TravelScale,direction,dt,false)))
                followAt=inspectAt=now;
        }
        lostSupport=carried=false;
        var area=FollowPin(scene,DisplayArea,actor,now,dt);
        if(lostSupport || area.Floor!=DisplayArea.Floor || actor.Space.Avoids(area.Target))
        {
            actor.EndManual();
            steering=null;
            followAt=0;
            if(lostSupport || area.Target!=0 && actor.Space.Avoids(area.Target))
            {
                drive.Y=transit.Point.Y;
                drive.Ignore=DisplayArea.Target;
                RecoverManual(scene,actor,drive,now);
            }
            else if(carried)
            {
                // FollowPin has already transformed this foot into the new
                // display's coordinates. Do not apply the translation twice.
                SetManualGround(actor,area,pinnedPart,actor.X,now);
            }
            dt=0;
            return false;
        }
        if(carried || previous!=area || solo!=(actor.Space.Registered==1))
        {
            solo=actor.Space.Registered==1;
            SetManualGround(actor,area,pinnedPart,actor.X,now);
            if(carried)dt=0;
        }
        var ground=transit.Point.Ground;
        if(drive.AttackFrame(actor,dt,area,preferred,ground) is {} swing)
        {
            result=new(preferred,swing,transit.Point,false,false);
            return true;
        }
        int look=ManualDrive.DirectionOf(jump!=0?jump:attack!=0?attack:0);
        actor.FaceJump(look!=0?look:direction);
        if(jump!=0)
        {
            bool down=ManualDrive.DownOf(jump);
            if(down && ground.Id!=0)
            {
                result=StartAir(scene,actor,drive,ground.Y,false,ground.Id);
                return true;
            }
            if(!down && CanLaunch(actor,ground,drive))
            {
                if(drive.Velocity==0 && look!=0)
                    drive.Velocity=look*MotionV4.Rate(actor.SpeedPercent)*bottom.TravelScale*.35;
                result=StartAir(scene,actor,drive,ground.Y,true,0);
                return true;
            }
        }
        if(attack!=0 && drive.StartAttack(actor,area,preferred,ground,ManualDrive.DownOf(attack)) &&
           drive.AttackFrame(actor,0,area,preferred,ground) is {} firstCell)
        {
            drive.Velocity=0;
            result=new(preferred,firstCell,transit.Point,false,false);
            return true;
        }
        if(drive.Down)
        {
            drive.Velocity=0;
            var prone=drive.Crouch(actor,area,preferred,ground,out double rise);
            drive.Prone=prone!=null;
            result=new(preferred,new(actor.X,drive.Prone?rise:0,new(0,actor.FacingRight,0),prone,
                Gesture:drive.Prone),transit.Point,false,false);
            return true;
        }
        drive.Prone=false;
        if(ground.Id==0 && TryGrip(scene,actor,drive,now,out result))return true;
        if(ground.Id==0 && TryDisplayWalk(scene,actor,direction,dt,now,out result))
            return true;
        result=StepManualWalk(scene,actor,drive,ground,direction,dt);
        return true;
    }

    private WalkResult StepManualWalk(Scene scene,Walker actor,ManualDrive drive,Ground ground,int direction,double dt)
    {
        double rate=MotionV4.Rate(actor.SpeedPercent)*preferred.TravelScale;
        double start=actor.X,x,stride;
        if(ground.Id==0)
            x=ManualDrive.MoveWithin(ref drive.Velocity,start,ground.Left,ground.Right,
                rate,direction,dt,false,out stride);
        else
        {
            double nextX=start+ManualDrive.Move(ref drive.Velocity,rate,direction,dt,false);
            x=ground.Clamp(nextX);
            if(x!=nextX)
            {
                actor.X=x;
                return StartAir(scene,actor,drive,ground.Y,false,ground.Id);
            }
            stride=Math.Abs(x-start);
        }
        int pose=drive.WalkPose(actor,stride,rate,dt);
        transit.Record(x);
        actor.Place(ledge,x,false);
        return new(preferred,new(x,0,new(pose,actor.FacingRight,0),null),transit.Point,false,false);
    }

    private void RecoverManual(Scene scene,Walker actor,ManualDrive drive,double now)
    {
        var point=new Point(actor.X,drive.Y);
        var lower=scene.SupportFloor(point,DisplayArea);
        // A reconfigured display invalidates the controls, not the local
        // contact. Drop vertically from that same point on the moved monitor.
        if(lower.DisplayId!=0 && lower.DisplayId==DisplayArea.DisplayId && lower!=DisplayArea.Floor)
        {
            double ratio=lower.Dpi/DisplayArea.Dpi;
            point=new(lower.Monitor.Left+(point.X-DisplayArea.Monitor.Left)*ratio,
                lower.Monitor.Top+(point.Y-DisplayArea.Monitor.Top)*ratio);
        }
        var site=DropPlacement.Choose(scene,lower,point,bounds,lane,false,
            drive.Rail?.Area.Target ?? drive.Ignore,solo,size,actor);
        manualDrop=true;
        Pin(site,point,now);
        actor.X=transit.Point.X;
    }

    private void SetManualGround(Walker actor,DesktopArea area,Ground? part,double x,double now)
    {
        DisplayArea=area;
        pinned=previous=area;
        pinnedPart=area.Target==0 ? null:part;
        preferred=Pad(WalkTrack.Place(area,bounds,lane,out bool onWindow,solo,size,manual:true),area.Work);
        ledge=Corridor.For(area,preferred,onWindow);
        if(onWindow && part is {} segment)ledge=VisibleEdges.Restrict(ledge,segment);
        bottom=onWindow?Pad(WalkTrack.Place(area.Floor,bounds,lane,out _,solo,size),area.Work):preferred;
        floor=Corridor.For(area.Floor,bottom,false);
        heldTrack=preferred;
        heldRoute=ledge;
        transit.Reset(Ground.Of(ledge),x);
        actor.Place(ledge,transit.Point.X,false);
        followAt=now+.16;
        inspectAt=now+.32;
    }

    private WalkResult LandManual(Walker actor,ManualDrive drive,DesktopArea area,Ground? part,double x,double now)
    {
        actor.Unbook();
        drive.Rail=null;
        drive.Airborne=drive.Jumping=false;
        drive.Ignore=0;
        drive.Landings.Clear();
        drive.Hint=drive.Guide;
        drive.Age=drive.Standing=0;
        SetManualGround(actor,area,part,x,now);
        return new(preferred,new(actor.X,0,new(0,actor.FacingRight,0),null),transit.Point,false,false);
    }

    private bool CanLaunch(Walker actor,Ground ground,ManualDrive drive)
    {
        if(ManualDrive.Picture(actor,6) is not {} jump)
        {
            drive.Hint="점프 그림이 없어요. ‘동작 보기’에서 확인해 주세요.";
            return false;
        }
        var ink=SpriteLayout.Pixels(jump.Bounds,actor.X,ground.Y,bottom.Scale,actor.FacingRight);
        double clearance=Math.Max(bottom.AnchorY,ground.Y-ink.Top)+MotionV4.JumpHeight*bottom.TravelScale;
        double radius=Math.Max(actor.X-ink.Left,ink.Right-actor.X)+1;
        if(ground.Y-clearance<DisplayArea.Work.Top+1 || actor.X-radius<DisplayArea.Work.Left ||
            actor.X+radius>DisplayArea.Work.Right)
        {
            drive.Hint="점프할 공간이 부족해요.";
            return false;
        }
        return true;
    }

    private WalkResult StartAir(Scene scene,Walker actor,ManualDrive drive,double y,bool jump,nint ignore)
    {
        drive.Airborne=true;
        drive.Jumping=jump;
        drive.Prone=false;
        drive.Y=y;
        drive.Age=0;
        drive.Ignore=ignore;
        drive.CheckFloor=0;
        drive.LastSurveyX=double.NaN;
        drive.Hint=jump?"점프":"내려가는 중";
        double height=MotionV4.JumpHeight*bottom.TravelScale;
        var flight=AirPath.Jump(actor.X,y,actor.X,y,height,MotionV4.JumpSeconds*1000);
        drive.Flight=jump ? flight:flight with {Vy=0};
        DisplayArea=DisplayArea.Floor;
        pinned=DisplayArea;
        pinnedPart=null;
        // Survey once. At the actual descending crossing we prove that the
        // exact window and exposed fragment are still under these feet.
        drive.Landings.Clear();
        if(!actor.Space.Plan.StayOnFloor)
        {
            int seen=0;
            foreach(var window in scene.Supports(DisplayArea))
            {
                if(++seen>WindowBand.MaxSurfaces)break;
                if(window.Target!=0 && window.Target!=ignore && window.Work==DisplayArea.Work &&
                   window.Dpi==DisplayArea.Dpi && window.Frame.Top>=y-(jump?height:0) &&
                   window.Frame.Top<DisplayArea.Work.Bottom && !actor.Space.Avoids(window.Target))
                    drive.Landings.Add(window);
            }
        }
        return AirDrawing(actor,drive,actor.X);
    }

    private WalkResult AirDrawing(Walker actor,ManualDrive drive,double x)
    {
        actor.Place(floor,x,true);
        var point=new TransitPoint(Ground.Of(floor),x,drive.Y,
            drive.Jumping?TravelMode.Jump:TravelMode.Falling,drive.Age*1000);
        return CachedFlight(actor,new(bottom,new(x,0,new(0,actor.FacingRight,0),null),point,false,false));
    }

    private WalkResult StepAir(Scene scene,Walker actor,ManualDrive drive,double dt,double now)
    {
        int direction=drive.Direction;
        actor.FaceJump(direction);
        double rate=MotionV4.Rate(actor.SpeedPercent)*bottom.TravelScale;
        var plane=Ground.Of(floor);
        if(ManualDrive.Picture(actor,6) is {} jump)
        {
            var b=jump.Bounds;
            double radius=Math.Max(150-b.X,b.X+b.Width-150)*bottom.Scale+1;
            plane=plane with {Left=Math.Max(plane.Left,DisplayArea.Work.Left+radius),
                Right=Math.Min(plane.Right,DisplayArea.Work.Right-radius)};
        }
        var start=drive.Flight;
        var landing=DisplayArea;
        Ground? segment=null;
        double finish=start.TimeTo(plane.Y)/1000;
        double initial=drive.Velocity;
        if(!actor.Space.Plan.StayOnFloor)
        {
            foreach(var candidate in drive.Landings)
            {
                double hit=start.TimeTo(candidate.Frame.Top)/1000;
                if(hit<=0 || hit>dt+1e-9 || hit>=finish || actor.Space.Avoids(candidate.Target))continue;
                double sample=initial;
                double center=ManualDrive.MoveWithin(ref sample,actor.X,plane.Left,plane.Right,
                    rate,direction,hit,true,out _);
                if(scene.Follow(candidate.Target)!=candidate ||
                    VisibleEdges.At(scene,candidate,center,bounds,lane,solo,size,manual:true) is not {} part ||
                    scene.Block.BlocksTravel(candidate.Work))continue;
                finish=hit;
                landing=candidate;
                segment=part;
            }
        }
        double elapsed=Math.Min(dt,finish);
        double x=ManualDrive.MoveWithin(ref drive.Velocity,actor.X,plane.Left,plane.Right,
            rate,direction,elapsed,true,out _);
        if(finish<=dt+1e-9)
        {
            var landed=LandManual(actor,drive,landing,segment,x,now);
            // Only horizontal motion consumes the remainder. No repeated
            // key edges, grip probes or further transitions on this tick.
            double rest=dt-elapsed;
            if(landing.Target!=0 || rest<=1e-9)return landed;
            if(drive.Down)
            {
                drive.Velocity=0;
                return landed;
            }
            return StepManualWalk(scene,actor,drive,transit.Point.Ground,direction,rest);
        }
        drive.Flight=start.After(dt*1000);
        drive.Y=drive.Flight.Y;
        drive.Age+=dt;
        return AirDrawing(actor,drive,x);
    }

    private bool TryGrip(Scene scene,Walker actor,ManualDrive drive,double now,out WalkResult result)
    {
        result=default;
        if(!drive.Up || drive.WaitForUpRelease || actor.Space.Plan.StayOnFloor ||
           !scene.CanExplore || actor.PassingBehind && actor.PartialCover==0)return false;
        if(now<drive.CheckRail && !double.IsNaN(drive.LastSurveyX) ||
           Math.Abs(drive.LastSurveyX-actor.X)<.01 && now<drive.CheckRail+.28)return false;
        drive.CheckRail=now+.10;
        drive.LastSurveyX=actor.X;
        double nearest=15*bottom.TravelScale;
        bool ladder=ReadyGrip(actor,false),rope=ReadyGrip(actor,true);
        if(!ladder && !rope)
        {
            drive.Hint="오르기 그림이 부족해요. ‘동작 보기’에서 점프와 사다리 또는 밧줄을 확인해 주세요.";
            return false;
        }
        FrameRoute? selected=null;
        var from=Ground.Of(floor);
        foreach(var route in FrameRoute.Routes(scene,DisplayArea.Floor,bounds,lane,size,from,false,direct:true))
        {
            double distance=Math.Abs(route.X-actor.X);
            if(distance>nearest || actor.Space.Avoids(route.Area.Target) ||
                actor.PartialCover!=0 && actor.PartialCover!=route.Area.Target ||
                drive.Airborne && (drive.Y<route.Top || drive.Y>route.Start))continue;
            if(distance>1)
            {
                var image=actor.Rails.Jump!.Bounds;
                double extent=Math.Max(150-image.X,image.X+image.Width-150)*bottom.Scale+1;
                if(actor.X-extent<DisplayArea.Work.Left || actor.X+extent>DisplayArea.Work.Right)continue;
            }
            bool right=route.X>route.Area.Frame.Left+route.Area.Frame.Width*.5;
            var candidate=route with {Rope=rope && (right || !ladder)};
            if(actor.Rails.Fit(candidate,bottom.Scale)==null ||
                !excursion.Climber.Safe(scene,actor,candidate,from,size))continue;
            selected=candidate;
            nearest=distance;
        }
        if(selected is not {} rail)
        {
            drive.Hint="창의 왼쪽이나 오른쪽 가장자리에서 위쪽 방향키를 눌러 보세요.";
            return false;
        }
        // These frames are already complete, so Reserve has no pending slot
        // and cannot start a download.
        actor.Reserve(rail);
        drive.Rail=rail;
        // The next survey after climbing down starts a new approach.
        drive.LastSurveyX=double.NaN;
        drive.CheckRail=now+.16;
        drive.CheckFloor=now+.24;
        drive.Crest=-1;
        drive.Age=drive.Velocity=drive.HandDistance=0;
        if(!drive.Airborne)drive.Y=rail.Start;
        drive.Airborne=false;
        drive.Landings.Clear();
        drive.Hint=rail.Rope?"밧줄 · 위아래로 이동 · 스페이스로 놓기":"사다리 · 위아래로 이동 · 스페이스로 놓기";
        // A near miss may reach a rail. Traverse the short lateral gap in
        // the catch pose rather than teleporting a full stride sideways.
        drive.CatchX=actor.X;
        drive.CatchTime=nearest<=1?0:Math.Max(.09,nearest/(115*rail.Scale));
        if(drive.CatchTime>0)actor.FaceJump(rail.X-actor.X);
        var first=drive.CatchTime>0 ? new RailPose(actor.X,drive.Y,RailPhase.Catch,0):
            new RailPose(rail.X,drive.Y,rail.Rope?RailPhase.Rope:RailPhase.Ladder,0);
        result=GripDrawing(actor,drive,rail,first);
        return true;
    }

    private static bool ReadyGrip(Walker actor,bool rope)
    {
        int id=rope?9:8;
        return ManualDrive.Picture(actor,6) is {} air && ManualDrive.Picture(actor,id) is {} first &&
            ManualDrive.Picture(actor,id,1) is {} last && first.Fingerprint!=last.Fingerprint &&
            first.Fingerprint!=air.Fingerprint && last.Fingerprint!=air.Fingerprint;
    }

    private bool CheckGrip(Scene scene,Walker actor,ManualDrive drive,FrameRoute rail,double now,double dt)
    {
        if(actor.Rail!=rail || !actor.Rails.Ready || actor.Space.Avoids(rail.Area.Target) ||
            scene.IsActive(rail.Area.Target) || actor.Space.Plan.StayOnFloor)return false;
        bool reaching=drive.Crest>=0 && rail.Summit+drive.Crest+dt>=rail.Duration;
        if(now<drive.CheckRail && !reaching)return true;
        drive.CheckRail=now+.16;
        return excursion.Climber.Safe(scene,actor,rail,Ground.Of(floor),size);
    }

    private WalkResult StepGrip(Scene scene,Walker actor,ManualDrive drive,FrameRoute rail,
        ManualKeys jump,double dt,double now)
    {
        if(jump!=0)
        {
            drive.ReleaseGrip();
            // Preserve the release direction even if both keys came up before this draw.
            int release=ManualDrive.DirectionOf(jump);
            if(release==0)release=drive.Direction;
            drive.Velocity=release*MotionV4.Rate(actor.SpeedPercent)*bottom.TravelScale;
            actor.FaceJump(release);
            // A catch may still be touching the floor. Keep the next input grounded.
            if(drive.Y>=rail.Start)
                return LandManual(actor,drive,DisplayArea.Floor,null,actor.X,now);
            actor.Unbook();
            return StartAir(scene,actor,drive,drive.Y,false,rail.Area.Target);
        }
        drive.Age+=dt;
        if(drive.Crest>=0)
        {
            drive.Crest+=dt;
            var pose=rail.At(rail.Summit+drive.Crest);
            actor.FaceJump(rail.LandX-rail.X);
            if(pose.Finished)return LandManual(actor,drive,rail.Area,rail.Exit,rail.LandX,now);
            return GripDrawing(actor,drive,rail,pose);
        }
        double y=Math.Clamp(drive.Y+(drive.Down?1:drive.Up?-1:0)*rail.Speed*dt,rail.Top,rail.Start);
        if(drive.Down && y>=rail.Start)
            return LandManual(actor,drive,DisplayArea.Floor,null,actor.X,now);
        if(drive.Age<drive.CatchTime)
        {
            double x=drive.CatchX+(rail.X-drive.CatchX)*MotionV4.Ease(drive.Age/drive.CatchTime);
            return GripDrawing(actor,drive,rail,new(x,y,RailPhase.Catch,0));
        }
        drive.HandDistance+=Math.Abs(y-drive.Y);
        if(y<=rail.Top && drive.Up)drive.Crest=0;
        RailPhase phase=y<=rail.Join?RailPhase.Edge:rail.Rope?RailPhase.Rope:RailPhase.Ladder;
        return GripDrawing(actor,drive,rail,new(rail.X,y,phase,
            (int)(drive.HandDistance/(MotionV4.ClimbStep*rail.Scale))&1));
    }

    private WalkResult GripDrawing(Walker actor,ManualDrive drive,FrameRoute rail,RailPose pose)
    {
        drive.Y=pose.Y;
        actor.Place(floor,pose.X,true,rail.Area.Target);
        bool crest=pose.Phase is RailPhase.Crest or RailPhase.Catch;
        var action=new Performance(pose.X,0,new(0,crest && actor.FacingRight,0),
            crest?actor.Rails.Jump:actor.Rails.Frame(pose.Frame));
        return new(bottom,action,new(Ground.Of(floor),pose.X,pose.Y,TravelMode.Climb,drive.Age*1000),
            crest,false,new(rail,pose));
    }
}
