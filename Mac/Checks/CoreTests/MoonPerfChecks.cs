namespace Avatar;

internal static partial class Checks
{
    // Exercise both render owners. Six simultaneous clips are an isolated
    // stress case. The actual room may intentionally suppress nearby dreams.
    private static void CheckMoonPerf()
    {
        MoonPerfClips();
        MoonPerfRoom();
        MoonPerfReplace();
    }

    private static void MoonPerfClips()
    {
        int[] ids=[6,13,16,19,23,31];
        var clips=new DreamBubble[6];
        var bodies=new Frame[6];
        var frames=new Dictionary<int,Frame>();
        var pixels=new byte[360000];
        const int ticks=96, rounds=24;
        var keys=new int[ticks,6];
        for(int i=0;i<6;i++)
        {
            var eyes=new Slot(Motion.All[4],0,"E06.1");
            eyes.Frame=Sample.Make(eyes,i);
            bodies[i]=eyes.Frame!;
            var slots=new Library().Groups[ids[i]];
            foreach(var slot in slots)slot.Frame=Sample.Make(slot,i);
            clips[i]=new DreamBubble();
            clips[i].Begin(bodies[i],slots);
        }
        try
        {
            // Match Surface.Tick for decorated frames. Only a new texture
            // identity needs the packed sheet expanded into the host buffer.
            for(int t=0;t<ticks;t++)
            for(int i=0;i<6;i++)
            {
                var image=clips[i].Picture(t*.025) ?? throw new Exception($"missing clip {i}/{t}");
                if(image.Body!=bodies[i] || image.DreamArt!=ids[i] || image.KeptForWalk)
                    throw new Exception($"wrong dream owner or walk-cache admission {i}/{t}");
                int key=keys[t,i]=Mac.Hold(WalkPacket.Image(i),image,image.Image);
                if(frames.TryAdd(key,image))image.Image.CopyPixels(pixels,1200,0);
                else if(frames[key]!=image)throw new Exception("two dream frames shared a texture key");
            }
            // Runtime.swift configures 8+7*6 entries for a six-person roster.
            // Timing is diagnostic. Repainting a held pose must neither mint
            // texture keys nor allocate a new object per screen refresh.
            Check(frames.Count<=50 && Enumerable.Range(0,6).All(i=>
                frames.Values.Count(f=>f.Body==bodies[i])>=Motion.All[ids[i]].Count),
                $"six simultaneous sample clips use {frames.Count} distinct Mac texture keys");
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int round=0;round<rounds;round++)
            for(int t=0;t<ticks;t++)
            for(int i=0;i<6;i++)
            {
                var image=clips[i].Picture(t*.025) ?? throw new Exception("lost warm clip");
                int key=Mac.Hold(WalkPacket.Image(i),image,image.Image);
                if(key!=keys[t,i] || frames[key]!=image)
                    throw new Exception($"recomposed a cached dream at {i}/{t}");
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start);
            Console.WriteLine($"MOON_CACHE calls={rounds*ticks*6} keys={frames.Count} warmBytes={bytes} warmMs={elapsed.TotalMilliseconds:F2}");
            Check(bytes<=8192,"replaying warmed six-lane dream clips has no per-refresh allocation");
        }
        finally
        {
            for(int i=0;i<6;i++){Mac.ClearWalkImage(i);clips[i].End();}
        }
        Check(clips.All(d=>d.Picture(.1)==null) && frames.Values.All(f=>f.Resident==null),
            "ending six dreams releases every rendered cell and its bitmap");
    }

    private static void MoonPerfRoom()
    {
        var room=new GroupRestChecks.Room(6,2160,monitorHeight:1080);
        room.Shelter(80,145);
        room.Plan.Choose(DayMode.Rest,null,room.Now);
        room.For(10.2);
        room.Settle();
        room.For(7);
        foreach(var pet in room.Pets)
        {
            // Simulate the motion cache's acceptance flags using synthetic
            // robot pixels only. No original files or equipment are read.
            var rest=room.Frames[pet.Lane];
            foreach(var slot in new[]{rest.MotionFrames(6)[0],rest.MotionFrames(0)[0]})
                slot.Frame=new Frame(Sample.Make(slot,pet.Lane).Image,true){VerifiedBody=true};
        }
        room.Plan.Automatic=true;
        room.Tick();
        var held=new HashSet<Frame>();
        int draws=0;
        long bytes=0,baseBytes=0,thoughtBytes=0;
        for(int t=0;t<240;t++)
        for(int i=0;i<6;i++)
        {
            var plain=room.Drawing(i,false);
            var scene=room.WithThought(i,t*.025);
            if(scene.Image.Body!=plain.Image.Body || scene.Ink!=plain.Ink || scene.Center!=plain.Center ||
               scene.ContactY!=plain.ContactY)throw new Exception($"dream moved the sleeper {i}/{t}");
            if(!scene.Decorated)continue;
            if(!room.Pets[i].RestSleeping || scene.Image.DreamArt<0)
                throw new Exception($"unexpected rest decoration {i}/{t}");
            held.Add(scene.Image);
            var resident=scene.Image.Image;
            var pet=room.Pets[i];
            var site=pet.InHome ? scene.Image.Bubble:(BubbleSite?)null;
            bool right=room.Results[i].Action.Pose.Right;
            if(draws==0 && pet.InHome)MoonPerfSeatCost(room,i,plain,right);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int j=0;j<16;j++)
                if(room.Drawing(i,false).Image!=plain.Image)throw new Exception("unstable undecorated rest");
            baseBytes+=GC.GetAllocatedBytesForCurrentThread()-before;
            before=GC.GetAllocatedBytesForCurrentThread();
            for(int j=0;j<16;j++)
                if(pet.Thought.Show(pet,plain.Image.Body,room.Now+t*.025,right,site)!=scene.Image)
                    throw new Exception($"direct sleep render missed its cached frame {i}/{t}");
            thoughtBytes+=GC.GetAllocatedBytesForCurrentThread()-before;
            before=GC.GetAllocatedBytesForCurrentThread();
            for(int j=0;j<16;j++)
            {
                var again=room.WithThought(i,t*.025);
                if(again.Image!=scene.Image || again.Image.Image!=resident)
                    throw new Exception($"same-time room redraw invalidated a dream {i}/{t}");
                draws++;
            }
            bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
        }
        foreach(var pet in room.Pets)pet.Thought.Reset();
        Console.WriteLine($"MOON_ROOM redraws={draws} keys={held.Count} plainBytes={baseBytes} thoughtBytes={thoughtBytes} warmBytes={bytes}");
        // The old seat calculation used 128 bytes per refresh. Both the
        // seat and the dream cache should now stay hot on a repeated draw.
        Check(draws>0 && held.Count<=50 && held.All(f=>f.Resident==null) &&
            held.Any(f=>f.DreamPicture?.Art==6) && held.Any(f=>f.DreamPicture?.Art==0),
            "occupied room reuses the shown dream bitmap and clears it on reset");
        Check(baseBytes<=8192 && thoughtBytes<=8192 && bytes<=8192,
            "warmed dream lookup and occupied-room layout have no per-frame allocation");

        // Size and house zoom are independent of the selected movement speed.
        // The reference display is 1080 points high with a negative origin.
        var house=HomeRoom.Bounds(room.Plan,room.Floor);
        if(house.Width!=487 || house.Height!=522 || room.Plan.HomePercent!=145)
            throw new Exception($"145% shelter changed: {house.Width} x {house.Height}");
        foreach(var actor in room.Pets)
        {
            static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            if(actor.SizePercent!=80 || actor.SpeedPercent!=100 || !Near(room.OutsideScale(actor),1.6))
                throw new Exception($"changed size or speed on lane {actor.Lane}");
            var track=WalkTrack.Place(room.Floor,new System.Windows.Rect(111,116,78,84),
                actor.Lane,out _,false,actor.SizePercent);
            var floor=Ground.Of(Corridor.For(room.Floor,track,false));
            bool right=(actor.Lane&1)==0;
            double x=(floor.Left+floor.Right)/2,sign=right ? 1:-1;
            var stride=new Stride{Percent=actor.SpeedPercent};
            double step=stride.Walk(x,x+sign*500,track.TravelScale,.1);
            double speed=Math.Abs(step-x)/.1;
            var skip=WalkPolicy.TrySkip(floor,x,right,track.TravelScale,speed,room.Floor.Work.Top,0,0,true)
                ?? throw new Exception("lost the ordinary running jump");
            var flight=new Transit();
            flight.Reset(floor,x);
            flight.Skip(skip);
            TransitPoint Tick(double dt)=>flight.Update(floor,floor,track.TravelScale,dt,true,false,room.Floor.Work.Top);
            Tick(.17);
            var peak=Tick(.171325);
            Tick(.17);
            var land=Tick(.171326);
            if(!Near(speed,150) || !Near(skip.Seconds,.68265) || !Near(peak.Y,floor.Y-139.80330675) ||
               !Near(peak.X,x+sign*51.19875) || peak.Mode!=TravelMode.Skip ||
               !Near(land.X,x+sign*102.3975) || !Near(land.Y,floor.Y) || land.Flying)
                throw new Exception($"changed 123% jump or horizontal speed on lane {actor.Lane}");
        }
        Check(true,"six sleepers retain 80% size, 145% house, 100% walk speed and a 123% jump in both directions");
    }

    // Keep the cost of finding a seat separate from the cost of painting
    // a dream. The same anchor is used by every occupied-room layout.
    private static void MoonPerfSeatCost(GroupRestChecks.Room room,int lane,SpriteLayout plain,bool right)
    {
        const int count=128;
        int seat=room.Pets[lane].IndoorSeat;
        var house=HomeRoom.Bounds(room.Plan,room.Floor);
        var point=HomeRoom.Seat(house,seat);
        double scale=room.Results[lane].Path.Scale;
        BubbleSite? Side()=>SpriteLayout.Beside(house,seat,plain.Image.Body,plain.Center,plain.ContactY,scale,right);
        var side=Side();
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int n=0;n<count;n++)
            if(HomeRoom.Bounds(room.Plan,room.Floor)!=house)throw new Exception("moving house on redraw");
        long boundsBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        before=GC.GetAllocatedBytesForCurrentThread();
        for(int n=0;n<count;n++)
            if(HomeRoom.Seat(house,seat)!=point)throw new Exception("moving seat on redraw");
        long seatBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        before=GC.GetAllocatedBytesForCurrentThread();
        for(int n=0;n<count;n++)
            if(Side()!=side)throw new Exception("moving side bubble on redraw");
        long sideBytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Console.WriteLine($"MOON_SEAT calls={count} boundsBytes={boundsBytes} seatBytes={seatBytes} besideBytes={sideBytes}");
        Check(boundsBytes+seatBytes+sideBytes<=1024,
            "warmed shelter, seat and side lookup reuse their positions without rebuilding arrays");
    }

    private static void MoonPerfReplace()
    {
        var body=new Slot(Motion.All[4],0,"E06.1");
        body.Frame=Sample.Make(body,0);
        var clip=new Library().Groups[13];
        foreach(var slot in clip)slot.Frame=Sample.Make(slot,0);
        var bubble=new DreamBubble();
        bubble.Begin(body.Frame!,clip);
        var old=bubble.Picture(.01) ?? throw new Exception("missing initial swing");
        _=old.Image;
        foreach(var slot in clip)slot.Frame=Sample.Make(slot,1);
        var replaced=bubble.Picture(.01);
        foreach(var slot in clip)slot.Frame=null;
        var missing=bubble.Picture(.01);
        bubble.End();
        Check((replaced==null || replaced!=old && replaced.DreamPicture!=old.DreamPicture) &&
            missing==null && old.Resident==null,
            "replacing or removing a live motion slot cannot replay the previous dream art");

        // A31 exercises all five cells. An updated source must not leave
        // one missing beat between the surviving frames of the same clip.
        var full=new Library().Groups[31];
        foreach(var slot in full)slot.Frame=Sample.Make(slot,0);
        bubble.Begin(body.Frame!,full);
        var retired=new Frame[full.Length];
        for(int i=0;i<full.Length;i++)
        {
            var frame=bubble.Picture(.01+i*.29) ?? throw new Exception("could not fill dream cache");
            if(frame.DreamPicture!=full[i].Frame)throw new Exception("missing original five-frame beat");
            retired[i]=frame;
            _=frame.Image;
        }
        full[0].Frame=Sample.Make(full[0],2);
        for(int i=0;i<full.Length;i++)
            if(bubble.Picture(.01+(full.Length+i)*.29)?.DreamPicture!=full[i].Frame)
                throw new Exception($"lost beat {i} after replacing a source in a full dream cache");
        bubble.End();
        Check(retired.All(f=>f.Resident==null),
            "a full five-frame cache accepts replacement art without dropping a beat or leaking retired bitmaps");
    }
}
