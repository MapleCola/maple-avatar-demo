using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    private static int passed;

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS  " + name);
        passed++;
    }

    private static async Task Reject(Func<Task> action, string name, Problem expected = Problem.Invalid)
    {
        try { await action(); }
        catch (LoadError ex) when (ex.Kind == expected) { Check(true, name); return; }
        throw new Exception(name);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            try
            {
                if (args.Contains("--partner-controls-only"))
                {
                    CheckActivityMenu();
                    await CheckPartnerPanel();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--auto-update-only"))
                {
                    CheckAutoUpdate();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--life-only"))
                {
                    await CheckLife();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--life-probe"))
                {
                    LifeProbe.Run();
                    Console.WriteLine("PASS  1 checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--direct-only"))
                {
                    CheckGameMask();
                    CheckActiveWindow();
                    CheckWindowMaskPixels();
                    CheckStartMenuObserver();
                    await CheckDirect();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--intensity-only"))
                {
                    CheckIntensity();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--climb-only"))
                {
                    await CheckClimb();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--behavior-only"))
                {
                    await CheckBehavior();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--cadence-only"))
                {
                    await CheckCadence();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--size-only"))
                {
                    CheckSizeAndMotion();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--roam-only"))
                {
                    await CheckRoam();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--placement-only"))
                {
                    CheckPlacement();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--key-only"))
                {
                    await CheckKeys();
                    Console.WriteLine($"PASS  {passed} checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--motion-desktop"))
                {
                    await CheckDesktopMotion();
                    Console.WriteLine($"PASS  {passed} desktop motion checks");
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--popup-check"))
                {
                    CheckPopup();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--panel-check"))
                {
                    CheckSpeedPanel();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--reference-only"))
                {
                    CheckReference();
                    app.Shutdown(0);
                    return;
                }
                if (args.Contains("--memory"))
                {
                    await MeasureMemory();
                    app.Shutdown(0);
                    return;
                }
                CheckPlayback();
                await CheckImages();
                await CheckRequests();
                await CheckSelectionContrast();
                await CheckStudio();
                await CheckPartnerPanel();
                CheckAutoUpdate();
                if (!args.Contains("--base-only"))
                {
                    await CheckPairs();
                    if (!args.Contains("--duo-only"))
                    {
                        await CheckEnvironment();
                        if (!args.Contains("--walk-only"))
                        {
                            await CheckSocial();
                            if (!args.Contains("--social-only"))
                            {
                                await CheckHomework();
                                if (!args.Contains("--stage5-only"))
                                {
                                    CheckReference();
                                    await CheckMotionV4();
                                    if (!args.Contains("--stage6-only"))
                                    {
                                        await CheckKeys();
                                        CheckPlacement();
                                        if (!args.Contains("--stage7-only"))
                                        {
                                            await CheckRoam();
                                            if (!args.Contains("--stage8-only"))
                                            {
                                                CheckSizeAndMotion();
                                                await CheckCadence();
                                                await CheckBehavior();
                                                await CheckClimb();
                                                CheckIntensity();
                                                CheckGameMask();
                                                CheckActiveWindow();
                                                CheckWindowMaskPixels();
                                                CheckStartMenuObserver();
                                                await CheckDirect();
                                                await CheckLife();
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                if (args.Contains("--desktop"))
                {
                    await CheckWindows(args.Contains("--preview"));
                }
                Console.WriteLine($"PASS  {passed} checks");
                app.Shutdown(0);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL  " + error);
                app.Shutdown(1);
            }
        };
        return app.Run();
    }

    private static void CheckPlayback()
    {
        Check(Motion.All.Length == 42 && Motion.Total == 113, "42 motions, 113 slots");
        Check(Motion.All.Select((m, i) => m.Id == i).All(b => b), "A00..A41 in order");
        var player = new Player();
        Check(player.Current == 4 && player.Playing, "starts at A04");
        var visited = new HashSet<string>();
        double elapsed = 0;
        for (int i = 0; i < 41; i++)
        {
            var motion = player.Motion;
            elapsed += motion.Duration;
            for (int tick = 0; tick < 500 && motion == player.Motion; tick++)
            {
                visited.Add(motion.Action(player.Showing));
                player.Advance(1.0 / 60);
            }
        }
        Check(visited.Count == 110 && visited.All(k=>!k.StartsWith("A10.")) &&
            player.Current == 4 && elapsed + Motion.All[10].Duration is > 124 and < 126,
            $"automatic cycle visits 110 selectable slots, duration {elapsed:F2}s");
        player.Select(9);
        player.Select(10);
        Check(player.Current==11,"step over cast forward");
        player.Select(10);
        Check(player.Current==9,"step over cast backward");
        player.Select(-1);
        Check(player.Current == 41, "wrap back");
        player.Select(42);
        Check(player.Current == 0, "wrap forward");
        player.Select(31);
        player.Freeze(3);
        player.Advance(10);
        Check(!player.Playing && player.Showing == 3, "thumbnail freeze");
        player.Playing = true;
        player.Advance(.22);
        Check(player.Showing == 4, "resume from frozen frame");
        player.Freeze(2);
        player.Select(2);
        Check(!player.Playing && player.Showing == 0, "selection preserves pause");
        Check(Pose.At(.1) == new Pose(0, false, 1) && Pose.At(.61).Index == 2, "rest at right edge");
        Check(Enumerable.Range(0, 44).All(i => Pose.At(1.21 + i * .15).Index == 3 + i % 4), "44 walk steps");
        Check(!Pose.At(8.3).Right && Pose.At(8.5).Right && Pose.At(15.8).Right && !Pose.At(16.3).Right, "mid-rest turns");
        Check(Math.Abs(Pose.At(4.5).Progress - .5) < .001 && Math.Abs(Pose.At(12.3).Progress - .5) < .001, "bidirectional timing");
    }

    private static byte[] Encode(BitmapSource image)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var data = new MemoryStream();
        png.Save(data);
        return data.ToArray();
    }

    private static async Task CheckImages()
    {
        var lib = new Library();
        Check(lib.Next(4, false)?.Code == "A04.0" && lib.Next(31, false)?.Code == "A31.0" &&
            lib.Next(31, true)?.Code == "A00.0", "selected motion and walk priority");
        foreach (var slot in lib.WalkSlots) lib.Store(slot, Sample.Make(slot));
        Check(lib.ForWalk().Length == 7, "seven different walk frames");
        var first = lib.ForWalk()[0];
        var copy = Frame.Decode(Encode(first.Image));
        lib.Store(lib.Groups[4][0], copy);
        Check(lib.Duplicates == 1 && lib.Groups[4][0].Duplicate == "A00.0", "PNG round trip and duplicate tracking");
        lib.Fail(lib.Groups[5][0], "missing");
        Check(lib.Next(4, false)?.Code == "A05.1" && lib.Failed == 1, "continue after missing image");
        var bad = new Library();
        foreach (var s in bad.WalkSlots) bad.Store(s, copy);
        await Reject(() => Task.FromResult(bad.ForWalk()), "reject duplicate walk sprites");
        await Reject(() => Task.FromResult(Frame.Decode([1,2])), "reject malformed PNG");
        var blank = new WriteableBitmap(300, 300, 96, 96, PixelFormats.Bgra32, null);
        await Reject(() => Task.FromResult(Frame.Decode(Encode(blank))), "reject empty PNG");
        var small = new WriteableBitmap(280, 300, 96, 96, PixelFormats.Bgra32, null);
        await Reject(() => Task.FromResult(Frame.Decode(Encode(small))), "reject incorrect size");
    }

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(reply(request));
    }

    private static string RosterFixture()
    {
        object Row(string id, string name, object level, string job, string world = "구름") =>
            new { ocid = id, character_name = name, world_name = world, character_class = job, character_level = level };
        return JsonSerializer.Serialize(new
        {
            account_list = new[]
            {
                new { character_list = new[] {
                    Row("1", "낮은레벨", 99, "초보자"), Row("2", "달빛여우", 280, "아델"),
                    Row("3", "겨울바람", 280, "윈드브레이커"), Row("4", "흰파도", 240, "바이퍼"),
                    Row("5", "해질녘", 255, "아크메이지(불,독)"), Row("6", "바람소리", 284, "소울마스터"),
                    Row("7", "산책시간", 275, "히어로"), Row("8", "무지개", 278, "비숍") } },
                new { character_list = new[] {
                    Row("9", "가을별", "289", "나이트로드", "노을"), Row("10", "별빛정원", 263, "팔라딘", "노을"),
                    Row("11", "맑은아침", 261, "아란", "노을"), Row("12", "여름하늘", 272, "엔젤릭버스터", "노을"),
                    Row("9", "가을별", 289, "나이트로드", "노을"), Row("bad?", "제외", 300, "비숍") } }
            }
        });
    }

    private static HttpResponseMessage Json(string data)
        => new(HttpStatusCode.OK) { Content = new StringContent(data, Encoding.UTF8, "application/json") };

    private static async Task CheckRequests()
    {
        var slot = new Library().Groups[31][4];
        var sample = Encode(Sample.Make(slot).Image);
        Func<HttpResponseMessage>? fault = null;
        string url = "https://open.api.nexon.com/static/maplestory/character/look/demo_1?ignore=1";
        var history = new List<(Uri Uri, bool Key)>();
        HttpResponseMessage Reply(HttpRequestMessage r)
        {
            var uri = r.RequestUri!;
            history.Add((uri, r.Headers.Contains("x-nxopen-api-key")));
            if (fault != null) return fault();
            if (uri.AbsolutePath.EndsWith("/list"))
                return Json(RosterFixture());
            if (uri.AbsolutePath.EndsWith("/basic"))
                return new(HttpStatusCode.OK) { Content = new StringContent(
                    $$"""{"character_name":"겨울바람","world_name":"구름","character_image":"{{url}}"}""") };
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(sample) };
        }
        using var client = new Nexon(new Stub(Reply));
        var roster = await client.ListCharacters("fixture-only", default);
        Check(history.Count == 1 && history[0].Uri.PathAndQuery == "/maplestory/v1/character/list" && history[0].Key,
            "key-only request lists all accounts without a name or image lookup");
        Check(roster.Members.Length == 10 && roster.Members.Select(c => c.Id)
            .SequenceEqual(new[] { "9","6","3","2","8","7","12","10","11","5" }),
            "top 10 across accounts, numeric order, ties, duplicate and invalid IDs");
        Check(roster.Members[0].World == "노을" && roster.Members[0].Job == "나이트로드", "display world and job");
        var selected = roster.Choose(roster.Members[2]);
        await client.Connect(selected, default);
        Check(history.Count == 2 && history[1].Uri.PathAndQuery == "/maplestory/v1/character/basic?ocid=3",
            "only the selected OCID is queried");
        using var few = new Nexon(new Stub(_ => Json("""
            {"account_list":[{"character_list":[{"ocid":"ok","character_name":"짧은목록","world_name":"구름","character_level":262}]}]}
            """)));
        var one = await few.ListCharacters("fixture", default);
        Check(one.Members.Length == 1 && one.Members[0].Job == "—", "less than ten and missing job");
        using var empty = new Nexon(new Stub(_ => Json("""{"account_list":[]}""")));
        await Reject(() => empty.ListCharacters("fixture", default), "empty character list");
        using var missing = new Nexon(new Stub(_ => Json("{}")));
        await Reject(() => missing.ListCharacters("fixture", default), "malformed character list");
        await Reject(() => client.ListCharacters("", default), "reject blank key before network");
        await Reject(() => client.ListCharacters("x\ny", default), "reject invalid key");
        Check(history.Count == 2, "invalid input made no requests");
        await client.Load(slot, default);
        Check(history.Count == 3 && history[0].Key && history[1].Key && !history[2].Key, "API key omitted on image request");
        Check(history.All(h => h.Uri.Host == "open.api.nexon.com" && h.Uri.Scheme == "https") &&
            history[2].Uri.Query == "?action=A31.4&emotion=E00", "fixed host and image query");
        // A failed Connect clears that client's look. Keep the working one for
        // the image cases, and prove every failure went through its own route.
        using var keyed = new Nexon(new Stub(Reply));
        async Task VerifyFailure(string name, Func<HttpResponseMessage> reply, Problem api, Problem image)
        {
            int start = history.Count;
            fault = reply;
            await Reject(() => keyed.ListCharacters(selected.Key, default), name + " roster", api);
            await Reject(() => keyed.Connect(selected, default), name + " basic", api);
            await Reject(() => client.Load(slot, default), name + " image", image);
            fault = null;
            Check(history.Count == start + 3 && history.Skip(start).SequenceEqual(history.Take(3)),
                name + " exact authenticated and keyless routes, one attempt each");
        }
        foreach (var code in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden })
            await VerifyFailure($"HTTP {(int)code}", () => new(code), Problem.Account, Problem.Invalid);
        await VerifyFailure("HTTP 429", () => new(HttpStatusCode.TooManyRequests), Problem.Limit, Problem.Limit);
        foreach (var code in new[] { HttpStatusCode.RequestTimeout, HttpStatusCode.ServiceUnavailable })
            await VerifyFailure($"HTTP {(int)code}", () => new(code), Problem.Connection, Problem.Connection);
        await VerifyFailure("offline", () => throw new HttpRequestException(), Problem.Connection, Problem.Connection);
        await VerifyFailure("timeout", () => throw new TaskCanceledException(), Problem.Connection, Problem.Connection);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        int beforeCancel = history.Count;
        try { await client.Load(slot, cancelled.Token); throw new Exception("cancelled image succeeded"); }
        catch (OperationCanceledException) { Check(history.Count == beforeCancel, "caller cancellation bypasses transport"); }
        await Reject(() => client.Connect(new Selection("겨울바람", "mock", "다른월드", "3"), default), "reject world mismatch");
        await Reject(() => client.Connect(new Selection("다른이름", "mock", "구름", "3"), default), "reject name mismatch");
        url = "https://example.invalid/static/maplestory/character/look/test";
        await Reject(() => client.Connect(selected, default), "reject unrelated image host");
        var folder = Directory.CreateTempSubdirectory("avatar-test-");
        var keyFile = Path.Combine(folder.FullName, "nexon_api_key.txt");
        try
        {
            await Reject(() => Task.FromResult(Selection.ReadKey(keyFile)), "missing key file");
            File.WriteAllText(keyFile, "fixture-only\r\n", Encoding.UTF8);
            Check(Selection.ReadKey(keyFile) == "fixture-only", "key file without registered character, UTF-8 BOM and CRLF");
        }
        finally
        {
            File.Delete(keyFile);
            folder.Delete();
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(System.Drawing.Point point);

    private static async Task CheckSelectionContrast()
    {
        var gallery = new Gallery();
        gallery.Navigate(StudioPage.Motions);
        gallery.Player.Playing = false;
        var content = (FrameworkElement)gallery.Content;
        var size = new Size(870, 675);
        try
        {
            var expected = Motion.All.Where(m => m.Id != 10).ToArray();
            Check(gallery.List.Items.Count == 41, "gallery offers 41 actions");
            for (int i = 0; i < expected.Length; i++)
            {
                var motion = expected[i];
                gallery.List.SelectedIndex = i;
                // A selected index alone does not realize an off-screen virtualized row.
                gallery.List.ScrollIntoView(gallery.List.Items[i]);
                content.Measure(size);
                content.Arrange(new Rect(size));
                content.UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                content.UpdateLayout();
                if (gallery.List.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem { IsSelected: true })
                    throw new Exception($"gallery row {motion.Code} was not realized and selected");
                var item = gallery.List.Items[i];
                var row = (DockPanel)(item is ListBoxItem container ? container.Content : item);
                if (gallery.Player.Current != motion.Id || gallery.Heading.Text != motion.Name ||
                    ((TextBlock)row.Children[0]).Text != motion.Code || gallery.Count.Text != $"{i + 1} / 41")
                    throw new Exception($"gallery row {i} does not select {motion.Code}");
                if (((TextBlock)row.Children[2]).Foreground is not SolidColorBrush brush || brush.Color != Colors.White)
                    throw new Exception($"selected row foreground at {motion.Code}");
            }
            Check(true, "41 rows keep their API codes, headings and selected contrast across scrolling");
        }
        finally { gallery.Close(); }
    }

    private static void CheckPicker(Gallery gallery, bool savePreview)
    {
        int calls = 0;
        var fake = new Nexon(new Stub(r =>
        {
            calls++;
            return calls == 1 ? new(HttpStatusCode.Forbidden) : Json(RosterFixture());
        }));
        var picker = new ConnectionPanel(null, fake);
        var host = new Window { Owner = gallery, Content = picker, Width = 548, Height = 544 };
        picker.Confirmed += host.Close;
        host.Closed += (_, _) => picker.Close();
        Exception? failure = null;
        host.ContentRendered += async (_, _) =>
        {
            try
            {
                Check(picker.Entry.IsVisible && !picker.Picker.IsVisible && picker.Secret.Password.Length == 0,
                    "key-only initial dialog");
                if (savePreview) File.WriteAllBytes("key-entry.png", Encode(Render((FrameworkElement)picker.Content)));
                picker.Secret.Password = "fixture-only";
                await picker.LookupAsync();
                Check(picker.Status.IsVisible && picker.Lookup.IsEnabled && !picker.Picker.IsVisible,
                    "bad key stays in input step and allows retry");
                await picker.LookupAsync();
                picker.UpdateLayout();
                Check(picker.Secret.Password.Length == 0 && !picker.Entry.IsVisible && picker.Members.Items.Count == 10,
                    "lookup clears key field and renders ten rows");
                Check(!picker.Confirm.IsEnabled && picker.Members.SelectedIndex == -1 && picker.Choice == null,
                    "no implicit first character");
                picker.Members.SelectedIndex = 2;
                picker.UpdateLayout();
                Check(picker.Confirm.IsEnabled && picker.Picker.IsVisible && picker.Members.ActualHeight > 150,
                    "selection enables confirmation");
                if (savePreview) File.WriteAllBytes("character-picker.png", Encode(Render((FrameworkElement)picker.Content)));
                picker.Confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            catch (Exception ex) { failure = ex; host.Close(); }
        };
        host.ShowDialog();
        if (failure != null) throw failure;
        Check(picker.Choice?.Id == "3" && picker.Choice.Name == "겨울바람" && picker.Choice.World == "구름",
            "confirmed third row returned expected character");
        var again = new ConnectionPanel(picker.Roster);
        var next = new Window { Owner = gallery, Content = again, Width = 548, Height = 544 };
        next.Show();
        Check(again.Picker.IsVisible && again.Members.Items.Count == 10, "reuse list for character switch");
        again.Change.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(again.Roster == null && again.Members.Items.Count == 0 && again.Entry.IsVisible,
            "changing key clears old results");
        again.Close();
        next.Close();
    }

    private static async Task CheckWindows(bool savePreview)
    {
        var gallery = new Gallery();
        gallery.Show();
        gallery.Start(null);
        gallery.Navigate(StudioPage.Motions);
        gallery.Player.Playing = false;
        for (var i = 0; i < 200 && gallery.Library.Loaded < 113; i++) await Task.Delay(50);
        Check(gallery.Library.Loaded == 113 && gallery.Library.Failed == 0, "WPF sample load");
        Check(gallery.ProgressLabel.Text == "선택 41종 110칸   ·   원본 113/113칸", "gallery separates playable motions from source frames");
        void Step(int from, Key key, int expected, int row)
        {
            gallery.Select(from);
            var input = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(gallery), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            gallery.RaiseEvent(input);
            Check(input.Handled && gallery.Player.Current == expected && !gallery.Player.Playing &&
                gallery.List.SelectedIndex == row && gallery.Heading.Text == Motion.All[expected].Name &&
                gallery.Count.Text == $"{row + 1} / 41", $"gallery {from} {key} selects {expected} and stays paused");
        }
        Step(9, Key.Right, 11, 10);
        Step(11, Key.Left, 9, 9);
        Step(41, Key.Right, 0, 0);
        Step(0, Key.Left, 41, 40);
        CheckPicker(gallery, savePreview);
        var stage = gallery.Stage;
        var images = new HashSet<string>();
        foreach (var motion in Motion.All.Where(m => m.Id != 10))
        {
            gallery.Select(motion.Id);
            if (gallery.Player.Current != motion.Id) throw new Exception($"wrong gallery action for {motion.Code}");
            for (int k = 0; k < motion.Count; k++)
            {
                gallery.Player.Freeze(k);
                gallery.Refresh();
                gallery.UpdateLayout();
                var bitmap = Render(stage);
                var raw = new int[bitmap.PixelWidth * bitmap.PixelHeight];
                bitmap.CopyPixels(raw, bitmap.PixelWidth * 4, 0);
                if (raw.Count(p => p != 0) < 100) throw new Exception("blank " + motion.Action(k));
                images.Add(motion.Action(k));
            }
        }
        Check(images.Count == 110, "WPF rendered every selectable frame (110/110)");
        gallery.Select(2);
        gallery.UpdateLayout();
        if (savePreview)
        {
            File.WriteAllBytes("viewer.png", Encode(Render((FrameworkElement)gallery.Content)));
            // Use the same pixel robot for the Explorer and notification area icon.
            var icon = new CroppedBitmap(gallery.Library.Groups[0][0].Frame!.Image, new Int32Rect(113, 102, 74, 74));
            var png = Encode(icon);
            using var file = new BinaryWriter(File.Create("Avatar.ico"));
            file.Write(new byte[] { 0, 0, 1, 0, 1, 0, 74, 74, 0, 0, 1, 0, 32, 0 });
            file.Write(png.Length);
            file.Write(22);
            file.Write(png);
        }
        // Keep the opt-in desktop check deterministic even when another app has focus.
        var safe = SystemParameters.WorkArea;
        double dpi = VisualTreeHelper.GetDpi(gallery).DpiScaleX;
        var pixels = safe;
        pixels.Scale(dpi, dpi);
        var testArea = new DesktopArea(pixels, dpi);
        var scene = new Scene(new EnvironmentStub { Value = new Reading(testArea, 0) });
        var frames = gallery.Library.ForWalk();
        var route = WalkTrack.Place(testArea, Frame.Union(frames), 0, out _);
        var walk = new WalkWindow(frames, 0, scene);
        var plate = new Window
        {
            Width = route.Width / dpi + 96, Height = route.Height / dpi + 10,
            Left = (route.Left + route.Distance) / dpi - 80, Top = route.Top / dpi - 5,
            WindowStyle = WindowStyle.None, Topmost = true, ShowActivated = false, ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize, Background = Brushes.MintCream
        };
        plate.Show();
        walk.Show();
        await Task.Delay(500);
        var hwnd = new WindowInteropHelper(walk).Handle;
        int flags = WalkWindow.NoActivate | WalkWindow.PassThrough | WalkWindow.ToolWindow | 0x80000;
        Check((WalkWindow.GetStyle(hwnd) & flags) == flags, "layered, transparent, no-activate, tool window");
        var center = walk.PointToScreen(new Point(walk.Width / 2, walk.Height / 2));
        var target = WindowFromPoint(new System.Drawing.Point((int)center.X, (int)center.Y));
        Check(target == new WindowInteropHelper(plate).Handle, "center hit test reaches the underlying test window");
        double start = walk.Left;
        plate.Close();
        Check(Math.Abs(walk.Top + route.AnchorY / dpi - safe.Bottom) < 2, "foot at taskbar edge");
        double min = start;
        var seen = new HashSet<int>();
        var startTime = System.Diagnostics.Stopwatch.StartNew();
        while (startTime.Elapsed.TotalSeconds < 13)
        {
            await Task.Delay(50);
            min = Math.Min(min, walk.Left);
            seen.Add(walk.Current.Index);
            if (walk.Current.Right && walk.Left > min + 25) break;
        }
        Check(min < start - 50 && walk.Left > min + 20 && walk.Current.Right, "desktop walk moved left, turned and moved right");
        Check(seen.Count == 7, "all seven live poses");
        walk.Close();
        gallery.ExitApp();
        Check(Application.Current.Windows.Count == 0, "windows closed cleanly");
    }

    private static RenderTargetBitmap Render(FrameworkElement element)
    {
        var image = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        return image;
    }
}
