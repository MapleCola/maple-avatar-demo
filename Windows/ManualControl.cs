using System;

namespace Avatar;

// Only the dedicated foreground controls may send this snapshot. No key codes,
// text, operating-system hooks, or key history enter the shared engine.
[Flags]
internal enum ManualKeys { None=0, Left=1, Right=2, Up=4, Down=8, Jump=16, Attack=32 }

internal sealed partial class PetSession
{
    public bool CanManual=>!disposed && Walking && Actor.CanManual;
    public bool ManualActive=>!disposed && Walking && Actor.ManualActive;
    public string ManualStatus=>Actor.ManualStatus;

    public bool BeginManual()
    {
        if(ManualActive)return Actor.BeginManual();
        if(!CanManual)return false;
        if(MenuOpen)CloseMenu(false);
        if(!Actor.BeginManual())return false;
        // The offline robot may have automatic activities turned off. Only
        // this local feed can fill in the control pictures without a request.
        if(feed is SampleFeed && ManualSamplePose()!=null)Schedule();
        return true;
    }
    private Slot? ManualSamplePose()
    {
        ReadOnlySpan<int> ids=[6,4,12,13,8,9];
        foreach(int id in ids)
            foreach(var slot in Library.Groups[id])
                if(slot.Pending)return slot;
        if(Actor.Drive is {Hint:ManualDrive.Missing} controls)controls.CheckPictures(Actor);
        return null;
    }
    public bool SetManual(int bits)=>!disposed && Walking && Actor.SetManual(bits);
    public void EndManual()=>Actor.EndManual();
}

internal sealed partial class MeetingSpace
{
    // A single private owner. Moving would pause every other walker.
    internal Walker? Controlled {get;set;}
}

internal sealed partial class Walker
{
    internal ManualDrive? Drive {get;private set;}
    internal bool ManualGrounded {get;set;}
    internal bool ManualActive=>Drive!=null;
    internal bool CanManual=>Ready && ManualGrounded && !Idle && !Occluded && !InTransit &&
        !PassingBehind && PartialCover==0 && !InHome && !PointerDown && !FinishingDrop &&
        space.At(lane)==this && space.DirectDrag && !space.Moving && space.Controlled==null &&
        (Route.Platform.Window==0 || !space.Plan.StayOnFloor && !space.Avoids(Route.Platform.Window));
    internal string ManualStatus=>Drive?.Hint ?? (CanManual ? "직접 조작을 시작할 수 있어요." :
        !space.DirectDrag ? "캐릭터 잠금을 풀어 주세요." :
        space.Controlled!=null ? "다른 캐릭터의 직접 조작을 먼저 끝내세요." :
        "캐릭터가 보이는 바닥이나 창 위에 있을 때 시작할 수 있어요.");

    internal bool BeginManual()
    {
        if(Drive is {} current)
        {
            // A mode change or a protected overlay can precede the next draw.
            if(current.Valid(this))return true;
            EndManual();
            return false;
        }
        if(!CanManual)return false;
        InterruptForInput(lastNow);
        space.EndGreeting(this,lastNow);
        CancelTouch();
        Home.Cancel();
        Corner.Clear();
        ClearRestFinish();
        ResetGroupRest();
        groupSeated=false;
        ForgetGame();
        ClearLift();
        Thought.Reset();
        LastSitting=false;
        Unbook();
        Remaining=bout=0;
        NewPath();
        Drive=new ManualDrive(space.Plan);
        Drive.CheckPictures(this);
        space.Controlled=this;
        return true;
    }

    internal bool SetManual(int bits)
    {
        if(Drive is not {} input)return false;
        if((uint)bits>63 || !input.Valid(this))
        {
            EndManual();
            return false;
        }
        input.Set((ManualKeys)bits);
        return true;
    }

    internal void EndManual()
    {
        if(Drive is not {} input)return;
        input.Clear();
        Drive=null;
        if(space.Controlled==this)space.Controlled=null;
        Unbook();
        Remaining=bout=0;
        NewPath();
    }

