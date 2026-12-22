using System;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckDistantWalk()
    {
        var area = new DesktopArea(new Rect(0,0,1600,830),1);
        var path = WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route = Corridor.For(area,path,false);
        var solo = new MeetingSpace();
        var pair = new MeetingSpace();
        Walker Add(MeetingSpace space, int lane)
        {
            var actor = new Walker(lane,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(112+lane));
            space.Attach(actor);
            actor.Advance(route,path,default,false,0,0);
            return actor;
        }
        var a = Add(solo,0);
        var b = Add(pair,0);
        var c = Add(pair,1);
        c.X = 100;
        for (int i=1;i<=60;i++)
        {
            var x = a.Advance(route,path,default,false,.025,i*.025);
            var y = b.Advance(route,path,default,false,.025,i*.025);
            if (x != y || a.Remaining != b.Remaining)
                throw new Exception($"Distant companion changed the walk at tick {i}: {a.Remaining:F1} vs {b.Remaining:F1}");
        }
        Check(pair.Count==0,"a distant companion cannot divert a walker's destination or pose");
    }

    private sealed class GreetingRoll(int value) : Random
    {
        public int Calls;
        public override int Next(int maxValue)
        {
            if (maxValue != 3) throw new Exception("unexpected greeting sampling range");
            Calls++;
            return value;
        }
    }

    private static void CheckEncounters()
    {
        var area=new DesktopArea(new Rect(0,0,1600,830),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route=Corridor.For(area,path,false);
        foreach (var range in Enum.GetValues<NoticeRange>())
        foreach (int roll in new[]{0,1,2})
        {
            var rng=new GreetingRoll(roll);
            var space=new MeetingSpace(rng){Range=range};
            Walker Add(int lane)
            {
                var w=new Walker(lane,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(100+lane));
                space.Attach(w);
                w.Advance(route,path,default,false,0,0);
                return w;
            }
            var a=Add(0);
            a.X=200;
            var b=Add(1);
            double limit=range switch {NoticeRange.Close=>152.72,NoticeRange.Normal=>229.08,_=>305.44};
            Check(Math.Abs(space.NoticeDistance(a,b)-limit)<.0001,"range matches sample body scale "+range);
            a.X=800;
            b.X=800+limit+.01;
            space.Evaluate(a,1);
            b.X=800+limit-.01;
            b.Occluded=true;
            space.Evaluate(a,1.1);
            b.Occluded=false;
            b.Place(route with { Platform=route.Platform with { Window=18 } },b.X,false);
            space.Evaluate(a,1.2);
            b.Place(route,b.X,true);
            space.Evaluate(a,1.3);
            b.Place(route,b.X,false);
            Check(rng.Calls==0,"no roll outside range, behind cover, across windows or in transit");
            double previous=b.X;
            space.Evaluate(a,2);
            Check(rng.Calls==1 && space.Count==(roll==0?1:0) && space.Reacting==(roll==0) &&
                Math.Abs(previous-b.X)<.02,"only one outcome can greet and no pull from afar");
            for(int t=0;t<1000;t++)
            {
                space.Evaluate(b,2+t*.004);
                space.Evaluate(a,2+t*.004);
            }
            Check(rng.Calls==1 && space.Encounters==1 && !space.Reacting,"no retries while close");
            b.X=800+limit+10;
            space.Evaluate(a,6);
            b.X=previous;
            space.Evaluate(b,6.1);
            Check(rng.Calls==1,"edge jitter cannot retrigger an encounter");
            b.X=1400;
            space.Evaluate(b,7);
            b.X=previous;
            space.Evaluate(b,8);
            space.Evaluate(b,35);
            Check(rng.Calls==(roll==0?1:2),"no delayed greeting after entering during cooldown");
            b.X=1400;
            space.Evaluate(b,36);
            b.X=previous;
            space.Evaluate(b,37);
            Check(space.Encounters==3 && rng.Calls==(roll==0?2:3),"clear separation permits a new encounter");
            space.Detach(b);
            Check(space.Encounters==0 && space.Count==0 && space.Rolls==0,"replacement starts fresh");
        }
    }

    private static void CheckGreetingCooldown()
    {
        var area=new DesktopArea(new Rect(0,0,1600,830),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route=Corridor.For(area,path,false);
        foreach (var range in Enum.GetValues<NoticeRange>())
        {
            // Always accept an eligible greeting so a random miss cannot mask a retry.
            var rng=new GreetingRoll(0);
            var space=new MeetingSpace(rng){Range=range,Relationship=Bond.Friend};
            var faces=new GreetingFrames(new RestFrames(new Library()));
            foreach (var slot in faces.Slots) slot.Frame=Sample.Make(slot);
            Walker Add(int lane,GreetingFrames frames)
            {
                var w=new Walker(lane,space,frames,()=>{},new Random(38+lane));
                space.Attach(w);
                w.Advance(route,path,default,false,0,0);
                return w;
            }
            var a=Add(0,faces);
            a.X=300;
            var b=Add(1,new GreetingFrames(new RestFrames(new Library())));
            void Approach(double time)
            {
                b.X=1200;
                space.Evaluate(a,time-.01);
                b.X=a.X+150;
                space.Evaluate(b,time);
                space.Evaluate(a,time);
            }
            Approach(1);
            space.Evaluate(a,3.125);
            Check(space.Count==1 && !space.Reacting,"initial greeting ends "+range);
            foreach (double time in new[]{4,10,15,22,31.5,33.124}) Approach(time);
            Check(space.Encounters==7 && rng.Calls==1 && space.Count==1 && !space.Reacting,
                "repeat passes do not roll for 30 seconds from the end "+range);
            space.Evaluate(b,34);
            a.Life.Pause(a,faces,1.2,34);
            var pose=a.Life.Still(a.X,false,.35,.85);
            Check(rng.Calls==1 && !pose.Pose.Right && pose.Extra==null,
                "expiry during contact cannot cause a greeting, look or friendly wink "+range);
            a.Life.End();
            Approach(35);
            Check(space.Count==2 && rng.Calls==2 && space.Reacting,
                "passing does not extend the deadline "+range);
            Check(space.BeginDrag(b,b.X,35.5) && !space.Reacting,"drag ends a greeting "+range);
            space.Drop(b,1200,35.6);
            Approach(65.4);
            Check(!space.Reacting && rng.Calls==2,"interrupted greeting also has a full cooldown "+range);
            Approach(65.5);
            Check(space.Reacting && rng.Calls==3,"new entry exactly at the deadline is eligible "+range);
            space.Detach(b);
            b=Add(1,new GreetingFrames(new RestFrames(new Library())));
            Approach(66);
            Check(space.Count==1 && space.Reacting,"another pair has its own cooldown "+range);
        }
    }

    private static void CheckDistanceStorage()
    {
        var folder = System.IO.Directory.CreateTempSubdirectory("pet-distance-");
        string file = System.IO.Path.Combine(folder.FullName,"profile.json");
        try
        {
            var original = new Preferences(file);
            var a=original.Identity(new PetSpec(null));
            var b=original.Identity(new PetSpec(null,true));
            original.Assign(a,b,Bond.Shy);
            original.Size(a,115);
            original.Save();
            var old = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(file))!.AsObject();
            old.Remove("Ranges");
            System.IO.File.WriteAllText(file,old.ToJsonString());
            var legacy=new Preferences(file);
            Check(legacy.Saved && legacy.Distance(a,b)==NoticeRange.Normal &&
                legacy.Relation(a,b)==Bond.Shy && legacy.Size(a)==115,
                "old settings retain their relationship and size with the new default");
            foreach(var value in Enum.GetValues<NoticeRange>())
            {
                var edit=new Preferences(file);
                edit.Distance(a,b,value);
                edit.Save();
                var reopen=new Preferences(file);
                Check(edit.Saved && reopen.Saved && reopen.Distance(b,a)==value &&
                    reopen.Distance(a,"other")==NoticeRange.Normal &&
                    reopen.Size(a)==115 && reopen.Relation(b,a)==Bond.Shy,
                    "distance survives restart and reversed order "+value);
            }
        }
        finally {System.IO.File.Delete(file);folder.Delete();}
    }

    private static void CheckPassing()
    {
        foreach(var range in Enum.GetValues<NoticeRange>())
        {
            // Two independently chosen paths. Do not inject either position or target.
            var random=new GreetingRoll(1);
            var space=new MeetingSpace(random){Range=range};
            var world=new World();
            var a=new Tour(world,401,0,space);
            var b=new Tour(world,904,0,space,1,a.Scene);
            a.Actor.Options=b.Actor.Options=new WalkOptions(false,10,Intensity.Auto,Intensity.Off);
            int crosses=0,side=0;
            double hidden=0,longest=0;
            for(int t=0;t<4800;t++)
            {
                a.Tick(.025);b.Tick(.025);
                double dx=a.Actor.X-b.Actor.X;
                int next=Math.Sign(dx);
                if(next*side<0)crosses++;
                if(next!=0)side=next;
                hidden=Math.Abs(dx)<MeetingSpace.Threshold(a.Actor,b.Actor)*.3 ? hidden+.025 : 0;
                longest=Math.Max(longest,hidden);
            }
            Check(crosses>0 && random.Calls>0 && space.Count==0 && !space.Reacting &&
                a.Actor.Walked>1000 && b.Actor.Walked>1000,"declined encounters allow actual crossings "+range);
            Check(longest<2,"walkers do not remain stacked "+range);
        }
    }
}
