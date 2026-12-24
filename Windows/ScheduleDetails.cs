using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Avatar;

// A collapsed group owns no item views until it is actually opened. Once open,
// the same view survives status ticks and is refreshed with a new snapshot.
public sealed class ScheduleDetails : ContentControl
{
    private sealed class Entry(ChecklistRow row) : INotifyPropertyChanged
    {
        public ChecklistRow Row => row;
        public BitmapSource? Image { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;
        public async Task ShowSymbol()
        {
            if (row.Icon.Length == 0) return;
            Image = await Icon(row.Icon);
            PropertyChanged?.Invoke(this, new(nameof(Image)));
        }
    }
    private sealed record Body(ProgressLine Source, Entry[] Rows, string Note);

    public ScheduleDetails()
    {
        Focusable = false;
        IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        IsVisibleChanged += Update;
        DataContextChanged += Update;
    }

    private void Update(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (!IsVisible || DataContext is not ProgressLine line) return;
        if (Content is Body current && current.Source.Equals(line))
        {
            // Only visibility/data changes can request artwork, never a painting tick.
            foreach (var entry in current.Rows) _ = entry.ShowSymbol();
            return;
        }
        var rows = Checklist.Present(line).Select(row => new Entry(row)).ToArray();
        // Older snapshots have just Detail. Current snapshots may repeat an
        // item's warning in the section note, especially for partial results.
        var note = rows.Length == 0 && !string.IsNullOrWhiteSpace(line.Detail) ? line.Detail :
            string.Join("\n", line.Note.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Except(rows.Select(item => item.Row.Detail), StringComparer.Ordinal));
        Content = new Body(line, rows, note);
        // A late response belongs to its original entry, even after a roster switch.
        foreach (var entry in rows) _ = entry.ShowSymbol();
    }

    // UI-dispatcher cache. At most 15 public symbols, with no files or credentials.
    private static readonly Dictionary<string, (DateTime Until, Task<BitmapSource?> Image)> Icons = new(StringComparer.Ordinal);
    private static readonly HttpClient Pictures = new(new HttpClientHandler
    {
        UseCookies = false, AllowAutoRedirect = false, MaxConnectionsPerServer = 2
    }) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 32768 };

    private static async Task<BitmapSource?> Icon(string code)
    {
        if (!Checklist.IsSymbol(code)) return null;
        if (Icons.TryGetValue(code, out var cached) && cached.Until > DateTime.UtcNow)
            return await cached.Image;
        var request = Fetch(code);
        Icons[code] = (DateTime.UtcNow.AddMinutes(2), request);
        var image = await request;
        if (image != null) Icons[code] = (DateTime.UtcNow.AddDays(1), request);
        return image;
    }

    private static async Task<BitmapSource?> Fetch(string code)
    {
        try
        {
            using var response = await Pictures.GetAsync("https://open.api.nexon.com/static/maplestory/item/icon/" + code)
                .ConfigureAwait(false);
            if (response.StatusCode != System.Net.HttpStatusCode.OK) return null;
            var data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (!Checklist.IsSymbolPng(data)) return null;
            using var stream = new MemoryStream(data, writable: false);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Public artwork is optional. Keep the text and status usable offline.
            return null;
        }
    }
}
