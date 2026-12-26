using System.Windows;
namespace Avatar;
internal static partial class Checks
{
    private static void TeamSocialMemory()
    {
        var area=new DesktopArea(new Rect(0,0,1600,900),1);
        var space=new MeetingSpace(new Random(888));
        space.Plan.Automatic=true;
        var library=new Library();
        foreach(int id in new[]{0,2,6,7})
            foreach(var slot in library.Groups[id])slot.Frame=Sample.Make(slot);
        var body=library.Groups[0][0].Frame!;
        var path=WalkTrack.Place(area,Frame.Union([body]),0,out _,true,100);
        var route=Corridor.For(area,path,false);
        var ground=Ground.Of(route);
        var actor=new Walker(0,space,new GreetingFrames(new RestFrames(library)),()=>{});
        space.Attach(actor);
        actor.Advance(route,path,default,false,0,1,false);
        actor.Place(route,450,false);
        void Pose(double now,int art)
        {
            actor.ManualTime(now);
            var action=new Performance(450,0,new Pose(0,false,0),library.Groups[art][0].Frame,Gesture:true,Perched:art==7);
            var r=new WalkResult(path,action,new TransitPoint(ground,450,ground.Y,TravelMode.Walking,0),false,art==7);
            var d=SpriteLayout.Plan(area,r,body,r.Picture(null),actor:actor,now:now);
            if(d.Image.Body.Art!=art)throw new Exception("fixture lost visible pose "+art);
        }
        foreach(int art in new[]{7,2})
        {
            var now=art==7 ? 1d:40;
            actor.ManualTime(now);
            actor.RememberInput(PartnerAsk.Cheer,new(ThoughtFeeling.Cheer,0));
            Pose(now+8,art);
            Pose(now+23.99,art);
            var cue=actor.DirectRecent(now+23.99,out var status,out _);
            Check(cue.Feeling==ThoughtFeeling.Cheer && status.Contains("응원"),"ordinary motion never erases a live cheer "+art);
            Pose(now+24,art);
            Check(actor.DirectRecent(now+24,out _,out _).Motion==art,"ordinary motion resumes exactly on memory expiry "+art);
        }
        actor.RememberPlay(66);
        Pose(75,7);
        actor.DirectRecent(75,out var game,out _);
        Check(game.Contains("가위바위보"),"sitting keeps a recent confirmed game");
        Pose(76,6);
        Check(actor.DirectRecent(76,out _,out _).Motion==6,"a new visible jump supersedes the last game");
        space.Plan.Choose(DayMode.Work,null,77);
        Pose(77,7);
        Check(actor.DirectRecent(77,out _,out _).Motion==7,"a changed activity never keeps the previous cue");
        space.Detach(actor);
    }
}