    internal void ManualTime(double now)=>lastNow=now;
    internal Slot[] ManualFrames(int id)=>frames.Cached(id);
}

// A drive lasts one turn at the controls. The motion driver retains the last
// physical contact until it can hand an interrupted fall back to Transit.
internal sealed partial class ManualDrive(ActivityPlan plan)
{
    private readonly int intent=plan.IntentRevision;
    private readonly bool automatic=plan.Automatic;
    internal bool Valid(Walker actor)=>actor.Space.Controlled==actor &&
        actor.Space.At(actor.Lane)==actor && actor.Space.DirectDrag && !actor.Space.Moving &&
        actor.Ready && !actor.Idle && !actor.InHome && !actor.Occluded && !actor.PointerDown &&
        intent==plan.IntentRevision && automatic==plan.Automatic;
    private ManualKeys held,jump,attack;

    internal void CheckPictures(Walker actor)
    {
        // A newly opened control panel can precede the first gallery visit.
        // Tell the user where to look without arming the network loader.
        bool ready=false;
        for(int id=13;id<=32 && !ready;id++)ready=HasMotion(actor,id);
        bool low=SharedProne(actor) is {} common ? DistinctTip(actor,common):
            HasMotion(actor,4) && HasMotion(actor,12);
        Hint=ready && HasMotion(actor,6) && low && (HasMotion(actor,8) || HasMotion(actor,9)) ? Guide:Missing;
    }
    private static bool HasMotion(Walker actor,int id)
    {
        int n=actor.ManualFrames(id).Length;
        for(int i=0;i<n;i++)if(Picture(actor,id,i)==null)return false;
        return true;
    }
    internal const string Missing="일부 동작이 준비되지 않았어요. ‘동작 보기’에서 필요한 그림을 확인해 주세요.";
    internal const string Ready="낮은 창은 점프로, 높은 창은 양쪽 가장자리에서 올라가세요.";
    internal string Guide=>plan.StayOnFloor ? "작업·영상·휴식 중에는 바닥에서만 움직여요." : Ready;
    internal string Hint=Ready;
    internal bool Up=>(held&(ManualKeys.Up|ManualKeys.Down))==ManualKeys.Up;
    internal static bool DownOf(ManualKeys keys)=>(keys&(ManualKeys.Up|ManualKeys.Down))==ManualKeys.Down;
    internal bool Down=>DownOf(held);
    internal static int DirectionOf(ManualKeys keys)=>
        ((keys&ManualKeys.Right)!=0?1:0)-((keys&ManualKeys.Left)!=0?1:0);
    internal int Direction=>DirectionOf(held);

    internal void Set(ManualKeys next)
    {
        // A short press, including its modifiers, can start and end between
        // two draws. Only action edges survive. A repeated key-down never queues.
        var pressed=next&~held;
        if((pressed&ManualKeys.Jump)!=0)jump=next;
        if((pressed&ManualKeys.Attack)!=0)attack=next;
        if((next&ManualKeys.Up)==0)WaitForUpRelease=false;
        if(pressed!=0 && Rail==null && !Attacking)Hint=Guide;
        held=next;
    }
    internal (ManualKeys Jump,ManualKeys Attack) Consume()
    {
        var actions=(jump,attack);
        jump=attack=0;
        return actions;
    }
    internal void Clear()
    {
        held=jump=attack=0;
        CancelAttack();
    }

    // Keep each accepted attack and facing intact until its final cell. The
    // six entries also cover a lead-in prone pose followed by a stab.
    private readonly Frame?[] cells=new Frame?[6];
    private int count,index,lastAttack=12;
    private double cellTime,raise;
    internal bool Attacking=>count!=0;
    internal bool Prone;
    internal void CancelAttack()
    {
        Array.Clear(cells);
        stagedProne=null;
        index=count=0;
        cellTime=0;
    }

