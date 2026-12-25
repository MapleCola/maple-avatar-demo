using System;
using System.Linq;
using Forms = System.Windows.Forms;

namespace Avatar;

internal sealed record TrayCommands(Action Show, Action StopWalks, Action Exit, Action<StudioPage> Open, Action ToggleTrayNotice);

internal sealed class WalkTray : IDisposable
{
    private readonly Forms.ContextMenuStrip menu = new();
    private readonly Forms.NotifyIcon icon;
    private readonly System.Drawing.Icon? custom;

    public WalkTray(PetGroup group, TrayCommands commands)
    {
        custom = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        menu.Items.Add("내 캐릭터 · 숙제", null, (_, _) => commands.Open(StudioPage.Home));
        menu.Items.Add("동작 보기 열기", null, (_, _) => commands.Open(StudioPage.Motions));
        menu.Items.Add("산책 설정 · 속도와 크기", null, (_, _) => commands.Open(StudioPage.Walk));
        var reset = menu.Items.Add("평소대로 돌아가기", null, (_, _) =>
            DesktopActivities.TryChoose(group.Space.Plan, DayMode.Free, out _));
        var presence = menu.Items.Add("플레이 중인 캐릭터", null, (_, _) => commands.Open(StudioPage.Connect));
        var move = new Forms.ToolStripMenuItem("클릭과 드래그");
        move.Click += (_, _) => group.Space.SetDirectDrag(!group.Space.DirectDrag);
        menu.Items.Add(move);
        var alerts = new Forms.ToolStripMenuItem("트레이 이동 알림");
        alerts.Click += (_, _) => commands.ToggleTrayNotice();
        menu.Items.Add(alerts);
        menu.Items.Add(new Forms.ToolStripSeparator());
        var items = new Forms.ToolStripMenuItem[MeetingSpace.MaxPets];
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var button = items[i] = new Forms.ToolStripMenuItem();
            button.Click += (_, _) =>
            {
                if (index >= group.Pets.Count) return;
                var pet = group.Pets[index];
                if (button.Tag is not WeakReference<PetSession> prior || !prior.TryGetTarget(out var target) || target!=pet) return;
                pet.SetWalk(!pet.WantsWalk);
            };
            menu.Items.Add(button);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        var stop = menu.Items.Add("산책만 중지", null, (_, _) => commands.StopWalks());
        menu.Items.Add("앱 종료", null, (_, _) => commands.Exit());
        menu.Opening += (_, _) =>
        {
            var plan = group.Space.Plan;
            reset.Enabled = plan.Mode != DayMode.Free;
            stop.Enabled = group.Pets.Any(p=>p.WantsWalk);
            presence.Visible = group.Presence.Available;
            presence.Text = group.Presence.ManualIndex>=0 ? "플레이 중인 캐릭터 변경 · 해제" : "플레이 중인 캐릭터 지정";
            move.Checked = group.Space.DirectDrag;
            alerts.Checked = group.Settings.ShowTrayNotice;
            for (int i = 0; i < items.Length; i++)
            {
                bool present=group.Pets.Count>1 && i<group.Pets.Count;
                items[i].Visible = present;
                if (!present)
                {
                    items[i].Tag=null;
                    items[i].Text=string.Empty;
                    continue;
                }
                var p = group.Pets[i];
                items[i].Tag=new WeakReference<PetSession>(p);
                items[i].Text = p.Spec.Caption.Replace("&", "&&") + "   ·   " +
                    (p.BlockedByPresence && p.WantsWalk ? "산책 대기 취소" : p.WantsWalk ? "산책 중지" :
                        p.Failure != null || p.WalkError != null ? "다시 시도" : "산책 시작");
            }
        };
        icon = new Forms.NotifyIcon
        {
            Icon = custom ?? System.Drawing.SystemIcons.Application,
            Text = "메이플 파트너",
            ContextMenuStrip = menu,
            Visible = true
        };
        icon.DoubleClick += (_, _) => commands.Show();
    }

    internal bool Registered => icon.Visible;

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        custom?.Dispose();
    }
}
