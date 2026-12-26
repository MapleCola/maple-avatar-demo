namespace Avatar;

internal static partial class Checks
{
    // Hold the simulated room at its closed-eye frame while advancing the thought
    // clock. This isolates repeated choices from seat changes and waking blinks.
    private static void CheckMoonDreams()
    {
        var room=new GroupRestChecks.Room(1,seed:74);
        room.Shelter(80,145);
        room.Plan.Choose(DayMode.Rest,null,room.Now);
        room.Settle();
        room.For(7);
        room.Plan.Automatic=true;
        room.Tick();
        var pet=room.Pets[0];
        var rest=room.Frames[0];
        var body=rest.Expressions[1].Frame ?? throw new Exception("missing closed seat fixture");
        if(!pet.RestSleeping || !pet.InHome || body.Expression!=6)
            throw new Exception("dream fixture never reached a settled sleep");
        var pose=room.Results[0];
        room.Results[0]=pose with {Action=pose.Action with {Extra=body}};
        var ordinary=room.Drawing(0,false);
        // Simulate a loaded motion cache in the existing isolated test room.
        // These are robot pixels with synthetic cache flags, never equipment or
        // evidence about source-file integrity. No feed or native host is used.
        foreach(int id in new[]{0,5,6}.Concat(Enumerable.Range(13,11)).Concat(Enumerable.Range(30,12)))
            foreach(var slot in rest.MotionFrames(id))
                slot.Frame=new Frame(Sample.Make(slot).Image,true){VerifiedBody=true};

        var faces=new GreetingFrames(rest);
        Check(!DreamLoot.Available(faces) && DreamLoot.CandidateCount(faces)==0,
            "a motion library alone cannot activate an equipment dream");
        MoonItemBoundary(body);
        MoonDreamsFloatingItem(body);
        var events=new List<int>();
        var firstPixels=new byte[360000];
        var laterPixels=new byte[firstPixels.Length];
        int animated=0;
        int Episode(int n)
        {
            double start=n*120;
            int art=-1;
            bool airborne=false,landed=false,airPixelsChanged=false,moved=false;
            var changes=new HashSet<string>();
            for(int tick=0;tick<=40;tick++)
            {
                var view=room.WithThought(0,start+tick*.1);
                var cell=view.Image;
                if(cell.DreamArt<0)continue;
                if(!view.Decorated || cell.Body!=body || view.Ink!=ordinary.Ink ||
                   cell.Feeling!=ThoughtFeeling.None || cell.DreamPicture is not {} picture ||
                   art>=0 && art!=cell.DreamArt ||
                   cell.DreamArt!=picture.Art && !(cell.DreamArt==6 && picture.Art==0))
                    throw new Exception($"dream changed its pose, source or story at episode {n}, tick {tick}");
                art=cell.DreamArt;
                if(art==DreamLoot.MotionId)
                    throw new Exception("equipment appeared in a sample-only room");
                if((uint)picture.Art>=Motion.All.Length ||
                    !rest.MotionFrames(picture.Art).Any(s=>s.Frame==picture) ||
                    rest.MotionFrames(art).Any(s=>s.Frame==null || s.Frame.Art!=art))
                    throw new Exception($"dream used a partial or foreign clip A{art}");
                if(art==6 && picture.Art==0 && airborne)landed=true;
                if(art==6 && picture.Art==6 && !airPixelsChanged)
                {
                    if(!airborne)cell.Image.CopyPixels(firstPixels,1200,0);
                    else
                    {
                        cell.Image.CopyPixels(laterPixels,1200,0);
                        airPixelsChanged=!firstPixels.AsSpan().SequenceEqual(laterPixels);
                    }
                    airborne=true;
                }
                if(art is >=13 and <=23 && !moved)
                {
                    if(changes.Count==0)cell.Image.CopyPixels(firstPixels,1200,0);
                    else if(!changes.Contains(picture.Fingerprint))
                    {
                        cell.Image.CopyPixels(laterPixels,1200,0);
                        moved=!firstPixels.AsSpan().SequenceEqual(laterPixels);
                    }
                }
                changes.Add(picture.Fingerprint);
            }
            if(art==6 && (!airborne || !airPixelsChanged || n<96 && !landed))
                throw new Exception($"jump {n} missing airborne motion or available landing");
            if(moved)animated++;
            // Keep eight consecutive opportunities in a single uninterrupted sleep.
            // A cover then clears the episode without resetting the actor's memory.
            if(n%8!=7)return art;
            pet.PassingBehind=true;
            var hidden=room.WithThought(0,start+5);
            pet.PassingBehind=false;
            if(hidden.Image.DreamArt>=0)throw new Exception("covered sleeper retained its dream");
            return art;
        }
        for(int n=0;n<96;n++)
        {
            int id=Episode(n);
            if(id>=0)events.Add(id);
        }
        // Count episodes, not animation frames or distinct IDs for the same subject.
        var topics=events.Select(id=>id switch {6=>6,>=13 and <=23=>13,_=>0}).ToArray();
        int jump=topics.Count(t=>t==6),swing=topics.Count(t=>t==13);
        int variants=events.Where(id=>id is >=13 and <=23).Distinct().Count();
        int transitions=topics.Zip(topics.Skip(1)).Distinct().Count();
        int repeats=events.Zip(events.Skip(1)).Count(pair=>pair.First==pair.Second);
        int cycle=Enumerable.Range(1,12).FirstOrDefault(period=>topics.Length>=8+period*3 &&
            topics.Skip(8+period).SequenceEqual(topics.Skip(8).Take(topics.Length-8-period)));
        string report=$"episodes={events.Count} jump={jump} swing={swing} moving={animated} "+
            $"variants={variants} transitions={transitions} repeats={repeats} period={cycle} ids="+string.Join(",",events.Distinct().Order());
        Check(events.Count>=48 && jump>=2 && variants>=2 && animated==swing && transitions>3 &&
            cycle==0 && repeats==0,
            "automatic sleep displays jump and moving swings without a fixed topic cycle, "+report);

        // Previously usable clips can become incomplete, mismatched, or repeated.
        // Leave only one eligible jump on the synthetic motion shelf.
        for(int id=0;id<Motion.All.Length;id++)
            if(id is not (6 or 7 or >=13 and <=17))
                foreach(var slot in rest.MotionFrames(id))slot.Frame=null;
        rest.MotionFrames(13)[^1].Frame=null;
        rest.MotionFrames(14)[1].Frame=rest.Seat.Frame;
        foreach(var s in rest.MotionFrames(15))s.Frame=rest.MotionFrames(15)[0].Frame;
        rest.MotionFrames(16)[1].Frame!.VerifiedBody=false;
        var robot=rest.MotionFrames(17)[1];
        robot.Frame=Sample.Make(robot);
        robot.Frame.VerifiedBody=true;
        var sparse=Enumerable.Range(96,16).Select(Episode).ToArray();
        Check(sparse.Contains(6) && sparse.All(id=>id is -1 or 6) && !DreamLoot.Available(faces),
            "partial, mismatched, static, unverified and sample clips never displace the remaining jump");
        MoonDreamNeighbours();
    }

