using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckPressRelease()
    {
        var source=new WindowsSource();
        source.Sync([0,0,1,0,0,0,0,0, 0,0,1600,960,0,0,1600,1000]);
        var space=new MeetingSpace();
        var rest=new RestFrames(new Library());
        var walker=new Walker(0,space,new GreetingFrames(rest),()=>{}){
            Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off)
        };
        space.Attach(walker);
        var body=Sample.Make(new Library().Groups[0][0]);
        var window=new WalkWindow(Enumerable.Repeat(body,7).ToArray(),0,new Scene(source));
        window.Bind(walker);
        window.Bind(rest,rest.SetActive);
        window.BindFlight(rest.MotionFrames(6)[0],_=>{});
        double[] frame=new double[24];
        window.Tick(10,frame);
        var origin=new Point(frame[1],frame[2]-32*frame[3]);
        bool Down()=>window.Pointer(7,origin.X,origin.Y,10);
        Check(Down(),"native press reaches the current sample");
        window.Pointer(9,origin.X,origin.Y,10,roomPixel:true,allowTap:false);
        Check(!walker.Touching && !walker.PointerDown && !space.Moving && Down(),
            "a room pixel cannot authorize a covered tap");
        window.Pointer(9,origin.X,origin.Y+5,10,changedOrigin:true);
        Check(!walker.Touching && !walker.PointerDown && !walker.FinishingDrop && Down(),
            "a primary display change cannot turn a pending tap into a drag");
        Check(window.Pointer(8,origin.X+10,origin.Y,10) && space.IsHeld(walker),"an actual move claims the grip");
        window.Pointer(9,origin.X+10,origin.Y,10,allowTap:false,changedOrigin:true);
        Check(!space.Moving && walker.FinishingDrop && !walker.Touching,"a claimed drag still drops across origin changes");
        window.Close();
        space.Detach(walker);
        FeedbackSession((pet,feed,drain)=>{
            var area=new World().Floor;
            var path=WalkTrack.Place(area,body71,0,out _);
            pet.Actor.Advance(Corridor.For(area,path,false),path,default,false,.01,10);
            Check(pet.OpenMenu(false) && !pet.Homework.Scheduled,"activity menu starts with no homework timer");
            Check(pet.BeginHomework() && pet.Homework.Scheduled,"homework opens on demand");
            drain();
            Check(pet.EndHomework() && pet.MenuOpen && !pet.Homework.Scheduled &&
                !pet.Homework.Loading && !pet.Homework.CanRefresh && !pet.EndHomework(),
                "back cancels only that homework watch, once");
            Check(pet.BeginHomework() && pet.Homework.Scheduled,"returning to homework reacquires the watch");
            pet.Detail(true);
            Check(pet.EndHomework() && pet.Homework.Scheduled,"back keeps a separate detail view subscribed");
            pet.Detail(false);
            pet.CloseMenu();
            Check(!pet.Homework.Scheduled && !pet.MenuOpen,"closing the final detail releases its timer");
        });
        var pixels=new byte[300*300*4];
        foreach(int x in new[]{148,151}) pixels[4*(199*300+x)+3]=255;
        var picture=new Frame(new System.Windows.Media.Imaging.BitmapSource(pixels));
        var box=new Rect(-4,8,8,2);
        var layout=new SpriteLayout(box,box,picture,10,false,false){Center=0};
        foreach(bool mirror in new[]{false,true})
        {
            bool Visible(double left)=>DirectDrag.VisibleBody(layout,2,mirror,
                [new(-4,8,left+4,2),new(left+1,8,3-left,2)]);
            Check(Visible(-4) && !Visible(-1) && !Visible(0) && Visible(3) &&
                !DirectDrag.VisibleBody(layout,2,mirror,[box]) && DirectDrag.VisibleBody(layout,2,mirror,[]),
                $"tap · a one-pixel slit must expose body ink, mirror={mirror}");
        }
        foreach (bool blocked in new[]{true,false})
        foreach (int delta in new[]{0,2,4,85})
        {
            var h=new Hiker(new World());
            var actor=h.Actor;
            actor.Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
            h.Tick();
            var art=Sample.Make(h.Library.Groups[0][0]);
            var draw=SpriteLayout.Plan(h.Motion.DisplayArea,h.At,art,null);
            var start=new Point(draw.Center,draw.ContactY-32*h.At.Path.Scale);
            var end=new Point(start.X+delta,start.Y);
            int observed=0;
            bool CheckPoint(Point p)
            {
                observed++;
                if (p!=end) throw new Exception("checked the original point instead of the release");
                return !blocked;
            }
            var drag=new DirectDrag(h.Scene,CheckPoint);
            if(!drag.Press(actor,start,draw,h.At.Path.Scale,h.At.Action.Pose,1,h.Time,[0]))
                throw new Exception("missed sample");
            drag.Finish(actor,h.Motion,h.Scene,end,h.Time);
            drag.Finish(actor,h.Motion,h.Scene,end,h.Time);
            bool moved=delta>=4;
            Check(!actor.PointerDown && !drag.Pressed && !h.Space.Moving && actor.FinishingDrop==moved &&
                actor.Touching==(!blocked && !moved) && observed==(moved ? 0:1),
                $"press · final-only movement {delta} and covered={blocked} consume one release");
        }
    }
}
