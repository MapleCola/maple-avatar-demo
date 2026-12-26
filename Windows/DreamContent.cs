using System;

namespace Avatar;

// Both a short nap and a longer rest use the same private, per-walker
// recollection. Inspect loaded motions only. Equipment never enters a
// library group or the queue used to prepare the original dream clips.
internal sealed partial class LocalLife
{
    private static ReadOnlySpan<int> DreamSwings=>[13,14,15,16,17,18,19,20,21,22,23];
    private int lastDreamSwing=-1;
    private string? lastDreamItem,priorDreamItem;
    // A clip being prepared is a reservation, not a viewed dream. Peers
    // inspect these fields only when an actual nap needs a new subject.
    private int plannedNap=-1;
    // One confirmed appearance per actor and theme. A second swing by the
    // same actor refreshes its time but never counts as a second actor.
    private readonly record struct Sighting(System.Windows.Rect Work,double At,int Id);
    private readonly Sighting[] sightings=new Sighting[(int)DreamKind.Memory+1];
    private struct Neighbours
    {
        internal ulong Subjects;
        private int seen,common;
        internal void Observe(DreamKind kind)
        {
            int bit=1<<(int)kind;
            common|=seen&bit;
            seen|=bit;
        }
        internal readonly bool Common(DreamKind kind)=>(common&(1<<(int)kind))!=0;
        internal readonly double Weight(DreamKind kind)=>(seen&(1<<(int)kind))!=0 ? .65:1;
    }

    private static ulong Subject(int id) => id switch {
        DreamLoot.MotionId => 1UL<<63, >=0 and <63 => 1UL<<id, _ => 0
    };

    private static Neighbours NearbyDreams(Walker? actor,double now)
    {
        if(actor==null)return default;
        var work=actor.Route.Platform.Work;
        Neighbours nearby=default;
        for(int lane=0;lane<MeetingSpace.MaxPets;lane++)
        {
            if(actor.Space.At(lane) is not {} friend ||
               friend.Route.Platform.Work!=work)continue;
            var other=friend.Life;
            if(friend!=actor)
            {
                if(other.Current==BreakPose.Nap)nearby.Subjects|=Subject(other.plannedNap);
                nearby.Subjects|=Subject(friend.Thought.PlannedDream(now));
            }
            foreach(var mark in other.sightings)
            {
                double age=now-mark.At;
                if(mark.Id<=0 || mark.Work!=work || age<0)continue;
                if(age<22)nearby.Observe(KindOfDream(mark.Id));
                if(friend!=actor && age<(mark.Id==DreamLoot.MotionId ? 35:12))
                    nearby.Subjects|=Subject(mark.Id);
            }
        }
        return nearby;
    }

    private void ClearDreamHistory()
    {
        lastDream=priorDream=lastDreamSwing=plannedNap=-1;
        Array.Clear(sightings);
        priorDreamItem=lastDreamItem=null;
    }

    // Picking a story alone does not consume it. Both callers commit only
    // once a bubble was actually composed, including the first jump drawing.
    internal void RecordDream(Frame bubble,Walker? actor=null,double now=0)
    {
        if(bubble.DreamArt<0 || bubble.DreamPicture is not {} picture)return;
        if(actor!=null)
        {
            sightings[(int)KindOfDream(bubble.DreamArt)]=new(actor.Route.Platform.Work,now,bubble.DreamArt);
        }
        priorDream=lastDream;
        lastDream=bubble.DreamArt;
        priorDreamItem=lastDreamItem;
        lastDreamItem=lastDream==DreamLoot.MotionId ? picture.Fingerprint:null;
        if(lastDream is >=13 and <=23)lastDreamSwing=lastDream;
    }

    private static bool DreamFrame(Slot slot,int id,int index,bool original) =>
        slot.Motion.Id==id && slot.Index==index && slot.Emotion=="E00" &&
        slot.Error==null && !slot.Fallback &&
        slot.Frame is {Walkable:true,Expression:0} frame && frame.Art==id &&
        (!original || frame.VerifiedBody && !frame.IsSample);

    private static bool DreamReady(Slot[] clip,int id)
    {
        if(clip.Length!=Motion.All[id].Count || !Usable(clip))return false;
        bool swing=id is >=13 and <=23, distinct=false;
        for(int i=0;i<clip.Length;i++)
        {
            if(!DreamFrame(clip[i],id,i,swing || id==6))return false;
            if(swing && clip[i].Frame!.Fingerprint!=clip[0].Frame!.Fingerprint)distinct=true;
        }
        // An intentional held drawing is fine inside a full swing.
        return !swing || distinct;
    }

    private static bool HasDream(GreetingFrames faces)
    {
        if(DreamReady(faces.Cached(6),6))return true;
        foreach(int id in DreamSwings)if(DreamReady(faces.Cached(id),id))return true;
        foreach(int id in DreamMotions)if(DreamReady(faces.Cached(id),id))return true;
        return DreamLoot.Available(faces);
    }

    // Exclude the activity bonus and the single point awarded to a quiet
    // sitting pose. Neither, by itself, recalls an actual gesture.
    private static bool Recalls(int id,ThoughtCue memory) =>
        DreamBubble.Relevance(id,DayMode.Free,memory)>1;

