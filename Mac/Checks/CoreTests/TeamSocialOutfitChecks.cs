using System.Windows;

namespace Avatar;
internal static partial class Checks
{
    // The host may repaint the observer twice before the wearer paints again.
    private static void TeamSocialOutfitChecks()
    {
        var area=new DesktopArea(new Rect(0,0,2000,860),1);
        var path=WalkTrack.Place(area,new Rect(106,90,88,110),0,out _,true);
        var floor=Corridor.For(area,path,false);
        foreach(string reason in new[]{"visible","observer-clipped","reattached","owner-clipped",
            "known-pixels","new-pixels","no-face","fresh-view"})
        {
            var room=new MeetingSpace(new PairDraw(22){Controlled=true,Value=.99});
            room.Plan.Automatic=true;
            room.Plan.SetHome(1,false);
            void Place(Walker actor,double now)
            {
                room.Attach(actor);
                actor.Occluded=true;
                actor.Advance(floor,path,default,false,0,now,false);
                actor.Place(floor,actor.Lane==0 ? 800:610,false);
                actor.FaceJump(1);
                actor.Occluded=false;
            }
            Walker Create(int lane,out Frame body)
            {
                var faces=new GreetingFrames(new RestFrames(new Library()));
                var stand=faces.Cached(0)[0];
                stand.Frame=body=Sample.Make(stand,lane);
                var wink=faces.Slots[(int)Greeting.Wink];
                if(lane==0 || reason!="no-face")wink.Frame=Sample.Make(wink,lane);
                var actor=new Walker(lane,room,faces,()=>{},new PairDraw(55){Controlled=true,Value=.01})
                    { WatchOutfits=true };
                Place(actor,10);
                actor.NoteOutfit(body,10);
                return actor;
            }
            var wearer=Create(0,out var prior);
            var peer=Create(1,out var other);
            var slot=new Library().Groups[0][0];
            var changed=Sample.Make(slot,2);
            var oldStep=Sample.Make(slot,3);
            if(reason=="fresh-view")
            {
                // An interruption before choosing a witness must not disqualify a new encounter.
                peer.NoteOutfit(null,10);
                peer.NoteOutfit(other,10);
            }
            if(reason is "known-pixels" or "new-pixels")
                wearer.BeforeOutfit([prior,oldStep],[changed,prior]);
            else wearer.BeforeOutfit([prior],[changed]);
            if(reason=="observer-clipped")peer.NoteOutfit(null,10.09);
            if(reason=="owner-clipped")wearer.NoteOutfit(null,10.09);
            if(reason=="reattached")
            {
                room.Detach(peer);
                Place(peer,10.09);
            }
            peer.NoteOutfit(other,10.18);
            wearer.NoteOutfit(reason is "known-pixels" or "new-pixels" ? prior:changed,10.18);
            if(reason=="new-pixels")
            {
                Check(!peer.Thought.ShowingReply,"outfit notice waits until a genuinely different picture is drawn");
                wearer.NoteOutfit(changed,10.21);
            }
            bool responds=reason is "visible" or "new-pixels" or "fresh-view";
            Check(!wearer.Thought.ShowingReply && peer.Thought.ShowingReply==responds,
                "outfit notice keeps the original uninterrupted witness and visible picture · "+reason);
            if(responds)
            {
                var shown=peer.Thought.Show(peer,other,10.25,true);
                Check(shown.FaceEmote && shown.Feeling==ThoughtFeeling.Wink && shown.Body==other &&
                    !shown.Speech && shown.TopicPicture==null,
                    "outfit reaction uses only the observer's face · "+reason);
            }
        }
    }
}
