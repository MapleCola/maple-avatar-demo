using System.Windows;
using static Avatar.Checks;

namespace Avatar;

internal static class ThoughtChecks
{
    private sealed class SceneKit
    {
        public readonly Library Library=new();
        public readonly GreetingFrames Faces;
        public readonly Walker Actor;
        public readonly MeetingSpace Room = new();
        public int Requests;
        public Frame Body(int id,int index=0)=>Library.Groups[id][index].Frame!;
        public SceneKit(bool complete=true,int lane=0)
        {
            foreach(var slot in Library.Groups.SelectMany(g=>g))
                if(complete || slot.Motion.Id is 0 or 2)Library.Store(slot,Sample.Make(slot,lane));
            Faces=new(new RestFrames(Library));
            Actor=new(lane,Room,Faces,()=>Requests++,new Random(819));
            Room.Attach(Actor);
        }
        public Frame Show(Frame body,double now,bool right=false)=>Actor.Thought.Show(Actor,body,now,right);
        public void Mode(DayMode mode)
        {
            Actor.Thought.Reset();
            Room.Plan.Choose(mode,new DesktopArea(new Rect(0,0,1440,900),1,7,new Rect(300,300,640,200)),0);
        }
    }

    public static void Run()
    {
        var kit=new SceneKit();
        DeviceEmoji.Clear();
        try
        {
            CheckMissing(kit);
            CheckPixels(kit);
            CheckScenes(kit);
            CheckSignals(kit);
            CheckPortraits();
            CheckAutomatic();
            CheckDreams(kit);
            CheckSparse();
            CheckBounds(kit);
            CheckStagger(kit);
        }
        finally
        {
            kit.Room.Detach(kit.Actor);
            DeviceEmoji.Clear();
        }
    }

    private static void CheckStagger(SceneKit kit)
    {
        var room=new MeetingSpace();
        room.Plan.Choose(DayMode.Hunt,new DesktopArea(new Rect(0,0,1700,920),1,7),0);
        var walkers=Enumerable.Range(0,MeetingSpace.MaxPets)
            .Select(lane=>new Walker(lane,room,kit.Faces,()=>throw new Exception("unexpected art request"))).ToArray();
        foreach(var actor in walkers)room.Attach(actor);
        var episodes=new int[walkers.Length];
        var symbols=new int[walkers.Length];
        var visible=new bool[walkers.Length];
        int peak=0;
        for(int tick=0;tick<960;tick++)
        {
            int count=0;
            foreach(var actor in walkers)
            {
                var frame=actor.Thought.Show(actor,kit.Body(2),tick*.1,false);
                bool showing=frame.Body!=frame;
                if(showing)
                {
                    if((frame.ThoughtArt>=0)==(frame.Feeling!=ThoughtFeeling.None))
                        throw new Exception("thought must contain exactly one image");
                    count++;
                    if(!visible[actor.Lane])
                    {
                        episodes[actor.Lane]++;
                        if(frame.Feeling!=ThoughtFeeling.None)symbols[actor.Lane]++;
                    }
                }
                visible[actor.Lane]=showing;
            }
            peak=Math.Max(peak,count);
        }
        foreach(var actor in walkers)room.Detach(actor);
        Check(peak==1 && episodes.Min()>=6 && episodes.Max()-episodes.Min()<=1,
            "six uninterrupted walks retain their stagger across repeated ambient thoughts");
        Check(symbols.Min()>=3 && Enumerable.Range(0,walkers.Length).All(i=>Math.Abs(2*symbols[i]-episodes[i])<=1),
            "each walker takes separate turns with motion and emoji even without a greeting");
    }

    // An asymmetric premultiplied test tile, never a bundled emoji or font.
    private static byte[] Tile(ThoughtFeeling feeling)
    {
        var pixels=new byte[DeviceEmoji.Bytes];
        for(int y=0;y<40;y++)for(int x=0;x<40;x++)
        {
            if(y==0 || x>14 && x<33 || y>32)continue;
            int p=4*(40*y+x);
            pixels[p]=(byte)(4*x);
            pixels[p+1]=(byte)(3*y);
            pixels[p+2]=(byte)(20*(int)feeling);
            pixels[p+3]=(byte)(x<15 ? 173 : 255);
        }
        return pixels;
    }