    // Draw one variant per family so adding equipment or a new swing does
    // not crowd out a jump. A recent, vivid memory gets first consideration.
    private Slot[]? DreamVariant(GreetingFrames faces,DayMode mode,ThoughtCue memory,
        bool swings,bool firstRecall,ulong nearby)
    {
        Slot[]? choice=null, repeat=null, fall=null;
        double total=0;
        int best=0;
        foreach(int id in swings ? DreamSwings:DreamMotions)
        {
            var clip=faces.Cached(id);
            if((nearby&Subject(id))!=0 || !DreamReady(clip,id))continue;
            if(id==33 && memory.Feeling!=ThoughtFeeling.Surprise){fall=clip;continue;}
            if(id==lastDream){repeat=clip;continue;}
            double weight;
            if(swings)
            {
                // Prefer the wide arcs that still read at miniature size.
                weight=id is 16 or 17 or 19 or 20 or 23 ? 2:1;
                if(id==memory.Motion)weight*=3;
                if(id==lastDreamSwing)weight*=.18;
            }
            else
            {
                int score=DreamBubble.Relevance(id,mode,memory);
                if(firstRecall)
                {
                    int priority=Recalls(id,memory) ? score:0;
                    if(priority<best)continue;
                    if(priority>best){best=priority;total=0;}
                }
                weight=1+Math.Max(0,score);
                // Sleep itself is a weak cue. Repeated naps should not
                // alternate between the same two high-scoring memories.
                if(memory.Feeling is ThoughtFeeling.None or ThoughtFeeling.Sleepy)
                    weight=Math.Sqrt(weight);
            }
            if(id==priorDream)weight*=.35;
            total+=weight;
            if(random.NextDouble()*total<weight)choice=clip;
        }
        return choice??repeat??fall;
    }

    private enum DreamKind { None, Item, Swing, Jump, Memory }
    private static DreamKind KindOfDream(int id)=>id switch {
        <0=>DreamKind.None, DreamLoot.MotionId=>DreamKind.Item,
        6=>DreamKind.Jump, >=13 and <=23=>DreamKind.Swing, _=>DreamKind.Memory
    };

    internal Slot[]? PickDream(GreetingFrames faces,DayMode mode,ThoughtCue memory,
        Walker? actor=null,double now=0)
    {
        var neighbours=NearbyDreams(actor,now);
        ulong nearby=neighbours.Subjects;
        bool vivid=memory.Feeling is not (ThoughtFeeling.None or ThoughtFeeling.Sleepy) &&
            memory.Motion is not (6 or >=13 and <=23);
        bool firstRecall=vivid && lastDream<0;
        var recall=DreamVariant(faces,mode,memory,false,firstRecall,nearby);
        if(firstRecall && recall!=null && Recalls(recall[0].Motion.Id,memory))
            return recall;

        double total=0, reserveWeight=0, repeatWeight=0;
        Slot[]? choice=null, repeat=null, reserve=null;
        double Variety(DreamKind kind) => neighbours.Weight(kind)*
            (kind==KindOfDream(lastDream) ? .14 : kind==KindOfDream(priorDream) ? .48:1);
        void Offer(Slot[]? clip,double weight)
        {
            if(clip==null)return;
            int id=clip[0].Motion.Id;
            var kind=KindOfDream(id);
            weight*=Variety(kind);
            if(id==lastDream){repeat=clip;repeatWeight=weight;return;}
            // Keep a separate weighted fallback. It can win only when
            // every other eligible theme is missing or cannot be decoded.
            if(neighbours.Common(kind))
            {
                reserveWeight+=weight;
                if(random.NextDouble()*reserveWeight<weight)reserve=clip;
                return;
            }
            total+=weight;
            if(random.NextDouble()*total<weight)choice=clip;
        }

        if(recall?[0].Motion.Id!=33 || memory.Feeling==ThoughtFeeling.Surprise)
            Offer(recall,vivid ? 46:20);
        Offer(DreamVariant(faces,mode,memory,true,false,nearby),memory.Motion is >=13 and <=23 ? 54:26);
        var jump=faces.Cached(6);
        if((nearby&Subject(6))==0 && DreamReady(jump,6))Offer(jump,memory.Motion==6 ? 48:22);

        // Draw only from the active library after its item family wins.
        // Otherwise the cached animation is still ready this frame.
        if((nearby&Subject(DreamLoot.MotionId))==0 && (lastDreamItem==null || choice==null))
        {
            // Only confirmed appearances consume the two-picture gap.
            // Count the original shelf so a replacement wish can surface if
            // no motion survives, without looping two pictures forever.
            double priority=DreamLoot.Priority(faces,lastDreamItem,priorDreamItem,out int count);
            bool motion=(choice??reserve??repeat??recall)!=null;
            bool waiting=motion && count==1 && (lastDreamItem!=null || priorDreamItem!=null);
            // A fallback motion still competes against a fading item. With
            // no motion left, allow a quiet turn for a weak item instead.
            double loot=motion ? priority*Variety(DreamKind.Item):priority;
            double fallback=reserve!=null ? reserveWeight:repeat!=null ? repeatWeight:20;
            double pool=motion ? loot+(choice!=null ? total:fallback) : Math.Max(20,loot);
            if(!waiting && loot>0 && random.NextDouble()*pool<loot &&
                DreamLoot.Pick(faces,random,lastDreamItem,priorDreamItem) is {Length:1} item &&
                item[0].Motion.Id==DreamLoot.MotionId &&
                item[0].Frame is {Art:DreamLoot.MotionId,IsSample:false})
                return item;
        }

        choice??=reserve??repeat??recall;
        if(choice==jump)
        {
            // The jump consists of one native image. A standing image gives
            // the inset a takeoff and a landing without moving the sleeper.
            var stand=faces.Cached(0);
            for(int i=0;i<stand.Length;i++)
                if(DreamFrame(stand[i],0,i,true) &&
                    stand[i].Frame!.Fingerprint!=jump[0].Frame!.Fingerprint)return [jump[0],stand[i]];
        }
        return choice;
    }
}
