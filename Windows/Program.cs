using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Avatar;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.FirstOrDefault() == "--maple-install")
        {
            WindowsInstall.Apply(args);
            return;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        bool isolated = args.Contains("--sample") && args.Contains("--sample-check");
        WindowRules.Start(args.Contains("--sample") || args.Contains("--sample-check") || args.Contains("--verify"));
        var preferences = isolated
            ? new Preferences(System.IO.Path.Combine(AppContext.BaseDirectory, "sample-check.json"))
            : args.Contains("--verify") ? null : Preferences.Local();
        var saved = isolated || args.Contains("--verify") ? null : SavedKey.Local();
        var window = new Gallery(new PetGroup(preferences: preferences),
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
        window.UpdateButton.IsEnabled = !isolated && !args.Contains("--verify");
        app.MainWindow = window;
        window.Loaded += Start;
        app.Run(window);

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
            if (args.Contains("--pair") && !connect && !verify)
                window.Configure(PetSpec.Samples(true), walk);
            else
                window.Start(null, walk && !connect);
            if (!verify && !isolated)
            {
                window.ReportLaunch(args);
                if (!args.Contains("--sample") && !args.Contains("--sample-check")) window.CheckForUpdatesOnLaunch();
            }
            if (connect) window.Dispatcher.InvokeAsync(() =>
            {
                if (window.IsVisible) window.OpenPicker(walk, start.Automatic);
            });
        }
    }
}
