using System.Windows;

namespace Avatar;

internal static class TeamSocialSyncChecks
{
    public static void Run()
    {
        // Separated synthetic bodies on one screen, with either host traversal order.
        foreach(bool reverse in new[]{false,true})
        {
            var area=new DesktopArea(new Rect(0,0,2400,900),1);
            var room=new MeetingSpace();
            room.Plan.Automatic=true;
            room.Plan.Choose(DayMode.Work,null,0);
            var library=new Library();
            foreach(int id in new[]{0,6,11})
                foreach(var slot in library.Groups[id])library.Store(slot,Sample.Make(slot));
            var body=library.Groups[0][0].Frame!;
            var path=WalkTrack.Place(area,Frame.Union([body]),0,out _,true,100);
            var route=Corridor.For(area,path,false);
            var ground=Ground.Of(route);
            var actors=Enumerable.Range(0,MeetingSpace.MaxPets).Select(lane=>
                new Walker(lane,room,new GreetingFrames(new RestFrames(library)),
                    ()=>throw new Exception("unexpected art request"))).ToArray();
            foreach(var actor in actors)room.Attach(actor);
            if(reverse)Array.Reverse(actors);
            Frame Draw(Walker actor,double now)
            {
                double x=200+400*actor.Lane;
                actor.Place(route,x,false);
                var result=new WalkResult(path,new Performance(x,0,new Pose(0,false,0),null),
                    new TransitPoint(ground,x,ground.Y,TravelMode.Walking,0),false,false);
                return SpriteLayout.Plan(area,result,body,null,actor:actor,now:now).Image;
            }
            static bool Focus(Frame f)=>!f.Speech &&
                (f.Feeling==ThoughtFeeling.Focus || f.ThoughtArt==11);
            static void Cover(Walker actor,bool hidden)
            {
                actor.Occluded=hidden && actor.Lane%3==0;
                actor.PassingBehind=hidden && actor.Lane%3==1;
                actor.PartialCover=hidden && actor.Lane%3==2 ? 17:0;
            }
            foreach(var actor in actors)
            {
                Draw(actor,0);
                Cover(actor,true);
                if(Draw(actor,1)!=body || actor.Lane<3 && Draw(actor,62)!=body)
                    throw new Exception("covered actor showed a thought");
                Cover(actor,false);
            }
            // First work intervals span 33 to 61.6 seconds. Even when the
            // host skipped hidden ticks, no lane wins the first visible tick.
            int count=actors.Count(actor=>Focus(Draw(actor,62.1)));
            Checks.Check(count==0 && actors.All(actor=>Draw(actor,95)==body),
                $"uncover discards overdue thoughts without picking a leader, got {count}, reverse={reverse}");
            // Do not assert an order, exact start, or single-speaker quota.
            // A 250 ms sample cannot miss the shortest 860 ms work thought.
            var seen=new bool[actors.Length];
            for(int i=1;i<=116;i++)
                foreach(var actor in actors)seen[actor.Lane]|=Focus(Draw(actor,95+i*.25));
            Checks.Check(seen.All(yes=>yes),"every deferred walker gets its own opportunity after uncovering");

            // Let the last visited lane leave cover before any work timer
            // can expire. It keeps its planned opportunity even if every
            // other lane remained covered for over a minute.
            foreach(var actor in actors)
            {
                actor.Thought.Reset();
                Draw(actor,130);
                Cover(actor,true);
                Draw(actor,131);
            }
            var due=actors[^1];
            Cover(due,false);
            Draw(due,162.5);
            foreach(var actor in actors)Cover(actor,false);
            var shown=actors.Where(actor=>Focus(Draw(actor,192.1))).ToArray();
            Checks.Check(shown.Length==1 && shown[0]==due,"short cover preserves a live timer in the last lane");
            var selected=actors[0];
            Checks.Check(selected.Thought.OfferReply(null,new(ThoughtFeeling.None,6),192.2) &&
                Draw(selected,192.2) is {Speech:true,ThoughtArt:6} &&
                Focus(Draw(due,192.2)),"a direct action can coexist with a different peer's work thought");
            foreach(var actor in actors)room.Detach(actor);
        }
    }
}
