using System.Diagnostics;
using System.Text.Json;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckPresence()
    {
        // Feed the real official-list parser an offline, multi-account response.
        static object Row(string id, string name, int level) => new {
            ocid=id, character_name=name, character_level=level, world_name="마을"
        };
        var payload = JsonSerializer.Serialize(new { account_list = new[] {
            new { character_list = new[] {
                Row("c","여울",263), Row("a","한라별",290), Row("b","파란달",284),
                Row("d","하늘빛",259), Row("e","같은이름",255), Row("c","여울",263)
            }},
            new { character_list = new[] {
                Row("f","같은이름",250), Row("g","나",249), Row("h","다",248), Row("i","라",247),
                Row("j","마",246), Row("k","목록밖",245)
            }}
        }});
        var http = new ScheduleHttp(payload);
        using var api = new Nexon(http);
        var roster = api.ListCharacters("offline-fixture", default).GetAwaiter().GetResult();
        Check(roster.Members.Length==10 && roster.Members.Select(c=>c.Id).SequenceEqual(
            ["a","b","c","d","e","f","g","h","i","j"]), "manual list uses the ten highest distinct characters");

        var previous = SynchronizationContext.Current;
        var queue = new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var feeds = new List<RecoveryFeed>();
            bool failFirst = false;
            IPetFeed Open(PetSpec spec)
            {
                var feed = new RecoveryFeed();
                feeds.Add(feed);
                if (failFirst && spec.Name=="한라별")
                    feed.Respond = (slot,_) => feed.Reads.Count==1
                        ? Task.FromException<Frame>(new LoadError("offline",Problem.Account))
                        : Task.FromResult(Sample.Make(slot));
                return feed;
            }
            using var group = new PetGroup(Open, (_,_)=>new HomeSurface(),
                scheduleFactory:_=>new ScheduleStub());
            var presence = group.Presence;
            int replacing=0,replaced=0;
            presence.Replacing += ()=>replacing++;
            presence.Replaced += ()=>replaced++;
            PetSpec Spec(int index) => new(roster.Choose(roster.Members[index]));
            void Drain()
            {
                var timer=Stopwatch.StartNew();
                while (group.Pets.Any(p=>p.Loading || p.Homework.Loading))
                {
                    if (timer.Elapsed>TimeSpan.FromSeconds(5)) throw new TimeoutException("presence load");
                    queue.Pump();
                    Thread.Yield();
                }
            }
            bool Pair(string first,string second)
            {
                Drain();
                return group.Pets[0].Spec.Name==first && group.Pets[1].Spec.Name==second &&
                    group.Pets.All(p=>p.Walking) && group.Pets[0].Lane!=group.Pets[1].Lane;
            }
            group.Configure(PetSpec.Samples(false),false,false);
            Check(!presence.Available && !presence.SetManual(0),
                "manual exclusion requires a connected roster");
            group.Configure([Spec(2),Spec(3)],false,true,roster);
            var first=group.Pets[0];
            var second=group.Pets[1];
            group.Focus(second);
            Check(Pair("여울","하늘빛") && presence.ManualIndex==-1 && presence.Names.Length==10 &&
                presence.Names[2]=="여울 · 마을 · Lv. 263" && replaced==0,
                "configuration shows the connected list and never replaces a pet on its own");
            var originalFeeds=feeds.ToArray();
            int reads=originalFeeds.Sum(f=>f.Reads.Count);
            Check(!presence.SetManual(-2) && !presence.SetManual(10) && presence.ManualIndex==-1 && replaced==0,
                "invalid manual choices leave the walk untouched");
            Check(presence.SetManual(2) && presence.ManualIndex==2 && Pair("한라별","하늘빛") &&
                !first.Walking && second==group.Current && replacing==1 && replaced==1 &&
                presence.Originals[0].Name=="여울", "highest level replaces only the selected member and preserves focus");
            var substitute=group.Pets[0];
            Check(presence.SetManual(2) && !presence.SetManual(99) && presence.ManualIndex==2 &&
                substitute==group.Pets[0] && replaced==1 && http.Count==1,
                "repeating a choice never refetches the roster or recreates the pet");
            Check(presence.SetManual(0) && Pair("여울","하늘빛") && group.Pets[0]==first &&
                originalFeeds.Sum(f=>f.Reads.Count)==reads,
                "choosing the substitute restores cached originals with no extra reads");
            presence.SetManual(2);
            Check(presence.SetManual(3) && Pair("여울","한라별") && group.Current==group.Pets[1] && !second.Walking,
                "switching the played character transfers exclusion between slots without a duplicate");
            Check(presence.SetManual(1) && Pair("여울","하늘빛") && presence.ManualIndex==1,
                "a character outside the walking pair leaves both originals in place");
            Check(presence.SetManual(-1) && presence.ManualIndex==-1 && Pair("여울","하늘빛"),
                "manual clear preserves both selected walkers");
            CheckPresenceDrag(group,queue);
            presence.SetManual(3);
            group.Pets[1].SetWalk(false);
            presence.SetManual(-1);
            Check(group.Pets[1]==second && !second.Walking && !second.WantsWalk && first.Walking,
                "stopping a replacement keeps that slot stopped when the original returns");
            presence.SetManual(3);
            Check(!group.Pets[1].WantsWalk && !group.Pets[1].Walking, "substitution never starts a paused walk");
            presence.Reset();
            Check(!presence.Available && presence.Names.Length==0 && !second.WantsWalk && second==group.Pets[1],
                "key reset clears the roster without losing an independently stopped walk");

            group.Configure([Spec(2),Spec(0)],false,true,roster);
            presence.SetManual(2);
            Check(Pair("파란달","한라별"), "an already selected highest-level pet is never duplicated");
            presence.SetManual(-1);
            Check(Pair("여울","한라별"), "manual clear restores the original walker immediately");
            var small = new Roster("offline-fixture",[roster.Members[2],roster.Members[0]]);
            group.Configure([Spec(2),Spec(0)],false,true,small);
            presence.SetManual(0);
            Check(first.BlockedByPresence && first.WantsWalk && !first.Walking && group.Pets[1].Walking,
                "no spare character hides only the active one, preserving walk intent");
            first.SetWalk(false);
            first.SetWalk(true);
            Check(first.BlockedByPresence && !first.Walking, "manual start cannot expose a blocked character");
            first.SetWalk(false);
            presence.SetManual(-1);
            Check(!first.BlockedByPresence && !first.Walking && !first.WantsWalk, "manual stop cancels deferred resume");
            group.Configure([Spec(2)],false,true,roster);
            failFirst=true;
            presence.SetManual(2);
            Drain();
            Check(group.Current.Failure=="offline" && !first.Walking && !group.Current.Walking,
                "replacement image error is retryable and never reveals the active character");
            group.Current.Retry();
            Drain();
            Check(group.Current.Walking && group.Current.Spec.Name=="한라별", "retry starts the highest-level substitute");
            presence.SetManual(-1);
            presence.SetManual(2);
            Drain();
            presence.Reset();
            Check(first.Walking && group.Current==first, "replacement error is not treated as a user stop on key reset");
            failFirst=false;
            group.Configure([Spec(4),Spec(5)],false,true,roster);
            presence.SetManual(5);
            Check(Pair("같은이름","한라별") && group.Pets[0].Spec.Character?.Id=="e",
                "same-name characters are selected by their list identity");
            group.Configure([Spec(2)],false,true,roster);
            presence.SetManual(2);
            int switches=replaced;
            var another=new Roster("second-fixture",roster.Members);
            group.Configure([Spec(2)],false,true,another);
            Drain();
            Check(replacing==replaced && replaced==switches && group.Current.Walking && !presence.Available &&
                !presence.SetManual(2), "a different account cannot cross-bind the roster");
            group.Configure([new(another.Choose(another.Members[2]))],false,true,another);
            Drain();
            Check(presence.Available && presence.ManualIndex==-1 && group.Current.Spec.Name=="여울",
                "reconnecting starts without a previous manual selection");
            group.Dispose();
            Check(!presence.Available && replacing==replaced && replaced==switches,
                "disposal clears the selection and emits no replacement events");
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private static void CheckPresenceDrag(PetGroup group, UIQueue queue)
    {
        var actor=group.Pets[0].Actor;
        var peer=group.Pets[1];
        var p=group.Presence;
        actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        var world=Layout12();
        world.Windows=[world.Edge(6,0,1000,3439,150)];
        var scene=new Scene(world);
        var motion=new WalkMotion(Profile12,actor.Lane,new Random(201));
        var gesture=new DirectDrag(scene);
        var standing=Sample.Make(group.Pets[0].Library.Groups[0][0]);
        WalkResult at=default;
        double now=0;
        void Tick()
        {
            now+=.05;
            scene.Update(now);
            at=motion.Advance(scene,scene.Area!.Value,actor,default,false,false,.05,now);
            motion.RecordDrawing(at.Foot.X,at.Foot.Y);
        }
        Point Press()
        {
            var draw=SpriteLayout.Plan(motion.DisplayArea,at,standing,null);
            var point=new Point(draw.Center,draw.ContactY-32*at.Path.Scale);
            if (!gesture.Press(actor,point,draw,at.Path.Scale,at.Action.Pose,1,now,new int[1]))
                throw new Exception("presence fixture missed body");
            return point;
        }
        void Land(int ground)
        {
            for(int i=0;i<60;i++)
            {
                Tick();
                if(at.Foot.Mode==TravelMode.Walking && at.Foot.Ground.Id==ground && !actor.FinishingDrop)return;
            }
            throw new Exception($"missing landing {ground} got {at.Foot.Ground.Id} {at.Foot.Mode}");
        }
        void WaitForSwap(int slot)
        {
            var elapsed=Stopwatch.StartNew();
            while(group.Pets[slot].Spec.Name!="한라별" || !group.Pets[slot].Walking)
            {
                if(elapsed.Elapsed>TimeSpan.FromSeconds(2))throw new TimeoutException("deferred substitution");
                queue.Pump();
                Thread.Sleep(1);
            }
        }
        Tick();
        var down=Press();
        p.SetManual(3);
        Check(group.Pets[1]==peer && actor.PointerDown, "a press before the drag threshold protects both walkers");
        var above=new Point(down.X,1000-32*at.Path.Scale);
        gesture.Finish(actor,motion,scene,above,now);
        Land(6);
        WaitForSwap(1);
        Check(!group.Space.Avoids(6), "an upward gesture finishes before replacing the other pet");
        p.SetManual(-1);
        down=Press();
        var below=new Point(down.X,down.Y+100);
        gesture.Track(actor,motion,below,now);
        Tick();
        p.SetManual(2);
        p.SetManual(3);
        Check(group.Space.IsHeld(actor) && group.Pets[1]==peer && group.Pets[0].Actor==actor &&
            p.ManualIndex==3 && p.Status.Contains("내려놓으면"),
            "changing the manual choice during a drag leaves both pets attached");
        gesture.Finish(actor,motion,scene,below,now);
        double released=now;
        Check(group.Space.Avoids(6) && actor.FinishingDrop && group.Pets[1]==peer,
            "mouse-up registers the window pause before any substitution");
        Land(0);
        WaitForSwap(1);
        Check(group.Pets[0].Actor==actor && group.Space.Avoids(6),
            "only the latest manual choice applies after landing");
        p.SetManual(-1);
        down=Press();
        gesture.Track(actor,motion,new Point(down.X+70,down.Y),now);
        p.SetManual(2);
        p.SetManual(-1);
        Check(p.ManualIndex==-1 && group.Space.IsHeld(actor) && group.Pets[0].Actor==actor &&
            !p.Status.Contains("내려놓으면"), "clearing a pending choice leaves the drag intact");
        p.SetManual(2);
        gesture.End(actor,motion);
        Land(0);
        WaitForSwap(0);
        Check(!group.Space.Dragging && group.Pets[1]==peer, "cancelled drag releases the deferred replacement of the held pet");
        p.SetManual(-1);
        group.Space.Expire(released+299.99);
        Check(group.Space.Avoids(6), "the original five-minute window pause survives both substitutions");
        group.Space.Expire(released+300);
        Check(!group.Space.Avoids(6), "neither a cancelled grip nor a restored walker extends the window pause");
    }
}
