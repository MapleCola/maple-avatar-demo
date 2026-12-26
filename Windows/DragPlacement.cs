using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal interface IDropSource
{
    DesktopArea? At(Point cursor);
    DesktopArea? Follow(nint handle);
    IEnumerable<DesktopArea> Supports(DesktopArea floor);
    // Inspect just the Z prefix up to a known handle. No match means unverified.
    IEnumerable<DesktopArea> Through(DesktopArea target) => Supports(target.Floor);
}

internal readonly record struct DropSite(DesktopArea Area, Ground Ground, bool Near);

// Keep the grabbed point in unscaled sprite coordinates across monitors. A grip has no image cache.
internal sealed class Grip(Point pointer, double center, double baseline, double scale, Pose pose)
{
    private readonly Vector offset = (pointer - new Point(center,baseline)) / scale;
    public Point Cursor { get; private set; } = pointer;
    public Pose Pose => pose;
    public bool Released { get; private set; }

    public void Move(Point cursor)
    {
        if (!Released && double.IsFinite(cursor.X) && double.IsFinite(cursor.Y)) Cursor = cursor;
    }
    public void Release() => Released=true;
    internal Point Desired(double zoom) => Cursor-offset*zoom;
    public Point Feet(DesktopArea area, WalkTrack path)
    {
        Point desired=Desired(path.Scale);
        var span=Corridor.For(area.Floor,path,false);
        return new(span.Clamp(desired.X),Math.Clamp(desired.Y,
            Math.Min(area.Work.Top+path.AnchorY,area.Work.Bottom),area.Work.Bottom));
    }

    public static bool Hit(SpriteLayout drawing, Point cursor, double scale, bool mirror, int[] pixel)
    {
        if (scale<=0 || !drawing.Ink.Contains(cursor) || cursor.X>=drawing.Ink.Right || cursor.Y>=drawing.Ink.Bottom) return false;
        int x=(int)Math.Floor(150+(cursor.X-drawing.Center)/scale);
        int y=(int)Math.Floor(200+(cursor.Y-drawing.ContactY)/scale);
        if (mirror) x=299-x;
        var body=drawing.Image.Body.Image;
        if (x<0 || x>=body.PixelWidth || y<0 || y>=body.PixelHeight) return false;
        body.CopyPixels(new Int32Rect(x,y,1,1),pixel,4,0);
        return (pixel[0] >> 24)!=0;
    }
}

internal static class DropPlacement
{
    // Coordinates are foot contacts, not mouse positions. A slight overlap with
    // the title strip is easy to miss when the pointer is over the pet's head.
    public const double TitleDepth=32, SnapGap=12;

    public static DropSite Choose(Scene scene, DesktopArea floor, Point foot, Rect bounds, int lane,
        bool allowSnap=true, nint exclude=0, bool solo=false, int size=100, Walker? actor=null)
    {
        floor=floor.Floor;
        var path=WalkTrack.Place(floor,bounds,lane,out _,solo,size);
        var ground=Ground.Of(Corridor.For(floor,path,false));
        double tolerance=allowSnap ? SnapGap*floor.Dpi : 0;
        double overlap=allowSnap ? TitleDepth*floor.Dpi : 0;
        double distance=double.PositiveInfinity;
        DropSite best=new(floor,ground,Math.Abs(foot.Y-ground.Y)<=tolerance);
        // Gathering for work, a video or a rest keeps even a deliberate
        // release on the floor. A protected game can still occlude rear ledges.
        if (actor?.Space.Plan.StayOnFloor==true) return best;
        foreach (var edge in VisibleEdges.All(scene,floor,bounds,lane,solo,size,manual:allowSnap))
        {
            var area = edge.Area;
            var target = edge.Part;
            if (area.Target == exclude || actor?.Space.Plan.Protects(area.Target)==true || !target.Supports(foot.X) ||
                !allowSnap && actor!=null && actor.Space.Avoids(area.Target) ||
                actor!=null && !Passage.CanUse(actor,target,foot.X,edge.Radius) ||
                scene.Block.Covers(new Rect(foot.X-edge.Radius,target.Y-edge.Body,
                    2*edge.Radius,edge.Body+1))) continue;
            double dy=target.Y-foot.Y;
            if (dy < -overlap || Math.Abs(dy)>=distance) continue;
            distance=Math.Abs(dy);
            best=new(area,target,dy<=tolerance);
        }
        return best;
    }
}
