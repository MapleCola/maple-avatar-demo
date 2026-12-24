using System.Text.Json.Nodes;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private sealed class RefugeRoll : Random
    {
        public override double NextDouble()=>.12;
    }

    private static void CheckFavoritePlace()
    {
        var area=new DesktopArea(new Rect(0,0,1600,900),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _,true);
        var floor=Corridor.For(area,path,false);
        var shelf=floor with { Platform=floor.Platform with { Window=73,Floor=615 } };
        Walker Start(Corridor route,Random? rng=null)
        {
            var space=new MeetingSpace();
            var walker=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{},rng??new Random(452));
            space.Attach(walker);
            walker.Options=new(false,Walking:Intensity.Auto,Lifestyle:Intensity.Low);
            walker.Advance(route,path,default,false,0,0);
            walker.X=1100;
            return walker;
        }

        var learner=Start(floor);
        var place=learner.Refuge;
        place.Rested(floor,72);
        place.Rested(floor,180);
        Check(place.PreferredCorner==0 && place.Visit(learner,Ground.Of(floor),new RefugeRoll())==null,
            "one or two free pauses cannot establish a refuge");
        place.Rested(floor,216);
        var moved=floor with { Left=-2600,Right=-600,Platform=new(0,new Rect(-2600,-200,2000,980),780) };
        var visitor=Start(moved);
        visitor.X=-1200;
        Check(place.PreferredCorner==-1 && place.Visit(visitor,Ground.Of(moved),new RefugeRoll())==-2400,
            "same relative band on a resized, negative-origin display");
        place.Arrived();
        Check(place.Visit(visitor,Ground.Of(moved),new RefugeRoll())==null,
            "the completed visit starts a return cooldown");
        for(int i=0;i<4;i++) place.Rested(shelf,1420);
        Check(place.PreferredCorner==-1,"occasional stops on a different shelf do not erase the original home");
        place=FavoritePlace.Restore(place.Snapshot)!;
        Check(place.PreferredCorner==-1,"a restart retains a home even after several outings elsewhere");
        place.Rested(shelf,1420);
        Check(place.PreferredCorner==1 && place.Visit(learner,Ground.Of(floor),new RefugeRoll())==null &&
            place.Visit(Start(shelf),Ground.Of(shelf with { Right=900 }),new RefugeRoll())==null &&
            place.Visit(Start(shelf),Ground.Of(shelf),new RefugeRoll())==1440,
            "a new preferred shelf supersedes an old floor and is never forced onto a missing band");

        var companion=new Walker(1,learner.Space,new GreetingFrames(new RestFrames(new Library())),()=>{});
        learner.Space.Attach(companion);
        companion.Advance(floor,path,default,false,0,0);
        companion.X=160;
        Check(FavoritePlace.Restore(learner.Refuge.Snapshot)!.Visit(learner,Ground.Of(floor),new RefugeRoll())==null,
            "a companion occupying a favorite has priority over a return");

        var walker=Start(floor,new RefugeRoll());
        for(int i=0;i<3;i++) walker.Refuge.Rested(floor,200);
        string before=walker.Refuge.Snapshot;
        int tick=0;
        void Step()=>walker.Advance(floor,path,default,false,.025,++tick*.025);
        while(tick<400 && walker.X!=160) Step();
        int arrival=tick;
        while(tick<510 && walker.X==160) Step();
        Check(arrival<400 && (tick-arrival)*.025 is >1.25 and <2 && walker.X!=160 &&
            walker.Refuge.Snapshot==before,
            "walk to the refuge, linger once, then depart without reinforcing the return");
        for(int i=0;i<4000;i++) Step();
        Check(walker.Refuge.Snapshot!=before,"subsequent self-directed walking rests update the habit");

        var dropped=Start(floor);
        dropped.NewPath(75);
        int steps=0;
        do
        {
            steps++;
            dropped.Advance(floor,path,default,false,.025,steps*.025);
        }
        while(steps<500 && (dropped.Walked==0 || dropped.Remaining>0));
        for(int i=1;i<=30;i++) dropped.Advance(floor,path,default,false,.025,(steps+i)*.025);
        Check(!dropped.Refuge.Learned && steps<500,"the first full walk after a hand placement never teaches a refuge");
        foreach(string reason in new[]{"idle","covered","transit","blocked","paused-window","held","confined","no-life","dozing","partial"})
        {
            var route=reason=="confined" ? floor with { Left=1010,Right=1190 } : shelf;
            var blocked=Start(route);
            blocked.PassingBehind=reason=="covered";
            blocked.Dozing=reason=="dozing";
            if(reason=="partial") blocked.PartialCover=9;
            if(reason=="transit") blocked.Place(route,blocked.X,true);
            if(reason=="paused-window") blocked.Space.PulledDown(73,0,new Scene(new World()),null);
            if(reason=="held") blocked.Space.SetMove(true,0);
            if(reason=="no-life") blocked.Options=blocked.Options with { Lifestyle=Intensity.Off };
            for(int i=1;i<=700;i++) blocked.Advance(route,path,default,reason=="idle",.025,i*.025,reason!="blocked");
            Check(!blocked.Refuge.Learned,"no habit from "+reason);
        }
        var empty=new CornerRoom();
        var tour=new Tour(empty.Geometry,107,scene:new Scene(empty));
        for(int i=0;i<3;i++) tour.Actor.Refuge.Rested(floor,188);
        tour.WaitFor(()=>tour.Actor.Corner.Active);
        string initial=tour.Actor.Refuge.Snapshot;
        tour.WaitFor(()=>tour.Actor.Corner.Waiting);
        for(int i=0;i<1200;i++) tour.Tick();
        Check(tour.Actor.Corner.Side==-1 && tour.Actor.Corner.Waiting && initial==tour.Actor.Refuge.Snapshot,
            "the empty desktop uses the familiar side without learning from forced walking or waiting");
        CheckRefugeProfiles(floor,shelf);
    }

    private static void CheckRefugeProfiles(Corridor floor,Corridor shelf)
    {
        var folder=Directory.CreateTempSubdirectory("pet-refuge-");
        string file=Path.Combine(folder.FullName,"prefs.json");
        try
        {
            var pair=PetSpec.Samples(true);
            var prefs=new Preferences(file);
            string a=prefs.Identity(pair[0]), b=prefs.Identity(pair[1]);
            prefs.Speed(a,120);
            prefs.Assign(a,b,Bond.Rival);
            prefs.Save();
            Check(!File.ReadAllText(file).Contains("Refuges"),"empty profiles have no assigned home");
            PetGroup Open()=>new(_=>new RecoveryFeed(),(_,_)=>new HomeSurface(),new Preferences(file),_=>new ScheduleStub());
            using(var group=Open())
            {
                group.Configure(pair,false,false);
                for(int i=0;i<4;i++)
                {
                    group.Pets[0].Actor.Refuge.Rested(floor,147);
                    group.Pets[1].Actor.Refuge.Rested(shelf,1499);
                }
            }
            using(var group=Open())
            {
                group.Configure([pair[1],pair[0]],false,false);
                Check(group.Pets[0].Actor.Refuge.PreferredCorner==1 && group.Pets[1].Actor.Refuge.PreferredCorner==-1,
                    "preferences follow each character across disposal, restart and a lane swap");
            }
            var doc=JsonNode.Parse(File.ReadAllText(file))!;
            var entries=doc["Refuges"]!.AsObject();
            Check(entries.Count==2 && entries.All(p=>p.Key.Length==64 && p.Value!.GetValue<string>().Length==22),
                "only opaque profile keys, ten small weights and the chosen band are saved");
            File.WriteAllText(file,doc.ToJsonString().Replace(entries[a]!.GetValue<string>(),"\\uD800"));
            var damaged=new Preferences(file);
            Check(damaged.Saved && damaged.RememberNewKey && damaged.Speed(a)==120 && damaged.Relation(a,b)==Bond.Rival &&
                !damaged.Refuge(a).Learned && damaged.Refuge(b).PreferredCorner==1,
                "invalid Unicode in one habit cannot break settings or the other character");
            foreach(string invalid in new[]{"null","42","[1,2]","{}","\"FFFFFFFFFFFFFFFFFFFF00\"",
                                             "\"01000000000000000000FE\"","\"not a place\""})
            {
                entries[a]=JsonNode.Parse(invalid);
                File.WriteAllText(file,doc.ToJsonString());
                var read=new Preferences(file);
                Check(read.Saved && read.RememberNewKey && read.Speed(a)==120 && read.Relation(a,b)==Bond.Rival &&
                      !read.Refuge(a).Learned && read.Refuge(b).PreferredCorner==1,
                    "a malformed habit leaves the other pet, key preference, speed and relationship intact");
            }
            doc["Refuges"]=false;
            File.WriteAllText(file,doc.ToJsonString());
            var intact=new Preferences(file);
            Check(intact.Saved && intact.RememberNewKey && intact.Speed(a)==120 && intact.Relation(a,b)==Bond.Rival &&
                !intact.Refuge(a).Learned,"malformed refuge collection cannot invalidate older preferences");
        }
        finally { File.Delete(file); folder.Delete(); }
    }
}
