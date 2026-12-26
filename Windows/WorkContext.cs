using System;
using System.Windows;

namespace Avatar;

internal static class WorkContext
{
    // Match complete executable names only. A browser, launcher or
    // unrecognized process cannot tell us what someone is doing.
    internal static WorkKind Windows(string? processName)
    {
        if(string.IsNullOrEmpty(processName))return WorkKind.Unknown;
        var name=processName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)
            ? processName[..^4] : processName;
        return name.ToUpperInvariant() switch
        {
            "WINWORD" or "NOTEPAD" => WorkKind.Writing,
            "CODE" or "DEVENV" => WorkKind.Development,
            "PHOTOSHOP" or "KRITA" => WorkKind.Drawing,
            "ADOBE PREMIERE PRO" => WorkKind.Editing,
            "MINECRAFT.WINDOWS" => WorkKind.Game,
            "MAPLESTORY" => WorkKind.Maple,
            _ => WorkKind.Unknown
        };
    }

    // Only gate a new visit. Existing gestures and fast passes keep their
    // ordinary rules. The pointer itself must be close to the working window.
    internal static bool YieldPointer(Scene scene,Point p,double now,double stillSince)
    {
        if(!scene.HasRecentInput(now,stillSince) ||
            scene.Work is not (WorkKind.Writing or WorkKind.Development or WorkKind.Drawing or WorkKind.Editing) ||
            scene.WorkFrame is not { Width:>0, Height:>0 } frame)return false;
        // Reuse the sampled display. Only a pointer on another screen
        // needs a separate monitor lookup.
        var area=scene.Area ?? new DesktopArea(default,1);
        var display=area.Monitor;
        double dpi=p.X>=display.Left && p.X<display.Right && p.Y>=display.Top && p.Y<display.Bottom
            ? area.Dpi : scene.At(p,area).Dpi;
        if(!double.IsFinite(dpi) || dpi<=0)return false;
        double radius=96*dpi;
        double dx=Math.Max(0,Math.Max(frame.Left-p.X,p.X-frame.Right));
        double dy=Math.Max(0,Math.Max(frame.Top-p.Y,p.Y-frame.Bottom));
        return dx*dx+dy*dy<=radius*radius;
    }
}