    // Both actors have one possible subject. A pending drawing temporarily
    // reserves it. Only a drawing the user saw should affect later choices.
    private static void MoonDreamNeighbours()
    {
        foreach(bool shown in new[]{false,true})
        foreach(int id in new[]{5,6,16})
        {
            var room=new GroupRestChecks.Room(2);
            room.Shelter();
            room.Plan.SetHome(1,false);
            room.Plan.Automatic=true;
            foreach(var rest in room.Frames)
                foreach(var slot in rest.MotionFrames(id))
                    slot.Frame=new Frame(Sample.Make(slot).Image,true){VerifiedBody=true};
            room.Plan.Choose(DayMode.Rest,null,room.Now);
            room.For(9);
            var friend=room.Pets[1];
            var supply=new GreetingFrames(room.Frames[1]);
            int? Offered(double seconds)=>friend.Life.PickDream(supply,DayMode.Rest,default,friend,
                room.Now+seconds)?[0].Motion.Id;
            if(!room.Pets.All(p=>p.RestSleeping) || Offered(0)!=id)
                throw new Exception($"missing peer fixture A{id}");
            room.WithThought(0,0);
            var first=room.WithThought(0,.9,displayed:shown);
            if(first.Image.DreamArt!=id || Offered(1)!=null)
                throw new Exception($"peer reused an active dream A{id}");
            if(room.WithThought(0,3.2).Decorated || Offered(3.2)!=(shown ? (int?)null:id) ||
               Offered(15)!=id)
                throw new Exception($"wrong peer quiet interval after A{id} shown={shown}");
        }
        Check(true,"a friend's active dream reserves a scene, jump or swing, and only a visible dream extends that reservation");
    }

