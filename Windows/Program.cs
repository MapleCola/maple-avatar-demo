using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Avatar;

internal static class Program
{
    // A sample count, even an invalid or missing one, must never fall through
    // to account lookup or the launch-time update check.
    internal static string[] SampleArguments(string[] args) =>
        !args.Contains("--sample") && (args.Contains("--six") || args.Contains("--count"))
            ? [..args,"--sample"] : args;

    internal static bool SkipSavedKey(string[] args) => SampleArguments(args).Contains("--sample") ||
        args.Contains("--sample-check") || args.Contains("--verify");

    internal static int SampleCount(string[] args)
    {
        if (args.Contains("--six")) return MeetingSpace.MaxPets;
        int option=Array.IndexOf(args,"--count");
        if (option>=0 && option+1<args.Length && int.TryParse(args[option+1],out var count) &&
            count is >=1 and <=MeetingSpace.MaxPets) return count;
        return args.Contains("--pair") ? 2 : 1;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--maple-install")
        {
            WindowsInstall.Apply(args);
            return 0;
        }
        args = SampleArguments(args);
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        WindowsEmoji.Initialize();
        bool isolated = args.Contains("--sample") && args.Contains("--sample-check");
        bool offline = SkipSavedKey(args);
        WindowRules.Start(offline);
        var preferences = isolated
            ? new Preferences(System.IO.Path.Combine(AppContext.BaseDirectory, "sample-check.json"))
            : args.Contains("--verify") ? null : Preferences.Local();
        // The connection tab may be opened just to change the sample count.
        var saved = offline ? null : SavedKey.Local();
        var window = new Gallery(new PetGroup(preferences: preferences, automatic:true),
            (g, commands) => new WalkTray(g, commands), saved);
        if (isolated)
        {
            window.Title += " · 샘플 검사";
            window.ConnectButton.IsEnabled = false;
            // An unattended sample-only UI check must not leave its overlays running.
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromMinutes(4) };
            timeout.Tick += (_, _) => { timeout.Stop(); window.ExitApp(); };
            timeout.Start();
        }
        window.UpdateButton.IsEnabled = window.SettingsPage.AutoUpdate.IsEnabled =
            !args.Contains("--sample-check") && !args.Contains("--verify");
        app.MainWindow = window;
        window.Loaded += Start;
        // Propagate the offline verification result, including a readiness timeout.
        return app.Run(window);

        void Start(object sender, RoutedEventArgs e)
        {
            window.Loaded -= Start;
            bool verify = args.Contains("--verify");
            var start = ConnectionStart.Decide(args, saved);
            bool connect = start.Open;
            bool walk = args.Contains("--walk");
            if (verify)
            {
                if (!walk) window.Navigate(StudioPage.Motions);
                // Verify the packaged build without reading user files or sending any requests.
                var started = System.Diagnostics.Stopwatch.StartNew();
                var check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                check.Tick += (_, _) =>
                {
                    bool ready = walk ? window.Walking && !window.IsVisible : window.Library.Loaded == Motion.Total && window.IsVisible;
                    if (!ready && started.Elapsed.TotalSeconds < 15) return;
                    check.Stop();
                    app.Shutdown(ready ? 0 : 1);
                };
                check.Start();
            }
            int count=SampleCount(args);
            if (count>1 && !connect && !verify)
                window.Configure(PetSpec.Samples(count), walk);
            else
                window.Start(null, walk && !connect);
            if (!verify && !isolated)
            {
                window.ReportLaunch(args);
                window.CheckForUpdatesOnLaunch(args);
            }
            if (connect) window.Dispatcher.InvokeAsync(() =>
            {
                if (window.IsVisible) window.OpenPicker(walk, start.Automatic);
            });
        }
    }
}
