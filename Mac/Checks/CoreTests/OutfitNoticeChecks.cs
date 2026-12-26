using System.Windows;

namespace Avatar;
internal static partial class Checks
{
    private static void OutfitNoticeChecks()
    {
        var area=new DesktopArea(new Rect(0,0,2000,860),1);
        var path=WalkTrack.Place(area,new Rect(106,90,88,110),0,out _,true);
        var floor=Corridor.For(area,path,false);
        foreach(var reason in new[]{"met","busy","hidden","oldpose","away","late","left","unchanged","sleep","far","third","pass","refresh","truncated","quiet","stale"})
        {
            var room=new MeetingSpace(new PairDraw(22){Controlled=true,Value=.99});
            room.Plan.Automatic=true;
            room.Plan.SetHome(1,false);
            var people=new Walker[3];
            var pictures=new Frame[3];
            for(int i=0;i<people.Length;i++)
            {
                var faces=new GreetingFrames(new RestFrames(new Library()));
                var stand=faces.Cached(0)[0];
                stand.Frame=pictures[i]=Sample.Make(stand,i);
                var wink=faces.Slots[(int)Greeting.Wink];
                wink.Frame=Sample.Make(wink,i);
                var rng=new PairDraw(55){Controlled=true,Value=reason=="pass"?.999:.01};
                var actor=people[i]=new Walker(i,room,faces,()=>{},rng){WatchOutfits=true};
                room.Attach(actor);
                actor.Occluded=true;
                actor.Advance(floor,path,default,false,0,10,false);
                actor.Place(floor,i==0 ? 800 : i==1 ? (reason=="far" ? 220:610) : 990,false);
                actor.FaceJump(i==2 && reason=="third" || i==1 && reason=="away" ? -1:1);
            }
            var owner=people[0];
            var peer=people[1];
            if(reason=="quiet")room.Plan.Choose(DayMode.Rest,null,10);
            foreach(var p in people)
            {
                p.Occluded=false;
                p.NoteOutfit(pictures[p.Lane],p==peer && reason=="stale"?9:10);
            }
            if(reason=="hidden")peer.PartialCover=9;
            if(reason=="busy")peer.PassiveMenu=true;
            if(reason=="sleep")peer.Dozing=true;
            var prior=pictures[0];
            var next=reason=="unchanged"?prior:pictures[2];
            owner.BeforeOutfit([prior],[next]);
            if(reason=="left")room.Detach(peer);
            const double check=10.18;
            foreach(var p in people.Skip(1))
                p.NoteOutfit(pictures[p.Lane],check);
            owner.NoteOutfit(reason=="oldpose" ? prior:reason=="truncated" ? null:next,reason=="late"?11:check);
            int count=people.Count(p=>p.Thought.ShowingReply);
            bool expect=reason is "met" or "third" or "refresh";
            Check(count==(expect?1:0) && !owner.Thought.ShowingReply,
                $"outfit witness {reason} count={count} from observed old and new poses");
            if(expect)
            {
                var witness=people.Single(p=>p.Thought.ShowingReply);
                var picture=witness.Thought.Show(witness,pictures[witness.Lane],check+.03,true);
                Check(picture.FaceEmote && !picture.Speech && picture.Feeling==ThoughtFeeling.Wink &&
                    picture.DreamArt<0 && picture.Body==pictures[witness.Lane],
                    "a single onlooker uses their own cached face and keeps walking");
                witness.Thought.Reset();
                owner.NoteOutfit(next,check+.08);
                Check(!witness.Thought.ShowingReply,"a redrawn look never replays a friend's reaction");
            }
        }
    }
}
