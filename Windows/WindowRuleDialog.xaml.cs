using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Avatar;

public partial class WindowRuleDialog : Window
{
    private readonly WindowRules rules;
    private readonly Func<IReadOnlyList<WindowChoice>> refresh;
    private sealed record Choice(string Caption,string AccessibleName,Action Run,string? Help=null);
    private sealed record Row(string Name,string Detail,string Status,params Choice[] Actions);

    internal WindowRuleDialog(WindowRules rules,Func<IReadOnlyList<WindowChoice>>? refresh=null)
    {
        this.rules=rules;
        this.refresh=refresh ?? rules.Refresh;
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        RenderRows();
    }
    private static string Geometry(WindowChoice w) =>
        $"위치 ({w.X}, {w.Y})  ·  {w.Width} × {w.Height}  ·  #{w.Id}";

    private Row Candidate(WindowChoice w)
    {
        string name=WindowRules.Label(w);
        if (w.IsMaple && rules.BlockMaple) return new(name,Geometry(w),"발판에서 제외 중");
        if (rules.Apps.ContainsKey(w.AppKey))
            return new(name,Geometry(w),"",new Choice("앱 제외 해제",name+" 앱 제외 해제",()=>rules.RemoveApp(w.AppKey)));
        var actions=new List<Choice>();
        string label=$"{name} {w.Id}번 창";
        if (rules.Windows.ContainsKey(w.Id))
            actions.Add(new("창 제외 해제",label+" 제외 해제",()=>rules.RemoveWindow(w.Id)));
        else actions.Add(new("이 창만 제외",label+"만 제외",()=>rules.AddWindow(w),
            "이 창 뒤로만 지나가요. 직접 끌어 놓아도 올라서지 않아요."));
        if (w.IsMaple) actions.Add(new("게임 창 발판 제외","모든 메이플스토리 게임 창을 발판에서 제외",
            ()=>rules.SetMaple(true),Maple.ToolTip as string));
        else if (w.AppKey.Length>0) actions.Add(new("앱 전체 제외",name+" 앱 전체 제외",()=>rules.AddApp(w),
            "이 앱의 모든 창 뒤로만 지나가요. 직접 끌어 놓아도 올라서지 않아요."));
        return new(name,Geometry(w),"",actions.ToArray());
    }
    private void RenderRows()
    {
        var open=refresh();
        Scope.Text=rules.Persists
            ? "모든 캐릭터에 적용해요. 개별 창은 이번 실행에만, 앱 전체는 다음 실행에도 제외해요."
            : "모든 캐릭터에 적용해요. 지금은 창과 앱 모두 이번 실행에만 제외해요.";
        Maple.IsChecked=rules.BlockMaple;
        BehindWithoutExit.IsChecked=rules.BehindWithoutExit;
        Candidates.ItemsSource=open.Select(Candidate).ToArray();
        var excluded=new List<Row>();
        foreach (var app in rules.Apps.OrderBy(a=>a.Key))
            excluded.Add(new(app.Value,"앱 전체  ·  "+app.Key,"",
                new Choice("제외 해제",app.Value+" 앱 전체 제외 해제",()=>rules.RemoveApp(app.Key))));
        foreach (var w in rules.Windows.Values.OrderBy(w=>w.Id))
            excluded.Add(new(WindowRules.Label(w),"이 창만  ·  "+Geometry(w),"",
                new Choice("제외 해제",$"{WindowRules.Label(w)} {w.Id}번 창 제외 해제",()=>rules.RemoveWindow(w.Id))));
        Exclusions.ItemsSource=excluded;
        Blocked.Header=$"직접 제외한 항목 {excluded.Count}";
        EmptyOpen.Visibility=open.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyBlocked.Visibility=excluded.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        Warning.Text=rules.Warning;
        Scope.Visibility=rules.Warning.Length==0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private void RefreshList(object sender,RoutedEventArgs args) => RenderRows();
    private void ToggleMaple(object sender,RoutedEventArgs args)
    {
        rules.SetMaple(Maple.IsChecked==true);
        RenderRows();
    }
    private void ToggleBehindWithoutExit(object sender,RoutedEventArgs args)
    {
        rules.SetBehindWithoutExit(BehindWithoutExit.IsChecked==true);
        RenderRows();
    }
    private void Change(object sender,RoutedEventArgs args)
    {
        if (sender is not FrameworkElement { DataContext:Choice action }) return;
        action.Run();
        RenderRows();
    }
}