    private static void CheckMissing(SceneKit kit)
    {
        var joy=ThoughtFeeling.Joy;
        var slot=kit.Faces.SeatedSlot(Greeting.Smile)!;
        slot.Frame=Sample.Make(slot);
        var face=slot.Frame!;
        var blank=new byte[DeviceEmoji.Bytes];
        var notPremultiplied=new byte[DeviceEmoji.Bytes];
        notPremultiplied[1]=255;
        Check(!DeviceEmoji.Set(joy,[]) && !DeviceEmoji.Set(joy,blank) &&
            !DeviceEmoji.Set(joy,notPremultiplied) && !DeviceEmoji.Set(ThoughtFeeling.None,Tile(joy)) &&
            DeviceEmoji.Get(joy)==null,"the shared emoji registry rejects invalid or blank tiles");
        kit.Mode(DayMode.Free);
        var fallback=kit.Show(face,0);
        Check(fallback.ThoughtArt==7 && fallback.Feeling==ThoughtFeeling.None && fallback.Body==face &&
            kit.Requests==0, "without an OS glyph the existing seated action plays by itself");
        Check(DeviceEmoji.Set(joy,Tile(joy)) && kit.Show(face,.1)==fallback &&
            kit.Show(face,5) is {Feeling:ThoughtFeeling.Joy,ThoughtArt:-1,DreamArt:-1},
            "a new glyph can appear on the next reaction without switching a running clip halfway");
        var sparse=new SceneKit(false);
        foreach(int id in new[]{10,30,31,32})
            foreach(var clip in sparse.Library.Groups[id])sparse.Library.Store(clip,Sample.Make(clip));
        foreach(var mode in new[]{DayMode.Hunt,DayMode.Boss})
        {
            sparse.Mode(mode);
            var neutral=sparse.Body(0);
            sparse.Show(neutral,0);
            Check(sparse.Show(neutral,2) is {ThoughtArt:2,DreamArt:-1} && sparse.Requests==0,
                $"awake {mode} never substitutes a cached skill or gunshot for an unavailable cue");
        }
        sparse.Room.Detach(sparse.Actor);
    }

    private static void CheckPixels(SceneKit kit)
    {
        var body=kit.Body(7);
        var a=new byte[360000];
        var b=new byte[a.Length];
        body.Image.CopyPixels(a,1200,0);
        var marks=new HashSet<string>();
        foreach(var feeling in Enum.GetValues<ThoughtFeeling>().Skip(1))
        {
            var pixels=Tile(feeling);
            if(!DeviceEmoji.Set(feeling,pixels))throw new Exception("fixture registration failed");
            byte[] tile=DeviceEmoji.Get(feeling)!;
            if(tile==pixels || !tile.SequenceEqual(pixels))throw new Exception("fixture not copied");
            foreach(bool right in new[]{false,true})
            {
                var blend=DreamBubble.Emoji(body,feeling,tile,right);
                var scanned=new Frame(blend.Image);
                blend.Image.CopyPixels(b,1200,0);
                int row=(body.Bounds.Y-1)*1200;
                if(blend.Body!=body || blend.Art!=7 || blend.Expression!=body.Expression ||
                    blend.ThoughtArt!=-1 || blend.DreamArt!=-1 || blend.Feeling!=feeling ||
                    scanned.Bounds!=blend.Bounds || !b.AsSpan(row).SequenceEqual(a.AsSpan(row)) ||
                    !marks.Add(scanned.Fingerprint)) throw new Exception($"invalid OS emoji {feeling}");
                var site=blend.Bubble;
                int d=site.Glyph;
                if(blend.BubbleBounds is not {Width:57,Height:56} || d!=28)
                    throw new Exception("the cloud and the glyph must both shrink");
                for(int y=0;y<d;y++)for(int x=0;x<d;x++)
                {
                    int dst=4*((site.Y-d/2+y)*300+site.X-d/2+(right ? d-1-x:x));
                    // Independent supersampling of each target pixel on white.
                    int blue=0,green=0,red=0;
                    for(int j=0;j<40;j++)for(int i=0;i<40;i++)
                    {
                        int src=4*((40*y+j)/d*40+(40*x+i)/d);
                        int white=255-tile[src+3];
                        blue+=tile[src]+white;green+=tile[src+1]+white;red+=tile[src+2]+white;
                    }
                    if(b[dst]!=(blue+800)/1600 || b[dst+1]!=(green+800)/1600 ||
                        b[dst+2]!=(red+800)/1600 || b[dst+3]!=255)
                            throw new Exception("the system glyph is mirrored, clipped or incorrectly blended");
                }
            }
        }
        Check(marks.Count==16,"eight OS tiles stay upright on white, preserve all original body pixels and never include a miniature");
        Check(Enum.GetValues<ThoughtFeeling>().Select(DeviceEmoji.Symbol).Distinct().Count()==9 &&
            DeviceEmoji.Symbol(ThoughtFeeling.None)=="","eight reactions map to separate system emoji");
    }