    internal static Frame? Picture(Walker actor,int id,int i=0)
    {
        var slot=actor.ManualFrames(id)[i];
        if(slot is not {Error:null,Duplicate:null,Frame:{Walkable:true,Expression:0} pic} ||
            pic.Art!=id || pic.Body!=pic || slot.Emotion!="E00")return null;
        // An unlabelled duplicate may have arrived through an older cache.
        foreach(var standing in actor.ManualFrames(0))
            if(standing.Frame?.Fingerprint==pic.Fingerprint)return null;
        foreach(var step in actor.ManualFrames(2))
            if(step.Frame?.Fingerprint==pic.Fingerprint)return null;
        return pic;
    }

    private Frame? sharedSource,proneView,stagedProne;

    // This one pair can be the same verified drawing in two genuine
    // requests. Library.Store retains the first owner, in either load order.
    // Never relabel that shared object, modify the ledger, or allow a
    // standing fallback to stand in for either half of the proof.
    private Frame? SharedProne(Walker actor)
    {
        var p=actor.ManualFrames(4)[0];
        var a=actor.ManualFrames(12)[0];
        if(p is not {Error:null,Emotion:"E00",Frame:{VerifiedBody:true,IsSample:false,Walkable:true,Expression:0} rest} ||
           a is not {Error:null,Emotion:"E00",Frame:{VerifiedBody:true,IsSample:false,Walkable:true,Expression:0} start} ||
           rest.Body!=rest || start.Body!=start || rest.Fingerprint!=start.Fingerprint)return null;
        bool forward=p.Duplicate==null && a.Duplicate=="A04.0" && rest.Art==4 && (start==rest || start.Art==12);
        bool reverse=a.Duplicate==null && p.Duplicate=="A12.0" && start.Art==12 && (rest==start || rest.Art==4);
        bool independent=p.Duplicate==null && a.Duplicate==null && rest.Art==4 && start.Art==12;
        if(!forward && !reverse && !independent)return null;
        foreach(int id in WalkArt)
            foreach(var step in actor.ManualFrames(id))
                if(step.Frame?.Fingerprint==rest.Fingerprint)return null;
        if(rest.Art==4)return rest;
        // An older library can point A04.0 at the actual A12.0 object.
        // Make one exact, local view for rendering A04.0, retaining the
        // original pixels, provenance and both slot labels untouched.
        if(sharedSource!=rest)
        {
            var view=new Frame(rest.Image,true){Art=4,VerifiedBody=rest.VerifiedBody};
            if(view.Fingerprint!=rest.Fingerprint)return null;
            sharedSource=rest;
            proneView=view;
        }
        return proneView;
    }
    private static ReadOnlySpan<int> WalkArt=>[0,2];

    private static bool DistinctTip(Walker actor,Frame common)=>
        Picture(actor,12,1) is {VerifiedBody:true,IsSample:false} tip && tip.Fingerprint!=common.Fingerprint;

    private static bool Fits(Frame frame,DesktopArea area,WalkTrack path,Walker actor,Ground ground,ref double lift)
    {
        double center=MotionV4.Pixel(actor.X-path.Width*.5)+path.Width*.5;
        double contact=MotionV4.Pixel(ground.Y-path.AnchorY)+path.AnchorY;
        var ink=SpriteLayout.Pixels(frame.Bounds,center,contact,path.Scale,actor.FacingRight);
        double reserve=ground.Id==0?Math.Min(area.BottomSpace,path.Height-path.AnchorY):0;
        lift=Math.Max(lift,Math.Ceiling(ink.Bottom-area.Work.Bottom-reserve));
        // Avoid starting a pose that would be visibly clipped by the host.
        return ink.Left>=area.Work.Left && ink.Right<=area.Work.Right && lift<=12*path.Scale &&
            ink.Top-lift>=area.Work.Top && ground.Y-lift>=area.Work.Top+path.AnchorY;
    }

