using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace Avatar;

// Deterministic parts of the Windows controls. Store only the currently held
// movement bits, never the keyboard events which produced them.
internal struct PartnerKeys
{
    internal ManualKeys Held { get; private set; }

    internal bool Accept(Key key,bool down,bool repeated,ModifierKeys modifiers)
    {
        var bit=key switch {
            Key.Left=>ManualKeys.Left, Key.Right=>ManualKeys.Right,
            Key.Up=>ManualKeys.Up, Key.Down=>ManualKeys.Down,
            Key.Space=>ManualKeys.Jump, Key.X=>ManualKeys.Attack, _=>ManualKeys.None
        };
        if (bit==ManualKeys.None || down && (modifiers & ~ModifierKeys.Shift)!=0) return false;
        // A key already held before the user chose Start must be released
        // and pressed again. KeyUp still counts after an Alt/Ctrl transition.
        if (!down && (Held & bit)==0) return false;
        if (!down) Held&=~bit;
        else if (!repeated) Held|=bit;
        return true;
    }
}

internal static class PartnerControls
{
    internal static string Format(DateOnly? day) =>
        day?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture) ?? "최신";

    internal static bool ReadDate(string text,WardrobeState state,out DateOnly date) =>
        (DateOnly.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date) ||
         DateOnly.TryParseExact(text,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)) &&
        date>=state.FirstDate && date<=state.LastDate;

    // The overlay has no popups. In cramped spaces use the built-in scroller
    // rather than shrinking text or crossing a monitor / protected window.
    internal static Rect Position(DesktopArea area,Rect ink,IReadOnlyList<Rect> cuts,
        IReadOnlyList<Rect> neighbors,bool manual)
    {
        double dpi=area.Dpi;
        double width=Math.Ceiling((manual?338:376)*dpi);
        double height=Math.Ceiling((manual?302:366)*dpi);
        double gap=Math.Ceiling(8*dpi);
        double cx=ink.X+ink.Width/2, cy=ink.Y+ink.Height/2;
        var keepOut=new List<Rect>(cuts.Count+1);
        keepOut.AddRange(cuts);
        keepOut.Add(new Rect(ink.X-gap,ink.Y-gap,ink.Width+gap*2,ink.Height+gap*2));
        double best=double.PositiveInfinity;
        var chosen=Rect.Empty;
        void Consider(Rect room)
        {
            double w=Math.Min(width,Math.Floor(room.Width)), h=Math.Min(height,Math.Floor(room.Height));
            if (w<222*dpi || h<136*dpi) return;
            double x=Math.Clamp(Math.Round(cx-w/2),room.X,room.Right-w);
            // A normal jump should not drag the controls upward frame by frame.
            double targetY=manual ? ink.Top-172*dpi-h : cy-h/2;
            double y=Math.Clamp(Math.Round(targetY),room.Y,room.Bottom-h);
            var rect=new Rect(x,y,w,h);
            double cost=(width-w)*3+(height-h)*2+Math.Abs(x+w/2-cx)+Math.Abs(y+h/2-cy);
            // Leave the walking lane open while the user holds a direction.
            if (manual && y+h>ink.Top) cost+=240*dpi;
            foreach (var peer in neighbors)
                if (GameMask.Overlaps(rect,peer)) cost+=1500*dpi;
            if (cost>=best) return;
            best=cost;
            chosen=rect;
        }
        foreach (var room in ActivityBubbles.ClearAreas(area.Work,keepOut)) Consider(room);
        // The nearest legal center can still cover a neighbor. Consider
        // origins against every neighbor's edge before accepting that result.
        if (!chosen.IsEmpty)
            foreach (var neighbor in neighbors)
            {
                if (!GameMask.Overlaps(chosen,neighbor)) continue;
                keepOut.AddRange(neighbors);
                foreach (var room in ActivityBubbles.ClearAreas(area.Work,keepOut)) Consider(room);
                break;
            }
        return chosen;
    }
}
