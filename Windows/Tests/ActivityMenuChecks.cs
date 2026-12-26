using System;
using System.Linq;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // No Show(), HWND, real accounts or user input. The two sessions already
    // use the in-memory walk surface and local sample schedules.
    private static void CheckTaskEntry(PetGroup group)
    {
        new Patrol(group).Tick();
        var pet = group.Current;
        Check(pet.OpenMenu(false) && !pet.Homework.Scheduled, "a right click alone does not request tasks");
        group.Space.Plan.Choose(DayMode.Boss,null,MeetingSpace.Clock);
        var menu = new PetMenu(null, pet, new Point(20,20), new Rect(0,0,40,40));
        try
        {
            static bool Glyph(object content,string symbol,int size) => content switch
            {
                System.Windows.Controls.Image image =>
                    image.Source==WindowsEmoji.MenuIcon(symbol) && image.Width==size && image.Height==size,
                System.Windows.Controls.TextBlock text => text.Text==symbol && text.FontSize==size,
                _ => false
            };
            bool Matches(ActivityBubble[] list, int lit)
            {
                var buttons = menu.Stage.Children.OfType<System.Windows.Controls.Button>().ToArray();
                return buttons.Length==list.Length && buttons.Select((b,i)=>
                    Glyph(b.Content,list[i].Symbol,27) && (b.Effect!=null)==(i==lit) &&
                    b.BorderThickness.Left==(i==lit?4:2) && b.ToolTip is string tip && tip.Contains(list[i].Label) &&
                    System.Windows.Automation.AutomationProperties.GetName(b).Contains(list[i].Label) &&
                    System.Windows.Automation.AutomationProperties.GetAcceleratorKey(b)==(i+1).ToString() &&
                    (System.Windows.Automation.AutomationProperties.GetItemStatus(b)=="현재 활동")==(i==lit)
                ).All(ok=>ok);
            }
            Check(Glyph(menu.Tasks.Content,"📋",17) && Glyph(menu.Release.Content,"🔄",17) &&
                Glyph(menu.Back.Content,"↩️",17) && Glyph(menu.ChecklistBack.Content,"↩️",17) &&
                menu.Release.Visibility==Visibility.Visible, "icon-only tools retain separate activity and homework controls");
            Check(menu.Schedule.State == null && menu.Stage.Children.OfType<System.Windows.Controls.Button>().Count()==5,
                "only five activities in the initial speech menu");
            Check(Matches(ActivityBubble.Main,3) && menu.FindName("Now")==null, "only Maple lights for a boss activity, with no status strip");
            var game = menu.Stage.Children.OfType<System.Windows.Controls.Button>().First();
            var oldWork = menu.Stage.Children.OfType<System.Windows.Controls.Button>().ElementAt(2);
            game.ApplyTemplate();
            Check(game.Template.FindName("Bubble",game) is System.Windows.Shapes.Path path && PetMenu.IsButtonHit(path)
                && !PetMenu.IsButtonHit(menu.Stage) && !PetMenu.IsButtonHit(menu.ChoicesView)
                && !PetMenu.IsButtonHit(null), "the shape accepts input but unpainted gaps do not");
            var click = System.Windows.Controls.Button.ClickEvent;
            menu.Stage.Children.OfType<System.Windows.Controls.Button>().ElementAt(3).RaiseEvent(new RoutedEventArgs(click));
            Check(Matches(ActivityBubble.Maple,0) && !pet.Homework.Scheduled,
                "Maple subchoices do not load tasks");
            // The old page owned the "Work" button. Delivering
            // it would commit a mode without needing any external window.
            oldWork.RaiseEvent(new RoutedEventArgs(click));
            Check(Matches(ActivityBubble.Maple,0) && group.Space.Plan.Mode==DayMode.Boss && pet.MenuOpen && !pet.Homework.Scheduled,
                "a detached activity button cannot send its old command into another page");
            group.Space.Plan.Choose(DayMode.Free,null,MeetingSpace.Clock);
            menu.Back.RaiseEvent(new RoutedEventArgs(click));
            Check(Matches(ActivityBubble.Main,-1) &&
                menu.Release.Visibility==Visibility.Collapsed,"no activity lights in free mode");
            menu.Tasks.RaiseEvent(new RoutedEventArgs(click));
            Check(menu.Schedule.State == pet.Homework && pet.Homework.Scheduled && !group.Pets[1].Homework.Scheduled,
                "only the clicked character starts a task watch");
            menu.ChecklistBack.RaiseEvent(new RoutedEventArgs(click));
            Check(menu.Schedule.State == null && !pet.Homework.Scheduled && pet.MenuOpen && !pet.EndHomework(),
                "returning to activities releases task interest and its response without closing the menu");
        }
        finally { menu.Dismiss(false); }
        Check(!pet.MenuOpen && !pet.Homework.Scheduled, "close releases the walking character");
    }

    private static void CheckActivityMenu()
    {
        Check(ActivityBubble.Main.Select(b=>b.Label).SequenceEqual(
                ["게임할 거야", "유튜브 볼 거야", "일할 거야", "메이플 할 거야", "나 쉴 거야"]) &&
            ActivityBubble.Maple.Select(b=>b.Label).SequenceEqual(["보스","재획"]),
            "five speech choices, only two Maple subchoices");
        Check(ActivityBubble.Main.Select(b=>b.Symbol).SequenceEqual(["🎮","📺","💼","🍁","😴"]) &&
            ActivityBubble.Maple.Select(b=>b.Symbol).SequenceEqual(["🐉","💰"]),
            "one emoji per activity in numeric shortcut order");
        foreach (DayMode mode in Enum.GetValues<DayMode>())
        {
            var current = ActivityBubble.Main.Where(c=>c.Selected(mode)).ToArray();
            Check(current.Length == (mode == DayMode.Free ? 0 : 1) &&
                !string.IsNullOrEmpty(ActivityBubble.Description(mode)), $"one current activity indicator for {mode}");
            if (mode == DayMode.Free) continue;
            var item = ActivityBubble.Main.Concat(ActivityBubble.Maple).Single(c=>c.Mode==mode);
            Check(item.Action(mode)==DayMode.Free && item.Action(DayMode.Free)==mode &&
                ActivityBubble.Main[3].Action(mode)==null, "repeat current activity to clear, Maple always opens submenu");
        }

        var monitors = new[] { new DesktopArea(new Rect(-2560,-160,2560,1390),1.5),
            new DesktopArea(new Rect(0,0,1366,730),1), new DesktopArea(new Rect(400,-1050,960,1020),2),
            new DesktopArea(new Rect(0,0,540,360),1.75) };
        foreach (var monitor in monitors)
        foreach (bool maple in new[] {false,true})
        {
            var work = monitor.Work;
            double w=70*monitor.Dpi, h=90*monitor.Dpi;
            foreach (double horizontal in new[]{0,.5,1})
            foreach (double vertical in new[]{0,.5,1})
            {
                var pet = new Rect(work.Left+(work.Width-w)*horizontal,work.Top+(work.Height-h)*vertical,w,h);
                var layout = ActivityBubbles.Arrange(monitor,pet,maple,[]);
                var canvas = new Rect(new Point(),layout.Canvas);
                var all = layout.Parts.ToArray();
                Check(work.Contains(layout.Frame) && all.Length==(maple?4:7) && all.All(r=>canvas.Contains(r)) &&
                    all.All(r=>all.Count(r.IntersectsWith)==1), "activity buttons and controls inside one monitor without overlap");
                foreach (var r in layout.Choices)
                {
                    var outline = PetMenu.Outline(r,layout.Pet,layout.Choices);
                    var dir = ActivityBubbles.TailDirection(r,layout.Pet);
                    double reach = ActivityBubbles.TailReach(r,dir,layout.Choices)-1.5;
                    Check(outline.IsFrozen && outline.FillContains(new Point(r.Width/2,r.Height/2)) &&
                        outline.FillContains(new Point(r.Width/2+dir.X*reach,r.Height/2+dir.Y*reach)) &&
                        !outline.FillContains(new Point(r.Width/2-dir.X*31,r.Height/2-dir.Y*31)) &&
                        !outline.FillContains(new Point(8,8)) && !outline.FillContains(new Point(0,0)),
                        "only the round button and the tail toward the pet accept clicks");
                }
            }
        }
        var desktop = monitors[1];
        foreach (bool row in new[]{true,false})
        {
            Rect[] adjacent = [new(0,0,72,72), new(row?64:0,row?0:64,72,72)];
            var midpoint = new Point(row?68:36,row?36:68);
            double total = adjacent.Sum(r=>ActivityBubbles.TailReach(r,ActivityBubbles.TailDirection(r,midpoint),adjacent));
            Check(total+2*2+1<=64 && total>2*ActivityBubbles.Radius,
                "two tails pointing to a pet between buttons still have a transparent gap");
        }
        var sprite = new Rect(625,640,90,90);
        var center = ActivityBubbles.Arrange(desktop,sprite,false,[]);
        Rect Global(ActivityBubbles layout,Rect rect)
        {
            double x=layout.Frame.Width/layout.Canvas.Width, y=layout.Frame.Height/layout.Canvas.Height;
            return new(layout.Frame.X+rect.X*x,layout.Frame.Y+rect.Y*y,rect.Width*x,rect.Height*y);
        }
        var arc = center.Choices.Select(c=>Global(center,ActivityBubbles.Body(c))).ToArray();
        Check(arc[0].X + arc[0].Width/2 == sprite.X + sprite.Width/2 && arc[0].Bottom <= sprite.Top &&
            arc[3].Right <= sprite.Left && arc[4].Left >= sprite.Right &&
            arc[1].Left < arc[3].Left && arc[2].Right > arc[4].Right &&
            arc[1].Top > arc[0].Top && arc[2].Top > arc[0].Top &&
            arc[1].Bottom < arc[3].Top && arc[2].Bottom < arc[4].Top &&
            arc[3].Bottom==sprite.Bottom-8 && arc[4].Bottom==sprite.Bottom-8,
            "left foot 4, ear 2, crown 1, ear 3, right foot 5 surround the pet");
        var neighbor = arc[3];
        foreach (var dpi in new[]{1,1.25,1.5,2,2.5})
        foreach (var factor in new[]{.15,.5,.75,1,1.25,1.5})
        foreach (var issue in new[]{true,false})
        {
            var screen = new DesktopArea(new Rect(-1700*dpi,-820*dpi,1600*dpi,820*dpi),dpi);
            var tiny = new Rect(-900*dpi-45*dpi*factor,-100*dpi*factor,90*dpi*factor,100*dpi*factor);
            var ring = ActivityBubbles.Arrange(screen,tiny,false,[],issue);
            var shapes = ring.Choices.Select(c=>Global(ring,ActivityBubbles.Body(c))).ToArray();
            Check(shapes.All(c=>Math.Abs(c.Width/dpi-56)<1 && Math.Abs(c.Height/dpi-56)<1 &&
                    !GameMask.Overlaps(c,tiny)) &&
                shapes[1].Bottom<shapes[3].Top && shapes[2].Bottom<shapes[4].Top &&
                shapes[0].Top<shapes[1].Top && shapes[0].Bottom<tiny.Top &&
                shapes[3].Right<tiny.Left && shapes[4].Left>tiny.Right &&
                ring.Notice.IsEmpty!=issue && screen.Work.Contains(ring.Frame),
                "round controls surround indoor and 50-150% pets without shrinking or hiding a failure prompt");
        }
        var shortArea = new DesktopArea(new Rect(0,0,540,360),2.5);
        var shortArc = ActivityBubbles.Arrange(shortArea,new Rect(215,240,110,120),false,[],true);
        Check(shortArea.Work.Contains(shortArc.Frame) && shortArc.Frame.Width/shortArc.Canvas.Width>=.70*shortArea.Dpi,
            "the smallest high-DPI workspace can flatten the five choices and fit a readable hint");
        var moved = ActivityBubbles.Arrange(desktop,sprite,false,[neighbor]);
        Check(moved.Parts.All(r=>!Global(moved,r).IntersectsWith(neighbor) &&
            !Global(moved,r).IntersectsWith(sprite)), "spare both the clicked pet and its neighbor when room exists");
        var side = new Rect(115,0,1251,730);
        var above = new Rect(0,0,1366,640);
        var column = ActivityBubbles.ClearLayout(desktop,new Rect(20,640,75,90),false,[],[side]);
        var widerSide = new Rect(200,0,1166,730);
        var wider = ActivityBubbles.ClearLayout(desktop,new Rect(62,640,75,90),false,[],[widerSide]);
        Check(wider != null && wider.Choices.Length==5 && !GameMask.Overlaps(wider.Frame,widerSide),
            "a wider gap allows the smaller round choices to curl around the pet");
        var line = ActivityBubbles.ClearLayout(desktop,sprite,false,[],[above]);
        Check(column != null && column.Canvas.Width < column.Canvas.Height && column.Choices.Length == 5 &&
            !GameMask.Overlaps(column.Frame,side), "five vertical speech choices beside the protected window");
        Check(line != null && line.Canvas.Width > line.Canvas.Height && line.Choices.Length == 5 &&
            !GameMask.Overlaps(line.Frame,above), "one row of choices below a protected window");
        Check(ActivityBubbles.ClearLayout(desktop,sprite,false,[],[desktop.Work]) == null &&
            ActivityBubbles.ClearLayout(desktop,sprite,true,[],[desktop.Work]) == null,
            "no input surface when protection covers the whole monitor");
    }
}
