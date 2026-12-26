using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Avatar;

internal static partial class Checks
{
    // Opt-in, sample-only test for the real speed editor. Never access the user's settings.
    private static void CheckSpeedPanel()
    {
        var temp = Directory.CreateTempSubdirectory("speed-panel-");
        string path = Path.Combine(temp.FullName,"pair.json");
        try
        {
            using var group = new PetGroup(preferences: new Preferences(path));
            group.Configure(PetSpec.Samples(true), false, true);
            var edit = new SocialDialog(group) { Title = "걷기 속도 · 샘플 두 명 검사", ShowInTaskbar = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen };
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(160) };
            timeout.Tick += (_,_) => { timeout.Stop(); edit.Close(); };
            timeout.Start();
            bool saved = edit.ShowDialog() == true;
            timeout.Stop();
            using var again = new PetGroup(preferences: new Preferences(path));
            again.Configure(PetSpec.Samples(true).Reverse().ToArray(),false,false);
            var values = group.Pets.Select(p=>p.Actor.SpeedPercent).ToArray();
            Console.WriteLine($"PANEL saved={saved} speeds={values[0]},{values[1]}");
            Check(saved && values.Any(x=>x!=100) && values.SequenceEqual(
                again.Pets.Reverse().Select(p=>p.Actor.SpeedPercent)), "edited UI rates restored in reverse order");
        }
        finally { File.Delete(path); temp.Delete(); }
    }

    // The only real windows moved here belong to this test. The desktop source is a bounded
    // adapter over a WPF test ledge, never a user's foreground window. No input is injected.
    private static async Task CheckDesktopMotion()
    {
        var work = SystemParameters.WorkArea;
        var ledge = new Window
        {
            Title = "산책 발판 검사", ShowActivated = false, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Width = Math.Min(work.Width - 80,1120),
            Height = 64, Top = work.Top + work.Height * .57, Left = work.Left + 28,
            Background = Brushes.MintCream,
            Content = new System.Windows.Controls.TextBlock { Text = "샘플 두 명 · 창 이동과 착지 검사", Margin = new Thickness(20) }
        };
        ledge.Show();
        double dpi = VisualTreeHelper.GetDpi(ledge).DpiScaleX;
        var physical = work;
        physical.Scale(dpi,dpi);
        var source = new MotionSource();
        void Observe(uint idle = 0, ScreenBlock block = default)
        {
            var desktop = new DesktopArea(physical,dpi);
            if (ledge.IsVisible) desktop = new(physical,dpi,new WindowInteropHelper(ledge).Handle,
                new Rect(ledge.PointToScreen(new Point()),new Size(ledge.ActualWidth*dpi,ledge.ActualHeight*dpi)));
            source.Value = new(desktop,idle,block);
        }
        Observe();
        var scene = new Scene(source);
        WalkWindow[] surfaces = new WalkWindow[2];
        using var group = new PetGroup(windows:(f,i)=>surfaces[i]=new WalkWindow(f,i,scene));
        var plate = new Window { WindowStyle=WindowStyle.None, ShowActivated=false, ShowInTaskbar=false,
            ResizeMode=ResizeMode.NoResize, Topmost=true, Background=Brushes.MintCream };
        try
        {
            group.Configure(PetSpec.Samples(true),false,true);
            group.SetSocial(Temper.Steady,Temper.Steady,Bond.Friend,120,75);
            await Until(()=>surfaces.All(w=>w?.IsLoaded==true) && group.Pets.All(p=>p.Actor.Ready));
            var a=surfaces[0];
            var b=surfaces[1];
            var actor=group.Pets[0].Actor;
            var peer=group.Pets[1].Actor;
            await Task.Delay(310);
            var x0=a.PointToScreen(new Point()).X;
            var x1=b.PointToScreen(new Point()).X;
            double d0=actor.Walked,d1=peer.Walked;
            await Task.Delay(330);
            double dx0=Math.Abs(a.PointToScreen(new Point()).X-x0);
            double dx1=Math.Abs(b.PointToScreen(new Point()).X-x1);
            Console.WriteLine($"DESKTOP dx={dx0:F1},{dx1:F1} scale={a.SourceScale:F2}");
            Check(dx0>8 && dx1>5 && dx0>dx1 && Math.Abs((actor.Walked-d0)/(peer.Walked-d1)-1.6)<.1,
                "both sample overlays physically move at distinct selected rates");
            int mask=WalkWindow.NoActivate|WalkWindow.PassThrough|WalkWindow.ToolWindow|0x80000;
            Check(surfaces.All(w=>(WalkWindow.GetStyle(new WindowInteropHelper(w).Handle)&mask)==(mask&~WalkWindow.PassThrough)
                && !w.IsActive),"walking pets accept direct drag without activation");
            group.Space.SetDirectDrag(false);
            Check(surfaces.All(w=>(WalkWindow.GetStyle(new WindowInteropHelper(w).Handle)&mask)==mask && !w.IsActive),
                "both overlay HWNDs are transparent, nonactivating tool windows");
            group.Space.SetDirectDrag(true);
            double originalY=ledge.PointToScreen(new Point()).Y;
            Check(Math.Abs(a.DrawnContactY-originalY)<=1 && Math.Abs(b.DrawnContactY-originalY)<=1,
                "both painted feet at the physical ledge");
            for(int i=0;i<4;i++)
            {
                ledge.Left+=4;
                ledge.Top+=5;
                Observe();
                await Task.Delay(185);
            }
            double top=ledge.PointToScreen(new Point()).Y;
            Check(top>originalY && Math.Abs(a.DrawnContactY-top)<=1 && Math.Abs(b.DrawnContactY-top)<=1,
                "ride the repositioned WPF test ledge");
            Observe(60001);
            await Until(()=>a.PaintedSeat);
            double seated=a.DrawnContactY;
            Console.WriteLine($"DESKTOP seat source={(seated-top)/a.SourceScale:F2} physical={seated-top:F1}");
            Check(Math.Abs(seated-top-11*a.SourceScale)<=1 && Math.Abs(b.DrawnContactY-top)<=1,
                "60s simulated idle paints a scaled sitting correction on one overlay");
            var mouse=a.PointToScreen(new Point(a.ActualWidth/2,a.ActualHeight/2));
            plate.Width=plate.Height=60;
            plate.Left=mouse.X/dpi-30;
            plate.Top=mouse.Y/dpi-30;
            plate.Show();
            a.Topmost=false;
            a.Topmost=true;
            await Task.Delay(125);
            Check(WindowFromPoint(new System.Drawing.Point((int)mouse.X,(int)mouse.Y))==new WindowInteropHelper(plate).Handle,
                "native center hit test passes through the real sample to the test plate");
            plate.Close();
            Observe();
            await Until(()=>!a.PaintedSeat && !scene.Resting);
            Check(Math.Abs(a.DrawnContactY-top)<=1, "return from idle restores real painted baseline");
            Observe(0,new ScreenBlock(true,physical));
            await Until(()=>a.Suppressed && b.Suppressed);
            Observe();
            await Until(()=>!a.Suppressed && !b.Suppressed);
            Check(true,"injected popup bounds suppress and restore real overlays");
            Observe(60001);
            await Until(()=>a.PaintedSeat);
            seated=a.DrawnContactY;
            ledge.Close();
            Observe(60001);
            await Until(()=>a.Travel==TravelMode.Falling);
            double first=a.DrawnContactY;
            Observe();
            await Until(()=>a.Travel==TravelMode.Land);
            Check(first>=seated-1 && first<physical.Bottom && Math.Abs(a.DrawnContactY-physical.Bottom)<=1,
                "closing the seated ledge falls without a lift then lands on the actual work-area bottom");
            await Until(()=>a.Travel==TravelMode.Walking && b.Travel==TravelMode.Walking);
            double saved=actor.Walked;
            await Until(()=>actor.Walked>saved+6);
            Check(Math.Abs(a.DrawnContactY-physical.Bottom)<=1,"walking resumes after landing");
            group.Pets[0].SetWalk(false);
            Check(a.Released && b.IsVisible && scene.Clock.Running,"close one overlay without interrupting the other");
            group.Pets[1].SetWalk(false);
            Check(b.Released && !scene.Clock.Running,"last overlay removes shared timer");
        }
        finally
        {
            if(ledge.IsVisible) ledge.Close();
            if(plate.IsVisible) plate.Close();
            group.Dispose();
        }
        Check(Application.Current.Windows.Count==0,"no visible test surfaces left");
        await CheckTrayAndViewer(source);
    }

    private static async Task CheckTrayAndViewer(MotionSource source)
    {
        var scene=new Scene(source);
        using var group=new PetGroup(windows:(frames,lane)=>new WalkWindow(frames,lane,scene));
        WalkTray? tray=null;
        TrayCommands? menu=null;
        var viewer=new Gallery(group,(g,commands)=>{ menu=commands; return tray=new WalkTray(g,commands); })
        {
            Title="샘플 동작 보기 검사", ShowActivated=false
        };
        try
        {
            viewer.Show();
            Check(!viewer.IsActive, "initial sample viewer does not take focus");
            viewer.Close();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Check(!viewer.IsVisible && tray?.Registered==true && !viewer.Walking && viewer.Notice?.IsVisible==true,
                "close before a walk leaves a restore icon and shows one tray notice");
            var notice = viewer.Notice!;
            Check(notice.Title=="메이플 파트너","the tray notice uses the partner name");
            notice.DoNotShow.IsChecked = true;
            notice.DoNotShow.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(!group.Settings.ShowTrayNotice, "tray notice opt-out is shared by both controls");
            menu!.Show();
            Check(!notice.IsVisible && viewer.Notice == null, "opening the app dismisses its notice");
            Check(viewer.IsVisible && tray?.Registered==false,"tray opens the same idle viewer");
            viewer.Navigate(StudioPage.Motions);
            viewer.Configure(PetSpec.Samples(true),false);
            await Until(()=>viewer.Library.Loaded==113 && group.Pets.All(p=>p.Walking));
            Check(tray?.Registered==true, "sample viewer creates a real notification icon");
            viewer.Player.Playing=false;
            int seen=0;
            foreach(var motion in Motion.All.Where(m => m.Id != 10))
            {
                viewer.Select(motion.Id);
                if(viewer.Player.Current!=motion.Id)throw new Exception($"wrong viewer action for {motion.Code}");
                for(int i=0;i<motion.Count;i++)
                {
                    viewer.Player.Freeze(i);
                    viewer.Refresh();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    if(viewer.Stage.Empty || viewer.Player.Showing!=i)throw new Exception("missing viewer frame");
                    seen++;
                }
            }
            viewer.Player.Playing=true;
            viewer.Player.Advance(viewer.Player.Motion.Duration);
            viewer.Refresh();
            Check(seen==110 && viewer.Player.Current==0 && viewer.List.SelectedIndex==0 && !viewer.Stage.Empty,
                "visible gallery steps across all 110 selectable slots and wraps to the first action at accelerated timing");
            viewer.HideButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(viewer.Notice == null, "tray button honors the checkbox from the close button");
            Check(!viewer.IsVisible && viewer.ReleasedViewer && group.Pets.All(p=>p.Walking) && tray?.Registered==true,
                "viewer close keeps walkers and tray alive while releasing images");
            var original=tray;
            menu!.Show();
            Check(viewer.IsVisible && ReferenceEquals(original,tray),"restore keeps the same tray");
            menu.ToggleTrayNotice();
            viewer.HideButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(viewer.Notice?.IsVisible == true, "tray menu restores the button notice");
            menu.Exit();
            Check(tray?.Registered==false && !scene.Clock.Running && Application.Current.Windows.Count==0,
                "explicit exit dismisses tray, walkers and hidden viewer");
        }
        finally
        {
            viewer.ExitApp();
        }
    }

    private sealed class PopupSource : IEnvironmentSource
    {
        private readonly WindowsSource actual = new();
        public DesktopArea Area;
        public bool Blocked, Resumed, Measured;
        public Reading Read()
        {
            var block = actual.Read().Block;
            if (block.Present) { Blocked=true; Measured |= block.Bounds.HasValue; }
            else if (Blocked) Resumed=true;
            return new(Area,0,block);
        }
    }

    // This check never opens the Start menu or synthesizes input. The tester opens and
    // dismisses it while a test panel has focus. Retain only booleans for the observation.
    private static void CheckPopup()
    {
        var panel = new Window { Title="산책 가림 검사 · 샘플", Width=380, Height=122,
            WindowStartupLocation=WindowStartupLocation.CenterScreen, ResizeMode=ResizeMode.NoResize };
        var status = new System.Windows.Controls.TextBlock { Text="샘플 산책 중", Margin=new Thickness(14) };
        var done = new System.Windows.Controls.Button { Content="검사 종료", Height=30 };
        done.Click += (_,_)=>panel.Close();
        panel.Content = new System.Windows.Controls.StackPanel { Children = { status, done } };
        var source=new PopupSource();
        var scene=new Scene(source);
        WalkWindow[] overlays = new WalkWindow[2];
        using var group=new PetGroup(windows:(f,i)=>overlays[i]=new WalkWindow(f,i,scene));
        var refresh = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(125) };
        bool hidden=false, returned=false;
        int ticks=0;
        refresh.Tick += (_,_)=>{
            if (++ticks>960) { panel.Close(); return; }
            if(overlays.Any(w=>w==null))return;
            hidden |= overlays.Any(w=>w.Suppressed);
            returned |= hidden && !scene.Block.Present && overlays.All(w=>!w.Suppressed);
            var label = $"popup={scene.Block.Present}   hidden={hidden}   restored={returned}";
            if (status.Text!=label) status.Text=label;
        };
        panel.Loaded += (_,_)=>{
            var work=SystemParameters.WorkArea;
            double dpi=VisualTreeHelper.GetDpi(panel).DpiScaleX;
            work.Scale(dpi,dpi);
            source.Area=new DesktopArea(work,dpi);
            group.Configure(PetSpec.Samples(true),false,true);
            refresh.Start();
        };
        panel.ShowDialog();
        refresh.Stop();
        Console.WriteLine($"POPUP detected={source.Blocked} bounds={source.Measured} hidden={hidden} restored={returned}");
        Check(source.Blocked && source.Resumed && hidden && returned,"foreground popup hides overlapping walkers and restores them");
    }
}
