using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Avatar;

// Created only for an explicit Together click. Commands stay bound to the
// clicked session, never the gallery's current row or an array index.
internal partial class PartnerPanel : UserControl
{
    private readonly PetMenu owner;
    private readonly PetSession pet;
    internal int Revision { get; private set; }
    private int shownGeneration=-1;
    private DateTimeOffset? nextExpiry;
    private DispatcherTimer? pinExpiry;
    private WardrobeState? shownLook;
    private Button? returnTo;
    private bool readyToStart;
    private bool Active => owner.CanUse(this);

    internal PartnerPanel(PetMenu owner,PetSession target)
    {
        this.owner=owner;
        pet=target;
        InitializeComponent();
        PetName.Text=pet.Spec.Caption;
        Pins.IsVisibleChanged+=(_,_) =>
        {
            if (Pins.IsVisible) { SetPinDeadline(); return; }
            pinExpiry?.Stop();
            Targets.Children.Clear();
            ClearPin.Content=null;
            shownGeneration=-1;
        };
    }

    private static Visibility Visible(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
    private static void Announce(TextBlock label,string text)
    {
        if (label.Text==text) return;
        label.Text=text;
        UIElementAutomationPeer.FromElement(label)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    internal void Warn(string message)
    {
        Problem.Visibility=Visible(!string.IsNullOrWhiteSpace(message));
        Announce(Problem,message);
        if (message.Length!=0) Pages.ScrollToTop();
    }

    private bool At(StackPanel page) => Active && page.Visibility==Visibility.Visible;

    internal void Open() => ShowPage(Home,"함께하기",Stroke);

    private void ShowPage(StackPanel page,string title,Button? focus)
    {
        Revision++;
        Warn("");
        Home.Visibility=Visible(page==Home);
        Drive.Visibility=Visible(page==Drive);
        Pins.Visibility=Visible(page==Pins);
        Stories.Visibility=Visible(page==Stories);
        Wardrobe.Visibility=Visible(page==Wardrobe);
        SetTitle(title);
        if (page==Wardrobe) shownLook=null;
        if (page==Pins) shownGeneration=-1;
        RefreshPage();
        // Never put default keyboard focus on a network action.
        (focus is {IsEnabled:true,Visibility:Visibility.Visible} ? focus : Previous).Focus();
        Pages.ScrollToTop();
    }

    private void SetTitle(string title)
    {
        SectionName.Text=title;
        AutomationProperties.SetName(owner,PetName.Text+" · "+title);
    }

    private void Navigate(object sender,RoutedEventArgs e)
    {
        if (sender==ToGame && At(Pins))
        {
            returnTo=Game;
            ShowPage(Stories,"게임 정보",Previous);
            return;
        }
        if (!At(Home) || sender is not Button button) return;
        returnTo=button;
        if (button==Control) ShowPage(Drive,"직접 조작",Previous);
        else if (button==Bookmark) ShowPage(Pins,"찜",Previous);
        else if (button==Game) ShowPage(Stories,"게임 정보",Previous);
        else if (button==Outfit) ShowPage(Wardrobe,"코디",Previous);
    }

    internal void Back()
    {
        if (!Active) return;
        if (At(Home)) owner.BackToActivities(this);
        else ShowPage(Home,"함께하기",returnTo);
    }

    private void Back(object sender,RoutedEventArgs e) => Back();
    private void Close(object sender,RoutedEventArgs e)
    {
        if (owner.PartnerHost.Content==this) owner.Dismiss(false);
    }

    internal void RefreshPage()
    {
        if (!Active) return;
        if (At(Drive))
        {
            if (readyToStart!=pet.CanManual) Revision++;
            readyToStart=pet.CanManual;
            Start.Content=readyToStart ? "조작 시작" : "시작 가능 여부 다시 확인";
            DriveHint(pet.ManualStatus);
        }
        else if (At(Pins)) RefreshPins();
        else if (At(Stories)) RefreshGame();
        else if (At(Wardrobe)) RefreshLook();
    }

    private void Ask(object sender,RoutedEventArgs e)
    {
        if (!At(Home)) return;
        if (sender==Stroke) owner.AskPartner(this,PartnerAsk.Pet);
        else if (sender==Recent) owner.AskPartner(this,PartnerAsk.Recent);
        else if (sender==Pending) owner.AskPartner(this,PartnerAsk.Pending);
        else if (sender==Wish) owner.AskPartner(this,PartnerAsk.Wish);
        else if (sender==Cheer) owner.AskPartner(this,PartnerAsk.Cheer);
    }

    private void BeginDrive(object sender,RoutedEventArgs e)
    {
        if (!At(Drive)) return;
        // Landing does not emit a network/session change event. Let users
        // recheck readiness without polling or starting on a recheck click.
        if (!pet.CanManual || !readyToStart) { RefreshPage(); return; }
        owner.StartDriving(this);
    }

    internal void DriveHint(string value) => Announce(ManualHint,value);

    internal void DrivingStarted()
    {
        Previous.Visibility=Start.Visibility=Visibility.Collapsed;
        Exit.Content="조작 종료";
        SetTitle("직접 조작 중");
        Warn("");
        DriveHint(pet.ManualStatus);
        Pages.ScrollToTop();
    }

    internal sealed record GoalEntry(string Label,BitmapSource? Icon);

    // Copy only the original non-transparent bounds. A CroppedBitmap would
    // keep the whole 300 x 300 decompressed sheet alive for every button.
    internal static BitmapSource? GoalImage(PartnerStories items,PartnerTopic topic)
    {
        if (!topic.CanPin || !items.Has(topic) || topic.Icon is not
            {Walkable:false,VerifiedBody:false,IsSample:false,Expression:0,Art:-1 or DreamLoot.MotionId} icon ||
            icon.Body!=icon) return null;
        var box=icon.Bounds;
        const int start=(300-IconTile.MaxSide)/2;
        if (box.Width<1 || box.Height<1 || box.X<start || box.Y<start ||
            box.X+box.Width>300-start || box.Y+box.Height>300-start) return null;
        bool cold=icon.Resident==null;
        try
        {
            int stride=box.Width*4;
            var pixels=new byte[stride*box.Height];
            icon.Image.CopyPixels(box,pixels,stride,0);
            var image=BitmapSource.Create(box.Width,box.Height,96,96,PixelFormats.Pbgra32,null,pixels,stride);
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is LoadError or ArgumentException or InvalidOperationException)
        {
            return null;
        }
        finally { if (cold) icon.ReleaseImage(); }
    }

    // Only wake a visible list at its next expiry. No timer reads the user,
    // performs a refresh or runs once the list is hidden.
    private void SetPinDeadline()
    {
        pinExpiry?.Stop();
        if (!Pins.IsVisible || nextExpiry is not {} due) return;
        if (pinExpiry==null)
        {
            pinExpiry=new DispatcherTimer(DispatcherPriority.Background);
            pinExpiry.Tick+=(_,_) =>
            {
                pinExpiry.Stop();
                if (!Pins.IsVisible || !At(Pins)) return;
                if (nextExpiry>pet.Rest.Stories.Now) SetPinDeadline();
                else RefreshPins();
            };
        }
        var delay=(due-pet.Rest.Stories.Now).TotalMilliseconds;
        pinExpiry.Interval=TimeSpan.FromMilliseconds(Math.Clamp(Math.Ceiling(delay),1,int.MaxValue-1));
        pinExpiry.Start();
    }

    private void RefreshPins()
    {
        var items=pet.Rest.Stories;
        var now=items.Now;
        if (shownGeneration==items.Generation && (nextExpiry==null || now<nextExpiry)) return;
        Revision++;
        shownGeneration=items.Generation;
        var pinned=items.Pinned;
        nextExpiry=items.Profile.Live(now) ? items.Profile.Expires : null;
        if (nextExpiry is {} until && until-items.Profile.AsOf>TimeSpan.FromDays(30))
            nextExpiry=items.Profile.AsOf.AddDays(30);
        bool refocus=Targets.IsKeyboardFocusWithin || ClearPin.IsKeyboardFocusWithin;
        Targets.Children.Clear();
        ClearPin.Visibility=Visible(pinned!=null);
        ClearPin.Content=pinned==null ? null : new GoalEntry("찜 해제",GoalImage(items,pinned));
        AutomationProperties.SetName(ClearPin,pinned==null ? "찜 해제" : pinned.Name+" 찜 해제");
        foreach (var topic in items.Topics)
        {
            if (!topic.CanPin || !topic.Live(now)) continue;
            if (topic.Until is {} end && (nextExpiry==null || end<nextExpiry)) nextExpiry=end;
            if (topic==pinned) continue;
            var button=new Button {
                Content=new GoalEntry(topic.Name+" 찜하기",GoalImage(items,topic)),
                Style=(Style)FindResource("PinAction"),
                Tag=topic
            };
            button.Click+=ChoosePin;
            Targets.Children.Add(button);
        }
        bool empty=Targets.Children.Count==0 && pinned==null;
        Announce(PinHint,pinned!=null ? "찜한 목표 · "+pinned.Name : empty
            ? "지금 찜할 수 있는 목표가 없어요." : "목표를 한 개 골라 주세요.");
        ToGame.Visibility=Visible(empty);
        SetPinDeadline();
        if (refocus) (pinned!=null ? ClearPin : Previous).Focus();
    }

    private void ChoosePin(object sender,RoutedEventArgs e)
    {
        if (!At(Pins) || sender is not Button {Tag:PartnerTopic topic} b || !Targets.Children.Contains(b)) return;
        var items=pet.Rest.Stories;
        bool done=items.Generation==shownGeneration && items.Has(topic) && topic.CanPin && items.Pin(topic.Key);
        Warn(done ? "" : "목표 목록이 바뀌었어요. 다시 골라 주세요.");
        shownGeneration=-1;
        RefreshPins();
    }

    private void Unpin(object sender,RoutedEventArgs e)
    {
        if (!At(Pins) || ClearPin.Visibility!=Visibility.Visible) return;
        var items=pet.Rest.Stories;
        if (items.Generation==shownGeneration && items.Pinned!=null)
        {
            items.Pin(null);
            Warn("");
        }
        else Warn("찜한 목표가 바뀌었어요. 확인해 주세요.");
        shownGeneration=-1;
        RefreshPins();
    }

    private static string InKorea(DateTimeOffset stamp) =>
        stamp.ToOffset(TimeSpan.FromHours(9)).ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture);

    private void RefreshGame()
    {
        bool busy=pet.StoryBusy, available=pet.StoryCanRefresh;
        var items=pet.Rest.Stories;
        var now=items.Now;
        bool current=items.Profile.Live(now), offline=pet.Spec.Character==null;
        OfflineHint.Visibility=Visible(offline);
        StoryRequests.Visibility=Visible(!offline);
        if (offline)
        {
            int count=0;
            foreach (var topic in items.Topics)
                if (topic.Live(now)) count++;
            OfflineHint.Text=count>0 ? $"저장된 그림 {count}개 · 실시간 조회 꺼짐" :
                "사용할 수 있는 저장 그림이 없어요. 실시간 조회는 꺼져 있어요.";
        }
        var status=offline && current ? "오프라인 게임 정보" : pet.StoryStatus;
        Announce(StoryHint,!string.IsNullOrWhiteSpace(status) ? status :
            busy ? "게임 정보를 확인하고 있어요." : !available ? "연결한 캐릭터만 새로 불러올 수 있어요." :
            current ? "이 캐릭터의 게임 정보를 확인했어요." : "아직 확인한 게임 정보가 없어요.");
        StoryTime.Visibility=Visible(current);
        StoryTime.Text=current ? "한국 시각 "+InKorea(items.Profile.AsOf)+" 기준" : "";
        if (LoadGame.IsEnabled!=(available && !busy) || StopGame.Visibility!=Visible(busy)) Revision++;
        LoadGame.Content=current ? "게임 정보 갱신" : "게임 정보 불러오기";
        LoadGame.Visibility=Visible(!busy);
        LoadGame.IsEnabled=available && !busy;
        if (!busy && StopGame.IsKeyboardFocusWithin) Previous.Focus();
        StopGame.Visibility=Visible(busy);
    }

    private void FetchGame(object sender,RoutedEventArgs e)
    {
        if (!At(Stories) || pet.StoryBusy || !pet.StoryCanRefresh || !LoadGame.IsEnabled) return;
        Warn(pet.RefreshStories() || !string.IsNullOrWhiteSpace(pet.StoryStatus)
            ? "" : "게임 정보를 불러올 수 없어요. 연결을 확인해 주세요.");
        RefreshGame();
        if (pet.StoryBusy) StopGame.Focus();
    }

    private void CancelGame(object sender,RoutedEventArgs e)
    {
        if (!At(Stories) || !pet.StoryBusy || StopGame.Visibility!=Visibility.Visible) return;
        pet.CancelStories();
        RefreshGame();
        Previous.Focus();
    }

    private void RefreshLook()
    {
        var state=pet.Wardrobe;
        if (shownLook==state) return;
        Revision++;
        bool entering=shownLook==null;
        shownLook=state;
        string date=PartnerControls.Format(state.Date);
        CurrentLook.Text=state.FetchedAt is {} time
            ? $"적용 중 · {date}  /  한국 시각 {InKorea(time)} 확인" :
            pet.Spec.Character==null ? "오프라인 코디" : "현재 코디 · "+date;
        string status=state.Status;
        if (string.IsNullOrWhiteSpace(status)) status=state.Busy ?
            PartnerControls.Format(state.RequestedDate)+" 코디를 확인하고 있어요." :
            !state.Available ? "연결한 캐릭터만 코디를 불러올 수 있어요." : "";
        Announce(OutfitHint,(state.Expired ? "코디 기록이 만료됐어요. " : "")+status);
        OutfitHint.Visibility=Visible(OutfitHint.Text.Length!=0);
        if (!state.Busy && StopLook.IsKeyboardFocusWithin) Previous.Focus();
        StopLook.Visibility=Visible(state.Busy);
        RangeHint.Text="한국 시각 "+PartnerControls.Format(state.FirstDate)+" ∼ "+PartnerControls.Format(state.LastDate);
        if (entering) Day.Text=PartnerControls.Format(state.RequestedDate ?? state.Date ?? state.LastDate);
        Day.IsEnabled=Latest.IsEnabled=Reload.IsEnabled=state.Available && !state.Busy;
        UpdateDate(state);
    }

    private void DateEdited(object sender,TextChangedEventArgs e)
    {
        if (shownLook is {} state) UpdateDate(state);
    }

    private void UpdateDate(WardrobeState state)
    {
        bool valid=PartnerControls.ReadDate(Day.Text,state,out var date);
        DayIssue.Visibility=Visible(!valid && state.Available && !state.Busy);
        ApplyDay.IsEnabled=Day.IsEnabled && valid;
        Yesterday.IsEnabled=ApplyDay.IsEnabled && date>state.FirstDate;
        Tomorrow.IsEnabled=ApplyDay.IsEnabled && date<state.LastDate;
    }

    private void ChangeDay(object sender,RoutedEventArgs e)
    {
        if (!At(Wardrobe) || !Day.IsEnabled) return;
        var state=pet.Wardrobe;
        if (!PartnerControls.ReadDate(Day.Text,state,out var date)) return;
        if (sender==Yesterday && date>state.FirstDate) Day.Text=PartnerControls.Format(date.AddDays(-1));
        if (sender==Tomorrow && date<state.LastDate) Day.Text=PartnerControls.Format(date.AddDays(1));
    }

    private void ApplyLook(object sender,RoutedEventArgs e)
    {
        if (!At(Wardrobe) || sender is not Button {IsEnabled:true}) return;
        var state=pet.Wardrobe;
        if (!state.Available || state.Busy || shownLook!=state) { RefreshLook(); return; }
        bool started;
        if (sender==ApplyDay && PartnerControls.ReadDate(Day.Text,state,out var date)) started=pet.ChangeOutfit(date);
        else if (sender==Latest) started=pet.ChangeOutfit(null);
        else if (sender==Reload) started=pet.RefreshOutfit();
        else return;
        Warn(started || !string.IsNullOrWhiteSpace(pet.Wardrobe.Status)
            ? "" : "코디를 불러올 수 없어요. 연결을 확인해 주세요.");
        RefreshLook();
        if (pet.Wardrobe.Busy) StopLook.Focus();
    }

    private void CancelLook(object sender,RoutedEventArgs e)
    {
        if (!At(Wardrobe) || !pet.Wardrobe.Busy || StopLook.Visibility!=Visibility.Visible) return;
        pet.CancelOutfit();
        RefreshLook();
        Previous.Focus();
    }
}
