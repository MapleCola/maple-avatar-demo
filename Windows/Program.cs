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
        var app = new Application();
        var window = new Gallery();
        app.MainWindow = window;
        window.Loaded += Start;
        app.Run(window);

        void Start(object sender, RoutedEventArgs e)
        {
            window.Loaded -= Start;
            bool verify = args.Contains("--verify");
            bool connect = !verify && args.Contains("--connect") && !args.Contains("--sample");
            bool walk = args.Contains("--walk");
            if (verify)
            {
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
            window.Start(null, walk && !connect);
            if (connect) window.Dispatcher.InvokeAsync(() => window.OpenPicker(walk));
        }
    }
}