    // Exercise the compositor only. This two-colour marker never enters DreamLoot.
    private static void MoonDreamsFloatingItem(Frame body)
    {
        static Frame Marker(bool swap)
        {
            var data=new byte[360000];
            for(int y=140;y<156;y++)for(int x=130;x<170;x++)
            {
                int p=4*(300*y+x);
                data[p+((x<142)^swap ? 2:1)]=data[p+3]=255;
            }
            return new Frame(System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
                System.Windows.Media.PixelFormats.Pbgra32,null,data,1200),true){IsSample=true};
        }
        static (int Left,int Top,string Colours) Stamp(Frame frame,bool reflected=false)
        {
            var pixels=new byte[360000];
            frame.Image.CopyPixels(pixels,1200,0);
            int left=300,top=300;
            var colours=new System.Text.StringBuilder();
            var b=frame.BubbleBounds;
            for(int y=b.Y;y<b.Y+b.Height;y++)for(int i=0;i<b.Width;i++)
            {
                int x=b.X+(reflected ? b.Width-1-i:i),p=4*(300*y+x);
                if(pixels[p]!=0 || pixels[p+3]!=255 || pixels[p+1]+pixels[p+2]!=255)continue;
                left=Math.Min(left,x);top=Math.Min(top,y);
                colours.Append((char)('A'+pixels[p+2]));
            }
            if(colours.Length==0 || colours[0]==colours[colours.Length-1])throw new Exception("missing two-colour marker");
            return (left,top,colours.ToString());
        }
        var faces=new GreetingFrames(new RestFrames(new Library()));
        var slot=new Slot(new Motion(90,"","",1),0){Frame=Marker(false)};
        var icon=slot.Frame!;
        var clip=new DreamBubble();
        clip.Begin(body,[slot]);
        Frame At(double seconds)=>clip.Picture(seconds) ?? throw new Exception("missing synthetic item");
        var low=At(0);
        var high=At(1.1);
        var back=At(2.2);
        var right=DreamBubble.Compose(body,icon,90,true,shot:low.DreamStage,reflect:true);
        var a=Stamp(low);
        var b=Stamp(high);
        Check(back==low && a.Left==b.Left && a.Top>b.Top && a.Colours==b.Colours &&
            a==Stamp(right,true) && low.Fingerprint!=right.Fingerprint &&
            new[]{low,high,right}.All(f=>f.DreamArt==DreamLoot.MotionId && f.DreamPicture==icon &&
                f.DreamStage?.Picture==icon && f.Body==body && DreamLoot.ItemId(faces,f)==-1) &&
            DreamLoot.ItemId(faces,icon)==-1,"one synthetic item floats, returns and keeps its orientation without claiming a reward");
        right.ReleaseImage();
        slot.Frame=Marker(true);
        var replacement=At(0);
        slot.Frame=null;
        Check(replacement!=low && replacement.Fingerprint!=low.Fingerprint &&
            Stamp(replacement).Colours!=a.Colours && DreamLoot.ItemId(faces,replacement)==-1 &&
            clip.Picture(0)==null,"replacing or removing the item cannot reuse a stale composite");
        clip.End();
    }
}
