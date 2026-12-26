using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal sealed partial class WalkWindow
{
    private readonly record struct InputSnapshot(IReadOnlyList<CoverWindow> Opening,Rect? Front,
        Rect[] MenuCuts,Rect[] BodyCuts);

    // A click is an observation between draw ticks. Never use its inventory
    // to consume the shared mouse edge or overwrite a peer's desktop sample.
    private enum InputKind { Press, Tap, OpenMenu, MenuButton }

    private bool ReadProtection(Point point, bool indoors, InputKind kind,
        out ActivityKey candidate, out IReadOnlyList<CoverWindow> opening, out IActivityWindows? input)
    {
        candidate=default;
        opening=[];
        input=null;
        if (closed || actor==null || !IsVisible) return false;
        if (!driver.RidingPopup && scene.Block.BlocksTravel(
            new(Math.Floor(point.X),Math.Floor(point.Y),1,1))) return false;
        if (scene.ActivitySource is not {} live) return true;
        var now=MeetingSpace.Clock;
        input=live.ForInput();
        if (kind==InputKind.OpenMenu) candidate=input.CaptureForeground();
        var activity=DesktopActivities.Update(actor.Space.Plan,scene,now);
        if (!PressClear(input,activity,point,indoors,now,out var snapshot)) return false;
        if (kind is InputKind.OpenMenu or InputKind.MenuButton)
        {
            opening=snapshot.Opening;
            ActiveFrame=snapshot.Front;
            // Keep the last painted, pet-specific crossing until its
            // next draw. A protection-only scan cannot advance that history.
            MenuCuts=passage.Passing ? [..snapshot.MenuCuts,..passage.MenuCuts] : snapshot.MenuCuts;
            if (GameMask.Covers(MenuCuts,point)) return false;
        }
        return kind!=InputKind.Tap || painted is {} art && DirectDrag.VisibleBody(art,path.Scale,Current.Right,snapshot.BodyCuts);
    }

    internal bool MenuPointClear(Point point,out IActivityWindows? input) =>
        ReadProtection(point,false,InputKind.MenuButton,out _,out _,out input);

    private bool TapClear(Point point) => actor!=null && !actor.Occluded &&
        ReadProtection(point,actor.InHome,InputKind.Tap,out _,out _,out _);

    internal static bool PressClear(IActivityWindows source,DesktopActivities? activity,
        Point pointer,bool indoors,double now) => PressClear(source,activity,pointer,indoors,now,out _);

    private static bool PressClear(IActivityWindows source,DesktopActivities? activity,
        Point pointer,bool indoors,double now,out InputSnapshot snapshot)
    {
        var opening=source.Inventory(now);
        var windows=activity?.WithTarget(opening,now) ?? opening;
        var menuCuts=GameMask.Protected(windows);
        var bodyCuts=indoors ? HomeLayout.Covers(windows,[]) : menuCuts;
        snapshot=new(opening,DesktopActivities.ActiveFrame(windows),menuCuts,bodyCuts);
        return source is not WindowsSource {DisplayInfoReady:false} &&
            (!indoors || source.CompleteInventory) && !GameMask.Covers(bodyCuts,pointer);
    }
}
