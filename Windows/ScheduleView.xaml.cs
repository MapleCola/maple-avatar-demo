using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Avatar;

// Both surfaces observe the same snapshot. The session owns the interest count,
// request lifetime and celebration. Painting a row must never trigger a request.
public partial class ScheduleView : UserControl
{
    private DataTemplate? template;
    internal Homework? State { get; private set; }
    private ToggleButton? expanded;
    public ScheduleView()
    {
        InitializeComponent();
        Rows.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(Expand));
    }

    private void Expand(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not ToggleButton row) return;
        if (expanded != null && expanded != row) expanded.IsChecked = false;
        expanded = row;
        Dispatcher.InvokeAsync(() =>
        {
            if (expanded == row && row.IsVisible && row.IsChecked == true &&
                row.Parent is FrameworkElement entry)
                entry.BringIntoView(new Rect(0, 0, entry.ActualWidth, System.Math.Min(190, entry.ActualHeight)));
        }, DispatcherPriority.Loaded);
    }

    internal void Bind(PetSession pet, bool compact)
    {
        Unbind();
        State = pet.Homework;
        template = (DataTemplate)FindResource(compact ? "CompactEntry" : "FullEntry");
        Heading.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Credit.Text = State.Sample ? "" : "Data based on NEXON Open API";
        Credit.Visibility = State.Sample ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(RefreshButton, pet.Spec.Caption + " 숙제 새로고침");
        State.Changed += Render;
        Render();
    }

    internal void Unbind()
    {
        if (State != null) State.Changed -= Render;
        State = null;
        expanded = null;
        Rows.Children.Clear();
        Status.Text = Count.Text = Credit.Text = "";
        RefreshButton.IsEnabled = false;
        AutomationProperties.SetName(RefreshButton, "숙제 새로고침");
    }

    private void RefreshClick(object sender, RoutedEventArgs e)
    {
        if (State?.CanRefresh == true) State.Pulse(true);
    }

    private void Render()
    {
        if (State == null) return;
        var lines = State.Rows;
        // Preserve open details and keyboard focus across background refreshes.
        for (int i = 0; i < lines.Count; i++)
        {
            if (i == Rows.Children.Count)
                Rows.Children.Add(new ContentPresenter { ContentTemplate = template });
            ((ContentPresenter)Rows.Children[i]).Content = lines[i];
        }
        while (Rows.Children.Count > lines.Count) Rows.Children.RemoveAt(Rows.Children.Count - 1);
        var done = lines.Count(x => x.Kind == ProgressKind.Done);
        Count.Text = State.AllDone ? "모두 완료" : $"완료 {done}개";
        Count.Visibility = Heading.Visibility == Visibility.Visible && (done > 0 || State.HasRemaining)
            ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = State.Status;
        RefreshButton.ToolTip = State.Loading ? "숙제 조회 중" : State.CanRefresh ? "숙제 새로고침" : "잠시 후 다시 조회할 수 있어요.";
        RefreshButton.Content = State.Loading ? "조회 중" : "새로고침";
        RefreshButton.IsEnabled = State.CanRefresh && !State.Loading;
    }
}
