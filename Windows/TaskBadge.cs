using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Avatar;

// One read-only vector badge per walking window. No bitmaps or per-frame text formatting.
internal sealed class TaskBadge : Border
{
    private static readonly Brush BackgroundInk = Ink(19, 39, 55);
    private static readonly Brush Gold = Ink(255, 208, 96);
    private static readonly Brush Mint = Ink(116, 245, 195);
    private static Brush Ink(byte r, byte g, byte b)
    {
        var color = new SolidColorBrush(Color.FromRgb(r,g,b));
        color.Freeze();
        return color;
    }
    private static readonly Geometry Crown = Shape("M0,3 L4,6 L7,0 L10,6 L14,3 L12,11 L2,11 Z M2,12 L12,12 L12,14 L2,14 Z");
    private static readonly Geometry Tree = Shape("M7,0 L12,6 L10,6 L14,11 L8.5,11 L8.5,14 L5.5,14 L5.5,11 L0,11 L4,6 L2,6 Z");
    private static Geometry Shape(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }

    private readonly TextBlock boss = Label(), park = Label();
    private readonly StackPanel bossPart, parkPart;
    private readonly TextBlock sample = Label();
    public Size ContentSize { get; private set; }
    private string? first, second;
    private bool demo;
    public int Measures { get; private set; }
    private static TextBlock Label() => new()
    {
        FontFamily = new FontFamily("Segoe UI, Malgun Gothic"), FontSize = 12,
        FontWeight = FontWeights.Bold, Foreground = Brushes.White,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static StackPanel Part(Geometry shape, Brush color, TextBlock value)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4,0,4,0) };
        row.Children.Add(new Path { Data = shape, Fill = color, Width = 14, Height = 14,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,4,0) });
        row.Children.Add(value);
        return row;
    }

    public TaskBadge()
    {
        IsHitTestVisible = Focusable = false;
        Background = BackgroundInk;
        BorderBrush = Brushes.White;
        BorderThickness = new Thickness(1.2);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(3,3,3,3);
        SnapsToDevicePixels = true;
        sample.Text = "예시";
        sample.Foreground = Gold;
        sample.Margin = new Thickness(4,0,3,0);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(sample);
        row.Children.Add(bossPart = Part(Crown, Gold, boss));
        row.Children.Add(parkPart = Part(Tree, Mint, park));
        Child = row;
        Visibility = Visibility.Collapsed;
    }

    public void Update(Homework state)
    {
        string? a = state.Enabled && (state.Choices & BadgeChoice.Boss) != 0 ? state.Boss.Badge : null;
        string? b = state.Enabled && (state.Choices & BadgeChoice.Park) != 0 ? state.Park.Badge : null;
        if (first == a && second == b && demo == state.Sample) return;
        first = a;
        second = b;
        demo = state.Sample;
        if (a == null && b == null)
        {
            boss.Text = park.Text = "";
            ContentSize = default;
            Visibility = Visibility.Collapsed;
            return;
        }
        boss.Text = a ?? "";
        park.Text = b ?? "";
        bossPart.Visibility = a == null ? Visibility.Collapsed : Visibility.Visible;
        parkPart.Visibility = b == null ? Visibility.Collapsed : Visibility.Visible;
        sample.Visibility = demo ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Visibility.Hidden;
        // Do not wait for the next WPF layout pass: placement uses the new width immediately.
        bossPart.InvalidateMeasure();
        parkPart.InvalidateMeasure();
        Child.InvalidateMeasure();
        InvalidateMeasure();
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        ContentSize = DesiredSize;
        Measures++;
    }
}

internal readonly record struct BadgePlan(Rect Host, Rect Badge)
{
    // Physical pixels. The original avatar bounds and anchor remain unchanged inside the extended host.
    public static BadgePlan Place(Rect work, Rect original, Rect body, Size size, double dpi, int lane,
        Rect neighbor, Rect neighborBadge)
    {
        if (size.Width <= 0 || size.Height <= 0) return new(original, Rect.Empty);
        double w = Math.Ceiling(size.Width * dpi), h = Math.Ceiling(size.Height * dpi), gap = Math.Ceiling(4 * dpi);
        if (w > work.Width || h > work.Height) return new(original, Rect.Empty);
        double center = original.Left + original.Width / 2;
        double left = center - w / 2;
        double top = body.Top - gap - h;
        if (!neighbor.IsEmpty)
        {
            double other = neighbor.Left + neighbor.Width / 2;
            if (Math.Abs(other - center) < w + gap + (neighborBadge.IsEmpty ? 0 : neighborBadge.Width) / 2)
            {
                bool onLeft = center < other || center == other && lane == 1;
                left = onLeft ? Math.Min(left, (center + other) / 2 - w - gap) :
                    Math.Max(left, (center + other) / 2 + gap);
            }
        }
        left = Math.Clamp(Math.Round(left), work.Left, work.Right - w);
        var badge = new Rect(left, Math.Floor(top), w, h);
        if (!neighbor.IsEmpty && badge.IntersectsWith(neighbor)) badge.Y = Math.Floor(neighbor.Top - gap - h);
        if (!neighborBadge.IsEmpty && badge.IntersectsWith(neighborBadge)) badge.Y = Math.Floor(neighborBadge.Top - gap - h);
        if (badge.Top < work.Top || badge.IntersectsWith(body) ||
            (!neighbor.IsEmpty && badge.IntersectsWith(neighbor))) return new(original, Rect.Empty);
        // Fixed horizontal padding avoids resizing an HWND at every step when two pets approach.
        double width = Math.Min(work.Width, Math.Max(original.Width, 2 * w + 4 * gap));
        double hostLeft = Math.Clamp(Math.Round(center - width / 2), work.Left, work.Right - width);
        double hostTop = Math.Max(work.Top, Math.Min(original.Top, badge.Top));
        var host = new Rect(hostLeft, hostTop, width, original.Bottom - hostTop);
        if (!host.Contains(badge) || !host.Contains(original)) return new(original, Rect.Empty);
        return new(host, badge);
    }
}