    private static void CheckScenes(SceneKit kit)
    {
        var body=kit.Body(7);
        foreach(var (mode,feeling,art,gap) in new[]{
            (DayMode.Video,ThoughtFeeling.Focus,7,23),(DayMode.Work,ThoughtFeeling.Focus,11,55),
            (DayMode.Game,ThoughtFeeling.Focus,11,36),(DayMode.Boss,ThoughtFeeling.Cheer,11,29),
            (DayMode.Hunt,ThoughtFeeling.Joy,13,14),(DayMode.Rest,ThoughtFeeling.Sleepy,7,31)})
        {
            kit.Mode(mode);
            double begin=mode==DayMode.Work?14.1:2;
            bool quiet=kit.Show(body,0)==body && kit.Show(body,begin-1)==body;
            var picture=kit.Show(body,begin);
            bool separate=picture==kit.Show(body,begin+.03,true) && kit.Show(body,begin+3)==body;
            var emotion=kit.Show(body,begin+gap+.1);
            Check(quiet && separate && picture.Feeling==ThoughtFeeling.None && picture.ThoughtArt==art &&
                picture.Body==body && emotion.Body==body && emotion.Feeling==feeling && emotion.ThoughtArt==-1 &&
                emotion.DreamArt==-1,$"{mode} separates its cached action {art} from a later {feeling} emoji");
        }
        kit.Mode(DayMode.Boss);
        kit.Show(body,0);
        var active=kit.Show(body,2);
        var next=kit.Show(body,2.34);
        Check(active!=next && active.Body==next.Body && active.ThoughtArt==next.ThoughtArt &&
            active==kit.Show(body,2.96) && active.Image!=null && active.Resident!=null,
            "only the miniature animates, and its first composed cell is reused");
        kit.Room.Plan.Choose(DayMode.Rest,null,2.99);
        Check(kit.Show(body,3)==body && active.Resident==null && kit.Show(body,5).ThoughtArt==7,
            "changing activity immediately releases old thought images before the new action");
        kit.Mode(DayMode.Work);
        kit.Show(body,0);
        Check(kit.Show(body,14).ThoughtArt==11 && kit.Show(body,42)==body &&
            kit.Show(body,69).Feeling==ThoughtFeeling.Focus && kit.Requests==0,
            "work has long quiet intervals and no artwork requests");
    }

    private static void CheckSignals(SceneKit kit)
    {
        foreach(var (kind,feeling) in new[]{
            (Greeting.Smile,ThoughtFeeling.Joy),(Greeting.Wink,ThoughtFeeling.Wink),
            (Greeting.Glare,ThoughtFeeling.Stern),(Greeting.Flustered,ThoughtFeeling.Surprise),
            (Greeting.Cheer,ThoughtFeeling.Cheer)})
        {
            kit.Mode(DayMode.Free);
            var slot=kit.Faces.SeatedSlot(kind) ?? kit.Faces.Slots[(int)kind];
            slot.Frame=Sample.Make(slot);
            var expression=slot.Frame!;
            var picture=kit.Show(expression,0);
            Check(picture.Feeling==feeling && picture.ThoughtArt==-1 && picture.DreamArt==-1 &&
                picture.Art==expression.Art && picture.Expression==expression.Expression &&
                picture.Body==expression && kit.Actor.Thought.Recent(1).Feeling==feeling,
                $"{kind} follows the visible expression without changing the pose");
        }
        kit.Mode(DayMode.Boss);
        var smile=kit.Faces.SeatedSlot(Greeting.Smile)!.Frame!;
        kit.Show(kit.Body(7),0);
        var action=kit.Show(kit.Body(7),2);
        var left=kit.Show(smile,2.1);
        var right=kit.Show(smile,2.2,true);
        Check(action.ThoughtArt==11 && left is {ThoughtArt:-1,Feeling:ThoughtFeeling.Joy} &&
            right.Feeling==left.Feeling && right!=left && kit.Show(smile,2.3)==left &&
            kit.Show(smile,2.4,true)==right,
            "a reaction replaces the entire action and caches both unmirrored glyph orientations");
        kit.Mode(DayMode.Free);
        var body=kit.Body(0);
        kit.Show(body,0);
        kit.Actor.Dozing=true;
        Check(kit.Show(body,2).ThoughtArt==7 && kit.Show(body,21).Feeling==ThoughtFeeling.Sleepy,
            "actual drowsiness takes precedence over walking activity");
        kit.Actor.Dozing=false;
        kit.Actor.PassingBehind=true;
        Check(kit.Show(body,21.1)==body,"partially covered walkers drop the bubble without moving the character");
        kit.Actor.PassingBehind=false;
        kit.Actor.PointerDown=true;
        Check(kit.Show(smile,21.2)==smile,"pressing clears the thought and does not mask the seated response");
        kit.Actor.PointerDown=false;
        kit.Actor.Options=kit.Actor.Options with { Lifestyle=Intensity.Off };
        Check(kit.Show(smile,30)==smile,"turning off automatic life also disables the extra artwork");
        kit.Actor.Options=WalkOptions.Default;
    }

