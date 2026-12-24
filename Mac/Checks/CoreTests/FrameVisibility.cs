using System.Windows;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    // Nontransparent accessories can extend below the fixed (150, 200) foot anchor.
    // Ordinary sample poses end exactly at 200 and used to hide this regression.
    private static void CheckFrameVisibility()
    {
        static Frame Art(int below, int radius, byte tint)
        {
            var pixels = new byte[300 * 300 * 4];
            for (int y = 116; y < 200 + below; y++)
            for (int x = 150 - radius; x < 150 + radius; x++)
            {
                int start = (y * 300 + x) * 4;
                pixels[start] = tint;
                pixels[start + 3] = 255;
            }
            return new Frame(new BitmapSource(pixels));
        }
        var upper = new Rect(-914, -1440, 3440, 1440);
        var screen = new DesktopArea(upper, 1, Monitor: upper);
        int cases = 0;
        foreach (int below in new[] { 1, 5, 18, 32 })
        {
            var ordinary = Art(below, 49, 50);
            var face = Art(below, 49, 170);
            var large = Art(below + 4, 94, 210);
            var bounds = Frame.Union([ordinary]);
            foreach (int size in new[] { 50, 85, 100, 150 })
            foreach (bool right in new[] { false, true })
            {
                var path = WalkTrack.Place(screen, bounds, 0, out _, true, size);
                var ground = Ground.Of(Corridor.For(screen, path, false));
                double x = right ? ground.Right : ground.Left;
                var tap = new WalkResult(path, new Performance(x, 0, new Pose(0, right, 0), face, Gesture: true),
                    new TransitPoint(ground, x, ground.Y, TravelMode.Walking, 0), false, false);
                var before = SpriteLayout.Plan(screen, tap, ordinary, null);
                foreach (var picture in new[] { face, large })
                foreach (bool seated in new[] { false, true })
                {
                    var result = tap with { Sitting = seated, Action = tap.Action with {
                        Perched = seated, Gesture = !seated, Extra = picture } };
                    var draw = SpriteLayout.Plan(screen, result, ordinary, picture);
                    if (draw.Image != picture || draw.Seated != seated)
                        throw new Exception($"lost bottom pose: under={below}, size={size}, seat={seated}");
                    if (draw.Center != before.Center || draw.ContactY != ground.Y ||
                        !upper.Contains(draw.Box) || !draw.Box.Contains(draw.Ink) || draw.Ink.Bottom != 0 ||
                        !DirectDrag.Hits(draw, new(draw.Center, -28), path.Scale, right, new int[1]) ||
                        DirectDrag.Hits(draw, new(draw.Center, 0), path.Scale, right, new int[1]) ||
                        DirectDrag.Hits(draw, new(draw.Center, 1), path.Scale, right, new int[1]))
                        throw new Exception("clipping changed the grip, obscured the face or crossed the seam");
                    cases++;
                }
            }
        }
        Check(cases == 128, "floor gestures and seated poses keep their original anchor at joined screen edges");

        var desk = new DesktopArea(new Rect(0, 33, 1512, 876), 1, Monitor: new Rect(0, 0, 1512, 982));
        var standing = Art(18, 49, 50);
        var smile = Art(18, 49, 190);
        var seatedPose = Art(18, 65, 170);
        SpriteLayout Layout(DesktopArea area, Frame picture, bool seated)
        {
            var path = WalkTrack.Place(area, Frame.Union([standing]), 0, out bool ledge);
            var ground = Ground.Of(Corridor.For(area, path, ledge));
            var action = new Performance(750, 0, default, picture, Perched: seated, Gesture: !seated);
            var result = new WalkResult(path, action, new(ground, 750, ground.Y, TravelMode.Walking, 0), false, seated);
            return SpriteLayout.Plan(area, result, standing, picture, useBottomReserve: false);
        }
        var greeting = Layout(desk, smile, false);
        var sit = Layout(desk, seatedPose, true);
        Check(greeting.Image == smile && sit.Image == seatedPose && sit.Seated && !sit.OverBottom &&
            greeting.ContactY == 909 && sit.ContactY == 909 && greeting.Ink.Bottom == 945 && sit.Ink.Bottom == 945,
            "the Dock keeps the ordinary silhouette without lowering a seated pet");
        var window = desk with { Target = 11, Frame = new Rect(150, 530, 1220, 360) };
        Check(Layout(window, smile, false).ContactY == 530 && Layout(window, seatedPose, true).ContactY == 552,
            "a window ledge keeps its seated offset and standing expressions keep their foot anchor");

        CheckPopupFrame(Art(5, 49, 50), Art(5, 49, 180));
        CheckFlightBoundary(Art(18, 50, 50));
    }

    private static void CheckPopupFrame(Frame body, Frame overlay)
    {
        var src = new WindowsSource();
        var space = new MeetingSpace();
        var rest = new RestFrames(new Library());
        var faces = new GreetingFrames(rest);
        faces.Store(faces.Slots[(int)Greeting.Wink], overlay);
        var pet = new Walker(0, space, faces, () => {}) {
            Trait = Temper.Lively,
            Options = new(false, 8, Intensity.Off, Intensity.Off, Intensity.Off, Intensity.Off)
        };
        space.Attach(pet);
        var win = new WalkWindow(Enumerable.Repeat(body, 7).ToArray(), 0, new Scene(src));
        win.Bind(pet);
        win.Bind(rest, rest.SetActive);
        win.BindFlight(rest.MotionFrames(6)[0], _ => {});
        double[] tick = new double[24], inspect = new double[5];
        double now = 100;
        void SamplePopup(double top, bool idle = false)
        {
            src.Sync([idle ? 61000 : 0, 0, 2, 0, 0, top, 1512, 148,
                0,-982,1512,982,0,-982,1512,982, 0,0,1512,982,0,0,1512,982]);
            for (int i=0; i<20; i++) {
                Array.Clear(tick);
                win.Tick(now += .025, tick);
            }
        }
        SamplePopup(0);
        Check(!pet.Occluded && tick[0] != 0 && tick[2] == 0, "a neighbouring popup touching the seam hides no pixels");
        double x = tick[1];
        Check(win.Pointer(7, x, -50, now), "the visible body still accepts a tap");
        win.Pointer(9, x, -50, now);
        SamplePopup(0);
        win.Inspect(inspect);
        Check(inspect[1] == 1 && tick[19] == 1, "tap changes the displayed image at the seam");
        SamplePopup(-1);
        Check(pet.Occluded && tick[0] == 0 && !win.Pointer(7, x, -50, now), "a one-point overlap still blocks a click");
        SamplePopup(0, true);
        Check(!pet.Occluded && tick[0] != 0 && tick[23] == 1 && tick[9] == 0, "a resting pet stays visible and ignores clicks");
        SamplePopup(0);
        SamplePopup(0);
        Check(win.Pointer(7, x, -50, now) && win.Pointer(8, x, -200, now), "wake restores direct drag");
        SamplePopup(0);
        Check(tick[18] == (int)TravelMode.Held && tick[2] == -150, "drag offset survives the clipped window");
        win.Pointer(9, x, -200, now);
        SamplePopup(0);
        SamplePopup(0);
        Check(tick[2] == 0 && !space.Moving, "dropping returns to the same floor");
        win.Close();
        space.Detach(pet);
    }

    private static void CheckFlightBoundary(Frame body)
    {
        var src = new WindowsSource();
        double[] upper = [0,-982,1512,982,0,-982,1512,982];
        double[] lower = [0,0,1512,982,0,0,1512,982];
        foreach (bool reversed in new[] { false, true })
        {
            src.Sync([0,0,2,0,0,0,0,0, ..(reversed ? lower : upper), ..(reversed ? upper : lower),
                0,reversed ? 17 : 42,reversed ? 42 : 17]);
            var seam = new Point(750, 0);
            var attached = src.At(new Point(750, -1))!.Value;
            Check(src.At(seam)?.DisplayId == 17 && new Scene(src).SupportFloor(seam, attached).DisplayId == 42 &&
                src.At(new Point(750, 982))?.DisplayId == 17,
                $"cursor and planted foot keep independent display ownership, reversed={reversed}");
        }

        var bounds = Frame.Union([body]);
        var area = src.Display(42)!.Value;
        var path = WalkTrack.Place(area, bounds, 0, out _, true);
        var ground = Ground.Of(Corridor.For(area, path, false));
        SpriteLayout Draw(TravelMode mode, double y)
        {
            var r = new WalkResult(path, new Performance(750, 0, default, null),
                new(ground, 750, y, mode, 0), true, false);
            return SpriteLayout.Plan(area, r, body, body, useBottomReserve: false);
        }
        var popup = new ScreenBlock(true, new Rect(0, 0, 1512, 148));
        foreach (var mode in new[] { TravelMode.Prepare, TravelMode.Jump, TravelMode.Skip, TravelMode.Falling, TravelMode.Climb })
        {
            var d = Draw(mode, -1);
            Check(d.Ink.Bottom == 0 && d.Box.Bottom == 0 && !Occlusion.For(popup, d.Ink).BodyHit,
                $"the other display cannot block {mode}");
        }
        var offscreen = Draw(TravelMode.Falling, -1250);
        Check(double.IsFinite(offscreen.Box.Width + offscreen.Ink.Top) && Occlusion.For(default, offscreen.Ink).Full &&
            !Occlusion.For(default, Draw(TravelMode.Falling, -800).Ink).BodyHit,
            "falling in from a disconnected monitor emits no invalid coordinates and restores visibility");
        Check(Draw(TravelMode.Held, -1).Ink.Bottom > 0, "dragging can still cross a display edge");

        // The below-foot pixels used to cover the popup on the very first preparation
        // tick. A false occlusion then cancelled every flight in WalkMotion.Advance.
        (int prepare, int jumps, int ledge) Run(bool blockedBelow)
        {
            src.Sync([0,0,2,1, 0,0,blockedBelow ? 1512 : 0,148, ..upper, ..lower,
                101,0,0,-160,1512,159, 0,42,17]);
            var scene = new Scene(src);
            var space = new MeetingSpace(new Random(21));
            var faces = new GreetingFrames(new RestFrames(new Library()));
            var pet = new Walker(0, space, faces, () => {}, new Random(20)) {
                Options = new(true, 8, Intensity.High, Intensity.High, Intensity.Off, Intensity.Off)
            };
            space.Attach(pet);
            var driver = new WalkMotion(bounds, 0, new Random(15));
            int prepare = 0, jumps = 0, ledge = 0;
            for (int i = 0; i < 5000; i++)
            {
                double now = .025 * i;
                scene.Update(now);
                var r = driver.Advance(scene, scene.Area!.Value, pet, default, false, false, .025, now);
                var draw = SpriteLayout.Plan(driver.DisplayArea, r, body, r.Picture(body), useBottomReserve: false);
                pet.Occluded = Occlusion.For(scene.Block, draw.Ink).BodyHit;
                if (pet.Occluded || draw.Box.Bottom > 0 || draw.Ink.Bottom > 0)
                    throw new Exception($"cross-monitor occlusion at tick {i}, {r.Foot.Mode}");
                driver.RecordDrawing(draw.Center, draw.ContactY);
                if (r.Foot.Mode == TravelMode.Prepare) prepare++;
                if (r.Foot.Mode == TravelMode.Jump) jumps++;
                if (r.Foot is { Mode: TravelMode.Walking, Ground.Id: 101 }) ledge++;
            }
            space.Detach(pet);
            return (prepare, jumps, ledge);
        }
        var control = Run(false);
        Check(control.prepare > 0 && control.jumps > 0 && control.ledge > 0 && Run(true) == control,
            "a popup on the neighbouring monitor leaves preparation, jumps and window walking unchanged");
    }
}
