using System;
using System.Linq;

namespace Avatar;

internal static partial class Checks
{
    private sealed class BalloonTapRoll : Random
    {
        public double? Value;
        public int PreferFace;
        public override double NextDouble()=>PreferFace>0 && --PreferFace==0 ? .1 : Value ?? base.NextDouble();
    }

    // These are synthetic pixels from the existing offline robot, never
    // screenshots or a claim about how any connected outfit looks.
    private static void CheckFaceBalloons()
    {
        var book=new Library();
        foreach(var slot in book.WalkSlots)book.Store(slot,Sample.Make(slot));
        var rest=new RestFrames(book);
        var faces=new GreetingFrames(rest);
        var ordinary=book.Groups[0][0].Frame!;
        var tear=rest.NextReaction()!;
        rest.Store(tear,Sample.Make(tear));
        var fire=rest.NextReaction()!;
        rest.Store(fire,Sample.Make(book.Groups[0][0]));
        var nod=rest.NextReaction()!;
        rest.Store(nod,Sample.Make(new Slot(Motion.All[0],0,"E06.1")));
        Check(new[]{tear,fire,nod}.All(s=>s.Code=="A00.0" && s.Compact) &&
            tear.Emotion=="E03.0" && fire.Emotion=="E07.0" && nod.Emotion=="E08.0" &&
            rest.ReactionFace(3) is {Expression:3,StoredBytes:>0,Resident:null} &&
            fire.Duplicate!=null && !fire.Pending && rest.ReactionFace(7)==null &&
            rest.ReactionFace(8) is {Expression:8,StoredBytes:>0,Resident:null} &&
            rest.ReactionFace(13)==null && rest.NextReaction()==null && book.Loaded==7,
            "optional reactions share the compressed cache, reject a neutral duplicate and exclude E13");
        var kit=new MeetingSpace();
        kit.Plan.Automatic=true;
        kit.Plan.SetAppearance(100,true);
        var roll=new BalloonTapRoll();
        var actor=new Walker(0,kit,faces,()=>throw new Exception("unexpected expression request"),roll);
        kit.Attach(actor);
        var smile=faces.Slots[(int)Greeting.Smile];
        rest.Store(smile,Sample.Make(smile));
        Frame Show(Frame body,double now)=>actor.Thought.Show(actor,body,now,false);
        var first=Show(smile.Frame!,0);
        Check(first==smile.Frame && !first.FaceEmote && first.Feeling==ThoughtFeeling.None &&
            actor.Thought.Recent(.1).Feeling==ThoughtFeeling.Joy &&
            Show(smile.Frame!,.81)==first && Show(smile.Frame!,1.51)==smile.Frame &&
            Show(smile.Frame!,35)==smile.Frame && Show(smile.Frame!,90)==smile.Frame,
            "an automatic smile speaks for itself and still leaves a single joyful memory");
        actor.Thought.Reset();
        var tears=rest.ReactionFace(3)!;
        Check(Show(smile.Frame!,0)==smile.Frame && Show(tears,1)==tears &&
            actor.Thought.Recent(1.1).Feeling==ThoughtFeeling.None &&
            actor.Thought.Portrait(tears,ThoughtFeeling.Surprise)==null &&
            Show(nod.Frame!,3)==nod.Frame &&
            actor.Thought.Portrait(nod.Frame!,ThoughtFeeling.Sleepy)==nod.Frame,
            "tears cannot become surprise or retain an earlier smile, and nodding stays on the body");
        var stale=DreamBubble.Compose(ordinary,ordinary,0,true);
        actor.Thought.Reset();
        Check(Show(stale,0)==ordinary && !DeviceEmoji.IsHand(Show(smile.Frame!,1).Feeling),
            "an awake actor drops the old dream instead of reusing the decorated frame");
        actor.PointerDown=true;
        Check(Show(smile.Frame!,1.05)==smile.Frame,"pressing clears a visible automatic thought immediately");
        actor.PointerDown=false;
        actor.Thought.Reset();
        actor.PartialCover=17;
        Check(Show(smile.Frame!,2)==smile.Frame,"a partial window mask suppresses the entire thought");
        actor.PartialCover=0;
        actor.Thought.Reset();
        foreach(var kind in new[]{Greeting.Smile,Greeting.Wink,Greeting.Flustered})
        {
            var missing=faces.Slots[(int)kind];
            missing.Frame=null;
            missing.Duplicate="A00.0";
        }
        var seated=faces.SeatedSlot(Greeting.Smile)!;
        seated.Frame=Sample.Make(seated);
        var area=new DesktopArea(new System.Windows.Rect(0,0,1600,890),1);
        var path=WalkTrack.Place(area,book.Bounds,0,out _,true);
        var floor=Corridor.For(area,path,false);
        actor.Advance(floor,path,default,false,.04,3);
        roll.Value=.95;
        actor.Tap(actor.X,4);
        roll.Value=null;
        var response=actor.Advance(floor,path,default,false,.04,4.3);
        var mark=Show(ordinary,4.3);
        Check(response.Gesture && actor.MissingTapFace && response.Extra==null && mark.Body==ordinary &&
            mark.FaceEmote && mark.Feeling==ThoughtFeeling.Joy && mark.DreamArt<0,
            "missing tap faces can borrow a portrait from the same actor without switching posture");
        actor.Advance(floor,path,default,false,.04,7);
        actor.Thought.Reset();
        roll.Value=.01;
        actor.Tap(actor.X,7.1);
        roll.Value=null;
        var glance=actor.Advance(floor,path,default,false,.04,7.4);
        Check(glance.Gesture && !actor.MissingTapFace && glance.Extra==null && Show(ordinary,7.4)==ordinary,
            "a deliberate glance is a whole answer, not a missing tap portrait");
        foreach(var (kind,feeling,time) in new[]{
            (Greeting.Wink,ThoughtFeeling.Wink,10.2),
            (Greeting.Flustered,ThoughtFeeling.Surprise,13.3)})
        {
            actor.Advance(floor,path,default,false,.04,time-.1);
            actor.Thought.Reset();
            actor.Dozing=kind==Greeting.Flustered;
            var alternate=faces.SeatedSlot(kind)!;
            alternate.Frame=Sample.Make(alternate);
            // Four timing choices, one glance decision, then the response.
            roll.Value=.95;
            roll.PreferFace=6;
            actor.Tap(actor.X,time);
            roll.Value=null;
            actor.Dozing=false;
            var reply=actor.Advance(floor,path,default,false,.04,time+.3);
            var symbol=Show(ordinary,time+.3);
            Check(reply.Gesture && reply.Extra==null && actor.MissingTapFace &&
                faces.RequestedEmotion==alternate.Emotion && symbol.Body==ordinary &&
                symbol.Feeling==feeling && symbol.FaceEmote &&
                symbol.Fingerprint.EndsWith("/face/"+alternate.Frame.Fingerprint,StringComparison.Ordinal),
                $"missing {kind} uses its own matching portrait even with a smile available");
        }
        kit.Detach(actor);
        rest.Clear();
        Check(rest.ReactionFace(3)==null && rest.ReactionFace(8)==null,
            "releasing one session also releases its three optional expressions");
    }
}