    private static void CheckPortraits()
    {
        var colors=new HashSet<string>();
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            var kit=new SceneKit(false,i);
            var plan=kit.Room.Plan;
            var slot=kit.Faces.SeatedSlot(Greeting.Wink)!;
            slot.Frame=Sample.Make(slot,i);
            var body=slot.Frame;
            var tile=IndoorPortrait.Tile(body);
            if(tile is not {Length:DeviceEmoji.Bytes} || !colors.Add(Convert.ToHexString(tile)))
                throw new Exception("a seated portrait is missing or belongs to a different sample");
            var device=kit.Show(body,0);
            plan.SetAppearance(100,true);
            var portrait=kit.Show(body,.1);
            var expected=DreamBubble.Emoji(body,ThoughtFeeling.Wink,tile,false,portrait:body);
            if(device.FaceEmote || device.Feeling!=ThoughtFeeling.Wink || !portrait.FaceEmote ||
               portrait.Feeling!=device.Feeling || portrait.Body!=body || portrait.ThoughtArt!=-1 ||
               portrait.DreamArt!=-1 || portrait!=kit.Show(body,.2) ||
               new Frame(expected.Image).Fingerprint!=new Frame(portrait.Image).Fingerprint ||
               portrait.Fingerprint==device.Fingerprint)
                throw new Exception("changing the emote setting restarted the thought or selected another face");
            plan.SetAppearance(100,false);
            var restored=kit.Show(body,.3);
            if(restored.FaceEmote || restored.Feeling!=device.Feeling || portrait.Resident!=null ||
                kit.Requests!=0 || new Frame(restored.Image).Fingerprint!=new Frame(device.Image).Fingerprint)
                throw new Exception("the original device emoji did not return on the next frame");
            plan.SetAppearance(100,true);
            var first=kit.Show(body,.4);
            slot.Frame=Sample.Make(slot,(i+1)%MeetingSpace.MaxPets);
            var replacement=kit.Show(slot.Frame,.5);
            if(first.Resident!=null || !replacement.FaceEmote || replacement.Body!=slot.Frame ||
                new Frame(replacement.Image).Fingerprint!=new Frame(DreamBubble.Emoji(slot.Frame,
                    ThoughtFeeling.Wink,IndoorPortrait.Tile(slot.Frame)!,false,portrait:slot.Frame).Image).Fingerprint)
                throw new Exception("a changed source reused a previously cached outfit");
            kit.Room.Detach(kit.Actor);
        }
        Check(colors.Count==6,"six original faces replace and restore each system wink in the same episode");