    internal Frame? Crouch(Walker actor,DesktopArea area,WalkTrack path,Ground ground,out double lift)
    {
        lift=0;
        var body=Picture(actor,4) ?? SharedProne(actor);
        if(body!=null && Fits(body,area,path,actor,ground,ref lift))return body;
        Hint=body==null ? "엎드리기 그림이 없어요. ‘동작 보기’에서 확인해 주세요." : "조금 더 안쪽에서 엎드려 보세요.";
        return null;
    }

    private bool Stage(Walker actor,DesktopArea area,WalkTrack path,Ground ground,int id)
    {
        // If A04.0 and A12.0 coincide, paint the preparation only once.
        // A missing or repeated A12.1 still rejects the entire stab.
        var shared=id==12?SharedProne(actor):null;
        if(shared!=null && !DistinctTip(actor,shared))return false;
        int skip=shared!=null?1:0;
        int length=actor.ManualFrames(id).Length-skip;
        int lead=id==12 && !Prone?1:0;
        raise=0;
        for(int j=0;j<length+lead;j++)
        {
            var pic=j<lead ? shared ?? Picture(actor,4):Picture(actor,id,j-lead+skip);
            if(pic==null)return false;
            for(int k=0;k<j;k++)
                if(cells[k]!.Fingerprint==pic.Fingerprint)return false;
            cells[j]=pic;
        }
        for(int j=0;j<length+lead;j++)
            if(!Fits(cells[j]!,area,path,actor,ground,ref raise))
            {
                Hint="동작이 잘리지 않도록 화면 안쪽으로 이동해 주세요.";
                return false;
            }
        // A later cell may need more space below the same foot. Confirm the
        // tallest earlier cell still fits after that shared adjustment.
        if(raise>0)
            for(int j=0;j<length+lead;j++)
                if(!Fits(cells[j]!,area,path,actor,ground,ref raise))return false;
        if(id!=12)lastAttack=id;
        stagedProne=shared;
        index=0;
        count=length+lead;
        cellTime=0;
        Hint=id==12 ? "엎드려 찌르기" : "공격";
        return true;
    }

    internal bool StartAttack(Walker actor,DesktopArea area,WalkTrack path,Ground ground,bool low)
    {
        Hint=low ? "엎드려 찌르기 그림이 부족해요. ‘동작 보기’에서 확인해 주세요." :
            "공격 그림이 부족해요. ‘동작 보기’에서 휘두르기나 찌르기를 확인해 주세요.";
        if(low)
        {
            if((Picture(actor,4)!=null || SharedProne(actor)!=null) && Stage(actor,area,path,ground,12))return true;
        }
        else
        {
            // Prefer another complete cached action. Never request missing
            // frames or substitute the recovery, ghost or death animations.
            for(int j=0;j<20;j++)
                if(Stage(actor,area,path,ground,13+(lastAttack-12+j)%20))return true;
        }
        CancelAttack();
        return false;
    }

    internal Performance? AttackFrame(Walker actor,double dt,DesktopArea area,WalkTrack path,Ground ground)
    {
        if(!Attacking)return null;
        // A delayed render can slow a swing, but may not skip its last image.
        cellTime+=dt;
        if(cellTime>=.145)
        {
            cellTime=Math.Min(.06,cellTime-.145);
            if(++index==count)
            {
                CancelAttack();
                Hint=Guide;
                return null;
            }
        }
        var picture=cells[index]!;
        // The window can move after staging. Never paint a blade past the
        // display edge, or a body from a replaced wardrobe.
        double check=raise;
        bool present=false;
        foreach(var slot in actor.ManualFrames(picture.Art))
            if(slot.Frame==picture && slot.Error==null && slot.Duplicate==null)present=true;
        if(stagedProne is {} common)
            present=(present || picture==common) && SharedProne(actor)==common && DistinctTip(actor,common);
        if(!present || !Fits(picture,area,path,actor,ground,ref check) || check!=raise)
        {
            CancelAttack();
            Hint=present?"화면 안쪽으로 이동해 주세요.":Missing;
            return null;
        }
        Prone=picture.Art is 4 or 12;
        return new(actor.X,raise,new Pose(0,actor.FacingRight,0),picture,Gesture:true);
    }
}
