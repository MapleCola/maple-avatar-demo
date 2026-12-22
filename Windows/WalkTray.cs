using System;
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
        menu.Items.Add("동작 보기 열기", null, (_, _) => commands.Open(StudioPage.Motions));
        menu.Items.Add("숙제 표시 및 새로 고침", null, (_, _) => commands.Open(StudioPage.Tasks));
        var edit = menu.Items.Add("산책 설정 · 크기와 동작", null, (_, _) => commands.Open(StudioPage.Walk));
        var move = new Forms.ToolStripMenuItem("캐릭터 바로 드래그");
        move.Click += (_, _) => group.Space.SetDirectDrag(!group.Space.DirectDrag);
        menu.Items.Add(move);
        var alerts = new Forms.ToolStripMenuItem("트레이 이동 알림");
        alerts.Click += (_, _) => commands.ToggleTrayNotice();
        menu.Items.Add(alerts);
        menu.Items.Add(new Forms.ToolStripSeparator());
        var items = new Forms.ToolStripMenuItem[2];
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            var button = items[i] = new Forms.ToolStripMenuItem();
            button.Click += (_, _) =>
            {
                if (index >= group.Pets.Count) return;
                var pet = group.Pets[index];
                pet.SetWalk(!pet.WantsWalk);
            };
            menu.Items.Add(button);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        var stop = menu.Items.Add("산책만 중지", null, (_, _) => commands.StopWalks());
        menu.Items.Add("앱 종료", null, (_, _) => commands.Exit());
        menu.Opening += (_, _) =>
        {
            bool pair = group.Pets.Count == 2;
            stop.Enabled = group.Pets[0].WantsWalk || pair && group.Pets[1].WantsWalk;
            edit.Text = pair ? "산책 설정 · 크기와 동작  ·  " + SocialText.Bonds[(int)group.Space.Relationship] : "산책 설정 · 크기와 동작";
            move.Checked = group.Space.DirectDrag;
            alerts.Checked = group.Settings.ShowTrayNotice;
            for (int i = 0; i < items.Length; i++)
            {
                items[i].Visible = pair;
                if (!pair) continue;
                var p = group.Pets[i];
                items[i].Text = p.Spec.Caption.Replace("&", "&&") + "   ·   " +
                    (p.WantsWalk ? "산책 중지" : p.Failure != null || p.WalkError != null ? "다시 시도" : "산책 시작");
            }
        };
        icon = new Forms.NotifyIcon
        {
            Icon = custom ?? System.Drawing.SystemIcons.Application,
            Text = "메이플 펫",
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