        var one=new SceneKit(false,1);
        var ordinary=one.Body(0);
        one.Room.Plan.SetAppearance(100,true);
        one.Mode(DayMode.Boss);
        one.Show(ordinary,0);
        var fallback=one.Show(ordinary,5);
        Check(!fallback.FaceEmote && fallback.Feeling==ThoughtFeeling.Cheer && fallback.ThoughtArt==-1 &&
            one.Faces.Next==null && one.Requests==0,"missing face art falls back to the device without requesting it");
        one.Mode(DayMode.Free);
        var raw=new byte[360000];
        // Valid overall silhouette, but no pixels in the head region.
        for(int i=0;i<144;i++)raw[4*((185+i/12)*300+137+i%12)+3]=255;
        var blank=new Frame(new System.Windows.Media.Imaging.BitmapSource(raw)){Art=0,Expression=2};
        Check(one.Show(blank,0) is {FaceEmote:false,Feeling:ThoughtFeeling.Joy,ThoughtArt:-1},
            "an empty portrait crop uses a single emoji, never a blank or stale face");
        var glare=one.Faces.Slots[(int)Greeting.Glare];
        glare.Frame=Sample.Make(glare,1);
        one.Mode(DayMode.Work);
        one.Show(ordinary,0);
        Check(one.Show(ordinary,18,true) is {FaceEmote:false,Feeling:ThoughtFeeling.Focus,ThoughtArt:-1},
            "work focus uses the matching device symbol even when a glare portrait is available");
        foreach(var (mode,feeling,source) in new[]{
            (DayMode.Rest,ThoughtFeeling.Sleepy,one.Faces.Expressions[1]),
            (DayMode.Boss,ThoughtFeeling.Cheer,one.Faces.SeatedSlot(Greeting.Smile)!)})
        {
            one.Mode(mode);
            source.Frame=Sample.Make(source,1);
            one.Show(ordinary,0);
            var actual=one.Show(ordinary,18,true);
            var expected=DreamBubble.Emoji(ordinary,feeling,IndoorPortrait.Tile(source.Frame)!,true,portrait:source.Frame);
            if(!actual.FaceEmote || actual.Feeling!=feeling || actual.ThoughtArt!=-1 ||
               new Frame(expected.Image).Fingerprint!=new Frame(actual.Image).Fingerprint)
                throw new Exception($"wrong cached face for {mode}");
        }
        Check(one.Faces.Next==null && one.Requests==0 && one.Library.Loaded==7,
            "closed eyes and a seated smile use only this character's loaded slots");
        one.Room.Detach(one.Actor);
    }

    private static void CheckAutomatic()
    {
        var kit=new SceneKit();
        kit.Room.Plan.Automatic=true;
        foreach(bool portraits in new[]{true,false})
        {
            kit.Room.Plan.SetAppearance(100,portraits);
            foreach(var mood in Enum.GetValues<Greeting>())
            foreach(var slot in new[]{kit.Faces.Slots[(int)mood],kit.Faces.SeatedSlot(mood)})
            {
                if(slot==null)continue;
                var body=slot.Frame=Sample.Make(slot);
                kit.Mode(DayMode.Free);
                if(kit.Show(body,0)!=body || kit.Show(body,100)!=body ||
                    kit.Actor.Thought.Recent(100.1).Feeling==ThoughtFeeling.None)
                    throw new Exception($"duplicated automatic {slot.Code} {mood}, portraits={portraits}");
            }
        }
        Check(kit.Actor.Thought.Portrait(kit.Body(0),ThoughtFeeling.Focus)==null &&
            kit.Actor.Thought.Portrait(kit.Body(0),ThoughtFeeling.Curious)==null &&
            kit.Actor.Thought.Portrait(kit.Body(0),ThoughtFeeling.Stern)?.Expression==4 &&
            kit.Actor.Thought.Portrait(kit.Body(0),ThoughtFeeling.Surprise)?.Expression==5,
            "only anger and surprise can use glare and flustered portraits");
        kit.Room.Plan.SetAppearance(100,true);
        kit.Mode(DayMode.Work);
        var plain=kit.Body(0);
        kit.Show(plain,0);
        var active=kit.Show(plain,100);
        var smile=kit.Faces.Slots[(int)Greeting.Smile].Frame!;
        Check(active is {Feeling:ThoughtFeeling.Focus,FaceEmote:false} &&
              kit.Show(smile,100.1)==smile && active.Resident==null && kit.Show(plain,100.2)==plain,
            "visible expression clears a different pending symbol without reviving it afterwards");
        var lid=kit.Faces.Expressions[1];
        var blink=lid.Frame=Sample.Make(lid);
        var stale=DreamBubble.Compose(blink,kit.Body(5),5,true);
        kit.Mode(DayMode.Rest);
        Check(kit.Show(stale,0)==blink && kit.Show(blink,1)==blink && kit.Show(blink,100)==blink,
            "closed eyes alone cannot start a dream or revive a sleep bubble");
        foreach(var mode in new[]{DayMode.Free,DayMode.Game,DayMode.Hunt,DayMode.Boss,DayMode.Video})
        {
            kit.Mode(mode);
            kit.Show(plain,0);
            foreach(int id in new[]{2,6,10,30,31,32})
            {
                var body=kit.Body(id);
                if(kit.Show(body,100*(id+1))!=body)
                    throw new Exception($"unprompted automatic celebration in {mode} while showing A{id:00}");
            }
        }
        Check(kit.Requests==0,"walking and selecting a game or video never imply a win or trigger new art");
        kit.Room.Detach(kit.Actor);
    }

    private static void CheckDreams(SceneKit kit)
    {
        int Recall(DayMode mode,ThoughtCue cue) =>
            kit.Actor.Life.PickDream(kit.Faces,mode,cue)![0].Motion.Id;
        kit.Mode(DayMode.Free);
        kit.Show(kit.Body(8),0);
        var memory=kit.Actor.Thought.Recent(1);
        Check(memory.Motion==8 && Recall(DayMode.Free,memory)==38 &&
            Recall(DayMode.Free,new(ThoughtFeeling.Curious,9))==39 &&
            kit.Actor.Thought.Recent(30).Feeling==ThoughtFeeling.None,
            "a recent ladder or rope returns as its own climbing dream, then the memory expires");
        Check(Recall(DayMode.Free,new(ThoughtFeeling.Wink,0)) is 5 or 36 or 40 &&
            Recall(DayMode.Free,new(ThoughtFeeling.Surprise,0)) is 33 or 36 &&
            Recall(DayMode.Boss,Thought.Activity(DayMode.Boss)) is 30 or 31 or 32 &&
            Recall(DayMode.Video,Thought.Activity(DayMode.Video))==41,
            "dream selection uses the last gesture and activity, rather than an unrelated clip");
        var arc=new DreamBubble();
        var body=kit.Body(4);
        arc.Begin(body,kit.Library.Groups[5]);
        Frame first=arc.Picture(.1)!, second=arc.Picture(.4)!;
        Check(first.Body==body && first.Feeling==ThoughtFeeling.None && first.DreamArt==5 &&
            first.ThoughtArt==5 && first!=second && kit.Show(first,31)==body,
            "a composed clip animates but cannot make an awake prone actor dream");
        arc.End();
        Check(arc.Picture(0)==null && first.Resident==null && second.Resident==null,
            "interruption releases the dream and its miniature cache");
    }

    private static void CheckSparse()
    {
        var kit=new SceneKit(false);
        var body=kit.Body(0);
        kit.Mode(DayMode.Boss);
        kit.Show(body,0);
        var picture=kit.Show(body,2);
        Check(picture.Feeling==ThoughtFeeling.None && picture.ThoughtArt==2 &&
            kit.Show(body,31) is {Feeling:ThoughtFeeling.Cheer,ThoughtArt:-1} &&
            kit.Library.Loaded==7 && kit.Requests==0 && kit.Faces.Next==null,
            "seven required poses suffice for separate action and emoji turns without new requests");
        var broken=kit.Library.Groups[30];
        broken[0].Frame=body;
        Check(!LocalLife.ThoughtReady(broken),"a standing fallback cannot masquerade as a complete shot");
        kit.Room.Detach(kit.Actor);
    }

    private static void CheckBounds(SceneKit kit)
    {
        var body=kit.Body(7);
        var ordinary=kit.Body(0);
        kit.Mode(DayMode.Video);
        kit.Show(body,0);
        var screen=new DesktopArea(new Rect(0,0,1700,920),1);
        var path=WalkTrack.Place(screen,kit.Library.Bounds,0,out _);
        var ground=Ground.Of(Corridor.For(screen,path,false));
        foreach(bool right in new[]{false,true})
        {
            var action=new Performance(860,0,new Pose(0,right,0),body,true);
            var at=new WalkResult(path,action,new(ground,860,ground.Y,TravelMode.Walking,0),false,true);
            var bare=SpriteLayout.Plan(screen,at,ordinary,body);
            var thought=SpriteLayout.Plan(screen,at,ordinary,body,actor:kit.Actor,now:2);
            Check(thought.Decorated && thought.Image.Body==body && thought.Ink==bare.Ink &&
                thought.Center==bare.Center && thought.ContactY==bare.ContactY && thought.Seated==bare.Seated &&
                thought.OverDecoration(new Point(thought.Center,thought.Ink.Top-15)),
                $"the bubble is outside the body hit region, feet and pivot are unchanged, right={right}");
        }
    }
}
