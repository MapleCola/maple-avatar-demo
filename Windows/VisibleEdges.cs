using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal readonly record struct OpenEdge(DesktopArea Area, Ground Part, WalkTrack Path, double Radius)
{
    public double Body => Path.AnchorY;
    public double Ceiling => Area.Work.Top + Body + 30 * Path.Scale;
}

internal static class VisibleEdges
{
    // Always fit once against the complete frame. Even a window too narrow to
    // walk on still occludes the body on any ledges behind it.
    // Only the registered visible viewer may stand in front of a higher window.
    // Keep the original occluders for all other targets in this survey.
    public static List<Rect> Covers(Scene scene,DesktopArea area,List<Rect> nearer) =>
        scene.IsGallery(area.Target)
            ? nearer.FindAll(r => r.Bottom > area.Frame.Top - 4*area.Dpi)
            : nearer;

    private static IEnumerable<OpenEdge> Parts(Scene scene, DesktopArea area, Rect bounds, int lane,
        bool solo, int size, List<Rect> nearer, bool manual)
    {
        var path = WalkTrack.Place(area,bounds,lane,out bool valid,solo,size,manual);
        if (!valid) yield break;
        var corridor = Corridor.For(area,path,true);
        foreach (var part in WalkPolicy.Open(Ground.Of(corridor),corridor.Radius,
            path.AnchorY,path.TravelScale,Covers(scene,area,nearer)))
            yield return new(area,part,path,corridor.Radius);
    }

    public static IEnumerable<OpenEdge> All(Scene scene, DesktopArea floor, Rect bounds,
        int lane, bool solo, int size, bool manual=false)
    {
        var nearer = new List<Rect>();
        foreach (var area in scene.Supports(floor))
        {
            if (area.Work != floor.Work || area.Dpi != floor.Dpi) continue;
            if (area.CoverOnly) { nearer.Add(area.Frame); continue; }
            if (area.Target==0) continue;
            foreach (var edge in Parts(scene,area,bounds,lane,solo,size,nearer,manual)) yield return edge;
            nearer.Add(area.Frame);
        }
    }

    // Never substitute another exposed fragment of the same HWND for this contact.
    public static Ground? At(Scene scene, DesktopArea target, double x, Rect bounds, int lane,
        bool solo, int size, bool manual=false)
    {
        var nearer = new List<Rect>();
        foreach (var area in scene.Through(target))
        {
            if (area.Target == target.Target)
            {
                if (area != target) return null;
                foreach (var edge in Parts(scene,area,bounds,lane,solo,size,nearer,manual))
                    if (edge.Part.Supports(x)) return edge.Part;
                return null;
            }
            if ((area.Target != 0 || area.CoverOnly) && area.Work == target.Work && area.Dpi == target.Dpi)
                nearer.Add(area.Frame);
        }
        return null;
    }

    public static Corridor Restrict(Corridor route, Ground part) => route with
    {
        Left = part.Left - route.Radius, Right = part.Right + route.Radius
    };
}
